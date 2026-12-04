using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>« TRIMMER » (2.0.0, 04/12/2026, Rémi) : retirer d'un écrit toutes ses lignes vides — les
    /// paragraphes où rien n'est écrit (ni lettre, ni image, ni filet, ni appel de note). Un import
    /// Word en laisse souvent une après chaque paragraphe : l'espace « après » y devient un saut de ligne.</summary>
    public static class Trimmer
    {
        /// <summary>Rien d'écrit dans ce paragraphe ? Des espaces, des retours à la ligne seuls ne comptent pas.</summary>
        public static bool IsEmpty(TextParagraph paragraph)
        {
            if (paragraph == null) return true;
            foreach (var run in paragraph.Runs)
            {
                if (run == null) continue;
                if (run.IsRule || run.ImageId != null || run.FootnoteId != null) return false;
                if (run.IsLineBreak) continue;
                var text = run.Text ?? "";
                for (var i = 0; i < text.Length; i++)
                    if (!char.IsWhiteSpace(text[i]) && text[i] != (char)0x200B) return false; // l'espace sans chasse n'est pas « blanc » pour .NET
            }
            return true;
        }

        public static int CountEmpty(TextDocument document)
        {
            var count = 0;
            if (document != null) foreach (var paragraph in document.Paragraphs) if (IsEmpty(paragraph)) count++;
            return count;
        }

        /// <summary>Les paragraphes du document sans ses lignes vides (les objets mêmes, dans l'ordre). Un
        /// document tout vide garde son premier paragraphe : un écrit ne vit jamais à zéro paragraphe.</summary>
        public static List<TextParagraph> Kept(TextDocument document, out int removed)
        {
            var kept = new List<TextParagraph>();
            removed = 0;
            if (document == null) return kept;
            foreach (var paragraph in document.Paragraphs)
            {
                if (IsEmpty(paragraph)) removed++;
                else kept.Add(paragraph);
            }
            if (kept.Count == 0 && document.Paragraphs.Count > 0)
            {
                kept.Add(document.Paragraphs[0]);
                removed--;
            }
            return kept;
        }
    }
}
