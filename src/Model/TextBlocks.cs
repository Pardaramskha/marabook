using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>LES BLOCS DE TEXTE (lot D des images, 05/12/2026) : un exergue,
    /// un encadré, un chapô — un texte court posé dans la page comme une
    /// image (on le glisse, on le tire, le texte courant le contourne). C'est
    /// un run d'image dont l'identifiant est ImageLayout.BlockId, le texte et
    /// le genre voyageant dans son placement. La page (écran, PDF) le compose
    /// dans son cadre ; les formats qui recoulent le texte (Word, EPUB,
    /// Markdown…) n'ont pas de cadre où le poser : Flatten l'y verse à la fin
    /// du paragraphe qui le porte.</summary>
    public static class TextBlocks
    {
        public static readonly string[] Kinds = { ImageLayout.BlockPull, ImageLayout.BlockBox, ImageLayout.BlockLead };

        public static string KindName(string kind)
        {
            if (kind == ImageLayout.BlockBox) return "Encadré";
            if (kind == ImageLayout.BlockLead) return "Chapô";
            return "Exergue";
        }

        /// <summary>Le texte proposé à la création, à remplacer.</summary>
        public static string Sample(string kind)
        {
            if (kind == ImageLayout.BlockBox) return "Titre de l'encadré\nLe texte de l'encadré.";
            if (kind == ImageLayout.BlockLead) return "Le chapô : quelques lignes qui annoncent le texte.";
            return "Une phrase à mettre en exergue.";
        }

        /// <summary>Les paragraphes d'un bloc : ses lignes non vides.</summary>
        public static List<string> ParagraphsOf(string text)
        {
            var parts = new List<string>();
            foreach (var part in (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var trimmed = part.Trim();
                if (trimmed.Length > 0) parts.Add(trimmed);
            }
            return parts;
        }

        public static bool Any(TextDocument document)
        {
            if (document == null) return false;
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.IsTextBlock) return true;
            return false;
        }

        /// <summary>Le document SANS blocs, pour un format qui recoule le
        /// texte : chaque bloc quitte sa place et son texte suit, à la ligne, à
        /// la fin du paragraphe qui le portait — en italique pour un exergue,
        /// en gras pour un chapô, son titre en gras pour un encadré. Le nombre
        /// de paragraphes ne change pas (les sections et les signets d'un
        /// export comptent en paragraphes). Rend le document lui-même quand il
        /// n'a aucun bloc.</summary>
        public static TextDocument Flatten(TextDocument document)
        {
            if (!Any(document)) return document;
            var copy = new TextDocument { Footnotes = document.Footnotes, Annotations = document.Annotations, LineSpacing = document.LineSpacing };
            foreach (var paragraph in document.Paragraphs)
            {
                var blocks = new List<TextRun>();
                foreach (var run in paragraph.Runs) if (run.IsTextBlock) blocks.Add(run);
                if (blocks.Count == 0) { copy.Paragraphs.Add(paragraph); continue; }
                var shell = PivotEdit.CloneParagraphShell(paragraph);
                var hasText = false;
                foreach (var run in paragraph.Runs)
                {
                    if (run.IsTextBlock) continue;
                    shell.Runs.Add(run);
                    if (!string.IsNullOrEmpty(run.Text) || run.ImageId != null) hasText = true;
                }
                foreach (var block in blocks)
                {
                    var layout = block.Image ?? new ImageLayout();
                    var kind = layout.ActiveBlockKind;
                    var parts = ParagraphsOf(layout.Text);
                    for (var i = 0; i < parts.Count; i++)
                    {
                        if (hasText) shell.Runs.Add(new TextRun { IsLineBreak = true });
                        var text = new TextRun { Text = parts[i] };
                        if (kind == ImageLayout.BlockPull) text.Italic = true;
                        else if (kind == ImageLayout.BlockLead || (i == 0 && parts.Count > 1)) text.Bold = true;
                        shell.Runs.Add(text);
                        hasText = true;
                    }
                }
                copy.Paragraphs.Add(shell);
            }
            return copy;
        }
    }
}
