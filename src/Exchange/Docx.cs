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
    /// <summary>Native .docx reader/writer — plain OOXML over ZipArchive, no
    /// dependency. The pivot was modeled on docx semantics precisely so this
    /// mapping stays direct: named paragraph styles, run overrides, footnotes,
    /// line and page breaks. Declared scope (PLAN §3): styles, character
    /// formatting, footnotes. Tables and fields are out of scope — tables
    /// are flattened to paragraphs on import. IMAGES (23/09/2026) : lues à
    /// l'import quand un projet est fourni (word/media via les relations,
    /// dessins inline ou ancrés, et les vieux w:pict) ; l'export ne les
    /// écrit pas encore.</summary>
    /// <summary>Une section d'un document Word exporté : à partir de ce
    /// paragraphe, cette mise en page (18/11).</summary>
    public class DocxSection
    {
        public int StartParagraph;
        public PageSetup Setup;
    }

    /// <summary>Ce que le gestionnaire d'export ajoute à un export Word.</summary>
    public class DocxExtras
    {
        public List<DocxSection> Sections = new List<DocxSection>();
        public string Title = "", Author = "";
        public bool Comments = true;
        public bool HasCore { get { return !string.IsNullOrEmpty(Title) || !string.IsNullOrEmpty(Author); } }

        /// <summary>Les sections utiles, dans l'ordre : la première part du
        /// paragraphe 0, aucune n'est vide.</summary>
        internal List<DocxSection> Ordered(int paragraphCount)
        {
            var list = new List<DocxSection>();
            foreach (var section in Sections)
                if (section != null && section.Setup != null && section.StartParagraph >= 0 && section.StartParagraph < paragraphCount) list.Add(section);
            list.Sort(delegate(DocxSection a, DocxSection b) { return a.StartParagraph.CompareTo(b.StartParagraph); });
            for (var i = list.Count - 1; i > 0; i--)
                if (list[i].StartParagraph == list[i - 1].StartParagraph) list.RemoveAt(i - 1);
            if (list.Count > 0) list[0] = new DocxSection { StartParagraph = 0, Setup = list[0].Setup };
            return list;
        }
    }

    public static class Docx
    {
        public const string Filter = "Document Word (*.docx)|*.docx";

        // Unit conversions: our sizes are WPF pixels (96 dpi).
        // 1 px = 0.75 pt; w:sz is half-points; spacing/indents are twips (pt*20).
        private static int HalfPoints(double px) { return (int)Math.Round(px * 1.5); }
        private static double PxFromHalfPoints(double halfPoints) { return halfPoints / 1.5; }
        private static int Twips(double px) { return (int)Math.Round(px * 15); }
        private static double PxFromTwips(double twips) { return twips / 15.0; }
        private static int TwipsFromMm(double mm) { return (int)Math.Round(mm * 1440.0 / 25.4); }

        // ------------------------------------------------------- export

        /// <summary>commentsAuthor (b49) : les annotations non résolues
        /// partent en COMMENTAIRES WORD sous ce nom (l'auteur du projet,
        /// sinon l'utilisateur de la machine).</summary>
        /// <summary>project (0.50.0) : le magasin d'images — chaque image posée
        /// part dans word/media avec son ANCRAGE (position dans la zone de
        /// texte, habillage) ; null = les images sont laissées de côté.</summary>
        public static void Export(TextDocument document, StyleSheet styles, string path,
            PageSetup setup = null, string commentsAuthor = null, Project project = null)
        {
            Export(document, styles, path, setup, commentsAuthor, project, null);
        }

        /// <summary>extras (gestionnaire d'export, 18/11) : les SECTIONS (une
        /// mise en page par suite d'écrits), le titre et l'auteur du fichier,
        /// les commentaires à laisser de côté.</summary>
        public static void Export(TextDocument document, StyleSheet styles, string path,
            PageSetup setup, string commentsAuthor, Project project, DocxExtras extras)
        {
            extras = extras ?? new DocxExtras();
            document = TextBlocks.Flatten(document); // les blocs de texte rejoignent le texte (lot D)
            var sections = extras.Ordered(document.Paragraphs.Count);
            if (sections.Count > 0) setup = sections[sections.Count - 1].Setup ?? setup; // la dernière section clôt le corps
            var hasLists = false;
            foreach (var paragraph in document.Paragraphs)
                if (paragraph.ListKind != null) { hasLists = true; break; }
            var hasFooter = setup != null && setup.FooterPageNumbers;
            var footerSetup = hasFooter ? setup : null;
            foreach (var section in sections)
                if (section.Setup.FooterPageNumbers) { hasFooter = true; if (footerSetup == null) footerSetup = section.Setup; }
            var hasSettings = styles != null && styles.Body != null && styles.Body.HyphenationEnabled; // la césure par style (09/10)
            var comments = extras.Comments ? CollectComments(document) : new List<ExportComment>();
            var images = CollectImages(document, project);
            // Les légendes d'image (lot F, 07/12) partent au style « Légendes
            // d'image » : la feuille le reçoit le temps de l'export si elle ne l'a pas.
            if (images.Count > 0 && HasCaptions(document) && styles != null)
            {
                var hasCaption = false;
                foreach (var style in styles.Styles) if (style.Id == StyleSheet.CaptionId) { hasCaption = true; break; }
                if (!hasCaption) { styles = styles.Clone(); styles.EnsureCaptionStyle(); }
            }

            using (var stream = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "[Content_Types].xml",
                    ContentTypes(document.Footnotes.Count > 0, hasLists, hasFooter, hasSettings, comments.Count > 0, images, extras.HasCore));
                WriteEntry(zip, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
                    (extras.HasCore ? "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>" : "") +
                    "</Relationships>");
                if (extras.HasCore) WriteEntry(zip, "docProps/core.xml", CoreXml(extras));
                WriteEntry(zip, "word/_rels/document.xml.rels",
                    DocumentRels(document.Footnotes.Count > 0, hasLists, hasFooter, hasSettings, comments.Count > 0, images));
                WriteEntry(zip, "word/styles.xml", StylesXml(styles, document));
                if (comments.Count > 0)
                    WriteEntry(zip, "word/comments.xml", CommentsXml(comments, commentsAuthor));
                if (document.Footnotes.Count > 0)
                    WriteEntry(zip, "word/footnotes.xml", FootnotesXml(document));
                if (hasLists) WriteEntry(zip, "word/numbering.xml", NumberingXml());
                if (hasFooter) WriteEntry(zip, "word/footer1.xml", FooterXml(footerSetup));
                if (hasSettings) WriteEntry(zip, "word/settings.xml", SettingsXml(styles));
                foreach (var image in images.Values)
                {
                    var entry = zip.CreateEntry("word/media/" + image.FileName, CompressionLevel.NoCompression);
                    using (var mediaStream = entry.Open()) mediaStream.Write(image.Bytes, 0, image.Bytes.Length);
                }
                WriteEntry(zip, "word/document.xml", DocumentXml(document, styles, setup, hasFooter, comments, images, project, sections));
            }
        }

        // ------------------------------------------------------- images (0.50.0)

        /// <summary>Une image du document qui part dans word/media.</summary>
        private sealed class ExportImage
        {
            public string RelId;
            public string FileName;
            public string Extension; // sans le point
            public byte[] Bytes;
            public int Number;
        }

        /// <summary>Les images citées par un run et présentes dans le magasin,
        /// dans l'ordre du texte, une entrée par image (id → media).</summary>
        private static Dictionary<string, ExportImage> CollectImages(TextDocument document, Project project)
        {
            var images = new Dictionary<string, ExportImage>();
            if (project == null) return images;
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                {
                    if (run.ImageId == null || images.ContainsKey(run.ImageId)) continue;
                    var stored = project.FindImage(run.ImageId);
                    if (stored == null || stored.Bytes == null || stored.Bytes.Length == 0) continue;
                    var extension = (stored.Extension ?? ".png").TrimStart('.').ToLowerInvariant();
                    if (extension == "jpg") extension = "jpeg";
                    var bytes = stored.Bytes;
                    // Word ne lit ni le SVG ni le WebP : ils partent en PNG (A5 bis, 06/12).
                    if (extension == "svg" || extension == "webp")
                    {
                        byte[] png = null;
                        try { png = Platform.Images.ToPng(bytes); } catch (Exception) { png = null; }
                        if (png != null) { bytes = png; extension = "png"; } // sans décodeur (essais), le fichier part tel quel
                    }
                    var number = images.Count + 1;
                    images[run.ImageId] = new ExportImage
                    {
                        RelId = "rIdImg" + number,
                        FileName = "image" + number + "." + extension,
                        Extension = extension,
                        Bytes = bytes,
                        Number = number
                    };
                }
            return images;
        }

        private static string ImageContentType(string extension)
        {
            switch (extension)
            {
                case "jpeg": return "image/jpeg";
                case "gif": return "image/gif";
                case "bmp": return "image/bmp";
                case "tif": case "tiff": return "image/tiff";
                default: return "image/png";
            }
        }

        private const double EmuPerPx = 9525;
        private const string WP = "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\"";

        /// <summary>Le dessin Word d'un run image : un wp:anchor positionné
        /// dans la ZONE DE TEXTE (relativeFrom="margin") aux offsets du
        /// placement — ou, image attachée à sa ligne, sous la ligne de
        /// l'ancre (relativeFrom="line") ; centrée quand X est nul ; habillage
        /// wrapTopAndBottom (texte au-dessus et en dessous) ou wrapSquare des
        /// deux côtés (texte de part et d'autre). La taille = celle du
        /// placement, sinon les pixels de l'image réduits à la colonne.</summary>
        private static string DrawingXml(TextRun run, ExportImage image, PageSetup setup, Project project)
        {
            var layout = run.Image ?? new ImageLayout();
            double width, height;
            ExportSize(run, project, setup, out width, out height);
            var cx = (long)Math.Round(Math.Max(1, width) * EmuPerPx);
            var cy = (long)Math.Round(Math.Max(1, height) * EmuPerPx);
            var usual = Print.CompositionEngine.ImageGap;
            var gap = (long)Math.Round(usual * EmuPerPx);
            var name = Esc(string.IsNullOrEmpty(layout.Name) ? image.FileName : layout.Name);
            // LE CADRE (lot F, 07/12) : Word garde l'image d'origine et reçoit les
            // réglages — rognage, rotation, miroirs, bordure, coins, ombre,
            // opacité, retouches — qu'on peut y reprendre, et que l'import relit.
            var frame = ImageExport.FrameOf(run, project, width, height);
            var framed = frame.Framed;
            // Ce qui déborde du rectangle posé : l'emprise du cadre tourné, l'ombre.
            double extraX = 0, extraY = 0, extraBottom = 0;
            if (framed)
            {
                extraX = Math.Max(0, (frame.Bounds.Width - width) / 2);
                extraY = Math.Max(0, (frame.Bounds.Height - height) / 2);
                if (frame.Shadow >= 0.001) { extraX += ImageFrame.ShadowBlur; extraY += ImageFrame.ShadowBlur; extraBottom = ImageFrame.ShadowOffsetY; }
            }
            var effect = "<wp:effectExtent l=\"" + Emu(extraX) + "\" t=\"" + Emu(extraY) + "\" r=\"" + Emu(extraX) + "\" b=\"" + Emu(extraY + extraBottom) + "\"/>";
            var docPr = "<wp:docPr id=\"" + image.Number + "\" name=\"" + name + "\""
                // Le texte alternatif (lot B, 05/12) : « descr », ce que Word lit aux lecteurs d'écran.
                + (string.IsNullOrEmpty(layout.Alt) ? "" : " descr=\"" + Esc(layout.Alt) + "\"") + "/>";
            var sb = new StringBuilder();
            if (layout.IsInline)
            {
                // « Dans la ligne » : un caractère de sa ligne — le wp:inline de Word.
                sb.Append("<w:r><w:drawing><wp:inline distT=\"0\" distB=\"0\" distL=\"0\" distR=\"0\">")
                  .Append("<wp:extent cx=\"").Append(cx).Append("\" cy=\"").Append(cy).Append("\"/>")
                  .Append(effect).Append(docPr).Append("<wp:cNvGraphicFramePr/>")
                  .Append(GraphicXml(image, name, frame, cx, cy, width, height))
                  .Append("</wp:inline></w:drawing></w:r>");
                return sb.ToString();
            }
            sb.Append("<w:r><w:drawing><wp:anchor distT=\"").Append(Emu(layout.GapOf(1, usual))).Append("\" distB=\"").Append(Emu(layout.GapOf(3, usual)))
              .Append("\" distL=\"").Append(Emu(layout.GapOf(0, usual))).Append("\" distR=\"").Append(Emu(layout.GapOf(2, usual)))
              .Append("\" simplePos=\"0\" relativeHeight=\"").Append(251658240 + image.Number)
              .Append("\" behindDoc=\"").Append(layout.IsThrough && !layout.IsFront ? "1" : "0")
              .Append("\" locked=\"").Append(layout.IsLocked ? "1" : "0").Append("\" layoutInCell=\"1\" allowOverlap=\"1\">")
              .Append("<wp:simplePos x=\"0\" y=\"0\"/>");
            // L'ancrage en miroir (lot C) : « outside » / « inside » de Word suivent la page, comme ici.
            var pinH = layout.ActivePinH;
            if (pinH == ImageLayout.PinOuter)
                sb.Append("<wp:positionH relativeFrom=\"margin\"><wp:align>outside</wp:align></wp:positionH>");
            else if (pinH == ImageLayout.PinInner)
                sb.Append("<wp:positionH relativeFrom=\"margin\"><wp:align>inside</wp:align></wp:positionH>");
            else if (pinH == ImageLayout.PinMargin)
                sb.Append("<wp:positionH relativeFrom=\"outsideMargin\"><wp:align>center</wp:align></wp:positionH>");
            else if (layout.X.HasValue)
                sb.Append("<wp:positionH relativeFrom=\"margin\"><wp:posOffset>")
                  .Append((long)Math.Round(layout.X.Value * EmuPerPx)).Append("</wp:posOffset></wp:positionH>");
            else
                sb.Append("<wp:positionH relativeFrom=\"margin\"><wp:align>center</wp:align></wp:positionH>");
            var pinV = layout.ActivePinV;
            if (pinV == ImageLayout.PinTop || pinV == ImageLayout.PinBottom)
                sb.Append("<wp:positionV relativeFrom=\"margin\"><wp:align>").Append(pinV == ImageLayout.PinTop ? "top" : "bottom").Append("</wp:align></wp:positionV>");
            else if (layout.Y.HasValue)
                sb.Append("<wp:positionV relativeFrom=\"margin\"><wp:posOffset>")
                  .Append((long)Math.Round(layout.Y.Value * EmuPerPx)).Append("</wp:posOffset></wp:positionV>");
            else
                sb.Append("<wp:positionV relativeFrom=\"line\"><wp:posOffset>").Append(gap).Append("</wp:posOffset></wp:positionV>");
            sb.Append("<wp:extent cx=\"").Append(cx).Append("\" cy=\"").Append(cy).Append("\"/>")
              .Append(effect)
              .Append(layout.IsThrough ? "<wp:wrapNone/>" : layout.IsWrap ? "<wp:wrapSquare wrapText=\"bothSides\"/>" : "<wp:wrapTopAndBottom/>")
              .Append(docPr)
              .Append("<wp:cNvGraphicFramePr/>")
              .Append(GraphicXml(image, name, frame, cx, cy, width, height))
              .Append("</wp:anchor></w:drawing></w:r>");
            return sb.ToString();
        }

        private static long Emu(double px) { return (long)Math.Round(px * EmuPerPx); }

        /// <summary>Les millièmes de pour cent de DrawingML (100 000 = 100 %).</summary>
        private static long Per100k(double fraction) { return (long)Math.Round(fraction * 100000); }

        /// <summary>Ce que Word appelle 100 % de contraste, rapporté au nôtre :
        /// notre curseur va d'une pente d'un tiers à une pente de 3, soit ± 2/3 chez Word.</summary>
        private const double WordContrastReach = 2.0 / 3.0;

        /// <summary>L'image elle-même (a:graphic) : le fichier, et — pour un
        /// cadre — ce qu'on en montre (a:srcRect), comment (retouches,
        /// opacité : dans a:blip) et sous quelle forme (rotation, miroirs,
        /// coins, bordure, ombre : dans pic:spPr).</summary>
        private static string GraphicXml(ExportImage image, string name, ImageFrame frame, long cx, long cy, double width, double height)
        {
            var sb = new StringBuilder();
            sb.Append("<a:graphic xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">")
              .Append("<a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\">")
              .Append("<pic:pic xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\">")
              .Append("<pic:nvPicPr><pic:cNvPr id=\"0\" name=\"").Append(name).Append("\"/><pic:cNvPicPr/></pic:nvPicPr>")
              .Append("<pic:blipFill><a:blip r:embed=\"").Append(image.RelId).Append("\"");
            var blip = new StringBuilder();
            if (frame.Framed)
            {
                if (frame.Opacity <= 0.999) blip.Append("<a:alphaModFix amt=\"").Append(Per100k(frame.Opacity)).Append("\"/>");
                if (frame.Retouch != null)
                {
                    if (frame.Retouch.Gray) blip.Append("<a:grayscl/>");
                    var bright = ImageRetouch.Clamp(frame.Retouch.Brightness) / ImageRetouch.Limit * ImageRetouch.BrightnessReach;
                    var contrast = ImageRetouch.Clamp(frame.Retouch.Contrast) / ImageRetouch.Limit * WordContrastReach;
                    if (Math.Abs(bright) >= 0.0005 || Math.Abs(contrast) >= 0.0005)
                    {
                        blip.Append("<a:lum");
                        if (Math.Abs(bright) >= 0.0005) blip.Append(" bright=\"").Append(Per100k(bright)).Append("\"");
                        if (Math.Abs(contrast) >= 0.0005) blip.Append(" contrast=\"").Append(Per100k(contrast)).Append("\"");
                        blip.Append("/>");
                    }
                }
            }
            if (blip.Length > 0) sb.Append(">").Append(blip).Append("</a:blip>");
            else sb.Append("/>");
            // Le rognage : ce que le cadre cache de chaque bord de l'image, en
            // parts de l'image (négatif = l'image flotte dans son cadre). Les
            // miroirs retournent la forme entière : les bords s'échangent.
            if (frame.Framed && frame.Content.Width > 0 && frame.Content.Height > 0)
            {
                var left = (frame.Frame.X - frame.Content.X) / frame.Content.Width;
                var right = (frame.Content.Right - frame.Frame.Right) / frame.Content.Width;
                var top = (frame.Frame.Y - frame.Content.Y) / frame.Content.Height;
                var bottom = (frame.Content.Bottom - frame.Frame.Bottom) / frame.Content.Height;
                if (frame.FlipH) { var swap = left; left = right; right = swap; }
                if (frame.FlipV) { var swap = top; top = bottom; bottom = swap; }
                if (Math.Abs(left) >= 0.00001 || Math.Abs(right) >= 0.00001 || Math.Abs(top) >= 0.00001 || Math.Abs(bottom) >= 0.00001)
                    sb.Append("<a:srcRect l=\"").Append(Per100k(left)).Append("\" t=\"").Append(Per100k(top))
                      .Append("\" r=\"").Append(Per100k(right)).Append("\" b=\"").Append(Per100k(bottom)).Append("\"/>");
            }
            sb.Append("<a:stretch><a:fillRect/></a:stretch></pic:blipFill>")
              .Append("<pic:spPr><a:xfrm");
            if (frame.Framed)
            {
                if (Math.Abs(frame.Rotation) >= 0.01)
                    sb.Append(" rot=\"").Append((long)Math.Round((frame.Rotation < 0 ? frame.Rotation + 360 : frame.Rotation) * 60000)).Append("\"");
                if (frame.FlipH) sb.Append(" flipH=\"1\"");
                if (frame.FlipV) sb.Append(" flipV=\"1\"");
            }
            sb.Append("><a:off x=\"0\" y=\"0\"/><a:ext cx=\"").Append(cx).Append("\" cy=\"").Append(cy).Append("\"/></a:xfrm>");
            if (frame.Framed && frame.Corner >= 0.01)
                sb.Append("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val ")
                  .Append(Math.Min(50000, Per100k(frame.Corner / Math.Max(1, Math.Min(width, height))))).Append("\"/></a:avLst></a:prstGeom>");
            else
                sb.Append("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>");
            if (frame.Framed && frame.BorderWidth >= 0.01)
                sb.Append("<a:ln w=\"").Append(Emu(frame.BorderWidth)).Append("\"><a:solidFill><a:srgbClr val=\"")
                  .Append(ImageExport.Hex(frame.BorderColor)).Append("\"/></a:solidFill></a:ln>");
            if (frame.Framed && frame.Shadow >= 0.001)
                sb.Append("<a:effectLst><a:outerShdw blurRad=\"").Append(Emu(ImageFrame.ShadowBlur)).Append("\" dist=\"").Append(Emu(ImageFrame.ShadowOffsetY))
                  .Append("\" dir=\"5400000\" algn=\"t\" rotWithShape=\"0\"><a:srgbClr val=\"000000\"><a:alpha val=\"")
                  .Append(Per100k(frame.Shadow * ImageFrame.ShadowDarkness)).Append("\"/></a:srgbClr></a:outerShdw></a:effectLst>");
            sb.Append("</pic:spPr></pic:pic></a:graphicData></a:graphic>");
            return sb.ToString();
        }

        /// <summary>La taille exportée d'une image : celle du placement, sinon
        /// ses pixels (à 96 dpi) réduits à la largeur de la colonne.</summary>
        private static void ExportSize(TextRun run, Project project, PageSetup setup, out double width, out double height)
        {
            var layout = run.Image ?? new ImageLayout();
            width = layout.Width;
            height = layout.Height;
            if (width > 0 && height > 0) return;
            var stored = project == null ? null : project.FindImage(run.ImageId);
            var ratio = 2.0 / 3.0;
            var pixels = 0;
            var pixelHeight = 0;
            var readable = stored != null && stored.Bytes != null
                && Platform.Images.TryGetSize(stored.Bytes, out pixels, out pixelHeight);
            if (!readable) { pixels = 0; pixelHeight = 0; }
            if (readable && pixels > 0) ratio = (double)pixelHeight / pixels;
            if (width <= 0) width = pixels > 0 ? pixels : 120;
            if (height <= 0) height = width * ratio;
            var column = (setup ?? new PageSetup()).ContentWidthPx;
            ImageLayout.FitInside(ref width, ref height, column, 0);
        }

        // ------------------------------------------------------- commentaires (b49)

        /// <summary>Une annotation qui part en commentaire : son numéro Word
        /// et le premier/dernier run qu'elle couvre.</summary>
        private sealed class ExportComment
        {
            public int Number;
            public Annotation Annotation;
            public int FirstParagraph = -1, FirstRun, LastParagraph = -1, LastRun;
        }

        /// <summary>Les annotations NON RÉSOLUES portées par au moins un run,
        /// dans l'ordre du texte.</summary>
        private static List<ExportComment> CollectComments(TextDocument document)
        {
            var list = new List<ExportComment>();
            var byId = new Dictionary<string, ExportComment>();
            for (var p = 0; p < document.Paragraphs.Count; p++)
                for (var r = 0; r < document.Paragraphs[p].Runs.Count; r++)
                {
                    var run = document.Paragraphs[p].Runs[r];
                    if (run.AnnotationId == null) continue;
                    ExportComment comment;
                    if (!byId.TryGetValue(run.AnnotationId, out comment))
                    {
                        var annotation = document.FindAnnotation(run.AnnotationId);
                        if (annotation == null || annotation.Resolved) continue;
                        comment = new ExportComment
                        {
                            Number = list.Count,
                            Annotation = annotation,
                            FirstParagraph = p,
                            FirstRun = r
                        };
                        byId[run.AnnotationId] = comment;
                        list.Add(comment);
                    }
                    comment.LastParagraph = p;
                    comment.LastRun = r;
                }
            return list;
        }

        private static string CommentsXml(List<ExportComment> comments, string author)
        {
            author = (author ?? "").Trim();
            if (author.Length == 0)
            {
                try { author = Environment.UserName; } catch { }
                if (string.IsNullOrEmpty(author)) author = "Marabook";
            }
            var initials = new StringBuilder();
            foreach (var word in author.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries))
                if (initials.Length < 3) initials.Append(char.ToUpperInvariant(word[0]));
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<w:comments ").Append(W).Append(">");
            foreach (var comment in comments)
            {
                sb.Append("<w:comment w:id=\"").Append(comment.Number)
                  .Append("\" w:author=\"").Append(Esc(author))
                  .Append("\" w:date=\"").Append(CommentMerge.ToIsoDate(comment.Annotation.Created))
                  .Append("\" w:initials=\"").Append(Esc(initials.ToString())).Append("\">");
                var lines = (comment.Annotation.Text ?? "").Replace("\r\n", "\n").Split('\n');
                foreach (var line in lines)
                    sb.Append("<w:p><w:r><w:t xml:space=\"preserve\">").Append(Esc(line)).Append("</w:t></w:r></w:p>");
                sb.Append("</w:comment>");
            }
            sb.Append("</w:comments>");
            return sb.ToString();
        }

        /// <summary>Un run du corps : saut de ligne, appel de note, ou texte
        /// avec ses propriétés ; les images sortent du périmètre docx.</summary>
        private static string RunXml(TextRun run, Dictionary<string, int> noteIds,
            Dictionary<string, ExportImage> images = null, PageSetup setup = null, Project project = null)
        {
            if (run.IsLineBreak) return "<w:r><w:br/></w:r>";
            if (run.ImageId != null)
            {
                // Une image posée (0.50.0) : son dessin ancré ; sans magasin, rien.
                ExportImage image;
                return images != null && images.TryGetValue(run.ImageId, out image)
                    ? DrawingXml(run, image, setup, project) : "";
            }
            if (run.FootnoteId != null)
            {
                int id;
                return noteIds.TryGetValue(run.FootnoteId, out id)
                    ? "<w:r><w:rPr><w:vertAlign w:val=\"superscript\"/></w:rPr>"
                        + "<w:footnoteReference w:id=\"" + id + "\"/></w:r>"
                    : "";
            }
            var sb = new StringBuilder("<w:r>");
            var props = RunProps(run);
            if (props.Length > 0) sb.Append("<w:rPr>").Append(props).Append("</w:rPr>");
            // Une tabulation est un élément à part (28/12) : la table des matières en porte une par ligne.
            var cells = (run.Text ?? "").Split('\t');
            for (var cell = 0; cell < cells.Length; cell++)
            {
                if (cell > 0) sb.Append("<w:tab/>");
                if (cells[cell].Length > 0 || cells.Length == 1)
                    sb.Append("<w:t xml:space=\"preserve\">").Append(Esc(cells[cell])).Append("</w:t>");
            }
            sb.Append("</w:r>");
            return sb.ToString();
        }

        private static void WriteEntry(ZipArchive zip, string name, string content)
        {
            var entry = zip.CreateEntry(name);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                writer.Write(content);
        }

        /// <summary>Document-level hyphenation, tuned by the body style's
        /// Césure tab (Word has no per-style hyphenation zone).</summary>
        private static string SettingsXml(StyleSheet styles)
        {
            var body = styles.Body;
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<w:settings ").Append(W).Append(">")
              .Append("<w:autoHyphenation/>")
              .Append("<w:consecutiveHyphenLimit w:val=\"")
              .Append(Math.Max(0, body.HyphenConsecutiveLimit)).Append("\"/>")
              .Append("<w:doNotHyphenateCaps/>")
              .Append("</w:settings>");
            return sb.ToString();
        }

        private static string ContentTypes(bool footnotes, bool lists, bool footer, bool settings, bool comments = false,
            Dictionary<string, ExportImage> images = null, bool core = false)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">")
              .Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>")
              .Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            if (images != null)
            {
                var extensions = new List<string>();
                foreach (var image in images.Values)
                    if (!extensions.Contains(image.Extension)) extensions.Add(image.Extension);
                foreach (var extension in extensions)
                    sb.Append("<Default Extension=\"").Append(extension).Append("\" ContentType=\"").Append(ImageContentType(extension)).Append("\"/>");
            }
            sb
              .Append("<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>")
              .Append("<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>");
            if (footnotes)
                sb.Append("<Override PartName=\"/word/footnotes.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.footnotes+xml\"/>");
            if (lists)
                sb.Append("<Override PartName=\"/word/numbering.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.numbering+xml\"/>");
            if (footer)
                sb.Append("<Override PartName=\"/word/footer1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml\"/>");
            if (settings)
                sb.Append("<Override PartName=\"/word/settings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml\"/>");
            if (comments)
                sb.Append("<Override PartName=\"/word/comments.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.comments+xml\"/>");
            if (core)
                sb.Append("<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        private static string DocumentRels(bool footnotes, bool lists, bool footer, bool settings, bool comments = false,
            Dictionary<string, ExportImage> images = null)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">")
              .Append("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            if (footnotes)
                sb.Append("<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/footnotes\" Target=\"footnotes.xml\"/>");
            if (lists)
                sb.Append("<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering\" Target=\"numbering.xml\"/>");
            if (footer)
                sb.Append("<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer\" Target=\"footer1.xml\"/>");
            if (settings)
                sb.Append("<Relationship Id=\"rId5\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/settings\" Target=\"settings.xml\"/>");
            if (comments)
                sb.Append("<Relationship Id=\"rId6\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/comments\" Target=\"comments.xml\"/>");
            if (images != null)
                foreach (var image in images.Values)
                    sb.Append("<Relationship Id=\"").Append(image.RelId)
                      .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"media/")
                      .Append(image.FileName).Append("\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private const string W = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";
        private const string R = "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

        /// <summary>Two fixed numbering definitions: numId 1 = bullets,
        /// numId 2 = decimal. Level 0 only — the pivot has flat lists.</summary>
        private static string NumberingXml()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<w:numbering ").Append(W).Append(">")
              .Append(AbstractNum(0, true))
              .Append(AbstractNum(1, false))
              .Append("<w:num w:numId=\"1\"><w:abstractNumId w:val=\"0\"/></w:num>")
              .Append("<w:num w:numId=\"2\"><w:abstractNumId w:val=\"1\"/></w:num>")
              .Append("</w:numbering>");
            return sb.ToString();
        }

        /// <summary>Les neuf niveaux d'une liste (15/10) : puces • ◦ ▪ ou
        /// numéros 1. a. i., en boucle, chaque niveau 360 twips plus à
        /// droite — ce que Word attend derrière un ilvl.</summary>
        private static string AbstractNum(int id, bool bullets)
        {
            var sb = new StringBuilder();
            sb.Append("<w:abstractNum w:abstractNumId=\"").Append(id).Append("\">");
            for (var level = 0; level <= TextParagraph.MaxListLevel; level++)
            {
                sb.Append("<w:lvl w:ilvl=\"").Append(level).Append("\"><w:start w:val=\"1\"/>");
                if (bullets)
                {
                    var glyph = level % 3 == 1 ? "◦" : level % 3 == 2 ? "▪" : "•";
                    sb.Append("<w:numFmt w:val=\"bullet\"/><w:lvlText w:val=\"").Append(glyph).Append("\"/>");
                }
                else
                {
                    var format = level % 3 == 1 ? "lowerLetter" : level % 3 == 2 ? "lowerRoman" : "decimal";
                    sb.Append("<w:numFmt w:val=\"").Append(format).Append("\"/><w:lvlText w:val=\"%").Append(level + 1).Append(".\"/>");
                }
                sb.Append("<w:lvlJc w:val=\"left\"/><w:pPr><w:ind w:left=\"").Append(720 + 360 * level)
                  .Append("\" w:hanging=\"360\"/></w:pPr></w:lvl>");
            }
            sb.Append("</w:abstractNum>");
            return sb.ToString();
        }

        /// <summary>Centered page number, footer font per the page setup
        /// (defaults: Times New Roman 10).</summary>
        private static string FooterXml(PageSetup setup)
        {
            var font = Esc(setup.FooterFont ?? "Times New Roman");
            var halfPoints = (int)Math.Round(setup.FooterSizePt * 2);
            var runProps = "<w:rPr><w:rFonts w:ascii=\"" + font + "\" w:hAnsi=\"" + font + "\"/>"
                + "<w:sz w:val=\"" + halfPoints + "\"/></w:rPr>";
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<w:ftr ").Append(W).Append(">")
              .Append("<w:p><w:pPr><w:jc w:val=\"center\"/></w:pPr>")
              .Append("<w:r>").Append(runProps).Append("<w:fldChar w:fldCharType=\"begin\"/></w:r>")
              .Append("<w:r>").Append(runProps).Append("<w:instrText xml:space=\"preserve\"> PAGE </w:instrText></w:r>")
              .Append("<w:r>").Append(runProps).Append("<w:fldChar w:fldCharType=\"separate\"/></w:r>")
              .Append("<w:r>").Append(runProps).Append("<w:t>1</w:t></w:r>")
              .Append("<w:r>").Append(runProps).Append("<w:fldChar w:fldCharType=\"end\"/></w:r>")
              .Append("</w:p></w:ftr>");
            return sb.ToString();
        }

        /// <summary>Le nom Word de chaque style écrit (18/11). Word FUSIONNE deux
        /// styles de même nom — un « Titre 1 » global et le « Titre 1 » d'un
        /// livre, ou celui qu'un import a ajouté — et l'un des deux y perd sa
        /// police : les styles employés par le document gardent leur nom (le
        /// second du nom prend un rang), un style inemployé de même nom n'est
        /// pas écrit.</summary>
        internal static Dictionary<string, string> StyleNames(StyleSheet styles, TextDocument document)
        {
            var used = new HashSet<string>();
            used.Add(styles.Body.Id);
            if (document != null)
            {
                foreach (var paragraph in document.Paragraphs) used.Add(styles.Find(paragraph.StyleId).Id);
                if (document.Footnotes.Count > 0) used.Add(StyleSheet.FootnoteId);
                if (HasCaptions(document)) used.Add(StyleSheet.CaptionId); // les légendes d'image (lot F)
            }
            var names = new Dictionary<string, string>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var style in styles.Styles)
            {
                if (!used.Contains(style.Id) || names.ContainsKey(style.Id)) continue;
                var name = string.IsNullOrEmpty(style.Name) ? "Style" : style.Name;
                var unique = name;
                for (var n = 2; taken.Contains(unique); n++) unique = name + " (" + n + ")";
                taken.Add(unique);
                names[style.Id] = unique;
            }
            foreach (var style in styles.Styles)
            {
                if (names.ContainsKey(style.Id)) continue;
                var name = string.IsNullOrEmpty(style.Name) ? "Style" : style.Name;
                if (taken.Contains(name)) continue;
                taken.Add(name);
                names[style.Id] = name;
            }
            return names;
        }

        /// <summary>Le NIVEAU DE TITRE d'un style (25/12/2026) : 1 à 9, 0 si ce n'est pas un
        /// titre. Les titres de la maison (« title1 », « title2 »…), les styles de niveau de
        /// l'export (ceux que l'export Markdown écrit en « # » et « ## »), puis tout style nommé
        /// « Titre n » — ou « heading n », resté d'un import d'avant.</summary>
        internal static int HeadingLevel(ParagraphStyle style)
        {
            if (style == null || style.IsSeparator) return 0;
            var id = style.Id ?? "";
            int level;
            if (id.StartsWith("title", StringComparison.Ordinal)
                && int.TryParse(id.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out level))
                return level >= 1 && level <= 9 ? level : 0;
            if (id == ExportLevels.StyleSubfolder || id == ExportFlow.StyleSheetTitle) return 2;
            if (ExportLevels.IsLevelStyle(id) || id == ExportFlow.StyleSection) return 1;
            return NamedHeadingLevel(style.Name);
        }

        /// <summary>« Titre 3 », « Titre3 », « heading 3 », « Heading3 » → 3 ; sinon 0.</summary>
        internal static int NamedHeadingLevel(string name)
        {
            name = (name ?? "").Trim();
            foreach (var prefix in new[] { "titre", "heading" })
            {
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var rest = name.Substring(prefix.Length).Trim();
                int level;
                if (rest.Length == 1 && int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out level) && level >= 1)
                    return level;
            }
            return 0;
        }

        /// <summary>LES TITRES NATIFS DE WORD (25/12/2026). Word ne tient un paragraphe pour un
        /// titre — volet de navigation, sommaire, « Titre 1 » du ruban — que si son style porte
        /// le nom natif « heading n » (le même dans toutes les langues ; l'identifiant, lui,
        /// est libre) ; nos « Titre 1 » partaient sous leur nom français, donc en styles
        /// quelconques. Un seul style par niveau peut porter ce nom : celui de la maison
        /// (« title n ») d'abord, sinon le premier écrit. Les autres gardent leur nom et
        /// reçoivent quand même le niveau de plan (w:outlineLvl), que Word suit aussi.
        /// Rend : identifiant du style → nom natif.</summary>
        private static Dictionary<string, string> NativeHeadings(StyleSheet styles, Dictionary<string, string> names)
        {
            var byLevel = new Dictionary<int, ParagraphStyle>();
            foreach (var style in styles.Styles)
            {
                if (!names.ContainsKey(style.Id)) continue;
                var level = HeadingLevel(style);
                if (level == 0) continue;
                ParagraphStyle holder;
                if (!byLevel.TryGetValue(level, out holder) || (style.Id == "title" + level && holder.Id != style.Id))
                    byLevel[level] = style;
            }
            var native = new Dictionary<string, string>();
            foreach (var pair in byLevel) native[pair.Value.Id] = "heading " + pair.Key;
            // La citation de la maison part sous le nom natif « Quote » : Word et LibreOffice
            // (qui en fait son « Quotations ») la reconnaissent, comme les titres.
            if (names.ContainsKey("quote")) native["quote"] = "Quote";
            return native;
        }

        private static string StylesXml(StyleSheet styles, TextDocument document = null)
        {
            var body = styles.Body;
            var names = StyleNames(styles, document);
            var native = NativeHeadings(styles, names);
            // Un style resté nommé « heading 1 » (import d'avant le 25/12) à côté du titre qui
            // prend ce nom natif : Word fusionnerait les deux (voir StyleNames). Il prend un rang.
            var nativeNames = new HashSet<string>(native.Values, StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<w:styles ").Append(W).Append(">")
              .Append("<w:docDefaults><w:rPrDefault><w:rPr>")
              .Append("<w:rFonts w:ascii=\"").Append(Esc(body.FontFamily))
              .Append("\" w:hAnsi=\"").Append(Esc(body.FontFamily)).Append("\"/>")
              .Append("<w:sz w:val=\"").Append(HalfPoints(body.FontSize)).Append("\"/>")
              .Append("</w:rPr></w:rPrDefault></w:docDefaults>");
            foreach (var style in styles.Styles)
            {
                string styleName;
                if (!names.TryGetValue(style.Id, out styleName)) continue; // un homonyme inemployé
                string nativeName;
                if (native.TryGetValue(style.Id, out nativeName)) styleName = nativeName;
                else if (nativeNames.Contains(styleName))
                {
                    var taken = new HashSet<string>(names.Values, StringComparer.OrdinalIgnoreCase);
                    var rank = 2;
                    while (taken.Contains(styleName + " (" + rank + ")")) rank++;
                    styleName = styleName + " (" + rank + ")";
                }
                var headingLevel = HeadingLevel(style);
                sb.Append("<w:style w:type=\"paragraph\" w:styleId=\"").Append(Esc(style.Id)).Append("\">")
                  .Append("<w:name w:val=\"").Append(Esc(styleName)).Append("\"/>")
                  .Append("<w:pPr>");
                if (style.SpaceBefore > 0 || style.SpaceAfter > 0 || style.LineHeight > 1)
                {
                    sb.Append("<w:spacing w:before=\"").Append(Twips(style.SpaceBefore))
                      .Append("\" w:after=\"").Append(Twips(style.SpaceAfter)).Append("\"");
                    if (style.LineHeight > 1)
                        sb.Append(" w:line=\"").Append(Twips(style.LineHeight))
                          .Append("\" w:lineRule=\"atLeast\"");
                    sb.Append("/>");
                }
                if (style.FirstLineIndent > 0 || style.LeftIndent > 0 || style.RightIndent > 0)
                    sb.Append("<w:ind w:left=\"").Append(Twips(style.LeftIndent))
                      .Append("\" w:right=\"").Append(Twips(style.RightIndent))
                      .Append("\" w:firstLine=\"").Append(Twips(style.FirstLineIndent)).Append("\"/>");
                if (!style.HyphenationEnabled)
                    sb.Append("<w:suppressAutoHyphens/>");
                if (style.KeepLinesTogether) sb.Append("<w:keepLines/>");
                if (style.KeepNextLines > 0) sb.Append("<w:keepNext/>");
                sb.Append("<w:jc w:val=\"").Append(Jc(style.Align)).Append("\"/>");
                if (headingLevel > 0) sb.Append("<w:outlineLvl w:val=\"").Append(headingLevel - 1).Append("\"/>"); // le niveau de plan (25/12)
                sb.Append("</w:pPr><w:rPr>")
                  .Append("<w:rFonts w:ascii=\"").Append(Esc(style.FontFamily))
                  .Append("\" w:hAnsi=\"").Append(Esc(style.FontFamily)).Append("\"/>");
                if (style.EffectiveWeight() >= 600) sb.Append("<w:b/>"); // la variante de police (01/10) : demi-gras et plus = gras Word
                if (style.Italic) sb.Append("<w:i/>");
                if (style.Color != null)
                    sb.Append("<w:color w:val=\"").Append(HexVal(style.Color)).Append("\"/>");
                sb.Append("<w:sz w:val=\"").Append(HalfPoints(style.FontSize)).Append("\"/>")
                  .Append("</w:rPr></w:style>");
            }
            sb.Append("</w:styles>");
            return sb.ToString();
        }

        private static string FootnotesXml(TextDocument document)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<w:footnotes ").Append(W).Append(">")
              .Append("<w:footnote w:type=\"separator\" w:id=\"0\"><w:p><w:r><w:separator/></w:r></w:p></w:footnote>")
              .Append("<w:footnote w:type=\"continuationSeparator\" w:id=\"1\"><w:p><w:r><w:continuationSeparator/></w:r></w:p></w:footnote>");
            var none = new Dictionary<string, int>(); // pas d'appel de note dans une note
            for (var i = 0; i < document.Footnotes.Count; i++)
            {
                // Le paragraphe porte le style « footnote » de la feuille
                // (0.50.0, écrit dans styles.xml avec les autres) et ses runs
                // gardent leurs formats.
                sb.Append("<w:footnote w:id=\"").Append(i + 2).Append("\"><w:p>")
                  .Append("<w:pPr><w:pStyle w:val=\"").Append(Esc(StyleSheet.FootnoteId)).Append("\"/></w:pPr><w:r>")
                  .Append("<w:rPr><w:vertAlign w:val=\"superscript\"/></w:rPr><w:footnoteRef/></w:r>")
                  .Append("<w:r><w:t xml:space=\"preserve\"> </w:t></w:r>");
                foreach (var run in document.Footnotes[i].Runs) sb.Append(RunXml(run, none));
                sb.Append("</w:p></w:footnote>");
            }
            sb.Append("</w:footnotes>");
            return sb.ToString();
        }

        private static string DocumentXml(TextDocument document, StyleSheet styles,
            PageSetup setup, bool footer, List<ExportComment> comments,
            Dictionary<string, ExportImage> images = null, Project project = null, List<DocxSection> sections = null)
        {
            // La fin d'une section (18/11) : ses propriétés voyagent dans le
            // DERNIER paragraphe qu'elle couvre ; la dernière clôt le corps.
            var sectionEnds = new Dictionary<int, PageSetup>();
            if (sections != null)
                for (var s = 0; s + 1 < sections.Count; s++)
                    sectionEnds[sections[s + 1].StartParagraph - 1] = sections[s].Setup;

            // Footnote id by note id (docx numbers them 2+).
            var noteIds = new Dictionary<string, int>();
            for (var i = 0; i < document.Footnotes.Count; i++)
                noteIds[document.Footnotes[i].Id] = i + 2;

            var figures = ImageExport.Figures(document);
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<w:document ").Append(W).Append(" ").Append(R).Append(" ").Append(WP).Append("><w:body>");
            for (var pIndex = 0; pIndex < document.Paragraphs.Count; pIndex++)
            {
                var paragraph = document.Paragraphs[pIndex];
                var isRule = false;
                foreach (var probe in paragraph.Runs) if (probe.IsRule) { isRule = true; break; }

                var style = styles.Find(paragraph.StyleId);
                sb.Append("<w:p><w:pPr><w:pStyle w:val=\"").Append(Esc(style.Id)).Append("\"/>");
                if (paragraph.ListKind != null)
                    sb.Append("<w:numPr><w:ilvl w:val=\"").Append(Math.Max(0, Math.Min(TextParagraph.MaxListLevel, paragraph.ListLevel))).Append("\"/><w:numId w:val=\"")
                      .Append(paragraph.ListKind == "number" ? 2 : 1).Append("\"/></w:numPr>");
                if (isRule)
                    sb.Append("<w:pBdr><w:bottom w:val=\"single\" w:sz=\"6\" w:space=\"1\" w:color=\"auto\"/></w:pBdr>");
                if (paragraph.PageBreakBefore) sb.Append("<w:pageBreakBefore/>");
                if (style.TabLeader != null && setup != null)
                {
                    // La tabulation de conduite (28/12) : un taquet droit au bord de la colonne, avec le signe de Word le plus proche.
                    var edge = (setup.PageWidthMm - setup.MarginLeftMm - setup.MarginRightMm) * PageSetup.PxPerMm - style.RightIndent;
                    var sign = style.TabLeader.StartsWith(".") ? "dot" : style.TabLeader.StartsWith("-") ? "hyphen"
                        : style.TabLeader.StartsWith("_") ? "underscore" : style.TabLeader.StartsWith("·") ? "middleDot" : "none";
                    sb.Append("<w:tabs><w:tab w:val=\"right\" w:leader=\"").Append(sign).Append("\" w:pos=\"").Append(Twips(Math.Max(40, edge))).Append("\"/></w:tabs>");
                }
                if (Math.Abs(document.LineSpacing - 1) > 0.001) // interligne du document (22/09)
                {
                    var leading = style.LineHeight > 1 ? style.LineHeight : style.FontSize * Math.Max(100, style.AutoLeadingPercent) / 100.0;
                    sb.Append("<w:spacing w:line=\"").Append(Twips(leading * document.LineSpacing)).Append("\" w:lineRule=\"atLeast\"/>");
                }
                if (paragraph.AlignOverride != null)
                    sb.Append("<w:jc w:val=\"").Append(Jc(paragraph.AlignOverride)).Append("\"/>");
                if (paragraph.Indent.HasValue || paragraph.FirstIndent.HasValue) // décalage du bloc et/ou de la première ligne
                {
                    double left, first;
                    paragraph.EffectiveIndents(style, out left, out first);
                    sb.Append("<w:ind w:left=\"").Append(Twips(left));
                    if (first >= left) sb.Append("\" w:firstLine=\"").Append(Twips(first - left));
                    else sb.Append("\" w:hanging=\"").Append(Twips(left - first));
                    sb.Append("\"/>");
                }
                // Les légendes (lot F, 07/12) : un paragraphe « Légende » sous le
                // paragraphe de l'image, le crédit à droite sous elle. La fin de
                // section, s'il y en a une ici, passe alors au dernier d'entre eux.
                var captions = isRule || images == null ? null : CaptionsXml(paragraph, images, figures);
                PageSetup sectionEnd;
                var endsSection = sectionEnds.TryGetValue(pIndex, out sectionEnd);
                if (endsSection && captions == null) sb.Append(SectionXml(sectionEnd, footer));
                sb.Append("</w:pPr>");
                if (isRule) { sb.Append("</w:p>"); continue; } // the border IS the rule
                for (var r = 0; r < paragraph.Runs.Count; r++)
                {
                    // Les commentaires (b49) : la plage ouvre avant le premier
                    // run annoté, se ferme après le dernier, l'appel suit.
                    foreach (var comment in comments)
                        if (comment.FirstParagraph == pIndex && comment.FirstRun == r)
                            sb.Append("<w:commentRangeStart w:id=\"").Append(comment.Number).Append("\"/>");
                    sb.Append(RunXml(paragraph.Runs[r], noteIds, images, setup, project));
                    foreach (var comment in comments)
                        if (comment.LastParagraph == pIndex && comment.LastRun == r)
                            sb.Append("<w:commentRangeEnd w:id=\"").Append(comment.Number).Append("\"/>")
                              .Append("<w:r><w:commentReference w:id=\"").Append(comment.Number).Append("\"/></w:r>");
                }
                sb.Append("</w:p>");
                if (captions != null)
                    for (var c = 0; c < captions.Count; c++)
                        sb.Append(captions[c].Replace(SectionMark, endsSection && c == captions.Count - 1 ? SectionXml(sectionEnd, footer) : ""));
            }

            // Section: page size, margins, columns and line numbers follow the
            // project's page setup (defaults: A4, 2.5 cm).
            sb.Append(SectionXml(setup, footer))
              .Append("</w:body></w:document>");
            return sb.ToString();
        }

        /// <summary>Où tombent, dans un paragraphe de légende, les propriétés de section qu'il porte peut-être.</summary>
        private const string SectionMark = "<!--section-->";

        /// <summary>Les paragraphes de légende des images d'un paragraphe
        /// (lot F, 07/12) : « Figure 2 — … » au style des légendes, puis le
        /// crédit, aligné à droite. null = aucune image légendée ici.</summary>
        private static List<string> CaptionsXml(TextParagraph paragraph, Dictionary<string, ExportImage> images,
            Dictionary<TextRun, int> figures)
        {
            List<string> list = null;
            foreach (var run in paragraph.Runs)
            {
                if (!ImageExport.IsPicture(run) || run.Image == null || !images.ContainsKey(run.ImageId)) continue;
                var texts = new[] { ImageExport.CaptionOf(run, figures), ImageExport.CreditOf(run) };
                for (var part = 0; part < 2; part++)
                {
                    if (texts[part].Length == 0) continue;
                    if (list == null) list = new List<string>();
                    list.Add("<w:p><w:pPr><w:pStyle w:val=\"" + Esc(StyleSheet.CaptionId) + "\"/>"
                        + (part == 1 ? "<w:jc w:val=\"right\"/>" : "") + SectionMark + "</w:pPr>"
                        + "<w:r><w:t xml:space=\"preserve\">" + Esc(texts[part]) + "</w:t></w:r></w:p>");
                }
            }
            return list;
        }

        /// <summary>Un document porte-t-il une image légendée ? (Le style des légendes part alors avec lui.)</summary>
        private static bool HasCaptions(TextDocument document)
        {
            if (document == null) return false;
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (ImageExport.IsPicture(run) && run.Image != null && run.Image.HasCaption) return true;
            return false;
        }

        /// <summary>Les propriétés d'une section : format, marges, colonnes,
        /// numéros de ligne — et le pied à folio si sa mise en page en veut.</summary>
        private static string SectionXml(PageSetup setup, bool footerPart)
        {
            var page = setup ?? new PageSetup();
            var sb = new StringBuilder();
            sb.Append("<w:sectPr>");
            if (footerPart && (setup == null || setup.FooterPageNumbers)) sb.Append("<w:footerReference w:type=\"default\" r:id=\"rId4\"/>");
            sb.Append("<w:pgSz w:w=\"").Append(TwipsFromMm(page.PageWidthMm))
              .Append("\" w:h=\"").Append(TwipsFromMm(page.PageHeightMm)).Append("\"/>")
              .Append("<w:pgMar w:top=\"").Append(TwipsFromMm(page.MarginTopMm))
              .Append("\" w:right=\"").Append(TwipsFromMm(page.MarginRightMm))
              .Append("\" w:bottom=\"").Append(TwipsFromMm(page.MarginBottomMm))
              .Append("\" w:left=\"").Append(TwipsFromMm(page.MarginLeftMm))
              .Append("\" w:footer=\"").Append(TwipsFromMm(Math.Max(5, page.MarginBottomMm / 2)))
              .Append("\"/>");
            if (page.Columns > 1)
                sb.Append("<w:cols w:num=\"").Append(page.ColumnCount).Append("\" w:space=\"")
                    .Append(TwipsFromMm(page.ColumnGapPx / PageSetup.PxPerMm)).Append("\"/>"); // la gouttière du document (lot D)
            if (page.LineNumbers)
                sb.Append("<w:lnNumType w:countBy=\"1\" w:restart=\"continuous\"/>");
            sb.Append("</w:sectPr>");
            return sb.ToString();
        }

        /// <summary>Titre et auteur du fichier (Fichier › Informations de Word).</summary>
        private static string CoreXml(DocxExtras extras)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">");
            if (!string.IsNullOrEmpty(extras.Title)) sb.Append("<dc:title>").Append(Esc(extras.Title)).Append("</dc:title>");
            if (!string.IsNullOrEmpty(extras.Author)) sb.Append("<dc:creator>").Append(Esc(extras.Author)).Append("</dc:creator>");
            sb.Append("</cp:coreProperties>");
            return sb.ToString();
        }

        private static string RunProps(TextRun run)
        {
            var sb = new StringBuilder();
            // w:noProof d'abord : l'ordre canonique OOXML le place en tête.
            if (run.NoProof) sb.Append("<w:noProof/>");
            if (run.FontFamily != null)
                sb.Append("<w:rFonts w:ascii=\"").Append(Esc(run.FontFamily))
                  .Append("\" w:hAnsi=\"").Append(Esc(run.FontFamily)).Append("\"/>");
            if (run.Bold.HasValue) sb.Append(run.Bold.Value ? "<w:b/>" : "<w:b w:val=\"0\"/>");
            if (run.Italic.HasValue) sb.Append(run.Italic.Value ? "<w:i/>" : "<w:i w:val=\"0\"/>");
            if (run.Strike == true) sb.Append("<w:strike/>");
            if (run.SmallCaps == true) sb.Append("<w:smallCaps/>"); // 0.50.0
            if (run.Color != null)
                sb.Append("<w:color w:val=\"").Append(HexVal(run.Color)).Append("\"/>");
            if (run.FontSize.HasValue)
                sb.Append("<w:sz w:val=\"").Append(HalfPoints(run.FontSize.Value)).Append("\"/>");
            if (run.Underline == true) sb.Append("<w:u w:val=\"single\"/>");
            if (run.Highlight != null)
                sb.Append("<w:shd w:val=\"clear\" w:fill=\"").Append(HexVal(run.Highlight)).Append("\"/>");
            return sb.ToString();
        }

        private static string Jc(string align)
        {
            if (align == "center") return "center";
            if (align == "right") return "right";
            if (align == "justify") return "both";
            return "left";
        }

        private static string HexVal(string color)
        {
            return color != null && color.StartsWith("#") ? color.Substring(1) : color;
        }

        private static string Esc(string text)
        {
            var sb = new StringBuilder();
            foreach (var c in text ?? "")
            {
                if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else if (c == '"') sb.Append("&quot;");
                else if (c == '\n' || c == '\r') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------- import

        /// <summary>Imports a .docx into a pivot document. Named paragraph styles
        /// missing from the project's sheet are created there (merge).</summary>
        /// <summary>project (23/09) : le magasin d'images qui reçoit les images
        /// du document ; null = les images sont ignorées (comme avant).</summary>
        public static TextDocument Import(string path, StyleSheet projectStyles, Project project = null)
        {
            List<DocxComment> ignored;
            return ImportWithComments(path, projectStyles, out ignored, project);
        }

        /// <summary>L'état d'une lecture (b49) : les commentaires du fichier,
        /// ceux dont la plage est ouverte, et les annotations créées pour eux ;
        /// (23/09) les relations d'image du document et le magasin qui les reçoit.</summary>
        private sealed class ImportContext
        {
            public Dictionary<string, DocxComment> Comments = new Dictionary<string, DocxComment>();
            public readonly List<string> Active = new List<string>();
            public readonly Dictionary<string, Annotation> Annotations = new Dictionary<string, Annotation>();
            public readonly List<DocxComment> Used = new List<DocxComment>();
            public TextDocument Document;
            public ImportedImages Images;
            public Dictionary<string, string> ImageRels = new Dictionary<string, string>(); // rId → entrée de l'archive
            public Project Project; // pour lire les pixels d'une image rognée (lot F)

            /// <summary>L'id d'image du projet pour une relation (r:embed,
            /// r:id), ou null.</summary>
            public string ImageFor(string relationId)
            {
                string entry;
                if (Images == null || relationId == null || !ImageRels.TryGetValue(relationId, out entry)) return null;
                return Images.Store(entry);
            }

            /// <summary>L'annotation d'un commentaire, créée à sa première plage.</summary>
            public Annotation AnnotationFor(string commentId)
            {
                Annotation annotation;
                if (Annotations.TryGetValue(commentId, out annotation)) return annotation;
                DocxComment comment;
                if (!Comments.TryGetValue(commentId, out comment)) return null;
                annotation = new Annotation
                {
                    Text = CommentMerge.Label(comment.Author, comment.Text),
                    Created = CommentMerge.ToCreated(comment.Date)
                };
                Annotations[commentId] = annotation;
                Document.Annotations.Add(annotation);
                Used.Add(comment);
                return annotation;
            }
        }

        /// <summary>Lit le document ET ses commentaires Word (b49) : chaque
        /// commentaire devient une annotation sur les runs de sa plage ;
        /// la liste rend en plus le passage commenté et son paragraphe
        /// (l'empreinte pour CommentMerge).</summary>
        public static TextDocument ImportWithComments(string path, StyleSheet projectStyles,
            out List<DocxComment> comments, Project project = null)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var styleMap = ReadStyles(zip, projectStyles);
                var footnotes = ReadFootnotes(zip, projectStyles);
                var numbering = ReadNumbering(zip);
                var documentEntry = zip.GetEntry("word/document.xml");
                if (documentEntry == null)
                    throw new InvalidDataException("word/document.xml introuvable : .docx invalide.");

                var xml = LoadXml(documentEntry);
                var ns = Ns(xml);
                var document = new TextDocument();
                foreach (var note in footnotes.Values) document.Footnotes.Add(note);
                var ctx = new ImportContext { Comments = ReadComments(zip), Document = document };
                if (project != null)
                {
                    ctx.Images = new ImportedImages(project, zip);
                    ctx.Project = project;
                    ctx.ImageRels = ReadImageRels(zip);
                }

                var body = xml.SelectSingleNode("//w:body", ns);
                if (body != null) ReadBlock(body, ns, document, projectStyles, styleMap, footnotes, numbering, ctx);
                // Les légendes (lot F, 07/12) : le paragraphe « Légende » qui suit une image redevient SA légende.
                if (project != null)
                    ImageExport.AbsorbCaptions(document, delegate(TextParagraph candidate) { return candidate.StyleId == StyleSheet.CaptionId; });
                if (document.Paragraphs.Count == 0) document.Paragraphs.Add(new TextParagraph());

                comments = new List<DocxComment>();
                foreach (var comment in ctx.Used)
                {
                    int first;
                    comment.Anchor = CommentMerge.AnchorOf(document, ctx.Annotations[comment.Id].Id, out first);
                    comment.ParagraphIndex = first;
                    comments.Add(comment);
                }

                // Keep only referenced notes, in reference order.
                var ordered = new List<Footnote>();
                foreach (var paragraph in document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                        if (run.FootnoteId != null)
                        {
                            var note = document.FindFootnote(run.FootnoteId);
                            if (note != null && !ordered.Contains(note)) ordered.Add(note);
                        }
                document.Footnotes = ordered;
                return document;
            }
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
            ns.AddNamespace("w", "http://schemas.openxmlformats.org/wordprocessingml/2006/main");
            return ns;
        }

        private static string Attr(XmlNode node, string name)
        {
            if (node == null || node.Attributes == null) return null;
            var attr = node.Attributes["w:val"];
            if (name != "w:val") attr = node.Attributes[name];
            return attr == null ? null : attr.Value;
        }

        /// <summary>docx styleId -> our style id; unknown styles are added to the
        /// project sheet with their basic properties.</summary>
        private static Dictionary<string, string> ReadStyles(ZipArchive zip, StyleSheet projectStyles)
        {
            var map = new Dictionary<string, string>();
            var entry = zip.GetEntry("word/styles.xml");
            if (entry == null) return map;
            var xml = LoadXml(entry);
            var ns = Ns(xml);
            foreach (XmlNode styleNode in xml.SelectNodes("//w:style[@w:type='paragraph']", ns))
            {
                var docxId = Attr(styleNode, "w:styleId");
                if (docxId == null) continue;
                var name = Attr(styleNode.SelectSingleNode("w:name", ns), "w:val") ?? docxId;

                // Match by our id first (round-trip of our own files), then by name.
                ParagraphStyle target = null;
                foreach (var existing in projectStyles.Styles)
                    if (string.Equals(existing.Id, docxId, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(existing.Name, name, StringComparison.CurrentCultureIgnoreCase))
                    { target = existing; break; }

                // LES TITRES NATIFS (25/12/2026) : Word, Pandoc et LibreOffice écrivent leurs
                // titres au style natif — nom « heading n » dans toutes les langues, identifiant
                // « Heading1 » (« Titre1 » dans un Word français) — et le nôtre repart désormais
                // sous ce nom. Ils entraient en styles neufs nommés « heading 1 », que rien ici
                // ne prenait pour un titre. Le niveau se lit au nom, à l'identifiant, sinon au
                // niveau de plan du style (0 à 8 ; 9 = corps de texte) ; il mène à notre
                // « Titre n », ou à un style neuf nommé ainsi.
                var headingLevel = target != null ? 0 : NamedHeadingLevel(name);
                if (target == null && headingLevel == 0) headingLevel = NamedHeadingLevel(docxId);
                if (target == null && headingLevel == 0)
                {
                    int outline;
                    var outlineNode = styleNode.SelectSingleNode("w:pPr/w:outlineLvl", ns);
                    if (outlineNode != null && int.TryParse(Attr(outlineNode, "w:val") ?? "", NumberStyles.None, CultureInfo.InvariantCulture, out outline)
                        && outline >= 0 && outline <= 8)
                        headingLevel = outline + 1;
                }
                if (headingLevel > 0)
                {
                    foreach (var existing in projectStyles.Styles)
                        if (existing.Id == "title" + headingLevel) { target = existing; break; }
                    if (target == null)
                        foreach (var existing in projectStyles.Styles)
                            if (!existing.IsSeparator && NamedHeadingLevel(existing.Name) == headingLevel) { target = existing; break; }
                    if (target == null) name = "Titre " + headingLevel; // le style neuf, créé plus bas
                }
                // La citation native (« Quote », « Block Text », « Block Quotation ») est la nôtre.
                if (target == null && headingLevel == 0 && (ImportStyles.IsQuoteName(docxId) || ImportStyles.IsQuoteName(name)))
                    target = ImportStyles.Quote(projectStyles);

                // Le style des légendes de Word (« Caption », « Légende ») est le
                // nôtre (lot F, 07/12) : c'est à lui qu'on reconnaît la légende d'une image.
                if (target == null && IsCaptionStyle(docxId, name)) target = projectStyles.EnsureCaptionStyle();
                if (target == null && !name.StartsWith("TOC") && docxId != "Normal")
                {
                    target = new ParagraphStyle { Name = name };
                    var rPr = styleNode.SelectSingleNode("w:rPr", ns);
                    if (rPr != null)
                    {
                        var fonts = Attr(rPr.SelectSingleNode("w:rFonts", ns), "w:ascii");
                        if (!string.IsNullOrEmpty(fonts)) target.FontFamily = fonts;
                        double sz;
                        if (double.TryParse(Attr(rPr.SelectSingleNode("w:sz", ns), "w:val") ?? "",
                            NumberStyles.Float, CultureInfo.InvariantCulture, out sz) && sz > 0)
                            target.FontSize = PxFromHalfPoints(sz);
                        target.Bold = IsOn(rPr.SelectSingleNode("w:b", ns));
                        target.Italic = IsOn(rPr.SelectSingleNode("w:i", ns));
                        var color = Attr(rPr.SelectSingleNode("w:color", ns), "w:val");
                        if (!string.IsNullOrEmpty(color) && color != "auto") target.Color = "#" + color;
                    }
                    var pPr = styleNode.SelectSingleNode("w:pPr", ns);
                    if (pPr != null)
                    {
                        target.Align = FromJc(Attr(pPr.SelectSingleNode("w:jc", ns), "w:val"));
                        double v;
                        var spacing = pPr.SelectSingleNode("w:spacing", ns);
                        if (double.TryParse(Attr(spacing, "w:before") ?? "", NumberStyles.Float,
                            CultureInfo.InvariantCulture, out v)) target.SpaceBefore = PxFromTwips(v);
                        if (double.TryParse(Attr(spacing, "w:after") ?? "", NumberStyles.Float,
                            CultureInfo.InvariantCulture, out v)) target.SpaceAfter = PxFromTwips(v);
                        var ind = pPr.SelectSingleNode("w:ind", ns);
                        if (double.TryParse(Attr(ind, "w:firstLine") ?? "", NumberStyles.Float,
                            CultureInfo.InvariantCulture, out v)) target.FirstLineIndent = PxFromTwips(v);
                        if (double.TryParse(Attr(ind, "w:left") ?? "", NumberStyles.Float,
                            CultureInfo.InvariantCulture, out v)) target.LeftIndent = PxFromTwips(v);
                    }
                    projectStyles.Styles.Add(target);
                }
                map[docxId] = target == null ? "body" : target.Id;
            }
            return map;
        }

        private static bool IsCaptionStyle(string docxId, string name)
        {
            foreach (var known in new[] { "caption", "légende", "lgende", "legende" })
                if (string.Equals(docxId, known, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, known, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>word/comments.xml (b49) : id → auteur, date, texte (les
        /// paragraphes du commentaire joints par un saut de ligne).</summary>
        private static Dictionary<string, DocxComment> ReadComments(ZipArchive zip)
        {
            var comments = new Dictionary<string, DocxComment>();
            var entry = zip.GetEntry("word/comments.xml");
            if (entry == null) return comments;
            var xml = LoadXml(entry);
            var ns = Ns(xml);
            foreach (XmlNode node in xml.SelectNodes("//w:comment", ns))
            {
                var id = Attr(node, "w:id");
                if (id == null) continue;
                var lines = new List<string>();
                foreach (XmlNode p in node.SelectNodes(".//w:p", ns))
                {
                    var sb = new StringBuilder();
                    foreach (XmlNode textNode in p.SelectNodes(".//w:t", ns)) sb.Append(textNode.InnerText);
                    lines.Add(sb.ToString());
                }
                comments[id] = new DocxComment
                {
                    Id = id,
                    Author = Attr(node, "w:author") ?? "",
                    Date = Attr(node, "w:date") ?? "",
                    Text = string.Join("\n", lines.ToArray()).Trim()
                };
            }
            return comments;
        }

        /// <summary>Les notes du document, runs et formats compris (0.50.0) :
        /// chaque w:p de la note est lu comme un paragraphe (les formats se
        /// mesurent au style « Notes de bas de page » de la feuille cible), les
        /// paragraphes d'une même note se suivent par un saut de ligne.</summary>
        private static Dictionary<string, Footnote> ReadFootnotes(ZipArchive zip, StyleSheet projectStyles)
        {
            var notes = new Dictionary<string, Footnote>();
            var entry = zip.GetEntry("word/footnotes.xml");
            if (entry == null) return notes;
            var xml = LoadXml(entry);
            var ns = Ns(xml);
            var noteStyle = projectStyles != null ? projectStyles.FootnoteStyle() : StyleSheet.DefaultFootnote(null);
            var noNotes = new Dictionary<string, Footnote>();
            var noteCtx = new ImportContext(); // ni commentaires ni images dans une note
            foreach (XmlNode noteNode in xml.SelectNodes("//w:footnote", ns))
            {
                var type = Attr(noteNode, "w:type");
                if (type == "separator" || type == "continuationSeparator") continue;
                var id = Attr(noteNode, "w:id");
                if (id == null) continue;
                var body = new TextParagraph();
                var first = true;
                foreach (XmlNode p in noteNode.SelectNodes("w:p", ns))
                {
                    if (!first) body.Runs.Add(new TextRun { IsLineBreak = true });
                    first = false;
                    ReadRuns(p, ns, body, noteStyle, noNotes, noteCtx);
                }
                // L'espace qui suit l'appel de note (w:footnoteRef) ne fait
                // pas partie du texte.
                while (body.Runs.Count > 0 && !PivotEdit.IsElement(body.Runs[0]))
                {
                    body.Runs[0].Text = body.Runs[0].Text.TrimStart();
                    if (body.Runs[0].Text.Length > 0) break;
                    body.Runs.RemoveAt(0);
                }
                if (body.Runs.Count > 0 && !PivotEdit.IsElement(body.Runs[body.Runs.Count - 1]))
                    body.Runs[body.Runs.Count - 1].Text = body.Runs[body.Runs.Count - 1].Text.TrimEnd();
                var note = new Footnote();
                note.SetRuns(body.Runs);
                notes[id] = note;
            }
            return notes;
        }

        /// <summary>numId → "bullet" | "number", resolved through abstractNum
        /// (level 0's numFmt decides).</summary>
        private static Dictionary<string, string> ReadNumbering(ZipArchive zip)
        {
            var kinds = new Dictionary<string, string>();
            var entry = zip.GetEntry("word/numbering.xml");
            if (entry == null) return kinds;
            try
            {
                var xml = LoadXml(entry);
                var ns = Ns(xml);
                var abstractKinds = new Dictionary<string, string>();
                foreach (XmlNode abstractNode in xml.SelectNodes("//w:abstractNum", ns))
                {
                    var id = Attr(abstractNode, "w:abstractNumId");
                    if (id == null) continue;
                    var format = Attr(abstractNode.SelectSingleNode("w:lvl/w:numFmt", ns), "w:val");
                    // « none » (25/12/2026) : une numérotation sans marque — celle que LibreOffice
                    // attache au plan de ses titres. Pas une liste : null.
                    abstractKinds[id] = format == "bullet" ? "bullet" : format == "none" ? null : "number";
                }
                foreach (XmlNode numNode in xml.SelectNodes("//w:num", ns))
                {
                    var numId = Attr(numNode, "w:numId");
                    var abstractId = Attr(numNode.SelectSingleNode("w:abstractNumId", ns), "w:val");
                    string kind;
                    if (numId != null && abstractId != null
                        && abstractKinds.TryGetValue(abstractId, out kind))
                        kinds[numId] = kind;
                }
            }
            catch { }
            return kinds;
        }

        private static void ReadBlock(XmlNode container, XmlNamespaceManager ns,
            TextDocument document, StyleSheet projectStyles,
            Dictionary<string, string> styleMap, Dictionary<string, Footnote> footnotes,
            Dictionary<string, string> numbering, ImportContext ctx)
        {
            foreach (XmlNode child in container.ChildNodes)
            {
                if (child.LocalName == "p")
                    document.Paragraphs.Add(ReadParagraph(child, ns, projectStyles, styleMap, footnotes, numbering, ctx));
                else if (child.LocalName == "tr")
                    ReadRow(child, ns, document, projectStyles, styleMap, footnotes, numbering, ctx);
                else if (child.LocalName == "tbl" || child.LocalName == "tc"
                    || child.LocalName == "sdt" || child.LocalName == "sdtContent")
                    ReadBlock(child, ns, document, projectStyles, styleMap, footnotes, numbering, ctx); // flatten
            }
        }

        /// <summary>UNE RANGÉE DE TABLEAU (25/12/2026) : un seul paragraphe, les cellules
        /// séparées par une tabulation (ImportStyles.Row). Avant, chaque cellule faisait son
        /// paragraphe et la rangée n'existait plus. Le contenu d'une cellule est lu comme le
        /// reste (un tableau imbriqué y rend ses propres rangées), puis repris au document.</summary>
        private static void ReadRow(XmlNode row, XmlNamespaceManager ns,
            TextDocument document, StyleSheet projectStyles,
            Dictionary<string, string> styleMap, Dictionary<string, Footnote> footnotes,
            Dictionary<string, string> numbering, ImportContext ctx)
        {
            var cells = new List<List<TextParagraph>>();
            CollectCells(row, cells, ns, document, projectStyles, styleMap, footnotes, numbering, ctx);
            var paragraph = ImportStyles.Row(cells);
            if (paragraph != null) document.Paragraphs.Add(paragraph);
        }

        private static void CollectCells(XmlNode container, List<List<TextParagraph>> cells, XmlNamespaceManager ns,
            TextDocument document, StyleSheet projectStyles,
            Dictionary<string, string> styleMap, Dictionary<string, Footnote> footnotes,
            Dictionary<string, string> numbering, ImportContext ctx)
        {
            foreach (XmlNode child in container.ChildNodes)
            {
                if (child.LocalName == "sdt" || child.LocalName == "sdtContent")
                {
                    CollectCells(child, cells, ns, document, projectStyles, styleMap, footnotes, numbering, ctx);
                    continue;
                }
                if (child.LocalName != "tc") continue;
                var start = document.Paragraphs.Count;
                ReadBlock(child, ns, document, projectStyles, styleMap, footnotes, numbering, ctx);
                var content = document.Paragraphs.GetRange(start, document.Paragraphs.Count - start);
                document.Paragraphs.RemoveRange(start, content.Count);
                foreach (var paragraph in content) { paragraph.ListKind = null; paragraph.ListLevel = 0; }
                cells.Add(content);
            }
        }

        private static TextParagraph ReadParagraph(XmlNode p, XmlNamespaceManager ns,
            StyleSheet projectStyles, Dictionary<string, string> styleMap,
            Dictionary<string, Footnote> footnotes, Dictionary<string, string> numbering,
            ImportContext ctx)
        {
            var paragraph = new TextParagraph();
            var pPr = p.SelectSingleNode("w:pPr", ns);
            var docxStyle = Attr(pPr == null ? null : pPr.SelectSingleNode("w:pStyle", ns), "w:val");
            string ourId;
            paragraph.StyleId = docxStyle != null && styleMap.TryGetValue(docxStyle, out ourId)
                ? ourId : "body";
            var style = projectStyles.Find(paragraph.StyleId);
            var jc = Attr(pPr == null ? null : pPr.SelectSingleNode("w:jc", ns), "w:val");
            if (jc != null && FromJc(jc) != style.Align) paragraph.AlignOverride = FromJc(jc);
            // Retrait gauche posé sur le paragraphe lui-même : notre décalage.
            var ind = pPr == null ? null : pPr.SelectSingleNode("w:ind", ns);
            var indLeft = Attr(ind, "w:left");
            double indTwips;
            if (indLeft != null && double.TryParse(indLeft, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out indTwips))
                paragraph.Indent = Math.Max(0, PxFromTwips(indTwips));
            // La première ligne posée sur le paragraphe lui-même (21/09) :
            // alinéa (firstLine) ou retrait suspendu (hanging), depuis le bloc.
            var firstLine = Attr(ind, "w:firstLine");
            var hanging = Attr(ind, "w:hanging");
            double firstTwips;
            if (firstLine != null && double.TryParse(firstLine, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out firstTwips))
                paragraph.FirstIndent = Math.Max(0, (paragraph.Indent ?? style.LeftIndent) + PxFromTwips(firstTwips));
            else if (hanging != null && double.TryParse(hanging, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out firstTwips))
                paragraph.FirstIndent = Math.Max(0, (paragraph.Indent ?? style.LeftIndent) - PxFromTwips(firstTwips));
            if (paragraph.FirstIndent.HasValue)
            {
                // Rien à garder si c'est déjà ce que le style (ou le bloc) donne.
                double left, first;
                var saved = paragraph.FirstIndent;
                paragraph.FirstIndent = null;
                paragraph.EffectiveIndents(style, out left, out first);
                if (Math.Abs(first - saved.Value) > 0.5) paragraph.FirstIndent = saved;
            }
            if (pPr != null && pPr.SelectSingleNode("w:pageBreakBefore", ns) != null)
                paragraph.PageBreakBefore = true;

            var numId = Attr(pPr == null ? null : pPr.SelectSingleNode("w:numPr/w:numId", ns), "w:val");
            if (numId != null)
            {
                string kind;
                paragraph.ListKind = numbering.TryGetValue(numId, out kind) ? kind : "bullet";
                var ilvl = Attr(pPr.SelectSingleNode("w:numPr/w:ilvl", ns), "w:val"); // le niveau (15/10)
                int level;
                if (paragraph.ListKind != null && ilvl != null && int.TryParse(ilvl, out level))
                    paragraph.ListLevel = Math.Max(0, Math.Min(TextParagraph.MaxListLevel, level));
            }

            ReadRuns(p, ns, paragraph, style, footnotes, ctx);

            // An empty paragraph carrying only a bottom border is a horizontal rule.
            if (paragraph.Runs.Count == 0 && pPr != null
                && pPr.SelectSingleNode("w:pBdr/w:bottom", ns) != null)
                paragraph.Runs.Add(new TextRun { IsRule = true });
            return paragraph;
        }

        private static void ReadRuns(XmlNode container, XmlNamespaceManager ns,
            TextParagraph paragraph, ParagraphStyle style, Dictionary<string, Footnote> footnotes,
            ImportContext ctx)
        {
            foreach (XmlNode child in container.ChildNodes)
            {
                if (child.LocalName == "hyperlink" || child.LocalName == "smartTag"
                    || child.LocalName == "ins")
                {
                    ReadRuns(child, ns, paragraph, style, footnotes, ctx);
                    continue;
                }
                // Les plages de commentaires (b49) : ouverte, tout run lu
                // jusqu'à sa fermeture porte l'annotation du commentaire.
                if (child.LocalName == "commentRangeStart")
                {
                    var id = Attr(child, "w:id");
                    if (id != null && ctx.Comments.ContainsKey(id) && !ctx.Active.Contains(id)) ctx.Active.Add(id);
                    continue;
                }
                if (child.LocalName == "commentRangeEnd")
                {
                    var id = Attr(child, "w:id");
                    if (id != null) ctx.Active.Remove(id);
                    continue;
                }
                if (child.LocalName != "r") continue;

                var commentReference = child.SelectSingleNode("w:commentReference", ns);
                if (commentReference != null)
                {
                    // Un appel sans plage (commentaire posé sur un point) :
                    // le run qui précède le porte, faute de mieux.
                    var id = Attr(commentReference, "w:id");
                    if (id != null && !ctx.Annotations.ContainsKey(id) && paragraph.Runs.Count > 0)
                    {
                        var last = paragraph.Runs[paragraph.Runs.Count - 1];
                        var annotation = PivotEdit.IsElement(last) ? null : ctx.AnnotationFor(id);
                        if (annotation != null && last.AnnotationId == null) last.AnnotationId = annotation.Id;
                    }
                    continue;
                }

                var reference = child.SelectSingleNode("w:footnoteReference", ns);
                if (reference != null)
                {
                    var id = Attr(reference, "w:id");
                    Footnote note;
                    if (id != null && footnotes.TryGetValue(id, out note))
                        paragraph.Runs.Add(new TextRun { FootnoteId = note.Id });
                    continue;
                }

                // Les images du run (23/09) : chaque dessin (w:drawing inline
                // ou ancré, dans un mc:AlternateContent ou non) et chaque
                // vieux w:pict deviennent un run image, à leur place dans le
                // texte — une même image citée deux fois par le run (Choice +
                // Fallback) n'entre qu'une fois.
                if (ctx != null && ctx.Images != null)
                    foreach (var imageRun in ImagesOf(child, ctx))
                        paragraph.Runs.Add(imageRun);

                var sb = new StringBuilder();
                foreach (XmlNode part in child.ChildNodes)
                {
                    if (part.LocalName == "t") sb.Append(part.InnerText);
                    else if (part.LocalName == "tab") sb.Append('\t');
                    else if (part.LocalName == "br")
                    {
                        FlushRun(paragraph, sb, child, ns, style, ctx);
                        paragraph.Runs.Add(new TextRun { IsLineBreak = true });
                    }
                }
                FlushRun(paragraph, sb, child, ns, style, ctx);
            }
        }

        /// <summary>Les ids d'image d'un run, dans l'ordre et sans doublon :
        /// les a:blip (r:embed) des dessins DrawingML, puis les v:imagedata
        /// (r:id) des dessins VML — une image liée hors du fichier (r:link
        /// seul) n'a pas d'octets, elle est ignorée.</summary>
        private static List<TextRun> ImagesOf(XmlNode run, ImportContext ctx)
        {
            var runs = new List<TextRun>();
            var seen = new List<string>();
            foreach (var pair in new[] { new[] { "blip", "embed" }, new[] { "imagedata", "id" } })
            {
                var nodes = run.SelectNodes(".//*[local-name()='" + pair[0] + "']");
                if (nodes == null) continue;
                foreach (XmlNode node in nodes)
                {
                    var relationId = LocalAttr(node, pair[1]);
                    var id = ctx.ImageFor(relationId);
                    if (id == null || seen.Contains(id)) continue;
                    seen.Add(id);
                    // Le placement (0.50.0) : le nom de l'entrée (image1.png),
                    // la taille du dessin (wp:extent, en EMU : 9 525 par px) —
                    // attachée à sa ligne, centrée, texte au-dessus et en dessous.
                    var layout = new ImageLayout();
                    string entry;
                    if (relationId != null && ctx.ImageRels.TryGetValue(relationId, out entry))
                        layout.Name = System.IO.Path.GetFileName(entry);
                    var extent = ExtentOf(node);
                    if (extent != null)
                    {
                        double cx, cy;
                        if (double.TryParse(LocalAttr(extent, "cx"), NumberStyles.Float, CultureInfo.InvariantCulture, out cx)
                            && double.TryParse(LocalAttr(extent, "cy"), NumberStyles.Float, CultureInfo.InvariantCulture, out cy)
                            && cx > 0 && cy > 0)
                        {
                            layout.Width = cx / EmuPerPx;
                            layout.Height = cy / EmuPerPx;
                        }
                    }
                    ReadAnchor(node, layout);
                    ReadFrame(node, layout, id, ctx);
                    // Le texte alternatif (lot F, 07/12) : « descr » du dessin, ce que Word lit aux lecteurs d'écran.
                    var described = LocalAttr(ChildOf(DrawingOf(node), "docPr"), "descr");
                    if (!string.IsNullOrWhiteSpace(described)) layout.Alt = described.Trim();
                    runs.Add(new TextRun { ImageId = id, Image = layout });
                }
            }
            return runs;
        }

        /// <summary>Le wp:inline ou wp:anchor qui porte ce blip, ou null (VML).</summary>
        private static XmlNode DrawingOf(XmlNode blip)
        {
            var node = blip.ParentNode;
            while (node != null)
            {
                if (node.LocalName == "inline" || node.LocalName == "anchor") return node;
                node = node.ParentNode;
            }
            return null;
        }

        /// <summary>Le wp:extent du dessin qui porte ce blip, ou null (VML).</summary>
        private static XmlNode ExtentOf(XmlNode blip)
        {
            var drawing = DrawingOf(blip);
            return drawing == null ? null : drawing.SelectSingleNode("*[local-name()='extent']");
        }

        /// <summary>L'ancrage d'un wp:anchor (0.50.0) : la position dans la
        /// zone de texte (positionH/positionV relativeFrom="margin" en EMU ;
        /// "line" = attachée à sa ligne ; align center = centrée), l'habillage
        /// (wrapSquare/wrapTight/wrapThrough = de part et d'autre, le reste =
        /// au-dessus et en dessous). Un wp:inline reste attaché, centré.</summary>
        private static void ReadAnchor(XmlNode blip, ImageLayout layout)
        {
            var drawing = DrawingOf(blip);
            if (drawing == null || drawing.LocalName != "anchor") return;
            var positionH = drawing.SelectSingleNode("*[local-name()='positionH']");
            var positionV = drawing.SelectSingleNode("*[local-name()='positionV']");
            double offset;
            if (positionH != null && LocalAttr(positionH, "relativeFrom") == "margin"
                && TryOffset(positionH, out offset)) layout.X = offset / EmuPerPx;
            if (positionV != null && LocalAttr(positionV, "relativeFrom") == "margin"
                && TryOffset(positionV, out offset)) layout.Y = offset / EmuPerPx;
            foreach (XmlNode child in drawing.ChildNodes)
                if (child.LocalName == "wrapSquare" || child.LocalName == "wrapTight" || child.LocalName == "wrapThrough")
                    layout.Wrap = ImageLayout.WrapAround;

            // Lot F (07/12) : ce qui fait de l'image un CADRE — le texte qui la
            // traverse, l'ancrage qui tient, les marges d'habillage à la main.
            var behind = LocalAttr(drawing, "behindDoc") == "1";
            foreach (XmlNode child in drawing.ChildNodes)
                if (child.LocalName == "wrapNone")
                {
                    layout.Wrap = behind ? ImageLayout.WrapBehind : ImageLayout.WrapFront;
                    layout.Framed = true;
                }
            var alignH = AlignOf(positionH);
            var fromH = positionH == null ? null : LocalAttr(positionH, "relativeFrom");
            if (fromH == "outsideMargin") { layout.PinH = ImageLayout.PinMargin; layout.Framed = true; }
            else if (alignH == "outside" || alignH == "inside")
            {
                layout.PinH = alignH == "outside" ? ImageLayout.PinOuter : ImageLayout.PinInner;
                layout.Framed = true;
            }
            var alignV = AlignOf(positionV);
            if (positionV != null && LocalAttr(positionV, "relativeFrom") == "margin" && (alignV == "top" || alignV == "bottom"))
            {
                layout.PinV = alignV == "top" ? ImageLayout.PinTop : ImageLayout.PinBottom;
                layout.Framed = true;
            }
            if (LocalAttr(drawing, "locked") == "1") layout.Locked = true;
            // Les marges d'habillage : gardées quand elles ne sont pas celles de toujours, autour d'une image habillée.
            var usual = Print.CompositionEngine.ImageGap;
            var gaps = new double?[4];
            var any = false;
            var names = new[] { "distL", "distT", "distR", "distB" };
            for (var side = 0; side < 4; side++)
            {
                double emu;
                if (!double.TryParse(LocalAttr(drawing, names[side]) ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out emu)) continue;
                var px = emu / EmuPerPx;
                if (Math.Abs(px - usual) > 0.5) { gaps[side] = Math.Round(px, 2); any = true; }
            }
            if (any && layout.Wrap == ImageLayout.WrapAround)
            {
                layout.GapLeft = gaps[0] ?? usual;
                layout.GapTop = gaps[1] ?? usual;
                layout.GapRight = gaps[2] ?? usual;
                layout.GapBottom = gaps[3] ?? usual;
                layout.Framed = true;
            }
        }

        private static string AlignOf(XmlNode position)
        {
            if (position == null) return null;
            var node = position.SelectSingleNode("*[local-name()='align']");
            return node == null ? null : node.InnerText.Trim();
        }

        private static bool TryAttr(XmlNode node, string name, out double value)
        {
            value = 0;
            var text = LocalAttr(node, name);
            return text != null && double.TryParse(text.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static XmlNode ChildOf(XmlNode node, string localName)
        {
            if (node == null) return null;
            foreach (XmlNode child in node.ChildNodes)
                if (child.LocalName == localName) return child;
            return null;
        }

        /// <summary>LE CADRE AU RETOUR (lot F, 07/12) : ce que Word dit de
        /// l'image — rognage (a:srcRect), rotation et miroirs (a:xfrm), coins
        /// (roundRect), bordure (a:ln), ombre (a:outerShdw), opacité et
        /// retouches (dans a:blip) — redevient un cadre. Une image que Word
        /// n'a ni rognée ni décorée reste une image simple.</summary>
        private static void ReadFrame(XmlNode blip, ImageLayout layout, string imageId, ImportContext ctx)
        {
            if (blip == null || blip.LocalName != "blip") return; // un vieux dessin VML
            var framed = false;
            double value;

            // Dans a:blip : l'opacité, le gris, la luminosité et le contraste.
            var alpha = ChildOf(blip, "alphaModFix");
            if (alpha != null && TryAttr(alpha, "amt", out value) && value < 99900)
            {
                layout.Opacity = Math.Max(0, Math.Min(1, value / 100000));
                framed = true;
            }
            if (ChildOf(blip, "grayscl") != null) { layout.Gray = true; framed = true; }
            var lum = ChildOf(blip, "lum");
            if (lum != null)
            {
                if (TryAttr(lum, "bright", out value) && Math.Abs(value) >= 50)
                {
                    layout.Brightness = ImageRetouch.Clamp(Math.Round(value / 100000 / ImageRetouch.BrightnessReach * ImageRetouch.Limit, 1));
                    framed = true;
                }
                if (TryAttr(lum, "contrast", out value) && Math.Abs(value) >= 50)
                {
                    layout.Contrast = ImageRetouch.Clamp(Math.Round(value / 100000 / WordContrastReach * ImageRetouch.Limit, 1));
                    framed = true;
                }
            }

            var fill = blip.ParentNode;
            var picture = fill == null ? null : fill.ParentNode;
            var shape = ChildOf(picture, "spPr");
            var xfrm = ChildOf(shape, "xfrm");
            var flipH = LocalAttr(xfrm, "flipH");
            var flipV = LocalAttr(xfrm, "flipV");
            if (flipH == "1" || flipH == "true") { layout.FlipH = true; framed = true; }
            if (flipV == "1" || flipV == "true") { layout.FlipV = true; framed = true; }
            if (TryAttr(xfrm, "rot", out value))
            {
                var degrees = ImageFrame.Normalize(value / 60000);
                if (Math.Abs(degrees) >= 0.01) { layout.Rotation = Math.Round(degrees, 2); framed = true; }
            }
            var geometry = ChildOf(shape, "prstGeom");
            if (geometry != null && LocalAttr(geometry, "prst") == "roundRect" && layout.Width > 0 && layout.Height > 0)
            {
                var adjust = 16667.0; // le rayon d'office de Word
                var guide = ChildOf(ChildOf(geometry, "avLst"), "gd");
                var formula = LocalAttr(guide, "fmla");
                double read;
                if (formula != null && formula.StartsWith("val ")
                    && double.TryParse(formula.Substring(4).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out read)) adjust = read;
                layout.Corner = Math.Round(Math.Max(0, Math.Min(50000, adjust)) / 100000 * Math.Min(layout.Width, layout.Height), 2);
                if (layout.Corner >= 0.01) framed = true;
            }
            var line = ChildOf(shape, "ln");
            if (line != null && ChildOf(line, "noFill") == null)
            {
                var solid = ChildOf(line, "solidFill");
                var widthEmu = 9525.0; // l'épaisseur d'office d'un trait
                var hasWidth = TryAttr(line, "w", out value);
                if (hasWidth) widthEmu = value;
                if ((solid != null || hasWidth) && widthEmu > 0)
                {
                    layout.BorderWidth = Math.Round(widthEmu / EmuPerPx, 2);
                    var color = LocalAttr(ChildOf(solid, "srgbClr"), "val");
                    if (color != null && color.Length == 6) layout.BorderColor = "#" + color.ToUpperInvariant();
                    framed = true;
                }
            }
            var shadow = ChildOf(ChildOf(shape, "effectLst"), "outerShdw");
            if (shadow != null)
            {
                var strength = 0.4; // une ombre de Word sans opacité écrite
                XmlNode color = null;
                foreach (XmlNode child in shadow.ChildNodes) if (child.NodeType == XmlNodeType.Element) { color = child; break; }
                if (TryAttr(ChildOf(color, "alpha"), "val", out value)) strength = value / 100000;
                layout.Shadow = Math.Round(Math.Max(0.05, Math.Min(1, strength / ImageFrame.ShadowDarkness)), 2);
                framed = true;
            }

            // Le rognage : les parts cachées de chaque bord → ajustement, grossissement, position.
            var crop = ChildOf(fill, "srcRect");
            if (crop != null && layout.Width > 0 && layout.Height > 0)
            {
                double left = 0, top = 0, right = 0, bottom = 0;
                if (TryAttr(crop, "l", out value)) left = value / 100000;
                if (TryAttr(crop, "t", out value)) top = value / 100000;
                if (TryAttr(crop, "r", out value)) right = value / 100000;
                if (TryAttr(crop, "b", out value)) bottom = value / 100000;
                var cropped = Math.Abs(left) >= 0.0005 || Math.Abs(top) >= 0.0005 || Math.Abs(right) >= 0.0005 || Math.Abs(bottom) >= 0.0005;
                int pixelWidth = 0, pixelHeight = 0;
                var stored = ctx == null || ctx.Project == null ? null : ctx.Project.FindImage(imageId);
                var readable = stored != null && stored.Bytes != null && Platform.Images.TryGetSize(stored.Bytes, out pixelWidth, out pixelHeight)
                    && pixelWidth > 0 && pixelHeight > 0;
                if (cropped && readable && left + right < 0.999 && top + bottom < 0.999)
                {
                    // Les miroirs retournent la forme : à l'écran, les bords s'échangent.
                    if (layout.FlipH) { var swap = left; left = right; right = swap; }
                    if (layout.FlipV) { var swap = top; top = bottom; bottom = swap; }
                    var contentWidth = layout.Width / (1 - left - right);
                    var contentHeight = layout.Height / (1 - top - bottom);
                    var scale = (contentWidth / pixelWidth + contentHeight / pixelHeight) / 2;
                    var filling = Math.Max(layout.Width / pixelWidth, layout.Height / pixelHeight);
                    var whole = Math.Min(layout.Width / pixelWidth, layout.Height / pixelHeight);
                    if (scale >= filling * 0.999) { layout.Fit = ImageLayout.FitFill; layout.Zoom = Math.Max(1, Math.Min(ImageFrame.MaxZoom, scale / filling)); }
                    else { layout.Fit = ImageLayout.FitWhole; layout.Zoom = Math.Max(1, Math.Min(ImageFrame.MaxZoom, scale / whole)); }
                    if (layout.Zoom < 1.0005) layout.Zoom = 1;
                    var slackX = layout.Width - contentWidth;
                    var slackY = layout.Height - contentHeight;
                    layout.PanX = Math.Abs(slackX) < 0.5 ? 0.5 : Math.Max(0, Math.Min(1, -left * contentWidth / slackX));
                    layout.PanY = Math.Abs(slackY) < 0.5 ? 0.5 : Math.Max(0, Math.Min(1, -top * contentHeight / slackY));
                    framed = true;
                }
            }
            if (framed) layout.Framed = true;
        }

        private static bool TryOffset(XmlNode position, out double value)
        {
            value = 0;
            var node = position.SelectSingleNode("*[local-name()='posOffset']");
            return node != null && double.TryParse(node.InnerText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static string LocalAttr(XmlNode node, string localName)
        {
            if (node == null || node.Attributes == null) return null;
            foreach (XmlAttribute attr in node.Attributes)
                if (attr.LocalName == localName) return attr.Value;
            return null;
        }

        /// <summary>Les relations d'image de word/document.xml : rId → entrée
        /// de l'archive (word/media/…). Une cible externe (TargetMode
        /// External) est laissée de côté.</summary>
        private static Dictionary<string, string> ReadImageRels(ZipArchive zip)
        {
            var rels = new Dictionary<string, string>();
            var entry = zip.GetEntry("word/_rels/document.xml.rels");
            if (entry == null) return rels;
            var xml = LoadXml(entry);
            var nodes = xml.SelectNodes("//*[local-name()='Relationship']");
            if (nodes == null) return rels;
            foreach (XmlNode node in nodes)
            {
                var type = LocalAttr(node, "Type") ?? "";
                if (!type.EndsWith("/image", StringComparison.Ordinal)) continue;
                if (string.Equals(LocalAttr(node, "TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                var id = LocalAttr(node, "Id");
                var target = ImportedImages.Resolve("word/", LocalAttr(node, "Target"));
                if (id != null && target != null) rels[id] = target;
            }
            return rels;
        }

        private static void FlushRun(TextParagraph paragraph, StringBuilder sb,
            XmlNode r, XmlNamespaceManager ns, ParagraphStyle style, ImportContext ctx)
        {
            if (sb.Length == 0) return;
            var run = new TextRun { Text = sb.ToString() };
            sb.Length = 0;
            // Dans une plage de commentaire (b49) : le premier ouvert gagne
            // (un run ne porte qu'une annotation).
            if (ctx != null && ctx.Active.Count > 0)
            {
                var annotation = ctx.AnnotationFor(ctx.Active[0]);
                if (annotation != null) run.AnnotationId = annotation.Id;
            }

            var rPr = r.SelectSingleNode("w:rPr", ns);
            if (rPr != null)
            {
                if (rPr.SelectSingleNode("w:b", ns) != null)
                {
                    var bold = IsOn(rPr.SelectSingleNode("w:b", ns));
                    if (bold != style.Bold) run.Bold = bold;
                }
                if (rPr.SelectSingleNode("w:i", ns) != null)
                {
                    var italic = IsOn(rPr.SelectSingleNode("w:i", ns));
                    if (italic != style.Italic) run.Italic = italic;
                }
                if (IsOn(rPr.SelectSingleNode("w:u", ns))
                    && Attr(rPr.SelectSingleNode("w:u", ns), "w:val") != "none")
                    run.Underline = true;
                if (IsOn(rPr.SelectSingleNode("w:strike", ns))) run.Strike = true;
                if (IsOn(rPr.SelectSingleNode("w:smallCaps", ns))) run.SmallCaps = true; // 0.50.0
                var fonts = Attr(rPr.SelectSingleNode("w:rFonts", ns), "w:ascii");
                if (!string.IsNullOrEmpty(fonts) && fonts != style.FontFamily) run.FontFamily = fonts;
                double sz;
                if (double.TryParse(Attr(rPr.SelectSingleNode("w:sz", ns), "w:val") ?? "",
                    NumberStyles.Float, CultureInfo.InvariantCulture, out sz) && sz > 0
                    && Math.Abs(PxFromHalfPoints(sz) - style.FontSize) > 0.1)
                    run.FontSize = PxFromHalfPoints(sz);
                var color = Attr(rPr.SelectSingleNode("w:color", ns), "w:val");
                if (!string.IsNullOrEmpty(color) && color != "auto"
                    && "#" + color != (style.Color ?? "")) run.Color = "#" + color;
                var shd = Attr(rPr.SelectSingleNode("w:shd", ns), "w:fill");
                if (!string.IsNullOrEmpty(shd) && shd != "auto") run.Highlight = "#" + shd;
                var highlight = Attr(rPr.SelectSingleNode("w:highlight", ns), "w:val");
                if (highlight != null) run.Highlight = NamedHighlight(highlight) ?? run.Highlight;
                if (IsOn(rPr.SelectSingleNode("w:noProof", ns))) run.NoProof = true;
            }
            paragraph.Runs.Add(run);
        }

        private static bool IsOn(XmlNode toggle)
        {
            if (toggle == null) return false;
            var val = Attr(toggle, "w:val");
            return val == null || (val != "0" && val != "false" && val != "none");
        }

        private static string FromJc(string jc)
        {
            if (jc == "center") return "center";
            if (jc == "right" || jc == "end") return "right";
            if (jc == "both" || jc == "distribute") return "justify";
            return "left";
        }

        private static string NamedHighlight(string name)
        {
            switch (name)
            {
                case "yellow": return "#FFFF00";
                case "green": return "#00FF00";
                case "cyan": return "#00FFFF";
                case "magenta": return "#FF00FF";
                case "red": return "#FF0000";
                case "blue": return "#0000FF";
                case "lightGray": return "#D3D3D3";
                case "darkGray": return "#A9A9A9";
                default: return null;
            }
        }
    }
}
