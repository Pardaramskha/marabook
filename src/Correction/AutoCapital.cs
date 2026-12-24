using System;
using System.Globalization;

namespace Marabook.Correction
{
    /// <summary>La MAJUSCULE AUTOMATIQUE en début de phrase (24/10, 1.0.6) :
    /// un mot tapé sans majuscule en tête de paragraphe, de réplique ou après
    /// une ponctuation de fin de phrase prend sa capitale, accents compris
    /// (é → É), quand l'auteur le termine : espace, ponctuation ou retour à
    /// la ligne (pas lettre à lettre — la capitale doit rester le DERNIER
    /// cran d'annulation, pour que Ctrl+Z la refuse sans défaire la frappe).
    ///
    /// 24/12 (revue 2.0.0) : la règle abîmait les dialogues (« — Tu viens ?
    /// Demanda-t-il ») et renvoyait l'incise à Ctrl+Z. Elle s'abstient
    /// désormais partout où la phrase peut continuer : après un guillemet
    /// fermant, après « … », après « ? » ou « ! » dans une réplique, et après
    /// une abréviation courante. Ctrl+Z reste là pour les cas qu'elle ne
    /// devine pas ; le refus tient tant que la lettre reste là.</summary>
    public static class AutoCapital
    {
        /// <summary>L'offset de la lettre à passer en capitale après une
        /// frappe qui laisse le caret à <paramref name="caret"/>, ou -1 si
        /// rien ne change ; <paramref name="upper"/> reçoit la capitale.</summary>
        public static int Find(string flat, int caret, out char upper)
        {
            upper = '\0';
            if (flat == null || caret <= 0 || caret > flat.Length) return -1;
            var i = caret - 1;
            // Le mot se termine : un séparateur vient d'être tapé, le mot est
            // juste avant lui. En cours de frappe (une lettre), rien encore.
            if (IsWordChar(flat[i])) return -1;
            i--;
            if (i < 0 || !IsWordChar(flat[i])) return -1;
            var start = i;
            while (start > 0 && IsWordChar(flat[start - 1])) start--;
            var first = flat[start];
            if (!char.IsLower(first)) return -1;
            if (!SentenceStart(flat, start)) return -1;
            upper = char.ToUpper(first, CultureInfo.InvariantCulture);
            return upper == first ? -1 : start;
        }

        /// <summary>Lettre, chiffre, apostrophe ou trait d'union intérieur :
        /// « l'été » et « peut-être » sont un mot.</summary>
        private static bool IsWordChar(char c)
        {
            return char.IsLetterOrDigit(c) || c == '\'' || c == '’' || c == '-';
        }

        /// <summary>Le mot ouvre-t-il une phrase ? Derrière lui, on saute les
        /// espaces, les guillemets OUVRANTS, tirets et parenthèses ; le début
        /// du paragraphe, un point ordinaire, ou « ? » et « ! » dans la
        /// narration disent oui. Un guillemet FERMANT dit non, quelle que soit
        /// la ponctuation qu'il enferme : ce qui suit est une incise.</summary>
        private static bool SentenceStart(string flat, int start)
        {
            var j = start - 1;
            while (j >= 0)
            {
                var c = flat[j];
                if (c == '»' || c == '”') return false;
                // Le guillemet droit ferme quand il colle à ce qui précède,
                // il ouvre en tête de paragraphe ou après une espace.
                if (c == '"' && j > 0 && !IsSpace(flat[j - 1])) return false;
                if (IsSpace(c)
                    || c == '«' || c == '"' || c == '“' || c == '‘' || c == '’' || c == '\''
                    || c == '—' || c == '–' || c == '-' || c == '(' || c == ')' || c == '[' || c == ']')
                {
                    j--;
                    continue;
                }
                if (c == '…') return false;
                if (c == '.') return !(j >= 2 && flat[j - 1] == '.' && flat[j - 2] == '.') && !Abbreviation(flat, j);
                if (c == '!' || c == '?') return !InReply(flat, j);
                return false;
            }
            return true;
        }

        private static bool IsSpace(char c)
        {
            return c == ' ' || c == '\u00A0' || c == '\u202F' || c == '\t' || c == '\n';
        }

        /// <summary>Les abréviations courantes dont le point ne finit pas la
        /// phrase. « M » et « MM » exigent leur capitale (« m. » n'est rien).</summary>
        private static readonly string[] Abbreviations = { "etc", "cf", "p", "chap", "vol", "ex" };

        private static bool Abbreviation(string flat, int dot)
        {
            var from = dot;
            while (from > 0 && char.IsLetter(flat[from - 1])) from--;
            if (from == dot) return false;
            var word = flat.Substring(from, dot - from);
            if (word == "M" || word == "MM") return true;
            foreach (var known in Abbreviations)
                if (string.Equals(word, known, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>La ponctuation à <paramref name="at"/> est-elle dans une
        /// réplique ? Oui si son paragraphe s'ouvre par un tiret de dialogue,
        /// ou si un guillemet y est encore ouvert.</summary>
        private static bool InReply(string flat, int at)
        {
            var from = flat.LastIndexOf('\n', at) + 1;
            var k = from;
            while (k < at && IsSpace(flat[k])) k++;
            if (k < at && (flat[k] == '—' || flat[k] == '–' || (flat[k] == '-' && IsSpace(flat[k + 1])))) return true;
            var french = 0;
            var english = 0;
            var straight = 0;
            for (k = from; k < at; k++)
            {
                var c = flat[k];
                if (c == '«') french++;
                else if (c == '»') french = 0;
                else if (c == '“') english++;
                else if (c == '”') english = 0;
                else if (c == '"') straight++;
            }
            return french > 0 || english > 0 || straight % 2 == 1;
        }
    }
}
