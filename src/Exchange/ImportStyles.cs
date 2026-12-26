using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Exchange
{
    /// <summary>Ce que les trois lecteurs (Word, OpenDocument, RTF) ont en commun depuis le
    /// 25/12/2026, quand un document de référence écrit par LibreOffice les a traversés : mener
    /// les styles NATIFS d'un fichier étranger — titres, citation — à ceux du projet au lieu
    /// d'en fabriquer des neufs, et garder d'un tableau son texte, une ligne par rangée (le
    /// pivot n'a pas de tableau).</summary>
    internal static class ImportStyles
    {
        /// <summary>Le style du projet pour un titre de niveau donné : « title n », sinon un
        /// style nommé « Titre n » ; null s'il reste à créer.</summary>
        public static ParagraphStyle Heading(StyleSheet styles, int level)
        {
            if (styles == null || level < 1) return null;
            foreach (var style in styles.Styles)
                if (style.Id == "title" + level) return style;
            foreach (var style in styles.Styles)
                if (!style.IsSeparator && Docx.NamedHeadingLevel(style.Name) == level) return style;
            return null;
        }

        /// <summary>Le même, créé au besoin (lecteurs qui n'ont pas les propriétés du style
        /// d'origine) : une copie du titre le plus proche au-dessus, nommée « Titre n ».</summary>
        public static ParagraphStyle EnsureHeading(StyleSheet styles, int level)
        {
            var found = Heading(styles, level);
            if (found != null || styles == null || level < 1) return found;
            ParagraphStyle model = null;
            for (var above = level - 1; above >= 1 && model == null; above--) model = Heading(styles, above);
            var created = model != null ? model.Clone() : new ParagraphStyle { Bold = true, FirstLineIndent = 0 };
            created.Id = Guid.NewGuid().ToString("N");
            created.Name = "Titre " + level;
            created.Scope = ParagraphStyle.ScopeGlobal;
            created.OwnerId = null;
            created.Shortcut = null;
            styles.Styles.Add(created);
            return created;
        }

        /// <summary>Le nom (ou l'identifiant) d'un style natif de citation : « Quote » et
        /// « Block Text » de Word, « Quotations » de LibreOffice, « Block Quotation » quand
        /// LibreOffice écrit du Word ou du RTF.</summary>
        public static bool IsQuoteName(string name)
        {
            var key = (name ?? "").Replace(" ", "").Replace("_20_", "").Trim();
            foreach (var known in new[] { "Quote", "Quotations", "BlockQuotation", "BlockQuote", "BlockText", "IntenseQuote" })
                if (string.Equals(key, known, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Le style « Citation » du projet, ou null s'il n'y est plus.</summary>
        public static ParagraphStyle Quote(StyleSheet styles)
        {
            if (styles == null) return null;
            foreach (var style in styles.Styles)
                if (style.Id == "quote") return style;
            return null;
        }

        /// <summary>UNE RANGÉE DE TABLEAU en un paragraphe : les cellules séparées par une
        /// tabulation, les paragraphes d'une même cellule joints par une espace, la mise en
        /// forme des runs gardée. Les tabulations du texte d'une cellule (et les rangées d'un
        /// tableau imbriqué, déjà réduites) deviennent des espaces : la tabulation ne sépare
        /// que les cellules. Rend null pour une rangée sans cellule.</summary>
        public static TextParagraph Row(List<List<TextParagraph>> cells)
        {
            if (cells == null || cells.Count == 0) return null;
            var row = new TextParagraph();
            var styled = false;
            for (var c = 0; c < cells.Count; c++)
            {
                if (c > 0) row.Runs.Add(new TextRun { Text = "\t" });
                var first = true;
                foreach (var paragraph in cells[c])
                {
                    if (paragraph.Runs.Count == 0) continue;
                    if (!styled) { row.StyleId = paragraph.StyleId; styled = true; }
                    if (!first) row.Runs.Add(new TextRun { Text = " " });
                    first = false;
                    foreach (var run in paragraph.Runs)
                    {
                        if (run.IsLineBreak) { row.Runs.Add(new TextRun { Text = " " }); continue; }
                        if (run.Text != null && run.Text.IndexOf('\t') >= 0) run.Text = run.Text.Replace('\t', ' ');
                        row.Runs.Add(run);
                    }
                }
            }
            return row;
        }
    }
}
