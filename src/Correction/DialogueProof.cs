using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>Un défaut de dialogue : où, quelle règle, et la correction EXACTE de la plage.</summary>
    public sealed class DialogueIssue
    {
        public int Paragraph;
        public int Start;
        public int Length;
        public string Rule = "";
        public string Message = "";
        public string Detail = "";
        public string Replacement = "";
        public int RelatedParagraph = -1; // le guillemet ouvrant d'un guillemet jamais fermé
        public int RelatedStart;
    }

    /// <summary>LE DIALOGUE FRANÇAIS, À LA NORME DE LA MAISON (2.2.0, lot 3). Une seule analyse, pure, sur les
    /// textes des paragraphes : le vérificateur en fait des signalements, la passe des dialogues en applique
    /// les corrections. Elle relève :
    ///   - un guillemet jamais fermé, un fermant sans ouvrant, des guillemets imbriqués mal fermés ;
    ///   - la dernière réplique hors norme (« Viens, » dit-il. ou « Viens, dit-il. ») — jamais sans choix ;
    ///   - la virgule absente avant l'incise ;
    ///   - les deux-points absents avant une réplique annoncée par un verbe de parole ;
    ///   - l'incise commencée par une capitale après « ! », « ? » ou « … ».
    /// Les blocs sont ceux de DialoguePass.Blocks ; les incises, celles d'Incise.
    ///
    /// Ce qui est JUSTE et ne se relève pas : la réplique qui reprend après l'incise (« Donne, dit-elle. Tout
    /// de suite. ») ; l'impératif (« Attends, fais-moi une place. ») ; un titre ou un surnom entre guillemets
    /// (« une chanson intitulée « Marées » ») ; une citation sur plusieurs paragraphes, avec ou sans
    /// guillemets de suite ; une question à sujet inversé (« Que dit-il ? »).</summary>
    public static class DialogueProof
    {
        public const string RuleOpen = "dialogue-guillemet-ouvert";
        public const string RuleStray = "dialogue-guillemet-ferme";
        public const string RuleNested = "dialogue-guillemets-imbriques";
        public const string RuleLast = "dialogue-derniere-replique";
        public const string RuleComma = "dialogue-virgule-incise";
        public const string RuleColon = "dialogue-deux-points";
        public const string RuleCapital = "dialogue-capitale-incise";
        public const string RulePoint = "dialogue-point-final";
        public const string RuleEarly = "dialogue-guillemet-tot";

        public static readonly string[] Rules = { RuleOpen, RuleStray, RuleNested, RuleLast, RuleComma, RuleColon, RuleCapital, RulePoint, RuleEarly };

        /// <summary>Le nom d'une règle, pour l'auteur.</summary>
        public static string Label(string rule)
        {
            switch (rule)
            {
                case RuleOpen: return "Guillemet jamais fermé";
                case RuleStray: return "Guillemet fermant sans ouvrant";
                case RuleNested: return "Guillemets imbriqués mal fermés";
                case RuleLast: return "Dernière réplique avec incise";
                case RuleComma: return "Virgule avant l'incise";
                case RuleColon: return "Deux-points avant la réplique";
                case RuleCapital: return "Capitale en tête d'incise";
                case RulePoint: return "Point final et guillemet fermant";
                case RuleEarly: return "Guillemet fermé avant la fin du dialogue";
                default: return null;
            }
        }

        // Après ces mots, un verbe à sujet inversé n'est pas une incise : « Que dit-il », « Peut-être
        // pensait-elle », « Ainsi parlait-il ».
        private static readonly HashSet<string> NotBeforeIncise = new HashSet<string>(StringComparer.Ordinal)
        {
            "que", "qu", "où", "quand", "comment", "pourquoi", "qui", "quoi", "combien", "lequel", "laquelle",
            "lesquels", "lesquelles", "ainsi", "aussi", "être", "doute", "peine", "encore", "moins", "plus",
            "vain", "toujours", "alors", "puis", "et", "mais", "donc", "tant", "certes", "là", "jamais", "comme",
            "ou", "car", "si", "tout", "ne", "n"
        };

        // Un guillemet qui suit l'un de ces mots en est le complément : pas de deux-points.
        private static readonly HashSet<string> CarriesQuote = new HashSet<string>(StringComparer.Ordinal)
        {
            "un", "une", "le", "la", "les", "des", "du", "de", "d", "ce", "cet", "cette", "ces", "son", "sa", "ses",
            "mon", "ma", "mes", "ton", "ta", "tes", "leur", "leurs", "notre", "nos", "votre", "vos", "quelques",
            "plusieurs", "deux", "trois", "chaque", "aucun", "aucune", "au", "aux", "à", "par", "avec", "en", "sur",
            "sans", "comme", "entre", "et", "ou"
        };

        private sealed class Opener
        {
            public int Paragraph;
            public int Index;
            public bool French;
            public bool Head;   // premier signe d'une réplique : un guillemet de BLOC
            public bool Nested; // un autre guillemet s'est ouvert à l'intérieur
        }

        private sealed class Pair
        {
            public Opener Open;
            public int Paragraph;
            public int Index;
            public bool TopLevel;
        }

        public static List<DialogueIssue> Analyze(IList<string> texts, TypographyOptions typography, DialogueQuote norm)
        {
            var issues = new List<DialogueIssue>();
            if (texts == null || texts.Count == 0) return issues;
            if (typography == null) typography = new TypographyOptions();
            var inBlock = new bool[texts.Count];
            foreach (var block in DialoguePass.Blocks(texts))
                foreach (var index in block) inBlock[index] = true;

            var pairs = Quotes(texts, typography, norm, issues);
            foreach (var pair in pairs)
                if (pair.TopLevel) Closing(texts, pair, typography, norm, issues);
            if (typography.OpeningDash == '\0') EarlyCloses(texts, pairs, issues);
            for (var p = 0; p < texts.Count; p++)
            {
                var text = texts[p] ?? "";
                if (text.Length == 0) continue;
                var spoken = inBlock[p] || text.IndexOf('«') >= 0 || text.IndexOf('\u201C') >= 0 || text.IndexOf('»') >= 0;
                if (spoken) Capitals(text, p, issues);
                if (inBlock[p]) BareIncises(text, p, issues);
                Colons(texts, p, typography, issues);
            }
            issues.Sort(delegate(DialogueIssue a, DialogueIssue b)
            {
                var byParagraph = a.Paragraph.CompareTo(b.Paragraph);
                return byParagraph != 0 ? byParagraph : a.Start.CompareTo(b.Start);
            });
            // Deux défauts sur la même plage : le premier parle, l'autre attendra la passe suivante.
            for (var i = issues.Count - 1; i > 0; i--)
                if (issues[i].Paragraph == issues[i - 1].Paragraph && issues[i].Start < issues[i - 1].Start + issues[i - 1].Length)
                    issues.RemoveAt(i);
            return issues;
        }

        // ------------------------------------------------------------ les guillemets

        private static bool IsOpen(char c) { return c == '«' || c == '\u201C'; }
        private static bool IsClose(char c) { return c == '»' || c == '\u201D'; }
        private static bool IsFrench(char c) { return c == '«' || c == '»'; }

        private static string CloseOf(bool french, TypographyOptions o)
        {
            return french ? o.InsideQuotes + "»" : "\u201D";
        }

        /// <summary>Parcourt les guillemets du texte entier et rend les paires ; relève en chemin les ouvrants
        /// jamais fermés, les fermants sans ouvrant et les imbriqués mal fermés.</summary>
        private static List<Pair> Quotes(IList<string> texts, TypographyOptions o, DialogueQuote norm, List<DialogueIssue> issues)
        {
            var pairs = new List<Pair>();
            var stack = new List<Opener>();
            var last = -1; // le dernier paragraphe non vide parcouru
            var plain = false; // la citation court sur des paragraphes SANS guillemet de suite
            var suiteRun = false; // …ou sur des paragraphes À guillemets de suite
            for (var p = 0; p < texts.Count; p++)
            {
                var text = texts[p] ?? "";
                if (DialoguePass.IsBlankText(text)) continue;
                int headStart, headEnd;
                var head = DialoguePass.HeadKind(text, out headStart, out headEnd);
                if (stack.Count > 0)
                {
                    // La citation ouverte plus haut court-elle encore ici ?
                    bool keeps;
                    if (head == 1) keeps = true; // un tiret de reprise : le dialogue ouvert par un guillemet continue
                    else if (head == 2)
                    {
                        // Un guillemet en tête alors qu'une citation court : guillemet de SUITE, ou réplique neuve
                        // après un fermant oublié ? De suite, s'il ne se referme pas ici, ou s'il termine une
                        // série de paragraphes à guillemets de suite. Sinon : après une réplique (guillemet en
                        // tête de son paragraphe), c'est une réplique neuve ; après une citation ouverte en cours
                        // de phrase, seulement si une incise suit son fermant.
                        if (plain) keeps = false;
                        else if (!ClosesItself(text, headStart)) { keeps = true; suiteRun = true; }
                        else if (suiteRun) keeps = true;
                        else keeps = !NewLineAfterSuite(text, headStart);
                    }
                    else { keeps = DialoguePass.ClosesAhead(texts, p, stack.Count); plain = keeps; }
                    if (!keeps)
                    {
                        Unclosed(texts, stack, last, o, norm, issues);
                        stack.Clear();
                    }
                }
                if (stack.Count == 0) { plain = false; suiteRun = false; }
                var suite = -1;
                if (stack.Count > 0)
                {
                    var first = 0;
                    while (first < text.Length && DialoguePass.IsSpaceChar(text[first])) first++;
                    if (first < text.Length && (IsOpen(text[first]) || IsClose(text[first]))) suite = first;
                }
                for (var i = 0; i < text.Length; i++)
                {
                    var c = text[i];
                    if (i == suite) continue;
                    if (IsOpen(c))
                    {
                        foreach (var open in stack) open.Nested = true;
                        stack.Add(new Opener { Paragraph = p, Index = i, French = IsFrench(c), Head = head == 2 && i == headStart });
                    }
                    else if (IsClose(c))
                    {
                        if (stack.Count == 0)
                        {
                            var from = i;
                            while (from > 0 && DialoguePass.IsSpaceChar(text[from - 1])) from--;
                            issues.Add(new DialogueIssue
                            {
                                Paragraph = p, Start = from, Length = i + 1 - from, Rule = RuleStray, Replacement = "",
                                Message = "Guillemet fermant sans ouvrant",
                                Detail = "Aucun guillemet n'est ouvert à cet endroit : ce fermant est de trop, ou l'ouvrant manque plus haut."
                            });
                            continue;
                        }
                        var top = stack[stack.Count - 1];
                        if (top.French != IsFrench(c) && stack.Count >= 2 && stack[stack.Count - 2].French == IsFrench(c))
                        {
                            // « Il a dit “viens. » : le guillemet intérieur n'est pas refermé.
                            var from = i;
                            while (from > 0 && DialoguePass.IsSpaceChar(text[from - 1])) from--;
                            issues.Add(new DialogueIssue
                            {
                                Paragraph = p, Start = from, Length = i + 1 - from, Rule = RuleNested,
                                Replacement = CloseOf(top.French, o) + text.Substring(from, i + 1 - from),
                                Message = "Guillemets imbriqués mal fermés",
                                Detail = "Le guillemet ouvert à l'intérieur de la citation n'est pas refermé avant elle.",
                                RelatedParagraph = top.Paragraph, RelatedStart = top.Index
                            });
                            stack.RemoveAt(stack.Count - 1);
                            top = stack[stack.Count - 1];
                        }
                        stack.RemoveAt(stack.Count - 1);
                        pairs.Add(new Pair { Open = top, Paragraph = p, Index = i, TopLevel = stack.Count == 0 });
                    }
                }
                last = p;
            }
            if (stack.Count > 0) Unclosed(texts, stack, last, o, norm, issues);
            return pairs;
        }

        /// <summary>Un paragraphe ouvert par « alors qu'une citation court : guillemet de suite, ou réplique
        /// neuve ? Réplique neuve si son fermant est suivi d'une incise (« Non », dit-elle.).</summary>
        private static bool NewLineAfterSuite(string text, int headStart)
        {
            var depth = 1;
            for (var i = headStart + 1; i < text.Length; i++)
            {
                var c = text[i];
                if (IsOpen(c)) depth++;
                else if (IsClose(c))
                {
                    depth--;
                    if (depth > 0) continue;
                    var after = SkipSpaces(text, i + 1);
                    if (after < text.Length && text[after] == ',') after = SkipSpaces(text, after + 1);
                    return after < text.Length && Incise.At(text, after) != null;
                }
            }
            return false;
        }

        /// <summary>Le guillemet en tête de ce paragraphe se referme-t-il dans le paragraphe ?</summary>
        private static bool ClosesItself(string text, int headStart)
        {
            var depth = 1;
            for (var i = headStart + 1; i < text.Length; i++)
            {
                if (IsOpen(text[i])) depth++;
                else if (IsClose(text[i]) && --depth == 0) return true;
            }
            return false;
        }

        private static void Unclosed(IList<string> texts, List<Opener> stack, int paragraph, TypographyOptions o, DialogueQuote norm, List<DialogueIssue> issues)
        {
            var bottom = stack[0];
            var nested = stack.Count >= 2 || bottom.Nested;
            var text = texts[paragraph] ?? "";
            var end = text.Length;
            while (end > 0 && DialoguePass.IsSpaceChar(text[end - 1])) end--;
            if (end == 0) return;
            var close = "";
            for (var i = stack.Count - 1; i >= 0; i--) close += CloseOf(stack[i].French, o);
            var at = end - 1; // le fermant se pose après ce caractère
            if (norm == DialogueQuote.Before && stack.Count == 1)
            {
                InciseMatch incise;
                var from = bottom.Paragraph == paragraph ? bottom.Index + 1 : 0;
                var before = FinalIncise(text, from, end, out incise);
                if (before >= 0) at = before;
            }
            issues.Add(new DialogueIssue
            {
                Paragraph = paragraph, Start = at, Length = 1, Rule = nested ? RuleNested : RuleOpen,
                Replacement = text[at] + close,
                Message = nested ? "Guillemets imbriqués mal fermés" : "Guillemet ouvert, jamais fermé",
                Detail = nested
                    ? "Un guillemet s'ouvre à l'intérieur d'un autre, et il en manque un pour tout refermer."
                    : "Le guillemet ouvert plus haut n'est jamais refermé : le fermant se pose à la fin de la dernière réplique.",
                RelatedParagraph = bottom.Paragraph, RelatedStart = bottom.Index
            });
        }

        /// <summary>À la norme des guillemets, un dialogue ouvert par « se ferme à sa DERNIÈRE réplique. Un
        /// fermant posé plus tôt, alors que des répliques au tiret suivent, laisse la suite hors des guillemets.</summary>
        private static void EarlyCloses(IList<string> texts, List<Pair> pairs, List<DialogueIssue> issues)
        {
            foreach (var pair in pairs)
            {
                if (!pair.TopLevel || !pair.Open.Head) continue;
                var p = pair.Paragraph;
                var text = texts[p] ?? "";
                var after = SkipSpaces(text, pair.Index + 1);
                // Le fermant doit finir le paragraphe. Suivi de son incise (« Viens, » dit-il.), c'est une
                // réplique complète à la norme « avant » : les tirets qui suivent sont un usage admis.
                if (after < text.Length) continue;
                var next = p + 1;
                while (next < texts.Count && DialoguePass.IsBlankText(texts[next] ?? "")) next++;
                if (next >= texts.Count || DialoguePass.HeadKind(texts[next] ?? "") != 1) continue;
                if (DialoguePass.IsSignature(texts, next)) continue; // une épigraphe et son auteur (30/12)
                var from = pair.Index;
                while (from > 0 && DialoguePass.IsSpaceChar(text[from - 1])) from--;
                issues.Add(new DialogueIssue
                {
                    Paragraph = p, Start = from, Length = pair.Index + 1 - from, Rule = RuleEarly, Replacement = "",
                    Message = "Guillemet fermé avant la fin du dialogue",
                    Detail = "Le dialogue continue au tiret après ce guillemet : le fermant se pose à la fin de la dernière réplique."
                });
            }
        }

        // ------------------------------------------------------------ autour du guillemet fermant

        private static int SkipSpaces(string text, int index)
        {
            while (index < text.Length && DialoguePass.IsSpaceChar(text[index])) index++;
            return index;
        }

        private static bool IsTerminator(char c) { return c == '.' || c == '!' || c == '?' || c == '…'; }

        /// <summary>L'incise qui TERMINE ce passage (de from à end, fermant exclu) : rend l'index de la
        /// ponctuation qui la précède, ou -1. Après elle, plus aucune fin de phrase que la dernière : sinon la
        /// réplique reprend, et c'est juste (« Donne, dit-elle. Tout de suite. »).</summary>
        private static int FinalIncise(string text, int from, int end, out InciseMatch incise)
        {
            incise = null;
            var core = end;
            while (core > from && (IsTerminator(text[core - 1]) || DialoguePass.IsSpaceChar(text[core - 1]))) core--;
            for (var k = from + 1; k < core; k++)
            {
                var c = text[k];
                if (c != ',' && c != '!' && c != '?' && c != '…') continue;
                var match = Incise.At(text, k + 1);
                if (match == null || match.End > core) continue;
                var clean = true;
                for (var i = match.End; i < core && clean; i++)
                    if (IsTerminator(text[i]) || IsOpen(text[i]) || IsClose(text[i])) clean = false;
                if (clean && SpeechResumes(text, match.End, core)) clean = false;
                if (!clean) continue;
                incise = match;
                return k;
            }
            return -1;
        }

        private static readonly char[] Commas = { ',', ';' };

        /// <summary>La parole reprend-elle après une virgule : « Messieurs, dit-il, demain on lève l'ancre ! » (30/12) ?
        /// Rien ne la distingue à coup sûr d'un complément de l'incise (« dit-il, la voix basse ») : dès qu'une
        /// virgule suit l'incise, on tient que la parole reprend, et on se tait. Seule exception sûre : le
        /// gérondif, précédé au plus d'un adjectif (« grogna Marthe, lasse, en posant son panier »).</summary>
        private static bool SpeechResumes(string text, int from, int end)
        {
            var comma = text.IndexOfAny(Commas, from, end - from);
            if (comma < 0) return false;
            var segments = text.Substring(comma + 1, end - comma - 1).Split(Commas);
            for (var i = 0; i < segments.Length; i++)
            {
                var words = segments[i].Split(new[] { ' ', '\u00A0', '\u202F' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length >= 2 && words[0] == "en" && words[1].EndsWith("ant", StringComparison.Ordinal)) continue;
                if (words.Length == 1 && i + 1 < segments.Length && char.IsLower(words[0][0])) continue;
                return true;
            }
            return false;
        }

        /// <summary>Après l'incise, la fin du paragraphe tient-elle en une phrase, sans guillemet ?</summary>
        private static bool SingleSentenceTail(string text, int from)
        {
            var core = text.Length;
            while (core > from && (IsTerminator(text[core - 1]) || DialoguePass.IsSpaceChar(text[core - 1]))) core--;
            for (var i = from; i < core; i++)
                if (IsTerminator(text[i]) || IsOpen(text[i]) || IsClose(text[i]) || text[i] == ':') return false;
            return true;
        }

        private static void Closing(IList<string> texts, Pair pair, TypographyOptions o, DialogueQuote norm, List<DialogueIssue> issues)
        {
            var p = pair.Paragraph;
            var text = texts[p] ?? "";
            var close = pair.Index;
            var french = IsFrench(text[close]);
            var last = close - 1; // le dernier caractère dit, avant le fermant
            while (last >= 0 && DialoguePass.IsSpaceChar(text[last])) last--;
            if (last < 0) return;
            var after = SkipSpaces(text, close + 1);
            var commaAfter = after < text.Length && text[after] == ',';
            var inciseAt = commaAfter ? SkipSpaces(text, after + 1) : after;
            var incise = inciseAt < text.Length ? Incise.At(text, inciseAt) : null;

            if (incise != null)
            {
                // « … » dit-il : le guillemet est fermé AVANT l'incise.
                var said = text[last];
                var punctuated = said == ',' || said == '!' || said == '?' || said == '…';
                if (norm == DialogueQuote.Before && commaAfter)
                {
                    // Une formule citée dans le récit (Il haussa les épaules. « Le vent tourne », disait-il aux
                    // marins) n'est pas une réplique : la norme du dialogue ne la concerne pas (30/12).
                    if (!pair.Open.Head) return;
                    // « Viens », dit-il. : à la norme « avant », la virgule appartient à la réplique. Après « ! »,
                    // « ? » ou « … », elle est de trop.
                    issues.Add(new DialogueIssue
                    {
                        Paragraph = p, Start = last + 1, Length = after + 1 - (last + 1), Rule = RuleLast,
                        Replacement = (punctuated ? "" : ",") + CloseOf(french, o),
                        Message = punctuated ? "Dernière réplique : pas de virgule après le guillemet" : "Dernière réplique : la virgule se place avant le guillemet",
                        Detail = "La norme de la maison ferme le guillemet avant l'incise, virgule comprise : « Je viens, » dit-il."
                    });
                    return;
                }
                if (!punctuated && !commaAfter)
                {
                    if (said == '.' && !(last > 0 && text[last - 1] == '.'))
                    {
                        // « Je pars. » dit-il : la réplique ne finit pas devant son incise.
                        var lower = char.IsUpper(text[incise.Start]) && incise.Sure;
                        var until = lower ? incise.Start + 1 : last + 1;
                        issues.Add(new DialogueIssue
                        {
                            Paragraph = p, Start = last, Length = until - last, Rule = RuleComma,
                            Replacement = "," + (lower ? text.Substring(last + 1, incise.Start - last - 1) + char.ToLowerInvariant(text[incise.Start]) : ""),
                            Message = "Point devant l'incise : une virgule",
                            Detail = "La réplique se poursuit par son incise (« dit-il ») : une virgule, pas un point."
                        });
                    }
                    else if (norm == DialogueQuote.Before)
                        issues.Add(new DialogueIssue
                        {
                            Paragraph = p, Start = last, Length = 1, Rule = RuleComma, Replacement = said + ",",
                            Message = "Virgule absente avant l'incise",
                            Detail = "Une virgule sépare la réplique de son incise (« dit-il »)."
                        });
                    else
                        issues.Add(new DialogueIssue
                        {
                            Paragraph = p, Start = close, Length = 1, Rule = RuleComma, Replacement = text[close] + ",",
                            Message = "Virgule absente avant l'incise",
                            Detail = "Une virgule sépare la réplique de son incise (« dit-il »)."
                        });
                    return;
                }
                if (norm == DialogueQuote.After && SingleSentenceTail(text, incise.End))
                {
                    var tail = text.Substring(incise.Start).TrimEnd(' ', '\u00A0', '\u202F', '\t');
                    if (tail.Length > 0 && !IsTerminator(tail[tail.Length - 1])) tail += ".";
                    issues.Add(new DialogueIssue
                    {
                        Paragraph = p, Start = last + 1, Length = text.Length - last - 1, Rule = RuleLast,
                        Replacement = (punctuated ? "" : ",") + " " + tail + CloseOf(french, o),
                        Message = "Dernière réplique : le guillemet se ferme après l'incise",
                        Detail = "La norme de la maison ferme le guillemet après l'incise : « Je viens, dit-il. »"
                    });
                }
                return;
            }

            if (after < text.Length && text[after] == '.' && !(after + 1 < text.Length && text[after + 1] == '.'))
            {
                var said = text[last];
                if (IsTerminator(said))
                {
                    // « Viens ! ». : deux ponctuations finales.
                    issues.Add(new DialogueIssue
                    {
                        Paragraph = p, Start = close, Length = after + 1 - close, Rule = RulePoint, Replacement = text[close].ToString(),
                        Message = "Point de trop après le guillemet",
                        Detail = "La réplique porte déjà sa ponctuation finale : pas de point après le guillemet fermant."
                    });
                    return;
                }
                if (pair.Open.Paragraph != p || FullSentence(text, pair.Open.Index))
                {
                    // Il dit : « Viens ». : une phrase entière entre guillemets garde son point.
                    issues.Add(new DialogueIssue
                    {
                        Paragraph = p, Start = last + 1, Length = after + 1 - (last + 1), Rule = RulePoint, Replacement = "." + CloseOf(french, o),
                        Message = "Point final : avant le guillemet",
                        Detail = "Une phrase entière entre guillemets, annoncée par deux-points ou seule dans son paragraphe, garde son point final à l'intérieur."
                    });
                    return;
                }
            }
            if (after < text.Length || norm != DialogueQuote.Before) return;
            // « …, dit-il. » : le guillemet est fermé APRÈS l'incise, en fin de paragraphe.
            InciseMatch final;
            var from = pair.Open.Paragraph == p ? pair.Open.Index + 1 : 0;
            var before = FinalIncise(text, from, last + 1, out final);
            if (before < 0) return;
            issues.Add(new DialogueIssue
            {
                Paragraph = p, Start = before + 1, Length = text.Length - before - 1, Rule = RuleLast,
                Replacement = CloseOf(french, o) + " " + text.Substring(final.Start, last + 1 - final.Start),
                Message = "Dernière réplique : le guillemet se ferme avant l'incise",
                Detail = "La norme de la maison ferme le guillemet avant l'incise : « Je viens, » dit-il."
            });
        }

        /// <summary>Ce guillemet ouvre-t-il une phrase ENTIÈRE : une capitale, et avant lui les deux-points ou
        /// le début du paragraphe ?</summary>
        private static bool FullSentence(string text, int open)
        {
            var first = SkipSpaces(text, open + 1);
            if (first >= text.Length || !char.IsUpper(text[first])) return false;
            var back = open;
            while (back > 0 && (DialoguePass.IsSpaceChar(text[back - 1]) || text[back - 1] == '—' || text[back - 1] == '–')) back--;
            return back == 0 || text[back - 1] == ':' || IsTerminator(text[back - 1]);
        }

        // ------------------------------------------------------------ la capitale d'incise

        /// <summary>La phrase qui contient cet endroit finit-elle par un point d'interrogation ?</summary>
        private static bool EndsAsQuestion(string text, int from)
        {
            for (var i = from; i < text.Length; i++)
                if (IsTerminator(text[i])) return text[i] == '?';
            return false;
        }

        private static void Capitals(string text, int paragraph, List<DialogueIssue> issues)
        {
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c != '!' && c != '?' && c != '…') continue;
                var j = SkipSpaces(text, i + 1);
                if (j < text.Length && IsClose(text[j])) j = SkipSpaces(text, j + 1);
                if (j == i + 1 || j >= text.Length || !char.IsUpper(text[j])) continue;
                var incise = Incise.At(text, j);
                if (incise == null || incise.Start != j || !incise.Sure || EndsAsQuestion(text, incise.End)) continue;
                var end = j;
                while (end < text.Length && char.IsLetter(text[end])) end++;
                issues.Add(new DialogueIssue
                {
                    Paragraph = paragraph, Start = j, Length = end - j, Rule = RuleCapital,
                    Replacement = char.ToLowerInvariant(text[j]) + text.Substring(j + 1, end - j - 1),
                    Message = "Capitale en tête d'incise",
                    Detail = "Après « ! », « ? » ou « … », l'incise continue la phrase : elle ne prend pas de capitale."
                });
            }
        }

        // ------------------------------------------------------------ l'incise sans virgule, dans une réplique au tiret

        private static void BareIncises(string text, int paragraph, List<DialogueIssue> issues)
        {
            var depth = 0;
            for (var i = 1; i < text.Length; i++)
            {
                var c = text[i];
                if (IsOpen(c)) depth++;
                else if (IsClose(c) && depth > 0) depth--;
                if (!char.IsLetter(c) || !DialoguePass.IsSpaceChar(text[i - 1])) continue;
                var space = i - 1;
                while (space > 0 && DialoguePass.IsSpaceChar(text[space - 1])) space--;
                if (space == 0 || !char.IsLetter(text[space - 1])) continue; // une ponctuation est déjà là
                var wordStart = space - 1;
                while (wordStart > 0 && char.IsLetter(text[wordStart - 1])) wordStart--;
                var previous = text.Substring(wordStart, space - wordStart).ToLowerInvariant();
                if (NotBeforeIncise.Contains(previous)) continue;
                // « …, se résigna-t-il », « …, lui dit-elle » (30/12) : le pronom appartient à l'incise, qui
                // commence AVANT lui et porte déjà sa virgule. S'il en manque une, elle manque devant le pronom,
                // et le tour de ce pronom l'a dit. « Prends-le dit-il » : après un trait d'union, le pronom est
                // celui de la réplique.
                if (Incise.IsClitic(previous) && !(wordStart > 0 && text[wordStart - 1] == '-')) continue;
                var incise = Incise.At(text, i);
                if (incise == null || incise.Start != i || !incise.Inverted) continue;
                if (EndsAsQuestion(text, incise.End)) continue;
                // Le mot d'avant ne doit pas être le sujet d'une question (« Marc dit-il vrai ? » est déjà écarté)
                // ni un autre pronom collé au verbe.
                if (Incise.VerbOf(previous) != null) continue;
                issues.Add(new DialogueIssue
                {
                    Paragraph = paragraph, Start = space, Length = i - space, Rule = RuleComma, Replacement = ", ",
                    Message = "Virgule absente avant l'incise",
                    Detail = "Une virgule sépare la réplique de son incise (« dit-il »)."
                });
            }
        }

        // ------------------------------------------------------------ les deux-points

        private static void Colons(IList<string> texts, int paragraph, TypographyOptions o, List<DialogueIssue> issues)
        {
            var text = texts[paragraph] ?? "";
            var colon = o.BeforeColon + ":";
            // Dans le paragraphe : Il dit « Viens. »
            var depth = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (IsClose(c)) { if (depth > 0) depth--; continue; }
                if (!IsOpen(c)) continue;
                depth++;
                if (depth != 1) continue;
                var back = i;
                while (back > 0 && DialoguePass.IsSpaceChar(text[back - 1])) back--;
                var gapStart = back;
                if (back > 0 && text[back - 1] == ',') { back--; while (back > 0 && DialoguePass.IsSpaceChar(text[back - 1])) back--; }
                if (back == 0 || !char.IsLetter(text[back - 1])) continue;
                var wordStart = back;
                while (wordStart > 0 && char.IsLetter(text[wordStart - 1])) wordStart--;
                if (wordStart > 0 && text[wordStart - 1] == '-') continue; // « lieu-dit », « soi-disant »

                // « lancer un « Bonsoir ! » », « avec quelques « Terre ! » » (30/12) : la citation est le
                // complément d'un déterminant ou d'une préposition, pas une réplique annoncée.
                if (CarriesQuote.Contains(text.Substring(wordStart, back - wordStart).ToLowerInvariant())) continue;
                if (!SpokenQuote(text, i)) continue;
                gapStart = back;
                issues.Add(new DialogueIssue
                {
                    Paragraph = paragraph, Start = gapStart, Length = i + 1 - gapStart, Rule = RuleColon,
                    Replacement = colon + " " + text[i],
                    Message = "Deux-points absents avant la réplique",
                    Detail = "Un verbe de parole qui annonce une réplique appelle les deux-points : Il dit : « … »"
                });
            }
            // En fin de paragraphe, devant une réplique : Il ajouta
            var end = text.Length;
            while (end > 0 && DialoguePass.IsSpaceChar(text[end - 1])) end--;
            if (end == 0 || DialoguePass.HeadKind(text) != 0) return;
            var mark = end;
            if (text[end - 1] == ',' || text[end - 1] == '.') mark = end - 1;
            else if (!char.IsLetter(text[end - 1])) return;
            if (mark >= 2 && text[mark - 1] == '.') return; // des points de suspension tapés
            var verbEnd = mark;
            while (verbEnd > 0 && DialoguePass.IsSpaceChar(text[verbEnd - 1])) verbEnd--;
            var verbStart = verbEnd;
            while (verbStart > 0 && char.IsLetter(text[verbStart - 1])) verbStart--;
            if (verbStart == verbEnd || (verbStart > 0 && text[verbStart - 1] == '-')) return;
            if (!Incise.AnnouncesWith(text.Substring(verbStart, verbEnd - verbStart))) return;
            var next = paragraph + 1;
            while (next < texts.Count && DialoguePass.IsBlankText(texts[next] ?? "")) next++;
            if (next >= texts.Count || DialoguePass.HeadKind(texts[next] ?? "") == 0) return;
            issues.Add(new DialogueIssue
            {
                Paragraph = paragraph, Start = verbEnd - 1, Length = text.Length - verbEnd + 1, Rule = RuleColon,
                Replacement = text[verbEnd - 1] + colon,
                Message = "Deux-points absents avant la réplique",
                Detail = "Un verbe de parole qui annonce la réplique suivante appelle les deux-points."
            });
        }

        /// <summary>Ce guillemet ouvre-t-il des paroles, et non un titre ou un surnom ? Des paroles commencent
        /// par une capitale et finissent par une ponctuation.</summary>
        private static bool SpokenQuote(string text, int open)
        {
            var first = SkipSpaces(text, open + 1);
            if (first >= text.Length || !char.IsUpper(text[first])) return false;
            var depth = 1;
            for (var i = open + 1; i < text.Length; i++)
            {
                if (IsOpen(text[i])) depth++;
                else if (IsClose(text[i]))
                {
                    depth--;
                    if (depth > 0) continue;
                    var last = i - 1;
                    while (last > open && DialoguePass.IsSpaceChar(text[last])) last--;
                    return IsTerminator(text[last]) || text[last] == ',';
                }
            }
            return true; // la citation court sur plusieurs paragraphes : des paroles
        }
    }

    /// <summary>Le VÉRIFICATEUR DES DIALOGUES (2.2.0, lot 3) : l'analyse de DialogueProof, en signalements.
    /// WholeDocument : un guillemet se ferme parfois dix paragraphes plus bas. Chaque alerte porte SA
    /// correction, exacte. La norme vient du profil de correction ; sans elle, la dernière réplique n'est
    /// jamais relevée.</summary>
    public class DialogueProofChecker : IChecker
    {
        public DialogueQuote Norm = DialogueQuote.None;
        /// <summary>Les signes de la maison (insécable devant les deux-points, dans les guillemets).</summary>
        public Func<TypographyOptions> Typography;

        public string Id { get { return "dialogue-norme"; } }
        public string Label { get { return "Dialogues"; } }
        public FindingCategory Category { get { return FindingCategory.Typography; } }
        public CheckerScope Scope { get { return CheckerScope.WholeDocument; } }

        public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
        {
            throw new NotSupportedException("DialogueProofChecker est WholeDocument.");
        }

        public List<Finding> Check(TextDocument document, StyleSheet styles)
        {
            var texts = new string[document.Paragraphs.Count];
            for (var i = 0; i < texts.Length; i++) texts[i] = PivotEdit.FlatText(document.Paragraphs[i]);
            var findings = new List<Finding>();
            foreach (var issue in DialogueProof.Analyze(texts, Typography == null ? null : Typography(), Norm))
            {
                var finding = new Finding
                {
                    ParagraphIndex = issue.Paragraph, Start = issue.Start, Length = issue.Length,
                    Category = FindingCategory.Typography, Severity = FindingSeverity.Warning,
                    // Pas de « mot » : écarter une alerte de dialogue « dans cet écrit » tait sa RÈGLE, jamais
                    // une virgule ou un guillemet partout.
                    Message = issue.Message, Detail = issue.Detail, RuleId = issue.Rule, CheckerId = Id
                };
                finding.Suggestions.Add(issue.Replacement);
                if (issue.RelatedParagraph >= 0)
                {
                    finding.RelatedParagraph = issue.RelatedParagraph;
                    finding.RelatedStart = issue.RelatedStart;
                    finding.RelatedLength = 1;
                }
                findings.Add(finding);
            }
            return findings;
        }
    }
}
