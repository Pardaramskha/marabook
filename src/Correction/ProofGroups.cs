using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>Un GROUPE du panneau de correction (2.2.0, lot 2) : les occurrences d'un même mot inconnu, ou
    /// les alertes d'une même règle. Une ligne du panneau, un compte, une fiche ouverte à la fois.</summary>
    public sealed class ProofGroup
    {
        public string Key = "";
        public string Title = "";
        public ProofLevel Level;
        public List<Finding> Findings = new List<Finding>();
        public int Count { get { return Findings.Count; } }
    }

    /// <summary>Le résultat du regroupement : les groupes dans l'ordre du texte, et les NOMS INCONNUS mis de
    /// côté — ils ne comptent dans aucun niveau, le bandeau du panneau les annonce.</summary>
    public sealed class ProofGrouping
    {
        public List<ProofGroup> Groups = new List<ProofGroup>();
        /// <summary>Les alertes des noms inconnus, et le nombre de noms différents.</summary>
        public List<Finding> NameFindings = new List<Finding>();
        public int Names;

        public int CountAt(ProofLevel level)
        {
            var count = 0;
            foreach (var group in Groups) if (group.Level == level) count += group.Count;
            return count;
        }

        public List<ProofGroup> At(ProofLevel level)
        {
            var list = new List<ProofGroup>();
            foreach (var group in Groups) if (group.Level == level) list.Add(group);
            return list;
        }

        /// <summary>Les alertes d'un niveau, dans l'ordre du texte : le parcours « Précédent / Suivant ».</summary>
        public List<Finding> FindingsAt(ProofLevel level)
        {
            var list = new List<Finding>();
            foreach (var group in Groups) if (group.Level == level) list.AddRange(group.Findings);
            list.Sort(delegate(Finding a, Finding b)
            {
                return a.ParagraphIndex != b.ParagraphIndex ? a.ParagraphIndex.CompareTo(b.ParagraphIndex) : a.Start.CompareTo(b.Start);
            });
            return list;
        }

        public ProofGroup GroupOf(Finding finding)
        {
            foreach (var group in Groups) if (group.Findings.Contains(finding)) return group;
            return null;
        }
    }

    /// <summary>LE REGROUPEMENT (2.2.0, lot 2), sans fenêtre : par mot pour l'orthographe, par règle pour le
    /// reste ; ordre stable (celui de la première occurrence) ; un titre lisible, jamais un identifiant.</summary>
    public static class ProofGroups
    {
        public static ProofGrouping Build(List<Finding> findings, TextDocument document)
        {
            return Build(findings, document, true);
        }

        /// <summary>setNamesAside faux : les noms inconnus restent des fautes d'orthographe (aucun bandeau pour les annoncer).</summary>
        public static ProofGrouping Build(List<Finding> findings, TextDocument document, bool setNamesAside)
        {
            var grouping = new ProofGrouping();
            if (findings == null) return grouping;
            var names = setNamesAside ? NameKeys(findings, document) : new HashSet<string>();
            var byKey = new Dictionary<string, ProofGroup>();
            foreach (var finding in findings)
            {
                if (finding.Level == ProofLevel.None) continue;
                if (IsWord(finding) && names.Contains(FrenchTokenizer.Fold(finding.Word)))
                {
                    grouping.NameFindings.Add(finding);
                    continue;
                }
                var key = KeyOf(finding);
                ProofGroup group;
                if (!byKey.TryGetValue(key, out group))
                {
                    group = new ProofGroup { Key = key, Level = finding.Level };
                    byKey[key] = group;
                    grouping.Groups.Add(group);
                }
                group.Findings.Add(finding);
            }
            grouping.Names = names.Count;
            if (grouping.NameFindings.Count == 0) grouping.Names = 0;
            foreach (var group in grouping.Groups) group.Title = TitleOf(group, document);
            return grouping;
        }

        private static bool IsWord(Finding finding)
        {
            return finding.Category == FindingCategory.Spelling && !string.IsNullOrEmpty(finding.Word);
        }

        /// <summary>La clé d'un groupe. Le niveau en fait partie : une même règle de grammaire peut donner une
        /// faute ici (une seule correction) et un passage à vérifier là (plusieurs accords).</summary>
        public static string KeyOf(Finding finding)
        {
            var level = ((int)finding.Level).ToString();
            if (IsWord(finding)) return level + "|mot|" + FrenchTokenizer.Fold(finding.Word);
            if (finding.Category == FindingCategory.Neologism || finding.Category == FindingCategory.Familiar)
                return level + "|" + finding.Category + "|" + FrenchTokenizer.Fold(finding.Word ?? "");
            return level + "|règle|" + RuleName(finding.RuleId);
        }

        /// <summary>Le nom d'une règle sans le suffixe de position de Grammalecte (« __b2_a1_1 »).</summary>
        public static string RuleName(string ruleId)
        {
            if (string.IsNullOrEmpty(ruleId)) return "";
            var cut = ruleId.LastIndexOf("__b", StringComparison.Ordinal);
            if (cut > 0)
            {
                var tail = ruleId.Substring(cut + 3);
                var ok = tail.Length > 0;
                foreach (var c in tail) if (!(char.IsDigit(c) || c == '_' || c == 'a')) { ok = false; break; }
                if (ok) return ruleId.Substring(0, cut);
            }
            return ruleId;
        }

        // ---- les noms inconnus -----------------------------------------------------------------------------

        /// <summary>Les mots inconnus qui ont l'air de NOMS : une capitale initiale suivie de minuscules, vue
        /// au moins une fois AILLEURS qu'en tête de phrase (là, la capitale ne dit rien). Une fois le nom
        /// reconnu, toutes ses occurrences — tête de phrase comprise — sont mises de côté.</summary>
        public static HashSet<string> NameKeys(List<Finding> findings, TextDocument document)
        {
            var names = new HashSet<string>();
            var lowered = new HashSet<string>();
            foreach (var finding in findings)
            {
                if (!IsWord(finding)) continue;
                var word = finding.Word;
                if (!char.IsUpper(word[0])) { lowered.Add(FrenchTokenizer.Fold(word)); continue; }
                if (word.Length < 2) continue;
                var lower = false;
                for (var i = 1; i < word.Length; i++) if (char.IsLower(word[i])) { lower = true; break; }
                if (!lower) continue; // un sigle
                if (StartsSentence(finding, document)) continue;
                names.Add(FrenchTokenizer.Fold(word));
            }
            // Le même mot écrit aussi sans capitale : ce n'est pas un nom, c'est un mot mal écrit.
            names.ExceptWith(lowered);
            return names;
        }

        private static bool StartsSentence(Finding finding, TextDocument document)
        {
            if (document == null || finding.ParagraphIndex < 0 || finding.ParagraphIndex >= document.Paragraphs.Count) return false;
            var text = PivotEdit.FlatText(document.Paragraphs[finding.ParagraphIndex]);
            var at = Math.Min(finding.Start, text.Length) - 1;
            while (at >= 0 && (char.IsWhiteSpace(text[at]) || text[at] == '«' || text[at] == '"' || text[at] == '“' || text[at] == '—' || text[at] == '–' || text[at] == '-')) at--;
            if (at < 0) return true;
            var before = text[at];
            return before == '.' || before == '!' || before == '?' || before == '…' || before == ':' || before == '»';
        }

        // ---- les titres ------------------------------------------------------------------------------------

        private static readonly Dictionary<string, string> HomeTitles = new Dictionary<string, string>
        {
            { "repetition", "Répétition" }, { "style-adverb", "Adverbe en -ment" }, { "style-dull-verb", "Verbe terne" },
            { "style-dialogue", "Verbe de dialogue répété" }, { "familiar", "Familier" }, { "neologism", "Néologisme" },
            // La grammaire en contexte (2.2.0, lot 8) — les noms de marabook_context.py.
            { "contexte-sujet-verbe", "Verbe et sujet séparés par un complément" }, { "contexte-sujet-inverse", "Verbe et sujet placé après lui" },
            { "contexte-mode", "Mode après la conjonction" }, { "contexte-participe-que", "Participe et « que » placé devant" },
            { "contexte-attribut", "Attribut loin de son nom" }, { "contexte-sujets-coordonnes", "Deux sujets, verbe au singulier" }, { "contexte-groupe-nu", "Accord d'un groupe sans déterminant" },
            { "contexte-futur-conditionnel", "Futur pour conditionnel" }, { "contexte-subjonctif-imparfait", "Subjonctif imparfait sans accent" }, { "contexte-imperatif", "Impératif en -es" },
            { "contexte-courrait", "« Courrait » ou « courait »" }, { "contexte-construction", "Construction du verbe" }, { "contexte-lequel", "« Lequel » et son nom" }, { "contexte-pris", "« Prit » ou « pris »" }, { "contexte-cents", "« Cent » au pluriel" }, { "contexte-sense-cense", "« Sensé » ou « censé »" }, { "contexte-ou", "« Ou » ou « où »" }
        };

        /// <summary>Le nom d'une règle pour l'auteur (celui du panneau), ou null si elle n'en a pas.</summary>
        public static string RuleTitle(string ruleId) { return HomeTitle(RuleName(ruleId)); }

        /// <summary>Le nom d'une règle maison pour l'auteur, ou null.</summary>
        private static string HomeTitle(string ruleId)
        {
            string home;
            if (HomeTitles.TryGetValue(ruleId ?? "", out home)) return home;
            return DialogueProof.Label(ruleId) ?? Locutions.RuleLabel(ruleId);
        }

        /// <summary>Le titre d'un groupe : le mot pour l'orthographe ; pour une règle, le passage visé quand il
        /// est le même partout, sinon le début de son message. Jamais l'identifiant de la règle.</summary>
        public static string TitleOf(ProofGroup group, TextDocument document)
        {
            if (group.Findings.Count == 0) return "";
            var first = group.Findings[0];
            if (IsWord(first) || first.Category == FindingCategory.Neologism || first.Category == FindingCategory.Familiar)
                return first.Word.Length > 0 ? first.Word : Label(first.Category);
            var home = HomeTitle(first.RuleId);
            if (home != null)
            {
                // Une règle de dialogue vise un signe, pas un mot : son nom suffit.
                var same = DialogueProof.Label(first.RuleId) != null ? null : CommonText(group, document);
                return same == null ? home : home + " : " + same;
            }
            var common = CommonText(group, document);
            if (common != null && common.Length <= 40) return common;
            return ShortMessage(first.Message);
        }

        private static string Label(FindingCategory category)
        {
            return category == FindingCategory.Neologism ? "Néologisme" : category == FindingCategory.Familiar ? "Familier" : "Signalement";
        }

        /// <summary>Le texte visé, s'il est le même (casse et accents pliés) pour toutes les alertes du groupe.</summary>
        private static string CommonText(ProofGroup group, TextDocument document)
        {
            string shown = null, folded = null;
            foreach (var finding in group.Findings)
            {
                var text = TextOf(finding, document);
                if (string.IsNullOrWhiteSpace(text)) return null;
                var key = FrenchTokenizer.Fold(text);
                if (folded == null) { folded = key; shown = text.Trim(); }
                else if (key != folded) return null;
            }
            return shown;
        }

        public static string TextOf(Finding finding, TextDocument document)
        {
            if (!string.IsNullOrEmpty(finding.Word)) return finding.Word;
            if (document == null || finding.ParagraphIndex < 0 || finding.ParagraphIndex >= document.Paragraphs.Count) return null;
            var text = PivotEdit.FlatText(document.Paragraphs[finding.ParagraphIndex]);
            if (finding.Start < 0 || finding.End > text.Length || finding.Length <= 0) return null;
            return text.Substring(finding.Start, finding.Length);
        }

        /// <summary>Le début d'un message : sa première phrase, coupée court sur une limite de mot.</summary>
        public static string ShortMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "Signalement";
            var text = message.Trim();
            var end = text.IndexOfAny(new[] { '.', ':', '\n', '?' });
            if (end > 8) text = text.Substring(0, end);
            if (text.Length > 48)
            {
                var cut = text.LastIndexOf(' ', 48);
                text = text.Substring(0, cut > 20 ? cut : 48).TrimEnd(',', ';', ' ') + "…";
            }
            return text;
        }

        // ---- corriger les N --------------------------------------------------------------------------------

        /// <summary>Un remplacement à faire : où, quoi attendre, quoi poser.</summary>
        public sealed class Replacement
        {
            public int ParagraphIndex, Start, Length;
            public string Expected = "", Text = "";
        }

        /// <summary>LA correction commune d'un groupe, ou null : « Corriger les N » ne s'offre que si TOUTES les
        /// occurrences reçoivent la même (à la capitale initiale près). Pour un mot inconnu, c'est la première
        /// proposition du dictionnaire (suggestionOf) ; pour une règle, son unique suggestion.</summary>
        public static string CommonFix(ProofGroup group, Func<Finding, string> suggestionOf)
        {
            return CommonFixCore(group, suggestionOf);
        }

        /// <summary>Une alerte qui porte SA correction exacte (2.2.0, lot 3) : les règles de dialogue, de
        /// locution et de petits signes calculent le remplacement de leur plage, un seul. Il ne se retouche
        /// pas (aucune capitale rendue) et diffère d'un passage à l'autre.</summary>
        public static bool IsExact(Finding finding)
        {
            if (finding == null || finding.Suggestions == null || finding.Suggestions.Count != 1) return false;
            var rule = finding.RuleId ?? "";
            return rule.StartsWith("dialogue-", StringComparison.Ordinal) || rule.StartsWith("locution-", StringComparison.Ordinal)
                || rule.StartsWith("signe-", StringComparison.Ordinal) || rule == Glossary.Rule;
        }

        /// <summary>« Corriger les N » s'offre-t-il ? Oui si tous les passages reçoivent la même correction, ou
        /// si chacun porte la sienne, exacte.</summary>
        public static bool CanFixAll(ProofGroup group, Func<Finding, string> suggestionOf)
        {
            if (group == null || group.Level != ProofLevel.Fault || group.Findings.Count < 2) return false;
            var exact = true;
            foreach (var finding in group.Findings)
                if (!IsExact(finding)) { exact = false; break; }
            return exact || CommonFixCore(group, suggestionOf) != null;
        }

        private static string CommonFixCore(ProofGroup group, Func<Finding, string> suggestionOf)
        {
            if (group == null || group.Level != ProofLevel.Fault || group.Findings.Count < 2) return null;
            string fix = null;
            foreach (var finding in group.Findings)
            {
                var own = suggestionOf != null ? suggestionOf(finding)
                    : finding.Suggestions != null && finding.Suggestions.Count == 1 ? finding.Suggestions[0] : null;
                if (string.IsNullOrEmpty(own)) return null;
                var folded = own.ToLowerInvariant();
                if (fix == null) fix = folded;
                else if (fix != folded) return null;
            }
            return fix;
        }

        /// <summary>Les remplacements de « Corriger les N », DE LA FIN VERS LE DÉBUT (les positions d'avant
        /// restent justes). Une occurrence dont le texte n'est plus celui attendu est laissée : on ne corrige
        /// jamais à l'aveugle. La capitale initiale du passage se conserve dans la correction.</summary>
        public static List<Replacement> Replacements(ProofGroup group, TextDocument document, Func<Finding, string> suggestionOf)
        {
            var list = new List<Replacement>();
            if (group == null || document == null) return list;
            foreach (var finding in group.Findings)
            {
                var exact = IsExact(finding);
                var fix = exact ? finding.Suggestions[0]
                    : suggestionOf != null ? suggestionOf(finding)
                    : finding.Suggestions != null && finding.Suggestions.Count > 0 ? finding.Suggestions[0] : null;
                if (fix == null) continue;
                if (finding.ParagraphIndex < 0 || finding.ParagraphIndex >= document.Paragraphs.Count) continue;
                var text = PivotEdit.FlatText(document.Paragraphs[finding.ParagraphIndex]);
                if (finding.Start < 0 || finding.Length <= 0 || finding.End > text.Length) continue;
                var found = text.Substring(finding.Start, finding.Length);
                if (!string.IsNullOrEmpty(finding.Word) && found != finding.Word) continue; // le texte a bougé
                list.Add(new Replacement
                {
                    ParagraphIndex = finding.ParagraphIndex, Start = finding.Start, Length = finding.Length,
                    Expected = found, Text = exact ? fix : KeepInitial(found, fix)
                });
            }
            list.Sort(delegate(Replacement a, Replacement b)
            {
                return a.ParagraphIndex != b.ParagraphIndex ? b.ParagraphIndex.CompareTo(a.ParagraphIndex) : b.Start.CompareTo(a.Start);
            });
            // Deux plages qui se chevauchent : la seconde est laissée.
            for (var i = list.Count - 1; i > 0; i--)
                if (list[i].ParagraphIndex == list[i - 1].ParagraphIndex && list[i].Start + list[i].Length > list[i - 1].Start) list.RemoveAt(i - 1);
            return list;
        }

        /// <summary>La capitale initiale du passage passe à la correction ; un mot tout en capitales le reste.</summary>
        public static string KeepInitial(string original, string corrected)
        {
            if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(corrected)) return corrected ?? "";
            var letters = 0;
            var allUpper = true;
            foreach (var c in original)
                if (char.IsLetter(c)) { letters++; if (!char.IsUpper(c)) allUpper = false; }
            if (allUpper && letters > 1) return corrected.ToUpperInvariant();
            if (char.IsUpper(original[0]) && char.IsLower(corrected[0]))
                return char.ToUpperInvariant(corrected[0]) + corrected.Substring(1);
            return corrected;
        }

        /// <summary>Applique les remplacements au document (déjà triés de la fin vers le début). Rend le nombre
        /// de passages corrigés. Chacun revérifie son texte : un paragraphe modifié entre-temps est sauté.</summary>
        public static int Apply(TextDocument document, List<Replacement> replacements, ICollection<int> touched)
        {
            var count = 0;
            foreach (var r in replacements)
            {
                if (r.ParagraphIndex < 0 || r.ParagraphIndex >= document.Paragraphs.Count) continue;
                var paragraph = document.Paragraphs[r.ParagraphIndex];
                var text = PivotEdit.FlatText(paragraph);
                if (r.Start < 0 || r.Start + r.Length > text.Length) continue;
                if (text.Substring(r.Start, r.Length) != r.Expected) continue;
                PivotEdit.ReplaceText(paragraph, r.Start, r.Start + r.Length, r.Text);
                if (touched != null && !touched.Contains(r.ParagraphIndex)) touched.Add(r.ParagraphIndex);
                count++;
            }
            return count;
        }

        // ---- le parcours -----------------------------------------------------------------------------------

        /// <summary>L'alerte qui suit (ou précède) une position, parmi celles d'un niveau ; boucle au bout.</summary>
        public static Finding Next(List<Finding> ordered, int paragraph, int offset, int direction)
        {
            if (ordered == null || ordered.Count == 0) return null;
            if (direction > 0)
            {
                foreach (var finding in ordered)
                    if (finding.ParagraphIndex > paragraph || (finding.ParagraphIndex == paragraph && finding.Start >= offset)) return finding;
                return ordered[0];
            }
            for (var i = ordered.Count - 1; i >= 0; i--)
            {
                var finding = ordered[i];
                if (finding.ParagraphIndex < paragraph || (finding.ParagraphIndex == paragraph && finding.End < offset)) return finding;
            }
            return ordered[ordered.Count - 1];
        }
    }
}
