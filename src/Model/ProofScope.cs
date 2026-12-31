using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>CE QUE LA CORRECTION D'UN LIVRE LIT (31/12/2026, Rémi) : un écrit s'EXCLUT des relevés de
    /// correction de son livre (BookInfo.ProofExcluded) — un brouillon, un hors-livre que l'on garde et qui
    /// encombrerait les relevés. L'exclusion ne touche ni l'écrit ouvert (son panneau le corrige toujours),
    /// ni les statistiques, ni la publication.</summary>
    public static class ProofScope
    {
        /// <summary>Cet écrit est-il exclu des relevés de correction de son livre ?</summary>
        public static bool IsExcluded(BinderItem text)
        {
            if (text == null) return false;
            var book = text.EnclosingBook();
            return book != null && book.Book != null && book.Book.ProofExcluded.Contains(text.Id);
        }

        /// <summary>Exclut un écrit des relevés de son livre, ou l'y remet. Vrai si le livre a changé.</summary>
        public static bool SetExcluded(BinderItem text, bool excluded)
        {
            if (text == null) return false;
            var book = text.EnclosingBook();
            if (book == null || book.Book == null || ReferenceEquals(book, text)) return false;
            var list = book.Book.ProofExcluded;
            if (!excluded) return list.Remove(text.Id);
            if (list.Contains(text.Id)) return false;
            list.Add(text.Id);
            return true;
        }

        /// <summary>Les écrits que la correction lit : ceux-ci, moins les exclus.</summary>
        public static List<BinderItem> Kept(IEnumerable<BinderItem> texts)
        {
            var kept = new List<BinderItem>();
            if (texts == null) return kept;
            foreach (var text in texts) if (!IsExcluded(text)) kept.Add(text);
            return kept;
        }

        /// <summary>Combien d'écrits de ce livre sont exclus — ceux qui y sont encore.</summary>
        public static int ExcludedCount(BinderItem book, IEnumerable<BinderItem> texts)
        {
            if (book == null || book.Book == null || book.Book.ProofExcluded.Count == 0 || texts == null) return 0;
            var count = 0;
            foreach (var text in texts) if (book.Book.ProofExcluded.Contains(text.Id)) count++;
            return count;
        }
    }
}
