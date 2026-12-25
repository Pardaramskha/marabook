using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Marabook.Model;

namespace Marabook.Exchange
{
    /// <summary>Native .odt reader/writer (ODF). Same declared scope as Docx:
    /// named paragraph styles, run overrides, footnotes, line breaks. Sizes are
    /// written in points (our px * 0.75).</summary>
    public static class Odt
    {
        public const string Filter = "Document OpenDocument (*.odt)|*.odt";

        private static string Pt(double px)
        {
            return (px * 0.75).ToString("0.##", CultureInfo.InvariantCulture) + "pt";
        }

        private static double PxFromLength(string length)
        {
            if (string.IsNullOrEmpty(length)) return 0;
            double value;
            var text = length.Trim();
            if (text.EndsWith("pt") &&
                double.TryParse(text.Substring(0, text.Length - 2), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)) return value / 0.75;
            if (text.EndsWith("cm") &&
                double.TryParse(text.Substring(0, text.Length - 2), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)) return value * 96 / 2.54;
            if (text.EndsWith("in") &&
                double.TryParse(text.Substring(0, text.Length - 2), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)) return value * 96;
            return 0;
        }

        // ------------------------------------------------------- export

        public static void Export(TextDocument document, StyleSheet styles, string path)
        {
            Export(document, styles, path, null, null);
        }

        /// <summary>project (lot F des images, 07/12) : le magasin d'images —
        /// chaque image posée part dans Pictures/ avec sa taille, son
        /// habillage, son texte alternatif et sa légende ; un cadre rogné,
        /// tourné ou retouché part tel que la page le montre. null = les
        /// images sont laissées de côté. setup : la page, pour la largeur de
        /// la colonne.</summary>
        public static void Export(TextDocument document, StyleSheet styles, string path, Project project, PageSetup setup)
        {
            document = TextBlocks.Flatten(document); // les blocs de texte rejoignent le texte (lot D)
            var pictures = CollectPictures(document, project, setup);
            if (pictures.Captions)
            {
                var hasCaption = false;
                foreach (var style in styles.Styles) if (style.Id == StyleSheet.CaptionId) { hasCaption = true; break; }
                if (!hasCaption) { styles = styles.Clone(); styles.EnsureCaptionStyle(); }
            }
            using (var stream = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                // The mimetype entry must be first and uncompressed.
                var mimetype = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
                using (var writer = new StreamWriter(mimetype.Open(), new UTF8Encoding(false)))
                    writer.Write("application/vnd.oasis.opendocument.text");

                var manifest = new StringBuilder();
                manifest.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                    "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.2\">" +
                    "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"application/vnd.oasis.opendocument.text\"/>" +
                    "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>" +
                    "<manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"/>");
                foreach (var file in pictures.Files)
                    manifest.Append("<manifest:file-entry manifest:full-path=\"").Append(file.Name)
                        .Append("\" manifest:media-type=\"").Append(MediaType(file.Image.Extension)).Append("\"/>");
                manifest.Append("</manifest:manifest>");
                WriteEntry(zip, "META-INF/manifest.xml", manifest.ToString());
                WriteEntry(zip, "styles.xml", StylesXml(styles));
                WriteEntry(zip, "content.xml", ContentXml(document, styles, pictures));
                foreach (var file in pictures.Files)
                {
                    var entry = zip.CreateEntry(file.Name, CompressionLevel.NoCompression);
                    using (var media = entry.Open()) media.Write(file.Image.Bytes, 0, file.Image.Bytes.Length);
                }
            }
        }

        // ------------------------------------------------------- images (lot F, 07/12)

        private sealed class PictureFile
        {
            public string Name; // Pictures/image1.png
            public ExportedImage Image;
        }

        /// <summary>Les images d'un export : un fichier par image distincte, et pour chaque run le sien.</summary>
        private sealed class Pictures
        {
            public readonly List<PictureFile> Files = new List<PictureFile>();
            public readonly Dictionary<TextRun, PictureFile> ByRun = new Dictionary<TextRun, PictureFile>();
            public readonly Dictionary<TextRun, ExportedImage> Shown = new Dictionary<TextRun, ExportedImage>();
            public Dictionary<TextRun, int> Figures = new Dictionary<TextRun, int>();
            public bool Captions;
            public double Column;
        }

        /// <summary>Ce qu'OpenDocument lit sans conversion ; le reste (WebP…) part en PNG.</summary>
        private static readonly string[] OdtFormats = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".svg", ".tif", ".tiff" };

        private static Pictures CollectPictures(TextDocument document, Project project, PageSetup setup)
        {
            var pictures = new Pictures { Column = Math.Max(1, (setup ?? new PageSetup()).ContentWidthPx) };
            if (project == null) return pictures;
            pictures.Figures = ImageExport.Figures(document);
            var byKey = new Dictionary<string, PictureFile>();
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                {
                    if (!ImageExport.IsPicture(run) || pictures.ByRun.ContainsKey(run)) continue;
                    var exported = ImageExport.For(run, project, pictures.Column, OdtFormats);
                    if (exported == null) continue;
                    PictureFile file;
                    if (!byKey.TryGetValue(exported.Key, out file))
                    {
                        file = new PictureFile { Name = "Pictures/image" + (pictures.Files.Count + 1) + exported.Extension, Image = exported };
                        byKey[exported.Key] = file;
                        pictures.Files.Add(file);
                    }
                    pictures.ByRun[run] = file;
                    pictures.Shown[run] = exported;
                    if (run.Image != null && run.Image.HasCaption) pictures.Captions = true;
                }
            return pictures;
        }

        private static string MediaType(string extension)
        {
            switch (extension)
            {
                case ".jpg": case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".bmp": return "image/bmp";
                case ".svg": return "image/svg+xml";
                case ".tif": case ".tiff": return "image/tiff";
                default: return "image/png";
            }
        }

        private static string Cm(double px)
        {
            return (px * 2.54 / 96).ToString("0.###", CultureInfo.InvariantCulture) + "cm";
        }

        /// <summary>Le cadre d'une image (draw:frame) : ancré à son
        /// paragraphe — ou « comme un caractère » pour une image dans la
        /// ligne —, à sa taille, centré ou calé du côté où le texte l'habille.</summary>
        private static void AppendFrame(StringBuilder body, TextRun run, Pictures pictures, StringBuilder autoStyles, Dictionary<string, string> autoKeys, ref int frameNumber)
        {
            PictureFile file;
            if (!pictures.ByRun.TryGetValue(run, out file)) return;
            var shown = pictures.Shown[run];
            var layout = run.Image ?? new ImageLayout();
            var kind = "center";
            if (layout.IsInline) kind = "char";
            else if (layout.IsThrough) kind = layout.IsFront ? "front" : "behind";
            else if (layout.IsWrap)
            {
                var pin = layout.ActivePinH;
                if (pin == ImageLayout.PinInner) kind = "left";
                else if (pin != null) kind = "right";
                else if (layout.X.HasValue) kind = layout.X.Value + shown.Width / 2 < pictures.Column / 2 ? "left" : "right";
            }
            var key = "G|" + kind;
            string styleName;
            if (!autoKeys.TryGetValue(key, out styleName))
            {
                styleName = "fr" + (autoKeys.Count + 1);
                autoKeys[key] = styleName;
                autoStyles.Append("<style:style style:family=\"graphic\" style:name=\"").Append(styleName).Append("\"><style:graphic-properties");
                if (kind == "char") autoStyles.Append(" style:vertical-pos=\"bottom\" style:vertical-rel=\"baseline\"");
                else
                {
                    autoStyles.Append(" style:vertical-pos=\"top\" style:vertical-rel=\"paragraph\" style:horizontal-rel=\"paragraph-content\"")
                      .Append(" style:horizontal-pos=\"").Append(kind == "left" ? "left" : kind == "right" ? "right" : "center").Append("\"");
                    if (kind == "left" || kind == "right") autoStyles.Append(" style:wrap=\"").Append(kind == "left" ? "right" : "left").Append("\""); // le texte passe de l'autre côté
                    else if (kind == "front" || kind == "behind") autoStyles.Append(" style:wrap=\"run-through\" style:run-through=\"").Append(kind == "front" ? "foreground" : "background").Append("\"");
                    else autoStyles.Append(" style:wrap=\"none\"");
                    var gap = Cm(Print.CompositionEngine.ImageGap);
                    autoStyles.Append(" fo:margin-left=\"").Append(gap).Append("\" fo:margin-right=\"").Append(gap)
                      .Append("\" fo:margin-top=\"").Append(gap).Append("\" fo:margin-bottom=\"").Append(gap).Append("\"");
                }
                autoStyles.Append(" fo:border=\"none\" fo:padding=\"0cm\"/></style:style>");
            }
            frameNumber++;
            double width = shown.Width, height = shown.Height;
            ImageLayout.FitInside(ref width, ref height, pictures.Column, 0);
            body.Append("<draw:frame draw:style-name=\"").Append(styleName).Append("\" draw:name=\"Image").Append(frameNumber)
                .Append("\" text:anchor-type=\"").Append(kind == "char" ? "as-char" : "paragraph")
                .Append("\" svg:width=\"").Append(Cm(width)).Append("\" svg:height=\"").Append(Cm(height))
                .Append("\" draw:z-index=\"").Append(frameNumber).Append("\">")
                .Append("<draw:image xlink:href=\"").Append(file.Name).Append("\" xlink:type=\"simple\" xlink:show=\"embed\" xlink:actuate=\"onLoad\"/>");
            if (!string.IsNullOrWhiteSpace(layout.Alt)) body.Append("<svg:title>").Append(Esc(layout.Alt)).Append("</svg:title>"); // le texte alternatif
            body.Append("</draw:frame>");
        }

        /// <summary>Les paragraphes de légende des images d'un paragraphe : la légende au style des légendes, le crédit à droite.</summary>
        private static void AppendCaptions(StringBuilder body, TextParagraph paragraph, Pictures pictures, StringBuilder autoStyles, Dictionary<string, string> autoKeys)
        {
            foreach (var run in paragraph.Runs)
            {
                if (!pictures.ByRun.ContainsKey(run)) continue;
                var caption = ImageExport.CaptionOf(run, pictures.Figures);
                var credit = ImageExport.CreditOf(run);
                if (caption.Length > 0)
                {
                    body.Append("<text:p text:style-name=\"US_").Append(Esc(StyleSheet.CaptionId)).Append("\">");
                    AppendText(body, caption);
                    body.Append("</text:p>");
                }
                if (credit.Length == 0) continue;
                string creditStyle;
                if (!autoKeys.TryGetValue("P|credit", out creditStyle))
                {
                    creditStyle = "PA" + (autoKeys.Count + 1);
                    autoKeys["P|credit"] = creditStyle;
                    autoStyles.Append("<style:style style:family=\"paragraph\" style:name=\"").Append(creditStyle)
                      .Append("\" style:parent-style-name=\"US_").Append(Esc(StyleSheet.CaptionId))
                      .Append("\"><style:paragraph-properties fo:text-align=\"end\"/></style:style>");
                }
                body.Append("<text:p text:style-name=\"").Append(creditStyle).Append("\">");
                AppendText(body, credit);
                body.Append("</text:p>");
            }
        }

        private static void WriteEntry(ZipArchive zip, string name, string content)
        {
            var entry = zip.CreateEntry(name);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                writer.Write(content);
        }

        private const string OfficeNs =
            "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" " +
            "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" " +
            "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" " +
            "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" " +
            "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" " +
            "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" " +
            "xmlns:xlink=\"http://www.w3.org/1999/xlink\" " +
            "office:version=\"1.2\"";

        private static string StyleProps(ParagraphStyle style)
        {
            var sb = new StringBuilder();
            sb.Append("<style:paragraph-properties fo:text-align=\"").Append(FoAlign(style.Align))
              .Append("\" fo:margin-top=\"").Append(Pt(style.SpaceBefore))
              .Append("\" fo:margin-bottom=\"").Append(Pt(style.SpaceAfter))
              .Append("\" fo:margin-left=\"").Append(Pt(style.LeftIndent))
              .Append("\" fo:margin-right=\"").Append(Pt(style.RightIndent))
              .Append("\" fo:text-indent=\"").Append(Pt(style.FirstLineIndent))
              .Append("\"");
            if (style.LineHeight > 1)
                sb.Append(" style:line-height-at-least=\"").Append(Pt(style.LineHeight)).Append("\"");
            sb.Append("/>");
            sb.Append("<style:text-properties style:font-name=\"").Append(Esc(style.FontFamily))
              .Append("\" fo:font-size=\"").Append(Pt(style.FontSize)).Append("\"");
            if (style.Weight != null) sb.Append(" fo:font-weight=\"").Append(style.EffectiveWeight()).Append("\""); // la variante de police (01/10)
            else if (style.Bold) sb.Append(" fo:font-weight=\"bold\"");
            if (style.Italic) sb.Append(" fo:font-style=\"italic\"");
            if (style.Color != null) sb.Append(" fo:color=\"").Append(style.Color).Append("\"");
            sb.Append("/>");
            return sb.ToString();
        }

        /// <summary>Le nom OpenDocument d'un style du projet : « US_ » + son identifiant — sauf la
        /// Citation de la maison, qui part sous « Quotations », le style de citation natif de
        /// LibreOffice (25/12/2026) : il la range alors avec les siennes, et Word après lui.</summary>
        private static string OdtName(ParagraphStyle style)
        {
            return style.Id == "quote" ? "Quotations" : "US_" + style.Id;
        }

        private static string StylesXml(StyleSheet styles)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>")
              .Append("<office:document-styles ").Append(OfficeNs).Append("><office:styles>");
            foreach (var style in styles.Styles)
            {
                // Un style natif n'a pas de nom d'affichage à lui : avec le nôtre (« Citation »),
                // LibreOffice en ferait un style quelconque de ce nom.
                sb.Append("<style:style style:family=\"paragraph\" style:name=\"")
                  .Append(Esc(OdtName(style))).Append("\" style:display-name=\"").Append(Esc(style.Id == "quote" ? OdtName(style) : style.Name)).Append("\">")
                  .Append(StyleProps(style))
                  .Append("</style:style>");
            }
            sb.Append("</office:styles></office:document-styles>");
            return sb.ToString();
        }

        private static string ContentXml(TextDocument document, StyleSheet styles, Pictures pictures)
        {
            var frameNumber = 0;
            // Automatic text styles: one per distinct run-override combination.
            var autoStyles = new StringBuilder();
            var autoKeys = new Dictionary<string, string>();

            var body = new StringBuilder();
            var noteNumber = 0;
            // LES LISTES (25/12/2026) : puces et numéros sortaient en paragraphes nus, ListKind
            // n'était pas lu ici. Les articles qui se suivent partent dans de vraies listes
            // (text:list › text:list-item), imbriquées selon le niveau. « open » tient la nature
            // de chaque liste ouverte, de la racine au niveau courant ; l'article du niveau
            // courant reste ouvert tant qu'un article plus profond peut encore s'y loger.
            var open = new List<string>();
            var anyList = false;
            foreach (var paragraph in document.Paragraphs)
            {
                var style = styles.Find(paragraph.StyleId);
                var styleName = OdtName(style);
                // LES TITRES (25/12/2026) : un titre est un text:h avec son niveau de plan — en
                // text:p, LibreOffice n'y voyait qu'un paragraphe (ni navigateur, ni sommaire).
                var headingLevel = Docx.HeadingLevel(style);
                var shifted = paragraph.Indent.HasValue || paragraph.FirstIndent.HasValue;
                double left = 0, first = 0;
                if (shifted) paragraph.EffectiveIndents(style, out left, out first);
                var listLevel = -1;
                if (paragraph.ListKind != null)
                {
                    anyList = true;
                    listLevel = Math.Max(0, Math.Min(TextParagraph.MaxListLevel, paragraph.ListLevel));
                    var kind = paragraph.ListKind == "number" ? "number" : "bullet";
                    while (open.Count > listLevel + 1) CloseList(body, open);
                    if (open.Count == listLevel + 1)
                    {
                        if (open[listLevel] == kind) body.Append("</text:list-item><text:list-item>");
                        else CloseList(body, open); // une puce après des numéros : une autre liste
                    }
                    while (open.Count < listLevel + 1)
                    {
                        // Le style est nommé sur chaque liste, imbriquée comprise : une puce
                        // peut vivre sous un numéro.
                        body.Append("<text:list text:style-name=\"").Append(kind == "number" ? ListNumberStyle : ListBulletStyle).Append("\"><text:list-item>");
                        open.Add(kind);
                    }
                    // Les retraits : nos styles de paragraphe posent tous leur marge et leur
                    // alinéa, et LibreOffice les fait alors passer AVANT ceux du niveau de
                    // liste — tous les niveaux sortiraient au même aplomb, l'alinéa du corps
                    // en prime. Chaque article porte donc les siens, sauf décalage voulu.
                    if (!shifted)
                    {
                        shifted = true;
                        left = style.LeftIndent + ListStepPx * (listLevel + 1);
                        first = left - ListStepPx;
                    }
                }
                else while (open.Count > 0) CloseList(body, open);
                var spaced = Math.Abs(document.LineSpacing - 1) > 0.001; // interligne du document (22/09)
                var leading = style.LineHeight > 1 ? style.LineHeight : style.FontSize * Math.Max(100, style.AutoLeadingPercent) / 100.0;
                if (paragraph.AlignOverride != null || paragraph.PageBreakBefore || shifted || spaced)
                {
                    // Per-paragraph automatic style deriving from the named one.
                    var key = "P|" + style.Id + "|" + paragraph.AlignOverride + "|" + paragraph.PageBreakBefore
                        + "|" + (shifted ? Pt(left) + "/" + Pt(first) : "") + "|" + (spaced ? Pt(leading * document.LineSpacing) : "");
                    string autoName;
                    if (!autoKeys.TryGetValue(key, out autoName))
                    {
                        autoName = "PA" + (autoKeys.Count + 1);
                        autoKeys[key] = autoName;
                        autoStyles.Append("<style:style style:family=\"paragraph\" style:name=\"")
                          .Append(autoName).Append("\" style:parent-style-name=\"").Append(Esc(OdtName(style)))
                          .Append("\"><style:paragraph-properties");
                        if (paragraph.AlignOverride != null)
                            autoStyles.Append(" fo:text-align=\"").Append(FoAlign(paragraph.AlignOverride)).Append("\"");
                        if (paragraph.PageBreakBefore)
                            autoStyles.Append(" fo:break-before=\"page\"");
                        if (shifted) // décalage du bloc et/ou de la première ligne (21/09)
                            autoStyles.Append(" fo:margin-left=\"").Append(Pt(left))
                              .Append("\" fo:text-indent=\"").Append(Pt(first - left)).Append("\"");
                        if (spaced)
                            autoStyles.Append(" style:line-height-at-least=\"").Append(Pt(leading * document.LineSpacing)).Append("\"");
                        autoStyles.Append("/></style:style>");
                    }
                    styleName = autoName;
                }

                if (headingLevel > 0) body.Append("<text:h text:style-name=\"").Append(Esc(styleName)).Append("\" text:outline-level=\"").Append(headingLevel).Append("\">");
                else body.Append("<text:p text:style-name=\"").Append(Esc(styleName)).Append("\">");
                foreach (var run in paragraph.Runs)
                {
                    if (run.IsLineBreak) { body.Append("<text:line-break/>"); continue; }
                    if (run.ImageId != null)
                    {
                        AppendFrame(body, run, pictures, autoStyles, autoKeys, ref frameNumber); // une image posée (lot F, 07/12)
                        continue;
                    }
                    if (run.FootnoteId != null)
                    {
                        var note = document.FindFootnote(run.FootnoteId);
                        noteNumber++;
                        // Le corps de la note (0.50.0) : le style « footnote » de
                        // la feuille et ses runs avec leurs formats.
                        body.Append("<text:note text:id=\"ftn").Append(noteNumber)
                            .Append("\" text:note-class=\"footnote\"><text:note-citation>")
                            .Append(noteNumber).Append("</text:note-citation><text:note-body><text:p text:style-name=\"US_")
                            .Append(Esc(StyleSheet.FootnoteId)).Append("\">");
                        if (note != null)
                            foreach (var noteRun in note.Runs)
                            {
                                if (noteRun.IsLineBreak) { body.Append("<text:line-break/>"); continue; }
                                if (PivotEdit.IsElement(noteRun)) continue;
                                AppendSpanRun(body, noteRun, autoStyles, autoKeys);
                            }
                        body.Append("</text:p></text:note-body></text:note>");
                        continue;
                    }
                    AppendSpanRun(body, run, autoStyles, autoKeys);
                }
                body.Append(headingLevel > 0 ? "</text:h>" : "</text:p>");
                AppendCaptions(body, paragraph, pictures, autoStyles, autoKeys);
            }
            while (open.Count > 0) CloseList(body, open);
            if (anyList) AppendListStyles(autoStyles);

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>")
              .Append("<office:document-content ").Append(OfficeNs).Append(">")
              .Append("<office:automatic-styles>").Append(autoStyles).Append("</office:automatic-styles>")
              .Append("<office:body><office:text>").Append(body).Append("</office:text></office:body>")
              .Append("</office:document-content>");
            return sb.ToString();
        }

        // ------------------------------------------------------- listes (25/12/2026)

        private const string ListBulletStyle = "MB_Puces", ListNumberStyle = "MB_Numeros";
        /// <summary>Le pas d'un niveau de liste : 0,635 cm, celui de LibreOffice et de Word.</summary>
        private const double ListStepPx = 24;

        private static void CloseList(StringBuilder body, List<string> open)
        {
            body.Append("</text:list-item></text:list>");
            open.RemoveAt(open.Count - 1);
        }

        /// <summary>Les deux styles de liste, un niveau ODF par niveau du pivot, aux marques de
        /// TextParagraph.ListMarker : • ◦ ▪ en boucle, et 1. a. i. en boucle. La marque est
        /// suivie d'une espace (pas d'un taquet : nos paragraphes n'en posent pas).</summary>
        private static void AppendListStyles(StringBuilder autoStyles)
        {
            var bullets = new[] { "•", "◦", "▪" };
            var formats = new[] { "1", "a", "i" };
            foreach (var number in new[] { false, true })
            {
                autoStyles.Append("<text:list-style style:name=\"").Append(number ? ListNumberStyle : ListBulletStyle).Append("\">");
                for (var level = 0; level <= TextParagraph.MaxListLevel; level++)
                {
                    var tag = number ? "text:list-level-style-number" : "text:list-level-style-bullet";
                    autoStyles.Append("<").Append(tag).Append(" text:level=\"").Append(level + 1).Append("\"");
                    if (number) autoStyles.Append(" style:num-format=\"").Append(formats[level % 3]).Append("\" style:num-suffix=\".\"");
                    else autoStyles.Append(" text:bullet-char=\"").Append(bullets[level % 3]).Append("\"");
                    autoStyles.Append("><style:list-level-properties text:list-level-position-and-space-mode=\"label-alignment\">")
                      .Append("<style:list-level-label-alignment text:label-followed-by=\"space\" fo:margin-left=\"").Append(Pt(ListStepPx * (level + 1)))
                      .Append("\" fo:text-indent=\"").Append(Pt(-ListStepPx)).Append("\"/>")
                      .Append("</style:list-level-properties></").Append(tag).Append(">");
                }
                autoStyles.Append("</text:list-style>");
            }
        }

        /// <summary>Un run de texte dans le corps : nu, ou dans un text:span
        /// dont le style automatique (T1, T2…) est créé à la première
        /// rencontre de cette combinaison de formats. Partagé par les
        /// paragraphes et le corps des notes (0.50.0).</summary>
        private static void AppendSpanRun(StringBuilder body, TextRun run,
            StringBuilder autoStyles, Dictionary<string, string> autoKeys)
        {
            var spanKey = RunKey(run);
            if (spanKey == null)
            {
                AppendText(body, run.Text);
                return;
            }
            string spanName;
            if (!autoKeys.TryGetValue(spanKey, out spanName))
            {
                spanName = "T" + (autoKeys.Count + 1);
                autoKeys[spanKey] = spanName;
                autoStyles.Append("<style:style style:family=\"text\" style:name=\"")
                  .Append(spanName).Append("\"><style:text-properties");
                if (run.Bold.HasValue)
                    autoStyles.Append(" fo:font-weight=\"").Append(run.Bold.Value ? "bold" : "normal").Append("\"");
                if (run.Italic.HasValue)
                    autoStyles.Append(" fo:font-style=\"").Append(run.Italic.Value ? "italic" : "normal").Append("\"");
                if (run.Underline == true)
                    autoStyles.Append(" style:text-underline-style=\"solid\"");
                if (run.Strike == true)
                    autoStyles.Append(" style:text-line-through-style=\"solid\"");
                if (run.SmallCaps == true)
                    autoStyles.Append(" fo:font-variant=\"small-caps\""); // 0.50.0
                if (run.FontFamily != null)
                    autoStyles.Append(" style:font-name=\"").Append(Esc(run.FontFamily)).Append("\"");
                if (run.FontSize.HasValue)
                    autoStyles.Append(" fo:font-size=\"").Append(Pt(run.FontSize.Value)).Append("\"");
                if (run.Color != null)
                    autoStyles.Append(" fo:color=\"").Append(run.Color).Append("\"");
                if (run.Highlight != null)
                    autoStyles.Append(" fo:background-color=\"").Append(run.Highlight).Append("\"");
                autoStyles.Append("/></style:style>");
            }
            body.Append("<text:span text:style-name=\"").Append(spanName).Append("\">");
            AppendText(body, run.Text);
            body.Append("</text:span>");
        }

        private static string RunKey(TextRun run)
        {
            if (run.Bold == null && run.Italic == null && run.Underline == null
                && run.Strike == null && run.SmallCaps == null && run.FontFamily == null && run.FontSize == null
                && run.Color == null && run.Highlight == null) return null;
            return "T|" + run.Bold + "|" + run.Italic + "|" + run.Underline + "|" + run.Strike
                 + "|" + run.SmallCaps
                 + "|" + run.FontFamily + "|" + run.FontSize + "|" + run.Color + "|" + run.Highlight;
        }

        private static void AppendText(StringBuilder sb, string text)
        {
            foreach (var c in text ?? "")
            {
                if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else if (c == '\t') sb.Append("<text:tab/>");
                else if (c == '\n' || c == '\r') sb.Append(' ');
                else sb.Append(c);
            }
        }

        private static string Esc(string text)
        {
            return (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;")
                .Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string FoAlign(string align)
        {
            if (align == "center") return "center";
            if (align == "right") return "end";
            if (align == "justify") return "justify";
            return "start";
        }

        // ------------------------------------------------------- import

        /// <summary>project (23/09) : le magasin d'images qui reçoit les images
        /// du document (Pictures/…, draw:frame › draw:image) ; null = ignorées.</summary>
        public static TextDocument Import(string path, StyleSheet projectStyles, Project project = null)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var contentEntry = zip.GetEntry("content.xml");
                if (contentEntry == null)
                    throw new InvalidDataException("content.xml introuvable : .odt invalide.");
                var images = new ImportedImages(project, zip);

                // Style catalog: named styles (styles.xml) + automatic styles (content.xml).
                var catalog = new Dictionary<string, OdtStyle>();
                var stylesEntry = zip.GetEntry("styles.xml");
                if (stylesEntry != null) ReadStyleCatalog(LoadXml(stylesEntry), catalog);
                var content = LoadXml(contentEntry);
                ReadStyleCatalog(content, catalog);

                // Map paragraph styles to project styles (create missing named ones).
                var map = new Dictionary<string, string>();
                foreach (var kv in catalog)
                {
                    var odt = kv.Value;
                    if (odt.Family != "paragraph" || odt.Automatic) continue;
                    ParagraphStyle target = null;
                    var wanted = odt.DisplayName ?? odt.Name;
                    if (odt.Name.StartsWith("US_"))
                        target = FindById(projectStyles, odt.Name.Substring(3));
                    // Le style des légendes (lot F, 07/12) — le nôtre, ou ceux de LibreOffice — est celui des légendes d'image.
                    if (target == null && project != null && (odt.Name == "US_" + StyleSheet.CaptionId || odt.Name == "Caption" || odt.Name == "Illustration" || odt.Name == "Figure"))
                        target = projectStyles.EnsureCaptionStyle();
                    if (target == null)
                        foreach (var existing in projectStyles.Styles)
                            if (string.Equals(existing.Name, wanted, StringComparison.CurrentCultureIgnoreCase))
                            { target = existing; break; }
                    // LES STYLES NATIFS (25/12/2026) : « Heading n » de LibreOffice (ou tout style
                    // qui porte un niveau de plan) est notre « Titre n », « Quotations » notre
                    // Citation — la même règle que la lecture de Word. Avant : des styles neufs
                    // « Heading 1 », que rien ne prenait pour des titres.
                    if (target == null)
                    {
                        var level = Docx.NamedHeadingLevel(wanted);
                        if (level == 0) level = Docx.NamedHeadingLevel(odt.Name.Replace("_20_", " "));
                        if (level == 0 && odt.OutlineLevel >= 1 && odt.OutlineLevel <= 9) level = odt.OutlineLevel;
                        if (level > 0)
                        {
                            target = ImportStyles.Heading(projectStyles, level);
                            if (target == null) wanted = "Titre " + level; // le style neuf, créé juste après
                        }
                        else if (ImportStyles.IsQuoteName(wanted) || ImportStyles.IsQuoteName(odt.Name))
                            target = ImportStyles.Quote(projectStyles);
                    }
                    if (target == null && odt.Name != "Standard")
                    {
                        target = new ParagraphStyle { Name = wanted };
                        odt.ApplyTo(target);
                        projectStyles.Styles.Add(target);
                    }
                    map[odt.Name] = target == null ? "body" : target.Id;
                }

                var ns = Ns(content);
                var document = new TextDocument();
                var textRoot = content.SelectSingleNode("//office:body/office:text", ns);
                if (textRoot != null)
                    foreach (XmlNode child in textRoot.ChildNodes)
                        ReadTextNode(child, ns, document, projectStyles, catalog, map, images);
                // Les légendes (lot F, 07/12) : le paragraphe « Légende » qui suit une image redevient SA légende.
                if (project != null)
                    ImageExport.AbsorbCaptions(document, delegate(TextParagraph candidate) { return candidate.StyleId == StyleSheet.CaptionId; });
                if (document.Paragraphs.Count == 0) document.Paragraphs.Add(new TextParagraph());
                return document;
            }
        }

        private sealed class OdtStyle
        {
            public string Name, DisplayName, Family, Parent;
            public int OutlineLevel; // style:default-outline-level (1…), 0 = aucun
            public Dictionary<int, string> ListKinds; // style de liste : niveau (1…) → "bullet" | "number" | null (sans marque)
            public bool Automatic;
            public bool? Bold, Italic, Underline, Strike, SmallCaps;
            public string FontFamily, Color, Highlight, Align;
            public double FontSize, SpaceBefore, SpaceAfter, FirstIndent, LeftIndent;

            public void ApplyTo(ParagraphStyle target)
            {
                if (FontFamily != null) target.FontFamily = FontFamily;
                if (FontSize > 0) target.FontSize = FontSize;
                target.Bold = Bold == true;
                target.Italic = Italic == true;
                if (Color != null) target.Color = Color;
                if (Align != null) target.Align = Align;
                target.SpaceBefore = SpaceBefore;
                target.SpaceAfter = SpaceAfter;
                target.FirstLineIndent = FirstIndent;
                target.LeftIndent = LeftIndent;
            }
        }

        private static ParagraphStyle FindById(StyleSheet styles, string id)
        {
            foreach (var style in styles.Styles)
                if (style.Id == id) return style;
            return null;
        }

        private static XmlDocument LoadXml(ZipArchiveEntry entry)
        {
            var xml = new XmlDocument();
            using (var reader = entry.Open()) xml.Load(reader);
            return xml;
        }

        private static XmlNamespaceManager Ns(XmlDocument xml)
        {
            var ns = new XmlNamespaceManager(xml.NameTable);
            ns.AddNamespace("office", "urn:oasis:names:tc:opendocument:xmlns:office:1.0");
            ns.AddNamespace("style", "urn:oasis:names:tc:opendocument:xmlns:style:1.0");
            ns.AddNamespace("text", "urn:oasis:names:tc:opendocument:xmlns:text:1.0");
            ns.AddNamespace("fo", "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0");
            return ns;
        }

        private static string Attr(XmlNode node, string localName, string nsUri)
        {
            if (node == null || node.Attributes == null) return null;
            foreach (XmlAttribute attr in node.Attributes)
                if (attr.LocalName == localName && (nsUri == null || attr.NamespaceURI == nsUri))
                    return attr.Value;
            return null;
        }

        private const string StyleUri = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
        private const string FoUri = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
        private const string TextUri = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

        private static void ReadStyleCatalog(XmlDocument xml, Dictionary<string, OdtStyle> catalog)
        {
            var ns = Ns(xml);
            // Les styles de liste (25/12/2026) : pour chaque niveau, puce ou numéro. Rangés
            // sous « list:nom » — un style de liste peut porter le nom d'un style de paragraphe.
            foreach (XmlNode listNode in xml.SelectNodes("//text:list-style", ns))
            {
                var name = Attr(listNode, "name", StyleUri);
                if (name == null) continue;
                var list = new OdtStyle { Name = name, Family = "list", ListKinds = new Dictionary<int, string>() };
                foreach (XmlNode levelNode in listNode.ChildNodes)
                {
                    int level;
                    if (!int.TryParse(Attr(levelNode, "level", TextUri) ?? "", out level)) continue;
                    if (levelNode.LocalName == "list-level-style-number")
                        // Un « numéro » sans format est une marque vide : LibreOffice en fait une liste sans marque.
                        list.ListKinds[level] = string.IsNullOrEmpty(Attr(levelNode, "num-format", StyleUri)) ? null : "number";
                    else if (levelNode.LocalName == "list-level-style-bullet" || levelNode.LocalName == "list-level-style-image")
                        list.ListKinds[level] = "bullet";
                }
                catalog[ListKey + name] = list;
            }
            foreach (XmlNode styleNode in xml.SelectNodes("//style:style", ns))
            {
                var style = new OdtStyle
                {
                    Name = Attr(styleNode, "name", StyleUri),
                    DisplayName = Attr(styleNode, "display-name", StyleUri),
                    Family = Attr(styleNode, "family", StyleUri),
                    Parent = Attr(styleNode, "parent-style-name", StyleUri),
                    Automatic = styleNode.ParentNode != null
                        && styleNode.ParentNode.LocalName == "automatic-styles"
                };
                if (style.Name == null) continue;
                int outline;
                if (int.TryParse(Attr(styleNode, "default-outline-level", StyleUri) ?? "", out outline)) style.OutlineLevel = outline;

                var textProps = styleNode.SelectSingleNode("style:text-properties", ns);
                if (textProps != null)
                {
                    var weight = Attr(textProps, "font-weight", FoUri);
                    if (weight != null) style.Bold = weight == "bold" || weight == "bolder";
                    var fontStyle = Attr(textProps, "font-style", FoUri);
                    if (fontStyle != null) style.Italic = fontStyle == "italic" || fontStyle == "oblique";
                    var underline = Attr(textProps, "text-underline-style", StyleUri);
                    if (underline != null && underline != "none") style.Underline = true;
                    var strike = Attr(textProps, "text-line-through-style", StyleUri);
                    if (strike != null && strike != "none") style.Strike = true;
                    var variant = Attr(textProps, "font-variant", FoUri);
                    if (variant != null) style.SmallCaps = variant == "small-caps"; // 0.50.0
                    style.FontFamily = Attr(textProps, "font-name", StyleUri)
                        ?? Attr(textProps, "font-family", FoUri);
                    if (style.FontFamily != null) style.FontFamily = style.FontFamily.Trim('\'', '"');
                    style.FontSize = PxFromLength(Attr(textProps, "font-size", FoUri));
                    var color = Attr(textProps, "color", FoUri);
                    if (color != null && color.StartsWith("#")) style.Color = color.ToUpperInvariant();
                    var background = Attr(textProps, "background-color", FoUri);
                    if (background != null && background.StartsWith("#"))
                        style.Highlight = background.ToUpperInvariant();
                }
                var paraProps = styleNode.SelectSingleNode("style:paragraph-properties", ns);
                if (paraProps != null)
                {
                    var align = Attr(paraProps, "text-align", FoUri);
                    if (align != null) style.Align = FromFoAlign(align);
                    style.SpaceBefore = PxFromLength(Attr(paraProps, "margin-top", FoUri));
                    style.SpaceAfter = PxFromLength(Attr(paraProps, "margin-bottom", FoUri));
                    style.FirstIndent = PxFromLength(Attr(paraProps, "text-indent", FoUri));
                    style.LeftIndent = PxFromLength(Attr(paraProps, "margin-left", FoUri));
                }
                catalog[style.Name] = style;
            }
        }

        private static string FromFoAlign(string align)
        {
            if (align == "center") return "center";
            if (align == "end" || align == "right") return "right";
            if (align == "justify") return "justify";
            return "left";
        }

        private static void ReadTextNode(XmlNode node, XmlNamespaceManager ns,
            TextDocument document, StyleSheet projectStyles,
            Dictionary<string, OdtStyle> catalog, Dictionary<string, string> map,
            ImportedImages images)
        {
            if (node.LocalName == "p" || node.LocalName == "h")
            {
                document.Paragraphs.Add(ReadParagraph(node, ns, document, projectStyles, catalog, map, images));
                return;
            }
            // Un cadre posé entre les paragraphes (ancré à la page) : son image
            // fait un paragraphe à elle seule (23/09).
            if (node.LocalName == "frame")
            {
                var paragraph = new TextParagraph();
                AddFrameImages(node, paragraph, images);
                if (paragraph.Runs.Count > 0) document.Paragraphs.Add(paragraph);
                return;
            }
            if (node.LocalName == "list")
            {
                ReadList(node, 0, null, ns, document, projectStyles, catalog, map, images);
                return;
            }
            // UNE RANGÉE DE TABLEAU (25/12/2026) : un seul paragraphe, les cellules séparées par
            // une tabulation (ImportStyles.Row). Avant, chaque cellule faisait son paragraphe —
            // et les rangées d'en-tête (table:table-header-rows) n'étaient pas lues du tout.
            if (node.LocalName == "table-row")
            {
                var cells = new List<List<TextParagraph>>();
                foreach (XmlNode cell in node.ChildNodes)
                {
                    if (cell.LocalName != "table-cell") continue; // une cellule couverte par une fusion n'a rien
                    var start = document.Paragraphs.Count;
                    foreach (XmlNode child in cell.ChildNodes)
                        ReadTextNode(child, ns, document, projectStyles, catalog, map, images);
                    var content = document.Paragraphs.GetRange(start, document.Paragraphs.Count - start);
                    document.Paragraphs.RemoveRange(start, content.Count);
                    foreach (var paragraph in content) { paragraph.ListKind = null; paragraph.ListLevel = 0; }
                    cells.Add(content);
                }
                var row = ImportStyles.Row(cells);
                if (row != null) document.Paragraphs.Add(row);
                return;
            }
            if (node.LocalName == "section" || node.LocalName == "table"
                || node.LocalName == "table-header-rows" || node.LocalName == "table-rows" || node.LocalName == "table-row-group")
                foreach (XmlNode child in node.ChildNodes)
                    ReadTextNode(child, ns, document, projectStyles, catalog, map, images);
        }

        private const string ListKey = "list:";

        /// <summary>UNE LISTE (25/12/2026) : le lecteur l'aplatissait en paragraphes simples.
        /// Le premier paragraphe de chaque article devient un article du pivot — puce ou numéro
        /// selon le style de la liste à ce niveau (celui de la liste elle-même, sinon celui
        /// de la liste qui la contient ; sans style, une puce). Le pivot n'a qu'un paragraphe
        /// par article : les suivants, et l'en-tête d'une liste (text:list-header, sans
        /// marque), restent des paragraphes ordinaires.</summary>
        private static void ReadList(XmlNode list, int level, string inheritedStyle, XmlNamespaceManager ns,
            TextDocument document, StyleSheet projectStyles,
            Dictionary<string, OdtStyle> catalog, Dictionary<string, string> map, ImportedImages images)
        {
            var styleName = Attr(list, "style-name", TextUri) ?? inheritedStyle;
            var kind = "bullet";
            OdtStyle style;
            if (styleName != null && catalog.TryGetValue(ListKey + styleName, out style) && style.ListKinds != null)
                if (!style.ListKinds.TryGetValue(level + 1, out kind)) kind = "bullet";
            foreach (XmlNode item in list.ChildNodes)
            {
                if (item.LocalName != "list-item" && item.LocalName != "list-header") continue;
                var marked = item.LocalName == "list-header" || kind == null;
                foreach (XmlNode child in item.ChildNodes)
                {
                    if (child.LocalName == "list")
                    {
                        ReadList(child, level + 1, styleName, ns, document, projectStyles, catalog, map, images);
                        continue;
                    }
                    if (child.LocalName != "p" && child.LocalName != "h")
                    {
                        ReadTextNode(child, ns, document, projectStyles, catalog, map, images);
                        continue;
                    }
                    var paragraph = ReadParagraph(child, ns, document, projectStyles, catalog, map, images);
                    if (!marked)
                    {
                        paragraph.ListKind = kind;
                        paragraph.ListLevel = Math.Min(TextParagraph.MaxListLevel, level);
                        marked = true;
                    }
                    document.Paragraphs.Add(paragraph);
                }
            }
        }

        /// <summary>Les images d'un draw:frame (23/09) : chaque draw:image à
        /// xlink:href interne (Pictures/…) devient un run image ; une image
        /// liée hors du fichier (href absolu, http…) n'a pas d'octets.</summary>
        private static void AddFrameImages(XmlNode frame, TextParagraph paragraph, ImportedImages images)
        {
            if (images == null || !images.Enabled) return;
            var nodes = frame.SelectNodes(".//*[local-name()='image']");
            if (nodes == null) return;
            foreach (XmlNode image in nodes)
            {
                var href = Attr(image, "href", null);
                if (string.IsNullOrEmpty(href) || href.Contains(":")) continue;
                var id = images.Store(ImportedImages.Resolve("", href));
                if (id == null) continue;
                // Le placement (0.50.0) : le nom du fichier, la taille du
                // cadre (svg:width / svg:height de draw:frame) — attachée à sa
                // ligne, centrée, le texte au-dessus et en dessous.
                var layout = new ImageLayout { Name = Path.GetFileName(href.Replace('\\', '/')) };
                var holder = image.ParentNode != null && image.ParentNode.LocalName == "frame" ? image.ParentNode : frame;
                var width = PxFromLength(Attr(holder, "width", null));
                var height = PxFromLength(Attr(holder, "height", null));
                if (width > 0 && height > 0) { layout.Width = width; layout.Height = height; }
                // Le texte alternatif (lot F, 07/12) : svg:title du cadre, sinon sa description.
                foreach (var tag in new[] { "title", "desc" })
                    foreach (XmlNode child in holder.ChildNodes)
                        if (child.LocalName == tag && string.IsNullOrWhiteSpace(layout.Alt) && child.InnerText.Trim().Length > 0)
                            layout.Alt = child.InnerText.Trim();
                paragraph.Runs.Add(new TextRun { ImageId = id, Image = layout });
            }
        }

        private static TextParagraph ReadParagraph(XmlNode p, XmlNamespaceManager ns,
            TextDocument document, StyleSheet projectStyles,
            Dictionary<string, OdtStyle> catalog, Dictionary<string, string> map,
            ImportedImages images)
        {
            var paragraph = new TextParagraph();
            var styleName = Attr(p, "style-name", TextUri);

            // Automatic paragraph styles derive from a named parent.
            OdtStyle auto = null;
            if (styleName != null && catalog.TryGetValue(styleName, out auto) && auto.Automatic
                && auto.Parent != null)
                styleName = auto.Parent;
            else
                auto = null;

            string ourId;
            paragraph.StyleId = styleName != null && map.TryGetValue(styleName, out ourId)
                ? ourId : "body";
            // Un text:h est un titre par nature (25/12/2026) : si son style n'en est pas un chez
            // nous, son niveau de plan (1 par défaut) désigne le « Titre n ».
            if (p.LocalName == "h" && !ExportBlankPages.IsTitleStyle(projectStyles, paragraph.StyleId))
            {
                int level;
                if (!int.TryParse(Attr(p, "outline-level", TextUri) ?? "", out level) || level < 1) level = 1;
                var heading = ImportStyles.EnsureHeading(projectStyles, Math.Min(9, level));
                if (heading != null) paragraph.StyleId = heading.Id;
            }
            var style = projectStyles.Find(paragraph.StyleId);
            if (auto != null && auto.Align != null && auto.Align != style.Align)
                paragraph.AlignOverride = auto.Align;

            ReadInlines(p, ns, paragraph, document, style, catalog, images);
            return paragraph;
        }

        private static void ReadInlines(XmlNode container, XmlNamespaceManager ns,
            TextParagraph paragraph, TextDocument document, ParagraphStyle style,
            Dictionary<string, OdtStyle> catalog, ImportedImages images, OdtStyle inheritedSpan = null)
        {
            foreach (XmlNode child in container.ChildNodes)
            {
                if (child.NodeType == XmlNodeType.Text)
                {
                    AddRun(paragraph, child.Value, style, inheritedSpan);
                    continue;
                }
                if (child.LocalName == "frame")
                {
                    AddFrameImages(child, paragraph, images);
                    continue;
                }
                if (child.LocalName == "line-break")
                {
                    paragraph.Runs.Add(new TextRun { IsLineBreak = true });
                    continue;
                }
                if (child.LocalName == "tab")
                {
                    AddRun(paragraph, "\t", style, inheritedSpan);
                    continue;
                }
                if (child.LocalName == "s")
                {
                    int count;
                    if (!int.TryParse(Attr(child, "c", TextUri) ?? "1", out count)) count = 1;
                    AddRun(paragraph, new string(' ', Math.Max(1, count)), style, inheritedSpan);
                    continue;
                }
                if (child.LocalName == "note")
                {
                    var noteBody = child.SelectSingleNode("text:note-body", ns);
                    var note = new Footnote();
                    if (noteBody != null)
                    {
                        // Les runs de la note avec leurs formats (0.50.0), lus
                        // contre le style du paragraphe porteur puis ramenés au
                        // style « Notes de bas de page » du projet.
                        var noteParagraph = new TextParagraph();
                        var firstBlock = true;
                        foreach (XmlNode block in noteBody.ChildNodes)
                        {
                            if (block.LocalName != "p" && block.LocalName != "h") continue;
                            if (!firstBlock) noteParagraph.Runs.Add(new TextRun { IsLineBreak = true });
                            firstBlock = false;
                            ReadInlines(block, ns, noteParagraph, document, style, catalog, images, inheritedSpan);
                        }
                        note.SetRuns(noteParagraph.Runs);
                        if (note.Runs.Count == 0) note.Text = noteBody.InnerText.Trim();
                        note.NormalizeAgainst(StyleSheet.DefaultFootnote(style));
                    }
                    document.Footnotes.Add(note);
                    paragraph.Runs.Add(new TextRun { FootnoteId = note.Id });
                    continue;
                }
                if (child.LocalName == "span")
                {
                    OdtStyle span = null;
                    var name = Attr(child, "style-name", TextUri);
                    if (name != null) catalog.TryGetValue(name, out span);
                    ReadInlines(child, ns, paragraph, document, style, catalog, images, span ?? inheritedSpan);
                    continue;
                }
                if (child.LocalName == "a") // hyperlink: keep the text
                    ReadInlines(child, ns, paragraph, document, style, catalog, images, inheritedSpan);
            }
        }

        private static void AddRun(TextParagraph paragraph, string text,
            ParagraphStyle style, OdtStyle span)
        {
            if (string.IsNullOrEmpty(text)) return;
            var run = new TextRun { Text = text };
            if (span != null)
            {
                if (span.Bold.HasValue && span.Bold.Value != style.Bold) run.Bold = span.Bold;
                if (span.Italic.HasValue && span.Italic.Value != style.Italic) run.Italic = span.Italic;
                if (span.Underline == true) run.Underline = true;
                if (span.Strike == true) run.Strike = true;
                if (span.SmallCaps == true) run.SmallCaps = true; // 0.50.0
                if (span.FontFamily != null && span.FontFamily != style.FontFamily)
                    run.FontFamily = span.FontFamily;
                if (span.FontSize > 0 && Math.Abs(span.FontSize - style.FontSize) > 0.1)
                    run.FontSize = span.FontSize;
                if (span.Color != null && span.Color != (style.Color ?? "")) run.Color = span.Color;
                if (span.Highlight != null) run.Highlight = span.Highlight;
            }
            paragraph.Runs.Add(run);
        }
    }
}
