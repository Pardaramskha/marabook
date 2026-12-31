using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>Une locution fautive et sa forme juste : une ligne de dict/locutions-fr.tsv.</summary>
    public sealed class Locution
    {
        public string Id = "";      // « locution-nez-a-nez » : stable, tiré de la forme juste
        public string Wrong = "";   // telle qu'écrite dans le fichier
        public string Right = "";
        public string Why = "";
        public bool Doubtful;       // « à vérifier » : discutée par les dictionnaires, ou affaire de sens
        public bool Style;          // « style » (30/12) : un calque, un pléonasme — jamais une faute ; règle « tour-… »
        internal bool NarrationOnly; // « hors-dialogue » : un personnage parle comme il veut
        public int Line;

        internal readonly List<Regex> Patterns = new List<Regex>();
        internal readonly List<string> Anchors = new List<string>();
        internal readonly List<string> Except = new List<string>();
        internal Regex Before; // « si-avant » : un de ces mots doit précéder
    }

    /// <summary>LES LOCUTIONS (2.2.0, lot 4) — des fautes nettes, une ligne de données chacune. Le fichier
    /// dict/locutions-fr.tsv se lit ici ; son format est décrit dans son en-tête. Ajouter une ligne ne touche
    /// pas au code. Une ligne abîmée est ignorée et signalée (Errors) ; les autres servent.</summary>
    public sealed class Locutions
    {
        public readonly List<Locution> Entries = new List<Locution>();
        /// <summary>Les lignes refusées : « ligne 12 : … ».</summary>
        public readonly List<string> Errors = new List<string>();

        private static Locutions _default;
        private static readonly object Gate = new object();

        public static string DataPath
        {
            get { return Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dict"), "locutions-fr.tsv"); }
        }

        /// <summary>La liste livrée avec Marabook, lue une fois. Sans fichier : une liste vide.</summary>
        public static Locutions Default
        {
            get
            {
                lock (Gate)
                {
                    if (_default != null) return _default;
                    string[] lines = null;
                    try { if (File.Exists(DataPath)) lines = File.ReadAllLines(DataPath, Encoding.UTF8); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    _default = Parse(lines ?? new string[0]);
                    return _default;
                }
            }
        }

        /// <summary>Le nom d'une règle de locution ou de petit signe, pour le panneau et le clic droit ;
        /// null si la règle n'est pas d'ici.</summary>
        public const string StylePrefix = "tour-";

        /// <summary>Ce passage est-il dans un dialogue : une réplique au tiret, ou entre guillemets ?</summary>
        private static bool InDialogue(string text, int index)
        {
            // Une réplique au tiret est un dialogue d'un bout à l'autre ; un paragraphe ouvert par un guillemet
            // ne l'est que jusqu'à son fermant (« Viens », dit-elle. Puis le récit reprend).
            var head = text.TrimStart();
            if (head.Length > 0 && (head[0] == '—' || head[0] == '–')) return true;
            var depth = 0;
            for (var i = 0; i < index && i < text.Length; i++)
            {
                if (text[i] == '«' || text[i] == '\u201C') depth++;
                else if ((text[i] == '»' || text[i] == '\u201D') && depth > 0) depth--;
            }
            return depth > 0;
        }

        public static string RuleLabel(string ruleId)
        {
            if (string.IsNullOrEmpty(ruleId)) return null;
            if (ruleId == Glossary.Rule) return Glossary.RuleTitle;
            var sign = SmallSigns.Label(ruleId);
            if (sign != null) return sign;
            if (!ruleId.StartsWith("locution-", StringComparison.Ordinal) && !ruleId.StartsWith(StylePrefix, StringComparison.Ordinal)) return null;
            foreach (var entry in Default.Entries)
                if (entry.Id == ruleId) return "Locution : « " + Regex.Replace(Regex.Replace(entry.Right, @"\{\d+\}", "…"), @"^(?:… )+", "") + " »";
            return null;
        }

        public static Locutions Parse(IList<string> lines)
        {
            var set = new Locutions();
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                string error;
                var entry = ParseLine(line, out error);
                if (entry == null) { set.Errors.Add("ligne " + (i + 1) + " : " + error); continue; }
                // Deux lignes peuvent mener à la même forme juste : une seule règle, plusieurs écritures fautives.
                entry.Line = i + 1;
                set.Entries.Add(entry);
            }
            return set;
        }

        private static Locution ParseLine(string line, out string error)
        {
            error = null;
            var cells = line.Split('\t');
            if (cells.Length < 2) { error = "il faut au moins la forme fautive et la forme juste, séparées par une tabulation"; return null; }
            var entry = new Locution { Wrong = cells[0].Trim(), Right = cells[1].Trim(), Why = cells.Length > 2 ? cells[2].Trim() : "" };
            if (entry.Wrong.Length == 0 || entry.Right.Length == 0) { error = "forme fautive ou forme juste vide"; return null; }
            var level = cells.Length > 4 ? cells[4].Trim().ToLowerInvariant() : "";
            if (level == "à vérifier" || level == "a verifier" || level == "vérifier") entry.Doubtful = true;
            else if (level == "style") entry.Style = true;
            else if (level.Length > 0 && level != "faute") { error = "niveau inconnu « " + cells[4].Trim() + " » (faute, à vérifier, ou style)"; return null; }

            foreach (var raw in entry.Wrong.Split(new[] { " / " }, StringSplitOptions.RemoveEmptyEntries))
            {
                var variant = raw.Trim();
                if (variant.Length == 0) continue;
                int groups;
                string anchor;
                var pattern = PatternOf(variant, out groups, out anchor, out error);
                if (pattern == null) return null;
                foreach (Match reference in Regex.Matches(entry.Right, @"\{(\d+)\}"))
                {
                    var n = int.Parse(reference.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (n < 1 || n > groups) { error = "« {" + n + "} » ne désigne aucun mot de « " + variant + " »"; return null; }
                }
                try { entry.Patterns.Add(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)); }
                catch (ArgumentException) { error = "forme illisible « " + variant + " »"; return null; }
                entry.Anchors.Add(anchor);
            }
            if (entry.Patterns.Count == 0) { error = "forme fautive vide"; return null; }

            if (cells.Length > 3)
                foreach (var raw in cells[3].Split(';'))
                {
                    var item = raw.Trim();
                    if (item.Length == 0) continue;
                    if (item == "hors-dialogue") { entry.NarrationOnly = true; continue; }
                    if (item.StartsWith("si-avant:", StringComparison.Ordinal))
                    {
                        var words = item.Substring("si-avant:".Length).Trim();
                        if (words.Length == 0 || words.IndexOf(' ') >= 0) { error = "« si-avant: » attend des mots séparés par « | »"; return null; }
                        entry.Before = new Regex(@"(?<![\p{L}\-])(?:" + Alternatives(words) + @")(?![\p{L}\-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    }
                    else
                    {
                        if (item.StartsWith("sauf:", StringComparison.Ordinal)) item = item.Substring("sauf:".Length).Trim();
                        if (item.Length > 0) entry.Except.Add(Normalize(item));
                    }
                }
            entry.Id = "locution-" + Slug(Regex.Replace(entry.Right, @"\{\d+\}", " "));
            // Une forme juste faite de rangs seuls (« {1} {2} ») : le nom vient de la forme fautive.
            if (entry.Id == "locution-") entry.Id = "locution-" + Slug(entry.Wrong.Split(new[] { " / " }, StringSplitOptions.None)[0].Replace("|", " "));
            if (entry.Id == "locution-") { error = "rien ne donne de nom à la règle"; return null; }
            // Une tournure de style ne porte pas le préfixe des fautes : elle va à la famille du style.
            if (entry.Style) entry.Id = StylePrefix + entry.Id.Substring("locution-".Length);
            return entry;
        }

        /// <summary>Un mot de la forme fautive, en motif : lettres telles quelles (l'apostrophe vaut la droite
        /// et la courbe), « * » pour une fin de mot libre, « | » entre des variantes.</summary>
        private static string Alternatives(string token)
        {
            var parts = new List<string>();
            foreach (var alternative in token.Split('|'))
            {
                if (alternative.Length == 0) return null;
                var pattern = new StringBuilder();
                foreach (var c in alternative)
                {
                    if (c == '*') pattern.Append(@"\p{L}*");
                    else if (c == '\'' || c == '\u2019') pattern.Append("['\u2019]");
                    else pattern.Append(Regex.Escape(c.ToString()));
                }
                parts.Add(pattern.ToString());
            }
            return string.Join("|", parts.ToArray());
        }

        private static string PatternOf(string variant, out int groups, out string anchor, out string error)
        {
            groups = 0;
            anchor = "";
            error = null;
            var tokens = variant.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var pattern = new StringBuilder(@"(?<![\p{L}\p{N}\-])");
            // « ^ » : en tête de phrase ou de réplique.
            if (tokens.Length > 1 && tokens[0] == "^")
            {
                pattern.Append("(?<=(?:^|[.!?…—–«\u201C]|^-)[ \u00A0\u202F]*)");
                var rest = new string[tokens.Length - 1];
                Array.Copy(tokens, 1, rest, 0, rest.Length);
                tokens = rest;
            }
            var first = true;
            for (var i = 0; i < tokens.Length; i++)
            {
                var alternatives = Alternatives(tokens[i]);
                if (alternatives == null) { error = "variante vide dans « " + tokens[i] + " »"; return null; }
                if (!first) pattern.Append("[ \u00A0\u202F]+");
                first = false;
                pattern.Append("(" + alternatives + ")");
                groups++;
                if (tokens[i].IndexOf('|') < 0 && tokens[i].IndexOf('*') < 0 && tokens[i].Length > anchor.Length) anchor = tokens[i];
            }
            var last = tokens[tokens.Length - 1];
            var lastChar = last[last.Length - 1];
            // Une forme finie par une apostrophe (« d' ») se colle au mot suivant ; une ponctuation finit seule.
            if (char.IsLetterOrDigit(lastChar)) pattern.Append(@"(?![\p{L}\p{N}\-])");
            anchor = Normalize(anchor);
            return pattern.ToString();
        }

        /// <summary>Le texte tel que les locutions le lisent : minuscules, apostrophe droite, blancs simples.
        /// Caractère pour caractère : les positions restent celles du texte.</summary>
        public static string Normalize(string text)
        {
            var chars = text.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                var c = chars[i];
                if (c == '\u2019') chars[i] = '\'';
                else if (c == '\u00A0' || c == '\u202F' || c == '\t') chars[i] = ' ';
                else chars[i] = char.ToLowerInvariant(c);
            }
            return new string(chars);
        }

        /// <summary>« quel que soit » → « quel-que-soit » : sans accents, sans signes.</summary>
        public static string Slug(string text)
        {
            var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var slug = new StringBuilder();
            foreach (var c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (c == 'œ') slug.Append("oe");
                else if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) slug.Append(c);
                else if (slug.Length > 0 && slug[slug.Length - 1] != '-') slug.Append('-');
            }
            return slug.ToString().Trim('-');
        }

        // ------------------------------------------------------------ la recherche

        /// <summary>La capitale et les capitales du passage vont à la correction ; l'apostrophe courbe aussi.</summary>
        public static string Dress(string found, string corrected)
        {
            if (corrected.Length == 0 || found.Length == 0) return corrected;
            if (found.IndexOf('\u2019') >= 0) corrected = corrected.Replace('\'', '\u2019');
            var letters = 0;
            var upper = true;
            foreach (var c in found)
                if (char.IsLetter(c)) { letters++; if (!char.IsUpper(c)) upper = false; }
            if (upper && letters > 1) return corrected.ToUpperInvariant();
            if (char.IsUpper(found[0]) && char.IsLower(corrected[0])) return char.ToUpperInvariant(corrected[0]) + corrected.Substring(1);
            return corrected;
        }

        private static int SentenceStart(string text, int index)
        {
            for (var i = index - 1; i >= 0; i--)
                if (text[i] == '.' || text[i] == '!' || text[i] == '?' || text[i] == '…') return i + 1;
            return 0;
        }

        /// <summary>Les locutions fautives d'un paragraphe.</summary>
        public List<Finding> Find(string text)
        {
            var findings = new List<Finding>();
            if (string.IsNullOrEmpty(text) || Entries.Count == 0) return findings;
            var normal = Normalize(text);
            foreach (var entry in Entries)
                for (var v = 0; v < entry.Patterns.Count; v++)
                {
                    if (entry.Anchors[v].Length > 0 && normal.IndexOf(entry.Anchors[v], StringComparison.Ordinal) < 0) continue;
                    foreach (Match match in entry.Patterns[v].Matches(text))
                    {
                        if (Excepted(entry, normal, match)) continue;
                        if (entry.NarrationOnly && InDialogue(text, match.Index)) continue;
                        var corrected = Regex.Replace(entry.Right, @"\{(\d+)\}", delegate(Match reference)
                        {
                            return match.Groups[int.Parse(reference.Groups[1].Value, CultureInfo.InvariantCulture)].Value;
                        });
                        corrected = Dress(match.Value, corrected);
                        if (corrected == match.Value) continue;
                        var finding = new Finding
                        {
                            Start = match.Index, Length = match.Length, Category = entry.Style ? FindingCategory.Style : FindingCategory.Grammar,
                            Severity = entry.Style ? FindingSeverity.Hint : FindingSeverity.Warning, RuleId = entry.Id, CheckerId = LocutionChecker.CheckerId,
                            Message = "« " + match.Value + " » : " + corrected,
                            Detail = entry.Why.Length > 0 ? entry.Why : "On écrit « " + corrected + " ».",
                            Doubtful = entry.Doubtful
                        };
                        finding.Suggestions.Add(corrected);
                        findings.Add(finding);
                    }
                }
            // Deux lignes sur le même passage : la plus longue parle.
            findings.Sort(delegate(Finding a, Finding b) { return a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.Length.CompareTo(a.Length); });
            for (var i = findings.Count - 1; i > 0; i--)
                if (findings[i].Start < findings[i - 1].End) findings.RemoveAt(i);
            return findings;
        }

        private static bool Excepted(Locution entry, string normal, Match match)
        {
            if (entry.Except.Count > 0)
            {
                var from = Math.Max(0, match.Index - 30);
                var window = normal.Substring(from, Math.Min(normal.Length, match.Index + match.Length + 30) - from);
                foreach (var phrase in entry.Except)
                    if (window.IndexOf(phrase, StringComparison.Ordinal) >= 0) return true;
            }
            if (entry.Before != null)
            {
                // Dans la phrase, les six mots d'avant.
                var start = SentenceStart(normal, match.Index);
                var words = 0;
                var from = match.Index;
                while (from > start && words < 6)
                {
                    from--;
                    if (normal[from] == ' ' && from + 1 < match.Index && normal[from + 1] != ' ') words++;
                }
                if (!entry.Before.IsMatch(normal.Substring(from, match.Index - from))) return true;
            }
            return false;
        }
    }

    /// <summary>LES PETITS SIGNES (2.2.0, lot 4) : cinq fautes de signes que le français écrit sans y penser.
    ///   signe-t-inversion    « demanda-telle », « fit-t-il », « va-il », « a t'il »
    ///   signe-liaison-doublee « lorsque lorsqu'il »
    ///   signe-trait-union    « pars tu ? », « sers toi », « voulez vous », « est ce que »
    ///   signe-cest-ce-que    « c'est-ce que » (le trait d'union n'appartient qu'à « est-ce que »)
    ///   signe-virgule-oui-non « — Oui je viens. »
    /// Ce qui est voulu et ne se relève pas : « faire faire », « nous nous », « Si tu pars tu verras »,
    /// « Entre toi et moi », « Non merci ». « Si » en tête de réplique est une condition : jamais relevé.</summary>
    public static class SmallSigns
    {
        public const string RuleEuphonic = "signe-t-inversion";
        public const string RuleDoubled = "signe-liaison-doublee";
        public const string RuleHyphen = "signe-trait-union";
        public const string RuleCestCe = "signe-cest-ce-que";
        public const string RuleYesNo = "signe-virgule-oui-non";

        public const string RuleVocative = "signe-virgule-apostrophe";

        public static readonly string[] Rules = { RuleEuphonic, RuleDoubled, RuleHyphen, RuleCestCe, RuleYesNo, RuleVocative };

        // Les mots qui interpellent sans rien régir : après eux, un nom est une apostrophe (30/12). Les verbes
        // qui prennent un complément (« Regarde Marthe ! », « Écoute Odalric ») n'y sont pas.
        private static readonly HashSet<string> Callers = new HashSet<string>(StringComparer.Ordinal)
        {
            "désolé", "désolée", "désolés", "désolées", "pardon", "merci", "bonjour", "bonsoir", "salut", "allez", "allons", "tiens", "tenez",
            "voyons", "adieu", "bravo", "courage", "vite", "doucement", "enfin", "entendu", "d'accord", "hé", "oh", "ah", "eh", "dis", "dites",
            "viens", "venez", "oui", "non", "bien", "bon", "alors", "silence", "attention", "revoir", "nuit", "sûr", "plaît", "excuse-moi", "excusez-moi"
        };

        // « ma grande », « mon vieux » : une apostrophe sans nom propre.
        private static readonly HashSet<string> Endearments = new HashSet<string>(StringComparer.Ordinal)
        {
            "grande", "grand", "vieux", "vieille", "ami", "amie", "amis", "chéri", "chérie", "petit", "petite", "petits", "fils", "fille", "garçon",
            "cher", "chère", "belle", "beau", "frère", "sœur", "gars", "pote", "cœur", "amour", "ange", "enfant", "enfants", "bonhomme", "lapin", "puce"
        };


        private static int WordEnd(string text, int at)
        {
            while (at < text.Length && (char.IsLetter(text[at]) || ((text[at] == '-' || text[at] == '\'' || text[at] == '\u2019') && at + 1 < text.Length && char.IsLetter(text[at + 1])))) at++;
            return at;
        }

        /// <summary>LA VIRGULE D'APOSTROPHE (30/12) : « Désolée Marthe. », « Allez ma grande ! », « Pardon Odalric, je
        /// sors. » En dialogue seulement ; après un mot qui interpelle, lui-même en tête de phrase ou après une
        /// virgule ; devant un nom du projet (fiches, dictionnaire) ou « mon vieux », « ma grande » ; et ce nom
        /// suivi d'une ponctuation ou de la fin. « C'est pas Marthe qui l'a dit » ne remplit aucune de ces
        /// conditions. names : les clés pliées de RepetitionChecker.NameSet.</summary>
        public static void Vocatives(string text, ICollection<string> names, List<Finding> findings)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(' ') < 0) return;
            var line = Typography.IsDialogueLine(text);
            var depth = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '«' || c == '\u201C') { depth++; continue; }
                if (c == '»' || c == '\u201D') { if (depth > 0) depth--; continue; }
                if (!char.IsLetter(c) || (i > 0 && (char.IsLetter(text[i - 1]) || text[i - 1] == '-' || text[i - 1] == '\'' || text[i - 1] == '\u2019'))) continue;
                if (!line && depth == 0) { i = WordEnd(text, i) - 1; continue; }
                // Le mot qui interpelle ouvre la phrase, ou suit une virgule.
                var before = i - 1;
                while (before >= 0 && IsSpace(text[before])) before--;
                var opens = before < 0 || ".!?…,—–-«\u201C:".IndexOf(text[before]) >= 0;
                var end = WordEnd(text, i);
                var word = text.Substring(i, end - i).ToLowerInvariant().Replace('\u2019', '\'');
                if (!Callers.Contains(word)) { i = end - 1; continue; }
                // « au revoir », « bonne nuit », « bien sûr », « s'il te plaît » : le dernier mot porte la règle.
                var tail = word == "revoir" || word == "nuit" || word == "sûr" || word == "plaît";
                if (tail)
                {
                    // Le mot d'avant fait la formule : « au revoir », pas « envie de revoir Marthe ».
                    var stop = before;
                    while (before >= 0 && (char.IsLetter(text[before]) || text[before] == '\'' || text[before] == '\u2019')) before--;
                    var previous = text.Substring(before + 1, stop - before).ToLowerInvariant().Replace('\u2019', '\'');
                    var formula = (word == "revoir" && previous == "au") || (word == "nuit" && previous == "bonne") || (word == "sûr" && previous == "bien")
                        || (word == "plaît" && (previous == "te" || previous == "vous"));
                    if (!formula) { i = end - 1; continue; }
                }
                else if (!opens) { i = end - 1; continue; }
                if (end >= text.Length || !IsSpace(text[end]) || end + 1 >= text.Length) { i = end - 1; continue; }
                var target = end + 1;
                var after = -1;
                var lower = WordEnd(text, target) > target ? text.Substring(target, WordEnd(text, target) - target).ToLowerInvariant() : "";
                if ((lower == "mon" || lower == "ma" || lower == "mes") && target + lower.Length < text.Length && IsSpace(text[target + lower.Length]))
                {
                    var noun = target + lower.Length + 1;
                    var nounEnd = WordEnd(text, noun);
                    if (nounEnd > noun && Endearments.Contains(text.Substring(noun, nounEnd - noun).ToLowerInvariant())) after = nounEnd;
                }
                else if (names != null && char.IsUpper(text[target]))
                {
                    // Un nom du projet, en un ou plusieurs mots (« Odalric Vannier »).
                    var at = target;
                    while (at < text.Length && char.IsUpper(text[at]))
                    {
                        var nameEnd = WordEnd(text, at);
                        if (!names.Contains(FrenchTokenizer.Fold(text.Substring(at, nameEnd - at)))) { after = -1; break; }
                        after = nameEnd;
                        if (nameEnd < text.Length && IsSpace(text[nameEnd]) && nameEnd + 1 < text.Length && char.IsUpper(text[nameEnd + 1])) at = nameEnd + 1;
                        else break;
                    }
                }
                if (after < 0) { i = end - 1; continue; }
                var next = after;
                while (next < text.Length && IsSpace(text[next])) next++;
                if (next < text.Length && ",.!?…»\u201D;".IndexOf(text[next]) < 0) { i = end - 1; continue; }
                // « À vérifier » : au banc privé, les trois alertes de la règle restent dans le texte corrigé.
                var vocative = Make(RuleVocative, end, 1, ", ", "Virgule avant « " + text.Substring(target, after - target) + " »",
                    "Le nom de la personne à qui l'on parle se détache par une virgule : « Désolée, Marthe. »");
                vocative.Doubtful = true;
                findings.Add(vocative);
                i = after - 1;
            }
        }

        public static string Label(string rule)
        {
            switch (rule)
            {
                case RuleEuphonic: return "« t » de l'inversion";
                case RuleDoubled: return "Mot de liaison doublé";
                case RuleHyphen: return "Trait d'union de l'inversion ou de l'impératif";
                case RuleCestCe: return "« C'est-ce que »";
                case RuleYesNo: return "Virgule après « oui » ou « non »";
                case RuleVocative: return "Virgule avant le nom de la personne à qui l'on parle";
                default: return null;
            }
        }

        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;
        private const string Pronoun = "(il|elle|ils|elles|on)";

        private static readonly Regex Glued = new Regex(@"(?<![\p{L}\-])(\p{L}*[ae])-t" + Pronoun + @"(?![\p{L}\-])", Options);
        private static readonly Regex Extra = new Regex(@"(?<![\p{L}\-])(\p{L}+[td])-t-" + Pronoun + @"(?![\p{L}\-])", Options);
        private static readonly Regex Missing = new Regex(@"(?<![\p{L}\-])(\p{L}*[ae])-" + Pronoun + @"(?![\p{L}\-])", Options);
        private static readonly Regex Loose = new Regex(@"(?<![\p{L}\-])(\p{L}*[ae])(?:[ \-]t['\u2019]|[ ]t-|-t[ ]|[ ]t[ ])" + Pronoun + @"(?![\p{L}\-])", Options);
        private static readonly Regex Doubled = new Regex(@"(?<![\p{L}\-'\u2019])(lorsque|puisque|quoique|jusque|que|de|ne|je|me|te|se|ce)[ \u00A0\u202F]+(lorsqu|puisqu|quoiqu|jusqu|qu|d|n|j|m|t|s|c)['\u2019]", Options);
        private static readonly Regex DoubledSi = new Regex(@"(?<![\p{L}\-'\u2019])(si)[ \u00A0\u202F]+(s['\u2019]ils?)(?![\p{L}\-])", Options);
        private static readonly Regex CestCe = new Regex(@"(?<![\p{L}\-])c['\u2019]est(-)ce[ \u00A0\u202F]+(?:que|qu['\u2019]|qui|dont)(?![\p{L}\-])", Options);
        private static readonly Regex EstCe = new Regex(@"(?<![\p{L}\-])est( )ce[ \u00A0\u202F]+(?:que|qu['\u2019]|qui|pas)(?![\p{L}\-])", Options);
        private static readonly Regex VerbTu = new Regex(@"(?<![\p{L}\-])(\p{L}+[sx])( )tu(?![\p{L}\-])", Options);
        private static readonly Regex VerbThird = new Regex(@"(?<![\p{L}\-])(\p{L}+[td])( )(il|elle|on|ils|elles)(?![\p{L}\-])", Options);
        private static readonly Regex VerbVous = new Regex(@"(?<![\p{L}\-])(\p{L}+ez)( )vous(?![\p{L}\-])", Options);
        private static readonly Regex VerbNous = new Regex(@"(?<![\p{L}\-])(\p{L}+ons)( )nous(?![\p{L}\-])", Options);
        private static readonly Regex VerbMe = new Regex(@"(?<![\p{L}\-])(\p{L}+[esx])( )(moi|toi)(?![\p{L}\-])", Options);
        private static readonly Regex YesNo = new Regex(@"^[ \u00A0\u202F]*(?:[—–-]|«|\u201C)[ \u00A0\u202F]*(Oui|Non)( )(\p{L}+)", RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // Devant « -il », « -elle » : pas des verbes.
        private static readonly HashSet<string> NotVerbBeforeHyphen = new HashSet<string>(StringComparer.Ordinal)
        {
            "entre", "contre", "grâce", "elle", "celle", "quelle", "telle", "une", "cette", "même", "comme", "la", "ça", "cela", "voilà", "là", "déjà"
        };

        // Des mots finis par s, x, e qui ne sont pas des verbes ici — ou qui en sont un par accident (« puis »,
        // « plus », « entre », « contre »).
        private static readonly HashSet<string> NotVerbs = new HashSet<string>(StringComparer.Ordinal)
        {
            "puis", "mais", "plus", "alors", "pas", "sans", "sous", "vers", "dès", "depuis", "après", "près", "très", "tous", "toutes",
            "jamais", "toujours", "parfois", "hors", "lors", "moins", "fois", "pis", "dans", "chez", "dehors", "dessus", "dessous",
            "ailleurs", "certes", "volontiers", "autres", "entre", "contre", "outre", "comme", "même", "pauvre", "autre", "notre", "votre",
            "elle", "elles", "que", "lorsque", "puisque", "quoique", "parce", "ensuite", "encore", "presque", "avec", "pour", "selon",
            "derrière", "malgré", "grâce", "face", "quelques", "plusieurs", "certains", "certaines", "nous", "vous", "eux", "tes", "mes",
            "ses", "les", "des", "ces", "nos", "vos", "leurs", "une", "cette", "toute", "chaque", "seule", "brave", "sacrée", "sale",
            "petite", "grande", "vieille", "jeune", "belle", "pas", "fils", "bras", "corps", "temps", "gens", "trois", "six", "dix", "deux",
            "aux", "ceux", "mieux", "vieux", "heureux", "ou", "donc", "merci", "salut", "bonjour", "sinon", "surtout", "ainsi", "aussi"
        };

        private static readonly HashSet<string> Subjects = new HashSet<string>(StringComparer.Ordinal)
        {
            "il", "elle", "on", "ils", "elles", "je", "tu", "nous", "vous", "qui", "j", "ça", "cela", "ce", "c"
        };

        private static readonly HashSet<string> ClauseOpeners = new HashSet<string>(StringComparer.Ordinal)
        {
            "et", "mais", "alors", "puis", "donc", "allez", "maintenant", "viens", "allons", "tiens"
        };

        private static readonly HashSet<string> AfterYesNo = new HashSet<string>(StringComparer.Ordinal)
        {
            "oui", "non", "et", "ou", "mais", "merci", "pas", "plus", "loin", "seulement", "sans", "content", "contente", "contents",
            "contentes", "que", "point", "moins", "da", "certes", "bien"
        };

        /// <summary>Le dictionnaire connaît-il ce mot comme une forme de verbe ? Sans dictionnaire : non (les
        /// règles qui en dépendent se taisent).</summary>
        public static bool VerbLike(string word)
        {
            var lower = word.ToLowerInvariant();
            if (NotVerbs.Contains(lower)) return false;
            var engine = SpellDictionary.Default;
            if (engine == null) return false;
            return engine.IsVerbForm(lower);
        }

        private static bool IsSpace(char c) { return c == ' ' || c == '\u00A0' || c == '\u202F' || c == '\t'; }

        private static int SentenceStart(string text, int index)
        {
            for (var i = index - 1; i >= 0; i--)
                if (text[i] == '.' || text[i] == '!' || text[i] == '?' || text[i] == '…') return i + 1;
            return 0;
        }

        private static char SentenceEnd(string text, int index)
        {
            for (var i = index; i < text.Length; i++)
                if (text[i] == '.' || text[i] == '!' || text[i] == '?' || text[i] == '…') return text[i];
            return '\0';
        }

        /// <summary>Le mot qui précède cet endroit, en minuscules ; "" en début de proposition.</summary>
        private static string WordBefore(string text, int index, out bool clauseStart)
        {
            var i = index;
            while (i > 0 && IsSpace(text[i - 1])) i--;
            clauseStart = i == 0 || !(char.IsLetter(text[i - 1]) || text[i - 1] == '\'' || text[i - 1] == '\u2019');
            if (i == 0) return "";
            if (text[i - 1] == '\'' || text[i - 1] == '\u2019') i--;
            var end = i;
            while (i > 0 && char.IsLetter(text[i - 1])) i--;
            return text.Substring(i, end - i).ToLowerInvariant();
        }

        private static bool HasWord(string text, int from, int to, string word)
        {
            var at = from;
            while (at < to)
            {
                var found = text.IndexOf(word, at, to - at, StringComparison.OrdinalIgnoreCase);
                if (found < 0) return false;
                var before = found == 0 || !char.IsLetter(text[found - 1]);
                var after = found + word.Length >= text.Length || !char.IsLetter(text[found + word.Length]);
                if (before && after) return true;
                at = found + word.Length;
            }
            return false;
        }

        private static Finding Make(string rule, int start, int length, string replacement, string message, string detail)
        {
            var finding = new Finding
            {
                Start = start, Length = length, Category = FindingCategory.Grammar, Severity = FindingSeverity.Warning,
                RuleId = rule, CheckerId = LocutionChecker.CheckerId, Message = message, Detail = detail
            };
            finding.Suggestions.Add(replacement);
            return finding;
        }

        /// <summary>« -t- », ou « -T- » après un verbe tout en capitales.</summary>
        private static string T(string verb)
        {
            if (verb.Length < 2) return "-t-";
            foreach (var c in verb)
                if (char.IsLetter(c) && !char.IsUpper(c)) return "-t-";
            return "-T-";
        }

        public static List<Finding> Find(string text) { return Find(text, null); }

        /// <summary>names : les noms propres du projet (clés pliées), pour la virgule d'apostrophe ; null = aucun.</summary>
        public static List<Finding> Find(string text, ICollection<string> names)
        {
            var findings = new List<Finding>();
            if (string.IsNullOrEmpty(text)) return findings;
            Vocatives(text, names, findings);
            var hasHyphen = text.IndexOf('-') >= 0;
            const string euphonic = "Entre un verbe fini par une voyelle et « il », « elle » ou « on », le « t » s'écrit entre deux traits d'union : « demanda-t-elle ». Après un verbe fini par t ou d, il n'y en a pas : « fit-il ».";

            if (hasHyphen)
            {
                foreach (Match match in Glued.Matches(text))
                    findings.Add(Make(RuleEuphonic, match.Index, match.Length, match.Groups[1].Value + T(match.Groups[1].Value) + match.Groups[2].Value,
                        "« " + match.Value + " » : " + match.Groups[1].Value + T(match.Groups[1].Value) + match.Groups[2].Value, euphonic));
                foreach (Match match in Extra.Matches(text))
                    findings.Add(Make(RuleEuphonic, match.Index, match.Length, match.Groups[1].Value + "-" + match.Groups[2].Value,
                        "« " + match.Value + " » : " + match.Groups[1].Value + "-" + match.Groups[2].Value, euphonic));
                foreach (Match match in Missing.Matches(text))
                {
                    if (NotVerbBeforeHyphen.Contains(match.Groups[1].Value.ToLowerInvariant())) continue;
                    findings.Add(Make(RuleEuphonic, match.Index, match.Length, match.Groups[1].Value + T(match.Groups[1].Value) + match.Groups[2].Value,
                        "« " + match.Value + " » : " + match.Groups[1].Value + T(match.Groups[1].Value) + match.Groups[2].Value, euphonic));
                }
                foreach (Match match in CestCe.Matches(text))
                    findings.Add(Make(RuleCestCe, match.Groups[1].Index, 1, " ", "« C'est-ce que » : c'est ce que",
                        "Le trait d'union appartient à la question « est-ce que ». « C'est ce que » s'écrit sans."));
            }
            foreach (Match match in Loose.Matches(text))
            {
                // « Il t'a t'il » : rare. « va t'en » n'a pas de pronom sujet et ne correspond pas.
                var fixedForm = match.Groups[1].Value + T(match.Groups[1].Value) + match.Groups[2].Value;
                if (fixedForm == match.Value) continue;
                findings.Add(Make(RuleEuphonic, match.Index, match.Length, fixedForm, "« " + match.Value + " » : " + fixedForm, euphonic));
            }
            foreach (Match match in Doubled.Matches(text))
            {
                var first = match.Groups[1].Value;
                var second = match.Groups[2].Value;
                if (!string.Equals(first.Substring(0, first.Length - 1), second, StringComparison.OrdinalIgnoreCase)) continue;
                // « de d'Alembert » : un nom à particule.
                var next = match.Index + match.Length;
                if (second.Length == 1 && next < text.Length && char.IsUpper(text[next])) continue;
                var kept = text.Substring(match.Groups[2].Index, match.Index + match.Length - match.Groups[2].Index);
                if (char.IsUpper(first[0])) kept = char.ToUpperInvariant(kept[0]) + kept.Substring(1);
                findings.Add(Make(RuleDoubled, match.Index, match.Length, kept, "« " + match.Value + " » : le mot est écrit deux fois",
                    "Le même mot de liaison est écrit en entier, puis élidé."));
            }
            foreach (Match match in DoubledSi.Matches(text))
            {
                var kept = match.Groups[2].Value;
                if (char.IsUpper(match.Groups[1].Value[0])) kept = char.ToUpperInvariant(kept[0]) + kept.Substring(1);
                findings.Add(Make(RuleDoubled, match.Index, match.Length, kept, "« " + match.Value + " » : le mot est écrit deux fois",
                    "« Si » est écrit en entier, puis élidé."));
            }
            const string hyphen = "Le pronom placé après son verbe s'y attache par un trait d'union : « pars-tu », « sers-toi », « voulez-vous », « est-ce que ».";
            foreach (Match match in EstCe.Matches(text))
            {
                bool clause;
                var before = WordBefore(text, match.Index, out clause);
                var apostrophe = match.Index > 0 && (text[match.Index - 1] == '\'' || text[match.Index - 1] == '\u2019');
                if (apostrophe && (before == "c" || before == "ç")) continue; // « c'est ce que »
                if (!apostrophe && !clause) continue; // « tout est ce qu'il doit être »
                findings.Add(Make(RuleHyphen, match.Groups[1].Index, 1, "-", "« est ce » : est-ce", hyphen));
            }
            Inversions(text, VerbTu, "tu", findings, hyphen);
            Inversions(text, VerbThird, null, findings, hyphen);
            Imperatives(text, VerbVous, findings, hyphen);
            Imperatives(text, VerbNous, findings, hyphen);
            Imperatives(text, VerbMe, findings, hyphen);

            var yesNo = YesNo.Match(text);
            if (yesNo.Success && !AfterYesNo.Contains(yesNo.Groups[3].Value.ToLowerInvariant()))
                findings.Add(Make(RuleYesNo, yesNo.Groups[2].Index, 1, ", ", "Virgule après « " + yesNo.Groups[1].Value + " »",
                    "En tête de réplique, « oui » et « non » se détachent par une virgule."));

            findings.Sort(delegate(Finding a, Finding b) { return a.Start.CompareTo(b.Start); });
            for (var i = findings.Count - 1; i > 0; i--)
                if (findings[i].Start < findings[i - 1].End) findings.RemoveAt(i);
            return findings;
        }

        /// <summary>« pars tu ? », « que fait il ? » : un verbe, un blanc, son sujet — dans une QUESTION, et
        /// sans sujet déjà dit (« Si tu pars tu verras » est juste).</summary>
        private static void Inversions(string text, Regex pattern, string pronoun, List<Finding> findings, string detail)
        {
            foreach (Match match in pattern.Matches(text))
            {
                var verb = match.Groups[1].Value;
                if (SentenceEnd(text, match.Index + match.Length) != '?') continue;
                if (!VerbLike(verb)) continue;
                var start = SentenceStart(text, match.Index);
                var subject = pronoun ?? match.Groups[3].Value;
                if (HasWord(text, start, match.Index, subject)) continue;
                bool clause;
                var before = WordBefore(text, match.Index, out clause);
                if (Subjects.Contains(before)) continue; // « Il sait elle aussi ? »
                findings.Add(Make(RuleHyphen, match.Groups[2].Index, 1, "-", "« " + match.Value + " » : " + verb + "-" + text.Substring(match.Groups[2].Index + 1, match.Index + match.Length - match.Groups[2].Index - 1), detail));
            }
        }

        /// <summary>« sers toi », « voulez vous » : en tête de proposition seulement.</summary>
        private static void Imperatives(string text, Regex pattern, List<Finding> findings, string detail)
        {
            foreach (Match match in pattern.Matches(text))
            {
                var verb = match.Groups[1].Value;
                if (verb.EndsWith("é", StringComparison.OrdinalIgnoreCase)) continue;
                bool clause;
                var before = WordBefore(text, match.Index, out clause);
                if (!clause && !ClauseOpeners.Contains(before)) continue;
                if (!VerbLike(verb)) continue;
                findings.Add(Make(RuleHyphen, match.Groups[2].Index, 1, "-", "« " + match.Value + " » : " + verb + "-" + text.Substring(match.Groups[2].Index + 1, match.Index + match.Length - match.Groups[2].Index - 1), detail));
            }
        }
    }

    /// <summary>Le vérificateur des locutions et des petits signes : par paragraphe, sous le cache du pilote.</summary>
    public class LocutionChecker : IChecker
    {
        public const string CheckerId = "locutions";

        /// <summary>La liste des locutions. Par défaut, celle livrée (dict/locutions-fr.tsv).</summary>
        public Locutions List;

        /// <summary>Les noms propres du projet (clés pliées, RepetitionChecker.NameSet) : la virgule d'apostrophe
        /// en a besoin. Lus à chaque paragraphe vérifié.</summary>
        public Func<ICollection<string>> Names;

        public string Id { get { return CheckerId; } }
        public string Label { get { return "Locutions et petits signes"; } }
        public FindingCategory Category { get { return FindingCategory.Grammar; } }
        public CheckerScope Scope { get { return CheckerScope.ParagraphLocal; } }

        public List<Finding> Check(TextDocument document, StyleSheet styles)
        {
            throw new NotSupportedException("LocutionChecker travaille par paragraphe.");
        }

        public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
        {
            var text = PivotEdit.FlatText(paragraph);
            var findings = (List ?? Locutions.Default).Find(text);
            var signs = SmallSigns.Find(text, Names != null ? Names() : null);
            // Une locution et un petit signe sur le même passage : la locution parle.
            foreach (var sign in signs)
            {
                var covered = false;
                foreach (var finding in findings)
                    if (sign.Start < finding.End && finding.Start < sign.End) { covered = true; break; }
                if (!covered) findings.Add(sign);
            }
            return findings;
        }
    }
}
