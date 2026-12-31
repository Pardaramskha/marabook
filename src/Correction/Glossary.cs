using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>LE GLOSSAIRE DU LIVRE (2.2.0, 30/12) : les choix de mots de l'auteur — « détente, pas gâchette ».
    /// Le mot écarté est relevé partout dans le texte, sous UNE règle (« coherence-glossaire ») : la correction
    /// étant la même à chaque passage, « Corriger les N » s'offre. Il l'emporte sur les paires de la cohérence.
    /// Rien n'est deviné : le pluriel en « s » suit, le reste est l'affaire de l'auteur.</summary>
    public static class Glossary
    {
        public const string Rule = "coherence-glossaire";
        public const string RuleTitle = "Glossaire du livre";

        /// <summary>Une ligne de l'auteur : « détente, pas gâchette » (ou « gâchette → détente »). Rend null
        /// et dit pourquoi quand la ligne ne se lit pas.</summary>
        public static GlossaryEntry Parse(string line, out string error)
        {
            error = null;
            var text = (line ?? "").Replace('\u00A0', ' ').Trim();
            string right = null, wrong = null;
            var arrow = Regex.Match(text, @"^(.+?)\s*(?:→|->|=>)\s*(.+)$");
            var not = Regex.Match(text, @"^(.+?)\s*,?\s+(?:pas|et non|non)\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (arrow.Success) { wrong = arrow.Groups[1].Value; right = arrow.Groups[2].Value; }
            else if (not.Success) { right = not.Groups[1].Value; wrong = not.Groups[2].Value; }
            else { error = "Écrivez le mot voulu, puis le mot écarté : « détente, pas gâchette »."; return null; }
            right = Clean(right);
            wrong = Clean(wrong);
            if (right.Length == 0 || wrong.Length == 0) { error = "Il faut deux mots : le mot voulu, et le mot écarté."; return null; }
            if (string.Equals(right, wrong, StringComparison.Ordinal)) { error = "Les deux mots sont les mêmes."; return null; }
            if (!HasLetter(right) || !HasLetter(wrong)) { error = "Un mot du glossaire contient au moins une lettre."; return null; }
            return new GlossaryEntry { Right = right, Wrong = wrong };
        }

        private static string Clean(string word)
        {
            return (word ?? "").Trim().Trim('«', '»', '"', '“', '”', '.', ';', ' ', '\u00A0', '\u202F').Trim();
        }

        private static bool HasLetter(string word)
        {
            foreach (var c in word) if (char.IsLetter(c)) return true;
            return false;
        }

        /// <summary>Ce que le glossaire montre d'une entrée.</summary>
        public static string Show(GlossaryEntry entry)
        {
            return "« " + entry.Right + " », pas « " + entry.Wrong + " »";
        }

        private static bool TakesPlural(string word)
        {
            if (word.Length == 0) return false;
            var last = char.ToLowerInvariant(word[word.Length - 1]);
            return char.IsLetter(last) && last != 's' && last != 'x' && last != 'z';
        }

        private static Regex PatternOf(GlossaryEntry entry)
        {
            var pattern = new StringBuilder(@"(?<![\p{L}\-])");
            foreach (var c in entry.Wrong)
            {
                if (c == ' ' || c == '\u00A0' || c == '\u202F') pattern.Append(@"[ \u00A0\u202F]");
                else if (c == '\'' || c == '\u2019') pattern.Append(@"['\u2019]");
                else pattern.Append(Regex.Escape(c.ToString()));
            }
            if (TakesPlural(entry.Wrong) && TakesPlural(entry.Right)) pattern.Append("(s?)");
            pattern.Append(@"(?![\p{L}\-])");
            // « Guerre, pas guerre » : quand seule la capitale sépare les deux mots, elle compte.
            var options = RegexOptions.CultureInvariant;
            if (!string.Equals(entry.Right, entry.Wrong, StringComparison.OrdinalIgnoreCase)) options |= RegexOptions.IgnoreCase;
            return new Regex(pattern.ToString(), options);
        }

        /// <summary>Le mot voulu, habillé comme le mot trouvé : capitale de début de phrase, tout en capitales.</summary>
        private static string Dress(string found, string wanted, GlossaryEntry entry)
        {
            if (string.Equals(entry.Right, entry.Wrong, StringComparison.OrdinalIgnoreCase)) return wanted;
            var letters = 0;
            var upper = true;
            foreach (var c in found)
                if (char.IsLetter(c)) { letters++; if (!char.IsUpper(c)) upper = false; }
            if (upper && letters > 1) return wanted.ToUpperInvariant();
            if (char.IsUpper(found[0]) && char.IsLower(entry.Wrong[0]) && char.IsLower(wanted[0])) return char.ToUpperInvariant(wanted[0]) + wanted.Substring(1);
            return wanted;
        }

        /// <summary>Les mots écartés d'un paragraphe.</summary>
        public static List<Finding> Find(string text, IList<GlossaryEntry> entries)
        {
            return Find(text, entries, null);
        }

        internal static List<Finding> Find(string text, IList<GlossaryEntry> entries, IList<Regex> patterns)
        {
            var findings = new List<Finding>();
            if (string.IsNullOrEmpty(text) || entries == null) return findings;
            for (var e = 0; e < entries.Count; e++)
            {
                var entry = entries[e];
                if (entry == null || string.IsNullOrEmpty(entry.Wrong) || string.IsNullOrEmpty(entry.Right)) continue;
                var pattern = patterns != null ? patterns[e] : PatternOf(entry);
                foreach (Match match in pattern.Matches(text))
                {
                    var plural = match.Groups.Count > 1 && match.Groups[1].Length > 0;
                    var corrected = Dress(match.Value, entry.Right + (plural ? "s" : ""), entry);
                    if (corrected == match.Value) continue;
                    var covered = false;
                    foreach (var other in findings)
                        if (match.Index < other.End && other.Start < match.Index + match.Length) { covered = true; break; }
                    if (covered) continue;
                    var finding = new Finding
                    {
                        Start = match.Index, Length = match.Length, Category = FindingCategory.Grammar, Severity = FindingSeverity.Warning,
                        RuleId = Rule, CheckerId = GlossaryChecker.CheckerId,
                        Message = "« " + match.Value + " » : " + corrected,
                        Detail = "Le glossaire de ce livre demande « " + entry.Right + " », pas « " + entry.Wrong + " »."
                    };
                    finding.Suggestions.Add(corrected);
                    findings.Add(finding);
                }
            }
            return findings;
        }

        internal static List<Regex> Patterns(IList<GlossaryEntry> entries)
        {
            var patterns = new List<Regex>();
            foreach (var entry in entries)
                patterns.Add(entry == null || string.IsNullOrEmpty(entry.Wrong) || string.IsNullOrEmpty(entry.Right) ? null : PatternOf(entry));
            return patterns;
        }

        /// <summary>Le glossaire tranche une paire de la cohérence : rend +1 quand il veut A, -1 quand il veut B,
        /// 0 quand il n'en dit rien.</summary>
        public static int Choice(IList<GlossaryEntry> entries, string family, string a, string b)
        {
            if (entries == null) return 0;
            var comparison = family == Coherence.FamilyCapital ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                if (string.Equals(entry.Right, a, comparison) && string.Equals(entry.Wrong, b, comparison)) return 1;
                if (string.Equals(entry.Right, b, comparison) && string.Equals(entry.Wrong, a, comparison)) return -1;
            }
            return 0;
        }
    }

    /// <summary>Le vérificateur du glossaire : par paragraphe, sur les entrées du projet ouvert.</summary>
    public class GlossaryChecker : IChecker
    {
        public const string CheckerId = "glossaire";

        /// <summary>Les entrées du glossaire, lues à chaque paragraphe vérifié.</summary>
        public Func<IList<GlossaryEntry>> Entries;

        private string _stamp;
        private List<Regex> _patterns;
        private List<GlossaryEntry> _entries;

        public string Id { get { return CheckerId; } }
        public string Label { get { return Glossary.RuleTitle; } }
        public FindingCategory Category { get { return FindingCategory.Grammar; } }
        public CheckerScope Scope { get { return CheckerScope.ParagraphLocal; } }

        public List<Finding> Check(TextDocument document, StyleSheet styles)
        {
            throw new NotSupportedException("GlossaryChecker travaille par paragraphe.");
        }

        public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
        {
            var entries = Entries != null ? Entries() : null;
            if (entries == null || entries.Count == 0) return new List<Finding>();
            var stamp = new StringBuilder();
            foreach (var entry in entries) stamp.Append(entry == null ? "" : entry.Right + "\u0001" + entry.Wrong).Append('\u0002');
            lock (this)
            {
                if (_stamp != stamp.ToString())
                {
                    _entries = new List<GlossaryEntry>(entries);
                    _patterns = Glossary.Patterns(_entries);
                    _stamp = stamp.ToString();
                }
                return Glossary.Find(PivotEdit.FlatText(paragraph), _entries, _patterns);
            }
        }
    }
}
