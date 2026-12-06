using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>LES FIGURES D'UN LIVRE (B3 bis, 05/12) : les images à légende
    /// numérotée se comptent dans l'ordre du texte, d'un écrit à l'autre du
    /// livre — « Figure 7 » au chapitre 3 suit « Figure 6 » du chapitre 2.</summary>
    public static class ImageFigures
    {
        /// <summary>Combien d'images numérotées porte ce document.</summary>
        public static int Count(TextDocument document)
        {
            if (document == null) return 0;
            var count = 0;
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.ImageId != null && run.Image != null && run.Image.Numbered) count++;
            return count;
        }

        /// <summary>Les figures des écrits qui PRÉCÈDENT celui-ci dans son
        /// livre : la première des siennes porte le numéro suivant. Hors d'un
        /// livre, ou écrit introuvable : 0.</summary>
        public static int Offset(BinderItem book, BinderItem item)
        {
            if (book == null || item == null || book == item) return 0;
            var texts = new List<BinderItem>();
            BookFlow.Texts(book, texts);
            var offset = 0;
            foreach (var text in texts)
            {
                if (text == item) return offset;
                offset += Count(text.Document);
            }
            return 0;
        }
    }
}
