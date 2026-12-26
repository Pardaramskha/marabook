using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Marabook.Correction
{
    /// <summary>L'ORDRE ET LE TRI DES SUGGESTIONS D'ORTHOGRAPHE (01/12/2026,
    /// Rémi), appliqués à la liste du moteur au moment de la montrer :
    ///   1. le mot dont le seul défaut est l'accent de sa PREMIÈRE lettre
    ///      (« Ca » → « Ça », « Etat » → « État ») passe en tête ;
    ///   2. jamais un mot TOUT EN CAPITALES (« ÇÀ », « CA ») pour un mot qui
    ///      n'était pas lui-même écrit en capitales ;
    ///   3. au cœur d'une phrase, un mot écrit en minuscules ne se voit pas
    ///      proposer la même correction avec une majuscule (« consiente » →
    ///      « consciente », pas « Consciente »).
    /// Pur, sans dictionnaire : la liste d'entrée n'est jamais modifiée.</summary>
    public static class SuggestionOrder
    {
        public static List<string> Arrange(string word, List<string> suggestions, bool midSentence)
        {
            var result = new List<string>();
            if (suggestions == null) return result;
            word = word ?? "";
            var writtenCaps = IsAllCaps(word);
            var writtenLower = word.Length > 0 && char.IsLetter(word[0]) && char.IsLower(word[0]);
            var lowered = new HashSet<string>(StringComparer.Ordinal);
            foreach (var suggestion in suggestions)
                if (!string.IsNullOrEmpty(suggestion) && char.IsLower(suggestion[0])) lowered.Add(suggestion);
            foreach (var suggestion in suggestions)
            {
                if (string.IsNullOrEmpty(suggestion)) { result.Add(suggestion); continue; }
                if (!writtenCaps && IsAllCaps(suggestion)) continue;
                if (midSentence && writtenLower && char.IsUpper(suggestion[0])
                    && lowered.Contains(char.ToLowerInvariant(suggestion[0]) + suggestion.Substring(1))) continue;
                if (FirstAccentOnly(word, suggestion)) result.Insert(0, suggestion);
                else result.Add(suggestion);
            }
            return result;
        }

        /// <summary>Deux lettres au moins, toutes en capitales (« ÇÀ », « CA », « OTAN »).</summary>
        public static bool IsAllCaps(string word)
        {
            var letters = 0;
            foreach (var c in word ?? "")
            {
                if (!char.IsLetter(c)) continue;
                if (!char.IsUpper(c)) return false;
                letters++;
            }
            return letters >= 2;
        }

        /// <summary>La suggestion est le mot écrit, à l'accent de la première lettre près.</summary>
        public static bool FirstAccentOnly(string word, string suggestion)
        {
            if (string.IsNullOrEmpty(word) || suggestion == null || suggestion.Length != word.Length) return false;
            if (word[0] == suggestion[0]) return false;
            if (string.CompareOrdinal(word, 1, suggestion, 1, word.Length - 1) != 0) return false;
            return Bare(suggestion[0]) == word[0];
        }

        private static char Bare(char c)
        {
            var decomposed = c.ToString().Normalize(NormalizationForm.FormD);
            foreach (var part in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark) return part;
            return c;
        }

        /// <summary>Le mot qui commence à <paramref name="start"/> est-il AU CŒUR d'une phrase ? En tête de
        /// paragraphe ou après un point, non. Une INCISE compte pour le cœur : après un tiret (« — dit-il —
        /// repris »), ou après la ponctuation d'une réplique refermée (« Tu viens ? » demanda-t-elle).</summary>
        public static bool MidSentence(string text, int start)
        {
            if (text == null) return false;
            var at = Math.Min(start, text.Length) - 1;
            var closedQuote = false;
            while (at >= 0)
            {
                var c = text[at];
                if (c == '»' || c == '”') closedQuote = true;
                else if (!(char.IsWhiteSpace(c) || c == ' ' || c == ' ' || c == '«' || c == '“' || c == '"'
                    || c == '—' || c == '–' || c == '-' || c == '(' || c == '[' || c == '*' || c == '_')) break;
                at--;
            }
            if (at < 0) return false;
            var before = text[at];
            if (before == '.' || before == '!' || before == '?' || before == '…') return closedQuote;
            return true;
        }
    }
}
