using System;
using System.Collections.Generic;
using System.Text;
using Marabook.Model;

namespace Marabook.Exchange
{
    /// <summary>Markdown import/export. Deliberately plain: #/## headings map to
    /// Titre 1/2, &gt; to Citation, **bold**, *italic*, ~~strike~~, [^n]
    /// footnotes. Underline, colors and fonts have no Markdown form and are
    /// dropped on export, which is the point of the format.</summary>
    public static class MarkdownExchange
    {
        public const string Filter = "Markdown (*.md)|*.md";

        // ------------------------------------------------------- export

        /// <summary>« - », « * » ou « 12. » en tête : un article de liste.</summary>
        private static bool IsListStart(string line)
        {
            if (line.StartsWith("- ") || line.StartsWith("* ")) return true;
            var dot = line.IndexOf(". ", StringComparison.Ordinal);
            if (dot <= 0 || dot > 3) return false;
            for (var d = 0; d < dot; d++) if (!char.IsDigit(line[d])) return false;
            return true;
        }

        public static string Export(TextDocument document)
        {
            return Export(document, null);
        }

        /// <summary>Les images d'un export Markdown (lot F des images, 07/12) :
        /// Markdown ne porte pas d'image, il la CITE — chaque image part donc
        /// dans un dossier posé à côté du .md, et le texte y renvoie par
        /// « ![texte alternatif](dossier/image1.png "légende") ».</summary>
        public sealed class Images
        {
            public Project Project;
            /// <summary>Le nom du dossier des images, tel que le texte le cite (relatif au .md).</summary>
            public string Folder = "images";
            /// <summary>La largeur de la colonne, pour la taille d'une image rendue.</summary>
            public double Column = new PageSetup().ContentWidthPx;
            /// <summary>Rempli par l'export : nom de fichier → octets, à écrire dans le dossier.</summary>
            public readonly List<KeyValuePair<string, byte[]>> Files = new List<KeyValuePair<string, byte[]>>();
            internal readonly Dictionary<string, string> Names = new Dictionary<string, string>();

            /// <summary>Écrit les fichiers à côté du .md ; rien si l'export n'a cité aucune image.</summary>
            public void WriteBeside(string markdownPath)
            {
                if (Files.Count == 0) return;
                var folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(markdownPath)) ?? "", Folder);
                System.IO.Directory.CreateDirectory(folder);
                foreach (var file in Files) System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, file.Key), file.Value);
            }
        }

        /// <summary>Ce qu'un lecteur de Markdown montre sans conversion ; le reste part en PNG.</summary>
        private static readonly string[] MarkdownFormats = { ".png", ".jpg", ".jpeg", ".gif", ".svg", ".webp" };

        /// <summary>La citation Markdown d'un run image, ou une chaîne vide.</summary>
        private static string ImageMark(TextRun run, Images images, Dictionary<TextRun, int> figures)
        {
            if (images == null || images.Project == null) return "";
            var exported = ImageExport.For(run, images.Project, images.Column, MarkdownFormats);
            if (exported == null) return "";
            string name;
            if (!images.Names.TryGetValue(exported.Key, out name))
            {
                name = "image" + (images.Files.Count + 1) + exported.Extension;
                images.Names[exported.Key] = name;
                images.Files.Add(new KeyValuePair<string, byte[]>(name, exported.Bytes));
            }
            var layout = run.Image ?? new ImageLayout();
            var alt = (layout.Alt ?? "").Replace("\r", " ").Replace("\n", " ").Replace("[", "(").Replace("]", ")").Trim();
            var title = ImageExport.CaptionOf(run, figures);
            var credit = ImageExport.CreditOf(run);
            if (credit.Length > 0) title = title.Length == 0 ? credit : title + " · " + credit;
            var sb = new StringBuilder();
            sb.Append("![").Append(alt).Append("](").Append(Uri.EscapeDataString(images.Folder ?? "").Replace("%2F", "/"));
            if (!string.IsNullOrEmpty(images.Folder)) sb.Append('/');
            sb.Append(name);
            if (title.Length > 0) sb.Append(" \"").Append(title.Replace("\"", "'")).Append("\"");
            sb.Append(")");
            return sb.ToString();
        }

        public static string Export(TextDocument document, Images images)
        {
            document = TextBlocks.Flatten(document); // les blocs de texte rejoignent le texte (lot D)
            var figures = ImageExport.Figures(document);
            var sb = new StringBuilder();
            var noteNumbers = new Dictionary<string, int>();
            for (var i = 0; i < document.Footnotes.Count; i++)
                noteNumbers[document.Footnotes[i].Id] = i + 1;

            var listNumbers = TextParagraph.ListNumbers(document.Paragraphs);
            for (var index = 0; index < document.Paragraphs.Count; index++)
            {
                var paragraph = document.Paragraphs[index];
                // Le niveau (15/10) : quatre espaces par cran, ce que Markdown
                // lit sous une puce comme sous un numéro.
                if (paragraph.ListKind != null && paragraph.ListLevel > 0) sb.Append(' ', 4 * paragraph.ListLevel);
                if (paragraph.ListKind == "number") sb.Append(listNumbers[index]).Append(". ");
                else
                {
                    if (paragraph.ListKind == "bullet") sb.Append("- ");
                    else if (paragraph.StyleId == "title1" || (ExportLevels.IsLevelStyle(paragraph.StyleId) && paragraph.StyleId != ExportLevels.StyleSubfolder)) sb.Append("# ");
                    else if (paragraph.StyleId == "title2" || paragraph.StyleId == ExportLevels.StyleSubfolder) sb.Append("## ");
                    else if (paragraph.StyleId == "quote") sb.Append("> ");
                }

                foreach (var run in SameMarksJoined(paragraph.Runs))
                {
                    if (run.IsRule) { sb.Append("---"); continue; }
                    if (run.IsLineBreak) { sb.Append("  \n"); continue; }
                    if (run.ImageId != null)
                    {
                        if (ImageExport.IsPicture(run)) sb.Append(ImageMark(run, images, figures)); // une image citée (lot F, 07/12)
                        continue;
                    }
                    if (run.FootnoteId != null)
                    {
                        int number;
                        if (noteNumbers.TryGetValue(run.FootnoteId, out number))
                            sb.Append("[^").Append(number).Append("]");
                        continue;
                    }
                    var text = run.Text;
                    var marks = "";
                    if (run.Bold == true) marks += "**";
                    if (run.Italic == true) marks += "*";
                    if (run.Strike == true) marks += "~~";
                    if (marks.Length > 0 && text.Trim().Length > 0)
                    {
                        // Markers hug the words; surrounding spaces stay outside.
                        var start = 0;
                        var end = text.Length;
                        while (start < end && text[start] == ' ') start++;
                        while (end > start && text[end - 1] == ' ') end--;
                        sb.Append(text.Substring(0, start)).Append(marks)
                          .Append(text.Substring(start, end - start))
                          .Append(Reverse(marks)).Append(text.Substring(end));
                    }
                    else sb.Append(text);
                }
                sb.Append("\n\n");
            }

            if (document.Footnotes.Count > 0)
            {
                for (var i = 0; i < document.Footnotes.Count; i++)
                    sb.Append("[^").Append(i + 1).Append("]: ")
                      .Append(document.Footnotes[i].Text.Replace("\n", " ")).Append("\n");
            }
            return sb.ToString();
        }

        /// <summary>Les runs voisins aux MÊMES marques réunis en un seul (25/12/2026). Deux runs
        /// barrés qui ne diffèrent que par ce que Markdown ne porte pas (couleur, police,
        /// « ne pas corriger ») sortaient en « ~~bar~~~~ré~~ » : les autres lecteurs de Markdown
        /// y montrent des tildes bruts — de même « **gras****gras** ». Le pivot n'est pas touché.</summary>
        private static List<TextRun> SameMarksJoined(List<TextRun> runs)
        {
            var joined = new List<TextRun>(runs.Count);
            TextRun last = null; // le dernier run de texte ajouté, encore prolongeable
            foreach (var run in runs)
            {
                var plain = !run.IsRule && !run.IsLineBreak && run.ImageId == null && run.FootnoteId == null;
                if (plain && last != null
                    && (last.Bold == true) == (run.Bold == true) && (last.Italic == true) == (run.Italic == true) && (last.Strike == true) == (run.Strike == true))
                {
                    last.Text += run.Text;
                    continue;
                }
                if (!plain) { joined.Add(run); last = null; continue; }
                last = new TextRun { Text = run.Text ?? "", Bold = run.Bold, Italic = run.Italic, Strike = run.Strike };
                joined.Add(last);
            }
            return joined;
        }

        private static string Reverse(string marks)
        {
            var chars = marks.ToCharArray();
            Array.Reverse(chars);
            // "**" and "~~" are symmetric; only the order of groups matters.
            return new string(chars);
        }

        // ------------------------------------------------------- import

        public static TextDocument Import(string markdown)
        {
            return Import(markdown, null, null);
        }

        /// <summary>baseDirectory + project (0.50.0) : les images « ![alt](chemin) »
        /// dont le fichier existe (chemin relatif au .md, ou absolu) entrent
        /// dans le magasin du projet, à leur place dans le texte ; sans projet
        /// ou fichier introuvable, l'alt reste en texte.</summary>
        public static TextDocument Import(string markdown, string baseDirectory, Project project)
        {
            var document = new TextDocument();
            var images = new ImageSource { BaseDirectory = baseDirectory, Project = project };
            var noteIds = new Dictionary<string, string>(); // "1" -> footnote id
            var lines = (markdown ?? "").Replace("\r\n", "\n").Split('\n');

            // First pass: footnote definitions "[^n]: text".
            foreach (var line in lines)
            {
                if (!line.StartsWith("[^")) continue;
                var close = line.IndexOf("]:", StringComparison.Ordinal);
                if (close < 0) continue;
                var number = line.Substring(2, close - 2);
                var note = new Footnote { Text = line.Substring(close + 2).Trim() };
                document.Footnotes.Add(note);
                noteIds[number] = note.Id;
            }

            foreach (var raw in lines)
            {
                if (raw.StartsWith("[^") && raw.Contains("]:")) continue; // definition line
                var line = raw;
                var paragraph = new TextParagraph();
                // Un article en retrait (15/10) : deux à quatre espaces par
                // niveau, une tabulation = un niveau.
                var leading = 0;
                var leadingWidth = 0;
                while (leading < line.Length && (line[leading] == ' ' || line[leading] == '\t'))
                {
                    leadingWidth += line[leading] == '\t' ? 4 : 1;
                    leading++;
                }
                if (leading > 0 && leading < line.Length && IsListStart(line.Substring(leading)))
                {
                    line = line.Substring(leading);
                    paragraph.ListLevel = Math.Min(TextParagraph.MaxListLevel, leadingWidth / 4 + (leadingWidth % 4 >= 2 ? 1 : 0));
                }
                if (line.StartsWith("# ")) { paragraph.StyleId = "title1"; line = line.Substring(2); }
                else if (line.StartsWith("## ")) { paragraph.StyleId = "title2"; line = line.Substring(3); }
                else if (line.StartsWith("### ")) { paragraph.StyleId = "title2"; line = line.Substring(4); }
                else if (line.StartsWith("> ")) { paragraph.StyleId = "quote"; line = line.Substring(2); }
                else if (line.StartsWith("- ") || line.StartsWith("* "))
                { paragraph.ListKind = "bullet"; line = line.Substring(2); }
                else
                {
                    // "12. item" -> numbered list entry
                    var dot = line.IndexOf(". ", StringComparison.Ordinal);
                    if (dot > 0 && dot <= 3)
                    {
                        var digits = true;
                        for (var d = 0; d < dot; d++) if (!char.IsDigit(line[d])) digits = false;
                        if (digits) { paragraph.ListKind = "number"; line = line.Substring(dot + 2); }
                    }
                }
                if (paragraph.ListKind == null) paragraph.ListLevel = 0;

                var trimmed = line.Trim();
                if (trimmed == "---" || trimmed == "___" || trimmed == "- - -")
                {
                    var rule = new TextParagraph();
                    rule.Runs.Add(new TextRun { IsRule = true });
                    document.Paragraphs.Add(rule);
                    continue;
                }
                if (line.Trim().Length == 0)
                {
                    // Blank lines separate paragraphs; avoid stacking empties.
                    if (document.Paragraphs.Count > 0
                        && document.Paragraphs[document.Paragraphs.Count - 1].Runs.Count == 0)
                        continue;
                    document.Paragraphs.Add(new TextParagraph());
                    continue;
                }
                ParseInline(line, paragraph, noteIds, images);
                document.Paragraphs.Add(paragraph);
            }

            // Trim a trailing empty paragraph left by the final blank line.
            while (document.Paragraphs.Count > 1
                && document.Paragraphs[document.Paragraphs.Count - 1].Runs.Count == 0)
                document.Paragraphs.RemoveAt(document.Paragraphs.Count - 1);
            if (document.Paragraphs.Count == 0) document.Paragraphs.Add(new TextParagraph());
            return document;
        }

        /// <summary>Single-pass inline parser: **, *, ~~ toggles and [^n] refs.
        /// Unclosed markers fall back to literal text at end of line.</summary>
        /// <summary>D'où viennent les images d'un Markdown importé (0.50.0).</summary>
        private sealed class ImageSource
        {
            public string BaseDirectory;
            public Project Project;

            /// <summary>Le run image d'un « ![alt](chemin) », ou null (pas de
            /// projet, fichier absent, format que WPF ne lit pas, plus de 20 Mo).</summary>
            public TextRun Load(string target, string alt)
            {
                if (Project == null || string.IsNullOrEmpty(target)) return null;
                try
                {
                    var path = target.Trim();
                    var space = path.IndexOf(' ');
                    string title = null;
                    if (space > 0 && path.IndexOf('"', space) > 0)
                    {
                        // Le titre « (chemin "titre") » : la légende de l'image (lot F, 07/12).
                        var open = path.IndexOf('"', space);
                        var close = path.LastIndexOf('"');
                        if (close > open) title = path.Substring(open + 1, close - open - 1).Trim();
                        path = path.Substring(0, space);
                    }
                    if (path.Contains("://")) return null;
                    path = Uri.UnescapeDataString(path).Replace('/', System.IO.Path.DirectorySeparatorChar);
                    if (!System.IO.Path.IsPathRooted(path) && !string.IsNullOrEmpty(BaseDirectory))
                        path = System.IO.Path.Combine(BaseDirectory, path);
                    if (!System.IO.File.Exists(path)) return null;
                    var extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
                    if (Array.IndexOf(ImportedImages.Supported, extension) < 0) { ImportedImages.ReportSkipped(path); return null; }
                    var info = new System.IO.FileInfo(path);
                    if (info.Length == 0 || info.Length > ImportedImages.MaxBytes) return null;
                    string stored;
                    var raw = System.IO.File.ReadAllBytes(path);
                    var faithful = Platform.Images.Faithful(raw, extension, out stored); // fidèle : l'image d'un écrit (lot A, 05/12)
                    if (faithful == null || faithful.Length == 0) { ImportedImages.ReportSkipped(path); return null; }
                    var id = Project.AddImage(faithful, stored, Tiff.IsCmyk(raw) ? raw : null, extension); // un TIFF CMJN garde ses encres (A8, 06/12)
                    var layout = new ImageLayout { Name = System.IO.Path.GetFileName(path) };
                    // « ![texte alternatif](chemin "légende") » : les deux reviennent avec l'image (lot F, 07/12).
                    if (!string.IsNullOrWhiteSpace(alt)) layout.Alt = alt.Trim();
                    if (!string.IsNullOrEmpty(title)) ImageExport.SetCaption(layout, title);
                    return new TextRun { ImageId = id, Image = layout };
                }
                catch (Exception) { return null; }
            }
        }

        private static void ParseInline(string line, TextParagraph paragraph,
            Dictionary<string, string> noteIds, ImageSource images)
        {
            var bold = false;
            var italic = false;
            var strike = false;
            var sb = new StringBuilder();
            var i = 0;
            while (i < line.Length)
            {
                // Une image « ![alt](chemin) » (0.50.0).
                if (Peek(line, i, "!["))
                {
                    var close = line.IndexOf("](", i, StringComparison.Ordinal);
                    var end = close < 0 ? -1 : line.IndexOf(')', close + 2);
                    if (close > i && end > close)
                    {
                        var alt = line.Substring(i + 2, close - i - 2);
                        var run = images == null ? null : images.Load(line.Substring(close + 2, end - close - 2), alt);
                        Flush(paragraph, sb, bold, italic, strike);
                        if (run != null) paragraph.Runs.Add(run);
                        else if (alt.Length > 0) sb.Append(alt);
                        i = end + 1;
                        continue;
                    }
                }
                if (Peek(line, i, "**")) { Flush(paragraph, sb, bold, italic, strike); bold = !bold; i += 2; continue; }
                if (Peek(line, i, "~~")) { Flush(paragraph, sb, bold, italic, strike); strike = !strike; i += 2; continue; }
                if (line[i] == '*') { Flush(paragraph, sb, bold, italic, strike); italic = !italic; i += 1; continue; }
                if (Peek(line, i, "[^"))
                {
                    var close = line.IndexOf(']', i);
                    if (close > i)
                    {
                        var number = line.Substring(i + 2, close - i - 2);
                        string noteId;
                        if (noteIds.TryGetValue(number, out noteId))
                        {
                            Flush(paragraph, sb, bold, italic, strike);
                            paragraph.Runs.Add(new TextRun { FootnoteId = noteId });
                            i = close + 1;
                            continue;
                        }
                    }
                }
                sb.Append(line[i]);
                i++;
            }
            Flush(paragraph, sb, bold, italic, strike);
        }

        private static bool Peek(string line, int index, string token)
        {
            return index + token.Length <= line.Length
                && string.CompareOrdinal(line, index, token, 0, token.Length) == 0;
        }

        private static void Flush(TextParagraph paragraph, StringBuilder sb,
            bool bold, bool italic, bool strike)
        {
            if (sb.Length == 0) return;
            paragraph.Runs.Add(new TextRun
            {
                Text = sb.ToString(),
                Bold = bold ? (bool?)true : null,
                Italic = italic ? (bool?)true : null,
                Strike = strike ? (bool?)true : null
            });
            sb.Length = 0;
        }
    }
}
