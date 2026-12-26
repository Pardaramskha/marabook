using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C103 — le chantier des images (05/12/2026), suite : les
    /// correctifs du lot B (ombre et bordure au TRACÉ d'une image détourée,
    /// curseur d'ombre suivi à la valeur près), B3 bis (style des légendes,
    /// numérotation des figures, table des illustrations) et le lot C — fond
    /// perdu, hors-texte (pleine page, double page), ancrages (haut, bas, dans
    /// la ligne, bord extérieur / intérieur et marge extérieure en miroir),
    /// habillage au contour, veuves et orphelines autour des images.</summary>
    public static class ImagesLotCTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C103 — images : tracé des PNG détourés, légendes numérotées, lot C (fond perdu, hors-texte, ancrages, contour, veuves) (05/12)");
            Trace(t);
            Slider(t);
            Captions(t);
            Figures(t);
            Pins(t);
            Inline(t);
            Plates(t);
            Bleed(t);
            Contour(t);
            Widows(t);
            Persistence(t);
            Folds(t);
        }

        // ------------------------------------------------------------ aides

        private static readonly byte[] PngHead = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };

        private static byte[] Png(int width, int height, int salt)
        {
            var bytes = new byte[40];
            Array.Copy(PngHead, bytes, PngHead.Length);
            bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16); bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
            bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16); bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;
            bytes[24] = 8; bytes[25] = 6; // RVBA : elle peut porter de la transparence
            bytes[39] = (byte)salt;
            return bytes;
        }

        /// <summary>Un disque opaque sur fond transparent, de 64 px de côté (rayon 28).</summary>
        private static AlphaPlane Disc()
        {
            var alpha = new byte[64 * 64];
            for (var y = 0; y < 64; y++)
                for (var x = 0; x < 64; x++)
                {
                    var dx = x + 0.5 - 32;
                    var dy = y + 0.5 - 32;
                    alpha[y * 64 + x] = dx * dx + dy * dy <= 28 * 28 ? (byte)255 : (byte)0;
                }
            return AlphaPlane.From(alpha, 64, 64, 512);
        }

        private const string Filler = "Le vent tournait sur la lande et les herbes hautes pliaient sous lui comme une mer lente. ";

        private static TextDocument Document(int paragraphs, TextRun image, int anchorParagraph = 0)
        {
            var document = new TextDocument();
            for (var i = 0; i < paragraphs; i++)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = Filler + Filler + Filler });
                if (i == anchorParagraph && image != null) paragraph.Runs.Add(image);
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }

        private static CompositionEngine Compose(Project project, TextDocument document, int folioOffset = 0, PageSetup setup = null, StyleSheet styles = null)
        {
            var engine = new CompositionEngine(document, styles ?? StyleSheet.CreateDefault(), setup ?? new PageSetup(), project, true, new StubGlyphMetrics());
            engine.FolioOffset = folioOffset;
            engine.ComposeAll();
            return engine;
        }

        private static PlacedImage First(CompositionEngine engine, out int pageIndex)
        {
            for (var k = 0; k < engine.Current.Pages.Count; k++)
                if (engine.Current.Pages[k].Images.Count > 0) { pageIndex = k; return engine.Current.Pages[k].Images[0]; }
            pageIndex = -1;
            return null;
        }

        private static bool Near(double a, double b) { return Math.Abs(a - b) < 0.05; }

        private static double ContentBottom(CompositionEngine engine)
        {
            return engine.Current.PageHeightPx - engine.Current.BottomPx;
        }

        private static string CaptionOf(PlacedImage image)
        {
            var text = new StringBuilder();
            if (image == null || image.CaptionLines == null) return "";
            foreach (var placed in image.CaptionLines)
                foreach (var piece in placed.Line.Pieces)
                    if (piece.Text != null) text.Append(piece.Text);
            return text.ToString();
        }

        private static int CountOf(string text, string what)
        {
            var count = 0;
            for (var i = text.IndexOf(what, StringComparison.Ordinal); i >= 0; i = text.IndexOf(what, i + what.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        // ------------------------------------------------------------ le tracé (correctif du lot B)

        private sealed class FlatCodec : IImageCodec
        {
            public bool TryGetSize(byte[] bytes, out int width, out int height)
            {
                if (ImageHeader.TryReadSize(bytes, out width, out height) && height > 0) return true;
                width = 2;
                height = 2;
                return true;
            }

            public byte[] ToRgb24(byte[] bytes, double maxWidthPx, out int width, out int height) { width = 0; height = 0; return null; }
            public byte[] ToPng(byte[] bytes) { return null; }
            public byte[] Optimize(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }
            public byte[] Faithful(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }

            public byte[] ToRgb24Alpha(byte[] bytes, double maxWidthPx, out int width, out int height, out byte[] alpha)
            {
                width = 2;
                height = 2;
                alpha = null;
                return new byte[] { 200, 10, 10, 10, 200, 10, 10, 10, 200, 90, 90, 90 };
            }
        }

        private static void Trace(Harness t)
        {
            var disc = Disc();
            t.Check(disc != null && disc.Width == 64, "un PNG détouré a un plan de transparence");
            var opaque = new byte[64 * 64];
            for (var i = 0; i < opaque.Length; i++) opaque[i] = 255;
            t.Check(AlphaPlane.From(opaque, 64, 64, 512) == null && !AlphaPlane.HasHoles(opaque), "une image opaque n'en a pas : rien ne change pour elle");
            t.Check(!ImageHeader.MayHaveAlpha(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46 }), "un JPEG ne peut pas être détouré : il n'est même pas décodé pour le savoir");
            t.Check(ImageHeader.MayHaveAlpha(Png(10, 10, 0)), "un PNG RVBA peut l'être");

            var frame = ImageFrame.Of(new ImageLayout { Framed = true, Width = 100, Height = 100 }, new Box(10, 20, 100, 100), 64, 64);
            var silhouette = ImageSilhouette.Of(disc, frame, 1, 12);
            Func<byte[], double, double, int> at = delegate(byte[] plane, double x, double y)
            {
                return plane[(silhouette.Pad + (int)y) * silhouette.Width + silhouette.Pad + (int)x];
            };
            t.Check(at(silhouette.Mask, 50, 50) > 200 && at(silhouette.Mask, 3, 3) < 20, "le tracé suit le disque : plein au centre, vide dans le coin du cadre");
            t.Check(!silhouette.IsEmpty, "…et n'est pas vide");
            var shadow = silhouette.Shadow(8);
            // Le disque a 43,75 px de rayon dans un cadre de 100 : à 47 px du centre, on est dehors.
            t.Check(at(silhouette.Mask, 97, 50) < 20 && at(shadow, 96, 50) > 4, "l'OMBRE déborde le tracé du disque…");
            t.Check(at(shadow, 2, 2) < at(shadow, 96, 50), "…et pas le coin du cadre, loin du disque");
            var ring = silhouette.Ring(3);
            t.Check(at(ring, 95, 50) > 120 && at(ring, 50, 50) == 0, "la BORDURE est un liseré à l'extérieur du tracé, rien sous l'image");
            t.Check(at(ring, 99, 50) == 0 && at(ring, 2, 2) == 0, "…de l'épaisseur demandée, pas un rectangle autour du cadre");

            // Le PDF : l'ombre et la bordure d'une image détourée sont des aplats portés par un masque doux.
            var saved = Platform.Images;
            Platform.Images = new FlatCodec();
            try
            {
                var project = Project.CreateNew();
                var id = project.AddImage(Png(64, 64, 1), ".png");
                var plain = project.AddImage(Png(64, 64, 2), ".png");
                project.FindImage(id).SetAlpha(Disc());
                project.FindImage(plain).SetAlpha(null);
                var rgb = new PdfExportOptions();
                var layout = new ImageLayout { Width = 120, Height = 120, Framed = true, Shadow = 0.8, BorderWidth = 3, BorderColor = "#336699" };
                var traced = Pdf(project, rgb, new TextRun { ImageId = id, Image = layout.Clone() });
                var boxed = Pdf(project, rgb, new TextRun { ImageId = plain, Image = layout.Clone() });
                t.Check(CountOf(traced, "/SMask") >= 2, "PDF d'une image détourée : l'ombre et le liseré portent chacun leur masque doux");
                t.Check(CountOf(traced, "/Subtype /Image") > CountOf(boxed, "/Subtype /Image") - 1 && traced != boxed, "…ce n'est pas le PDF de la même image opaque, dont la bordure reste un tracé");
                var icc = IccProfiles.Embedded();
                var pdfx = new PdfExportOptions { Cmyk = true, PdfX = true, Title = "Essai", IccProfile = icc == null ? null : icc.Bytes };
                var flat = Pdf(project, pdfx, new TextRun { ImageId = id, Image = layout.Clone() });
                t.Check(!flat.Contains("/SMask") && !flat.Contains("/ExtGState") && CountOf(flat, "/Subtype /Image") >= 1,
                    "PDF/X-1a : ombre, liseré et image détourée fondus sur le blanc, sans masque ni transparence");
                var bare = Pdf(project, rgb, new TextRun { ImageId = id, Image = new ImageLayout { Width = 120, Height = 120, Framed = true } });
                t.Check(CountOf(bare, "/Subtype /Image") <= 2, "sans ombre ni bordure, une image détourée reste UNE image (et son masque)");
            }
            finally { Platform.Images = saved; }
        }

        private static string Pdf(Project project, PdfExportOptions options, TextRun image)
        {
            var engine = Compose(project, Document(2, image));
            return Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { new PdfPart { Composition = engine.Current } }, options));
        }

        /// <summary>Les opérateurs des pages d'un PDF : ses flux compressés, décompressés et mis bout à bout (les images n'y sont que du bruit).</summary>
        internal static string Operators(string pdf)
        {
            var latin = Encoding.GetEncoding(28591);
            var bytes = latin.GetBytes(pdf);
            var text = new StringBuilder();
            var at = 0;
            while (true)
            {
                var start = pdf.IndexOf("stream\n", at, StringComparison.Ordinal);
                if (start < 0) break;
                start += 7;
                var end = pdf.IndexOf("endstream", start, StringComparison.Ordinal);
                if (end < 0) break;
                at = end + 9;
                if (end - start < 4) continue;
                try
                {
                    using (var source = new MemoryStream(bytes, start + 2, end - start - 2))
                    using (var inflate = new System.IO.Compression.DeflateStream(source, System.IO.Compression.CompressionMode.Decompress))
                    using (var target = new MemoryStream())
                    {
                        inflate.CopyTo(target);
                        text.Append(latin.GetString(target.ToArray())).Append('\n');
                    }
                }
                catch { }
            }
            return text.ToString();
        }

        // ------------------------------------------------------------ le curseur d'ombre (correctif du lot B)

        private static void Slider(Harness t)
        {
            var a = new ImageLayout { Width = 100, Height = 80, Framed = true, Shadow = 0.004 };
            var b = a.Clone();
            b.Shadow = 0;
            t.Check(a.SameAs(b) && !a.Identical(b), "un curseur mené à petits pas : SameAs ne voit pas la différence, Identical si");
            t.Check(a.Identical(a.Clone()), "…et un placement est identique à sa copie");
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 3), ".png");
            int page;
            var with = First(Compose(project, Document(3, new TextRun { ImageId = id, Image = a })), out page);
            var without = First(Compose(project, Document(3, new TextRun { ImageId = id, Image = b })), out page);
            t.Check(with.Look != without.Look, "l'empreinte du dessin suit l'ombre à la valeur près : la page se redessine quand elle revient à zéro");
        }

        // ------------------------------------------------------------ B3 bis : le style des légendes

        private static void Captions(Harness t)
        {
            var styles = StyleSheet.CreateDefault();
            var before = styles.Styles.Count;
            var caption = styles.CaptionStyle();
            t.Check(caption.Id == StyleSheet.CaptionId && caption.Italic && caption.Align == "center" && styles.Styles.Count == before,
                "le style des légendes d'office : italique, centré — sans rien ajouter à la feuille");
            t.Check(Near(caption.FontSize, styles.FootnoteStyle().FontSize), "…au corps des notes, comme avant");
            var ensured = styles.EnsureCaptionStyle();
            t.Check(styles.Find(StyleSheet.CaptionId) == ensured && styles.EnsureCaptionStyle() == ensured && styles.Styles.Count == before + 1,
                "« Style des légendes… » le crée dans la feuille, une seule fois");

            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 4), ".png");
            Func<StyleSheet, PlacedImage> compose = delegate(StyleSheet sheet)
            {
                int page;
                return First(Compose(project, Document(3, new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 120, Caption = "La lande au matin", Credit = "A. Nonyme" } }), 0, null, sheet), out page);
            };
            var usual = compose(StyleSheet.CreateDefault());
            ensured.FontSize = ensured.FontSize * 2;
            if (ensured.LineHeight > 1) ensured.LineHeight = ensured.LineHeight * 2;
            var bigger = compose(styles);
            t.Check(usual.CaptionLines != null && bigger.CaptionLines != null && bigger.CaptionLines[0].Line.Height > usual.CaptionLines[0].Line.Height * 1.5,
                "une légende suit SON style : doublé, sa ligne double");
            t.Check(bigger.Hold.Height > usual.Hold.Height + 5, "…et l'emprise de l'image grandit avec elle");
            t.Check(CaptionOf(usual).Contains("lande") && CaptionOf(usual).Contains("Nonyme"), "la légende et le crédit se composent toujours sous l'image");
        }

        // ------------------------------------------------------------ B3 bis : figures et table des illustrations

        private static void Figures(Harness t)
        {
            var layout = new ImageLayout { Caption = "La gare", Numbered = true };
            t.Equal("Figure 3 — La gare", layout.CaptionText(3), "une légende numérotée : « Figure 3 — … »");
            t.Equal("La gare", layout.CaptionText(0), "sans numéro : la légende seule");
            t.Equal("Figure 7", new ImageLayout { Numbered = true }.CaptionText(7), "numérotée sans légende : « Figure 7 »");
            t.Equal("La gare", new ImageLayout { Caption = "La gare" }.CaptionText(4), "une légende non numérotée ne prend pas de numéro");
            t.Check(new ImageLayout { Numbered = true }.HasCaption && !new ImageLayout().HasCaption, "une image numérotée a une légende, même sans texte");

            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 5), ".png");
            var document = Document(6, null);
            var first = new TextRun { ImageId = id, Image = new ImageLayout { Width = 120, Height = 80, Caption = "Une", Numbered = true } };
            var silent = new TextRun { ImageId = id, Image = new ImageLayout { Width = 120, Height = 80, Caption = "Sans numéro" } };
            var second = new TextRun { ImageId = id, Image = new ImageLayout { Width = 120, Height = 80, Numbered = true } };
            document.Paragraphs[0].Runs.Add(first);
            document.Paragraphs[1].Runs.Add(silent);
            document.Paragraphs[2].Runs.Add(second);
            t.Equal(2, ImageFigures.Count(document), "deux figures numérotées dans le document");
            var engine = Compose(project, document);
            var found = new Dictionary<TextRun, PlacedImage>();
            foreach (var page in engine.Current.Pages)
                foreach (var image in page.Images) found[image.Run] = image;
            t.Check(found.Count == 3 && found[first].Figure == 1 && found[silent].Figure == 0 && found[second].Figure == 2,
                "les figures se numérotent dans l'ordre du texte ; une image non numérotée ne compte pas");
            t.Check(CaptionOf(found[first]).Contains("Figure") && CaptionOf(found[first]).Contains("1") && CaptionOf(found[second]).Contains("2") && !CaptionOf(found[silent]).Contains("Figure"),
                "…et leur légende le dit");
            var later = new CompositionEngine(document, StyleSheet.CreateDefault(), new PageSetup(), project, true, new StubGlyphMetrics());
            later.FigureOffset = 5;
            later.ComposeAll();
            PlacedImage shifted = null;
            foreach (var page in later.Current.Pages)
                foreach (var image in page.Images)
                    if (ReferenceEquals(image.Run, second)) shifted = image;
            t.Check(shifted != null && shifted.Figure == 7, "dans un livre, la numérotation reprend après les figures des écrits d'avant");
            t.Check(found[second].Look != shifted.Look, "…et la page se redessine quand le numéro change");

            // D'un écrit à l'autre du livre.
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre", Book = new BookInfo() };
            var one = new BinderItem { Kind = ItemKind.Text, Title = "Un", Document = document, Parent = book };
            var two = new BinderItem { Kind = ItemKind.Text, Title = "Deux", Document = Document(2, new TextRun { ImageId = id, Image = new ImageLayout { Numbered = true } }), Parent = book };
            book.Children.Add(one);
            book.Children.Add(two);
            t.Check(ImageFigures.Offset(book, one) == 0 && ImageFigures.Offset(book, two) == 2, "le deuxième écrit du livre commence à la figure 3");
            t.Equal(0, ImageFigures.Offset(book, new BinderItem { Kind = ItemKind.Text }), "un écrit qui n'est pas du livre : aucun décalage");

            // La table des illustrations.
            t.Check(ExtraPages.IsDynamicKind(ExtraPages.KindFigures) && ExtraPages.SectionOfKind(ExtraPages.KindFigures) == ExtraPages.SectionAnnex,
                "la table des illustrations est une annexe, rebâtie d'après le livre");
            var table = new TextDocument();
            ExtraPages.FillFigures(table, new List<ExtraPages.FigureEntry>
            {
                new ExtraPages.FigureEntry { Label = "Figure 1 — La gare", Credit = "A. Nonyme", Folio = 12 },
                new ExtraPages.FigureEntry { Label = "Hors pagination", Folio = 0 }
            }, 30);
            var flat = new StringBuilder();
            foreach (var paragraph in table.Paragraphs)
            {
                foreach (var run in paragraph.Runs) flat.Append(run.Text);
                flat.Append('\n');
            }
            var all = flat.ToString();
            t.Check(all.ToUpperInvariant().Contains("TABLE DES ILLUSTRATIONS") && all.Contains("La gare (A. Nonyme) .") && all.Contains(". 12\n"),
                "elle liste chaque illustration, son crédit, ses points de conduite et son folio");
            t.Check(all.Contains("Hors pagination\n"), "…sans numéro de page pour un écrit hors pagination");
            var empty = new TextDocument();
            ExtraPages.FillFigures(empty, new List<ExtraPages.FigureEntry>(), 30);
            var hint = "";
            foreach (var paragraph in empty.Paragraphs) foreach (var run in paragraph.Runs) hint += run.Text;
            t.Check(hint.Contains("légende"), "vide, elle dit comment elle se remplit");
        }

        // ------------------------------------------------------------ C4 : les ancrages

        private static void Pins(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 6), ".png");
            int page;
            Func<ImageLayout, int, PageSetup, CompositionEngine> compose = delegate(ImageLayout layout, int folio, PageSetup setup)
            {
                return Compose(project, Document(4, new TextRun { ImageId = id, Image = layout }, 1), folio, setup);
            };

            var top = compose(new ImageLayout { Width = 150, Height = 100, Framed = true, PinV = ImageLayout.PinTop, Wrap = ImageLayout.WrapAround }, 0, null);
            var placed = First(top, out page);
            t.Check(placed != null && page == 0 && Near(placed.Hold.Y, top.Current.TopPx) && !placed.Attached, "ancrée en haut : collée au haut de la zone de texte de sa page, quelle que soit sa ligne");
            var bottom = compose(new ImageLayout { Width = 150, Height = 100, Framed = true, PinV = ImageLayout.PinBottom, Caption = "Bas" }, 0, null);
            placed = First(bottom, out page);
            t.Check(placed != null && Near(placed.Hold.Bottom, ContentBottom(bottom)), "ancrée en bas : son emprise, légende comprise, finit au bas de la zone de texte");
            var dormant = compose(new ImageLayout { Width = 150, Height = 100, PinV = ImageLayout.PinTop, PinH = ImageLayout.PinOuter, Plate = ImageLayout.PlatePage }, 0, null);
            placed = First(dormant, out page);
            t.Check(placed != null && placed.Attached && !placed.Plate && dormant.Current.Pages.Count == compose(new ImageLayout { Width = 150, Height = 100 }, 0, null).Current.Pages.Count,
                "sur une image SIMPLE, ancrages et hors-texte dorment : elle reste sous sa ligne");

            // En miroir : page de droite (folio 1), page de gauche (folio 2).
            var recto = compose(new ImageLayout { Width = 150, Height = 100, Framed = true, PinH = ImageLayout.PinOuter }, 0, null);
            var verso = compose(new ImageLayout { Width = 150, Height = 100, Framed = true, PinH = ImageLayout.PinOuter }, 1, null);
            var onRecto = First(recto, out page);
            var onVerso = First(verso, out page);
            var rectoLeft = recto.Current.LeftPxFor(0);
            var versoLeft = verso.Current.LeftPxFor(0);
            var width = recto.Current.Setup.ContentWidthPx;
            t.Check(Near(onRecto.Rect.Right, rectoLeft + width) && Near(onVerso.Rect.X, versoLeft),
                "bord extérieur : à droite sur une page de droite, à gauche sur une page de gauche");
            var innerRecto = First(compose(new ImageLayout { Width = 150, Height = 100, Framed = true, PinH = ImageLayout.PinInner }, 0, null), out page);
            var innerVerso = First(compose(new ImageLayout { Width = 150, Height = 100, Framed = true, PinH = ImageLayout.PinInner }, 1, null), out page);
            t.Check(Near(innerRecto.Rect.X, rectoLeft) && Near(innerVerso.Rect.Right, versoLeft + width), "bord intérieur : côté reliure, l'inverse");
            t.Check(onRecto.Attached, "un ancrage horizontal seul laisse l'image sous sa ligne");

            // La marge extérieure : à côté du texte, qui garde toute sa largeur.
            var wide = new PageSetup { MarginRightMm = 55, MarginLeftMm = 25 };
            var margin = compose(new ImageLayout { Width = 120, Height = 90, Framed = true, PinH = ImageLayout.PinMargin }, 0, wide);
            placed = First(margin, out page);
            var marginLeft = margin.Current.LeftPxFor(page);
            var marginWidth = margin.Current.Setup.ContentWidthPx;
            t.Check(placed != null && placed.Rect.X >= marginLeft + marginWidth + 1 && placed.Rect.Right <= margin.Current.PageWidthPx - 5,
                "marge extérieure : l'image tient dans la marge, hors de la colonne");
            var bare = Compose(project, Document(4, null), 0, wide);
            t.Equal(bare.Current.Pages[0].Lines.Count, margin.Current.Pages[0].Lines.Count, "…et le texte ne s'écarte pas : autant de lignes que sans elle");
            var marginVerso = compose(new ImageLayout { Width = 120, Height = 90, Framed = true, PinH = ImageLayout.PinMargin }, 1, wide);
            placed = First(marginVerso, out page);
            t.Check(placed != null && placed.Rect.Right <= marginVerso.Current.LeftPxFor(page) - 1 && placed.Rect.X >= 5, "sur une page de gauche, elle est dans la marge de gauche");
            var narrow = new PageSetup { MarginRightMm = 6, MarginLeftMm = 25 };
            var fallback = compose(new ImageLayout { Width = 120, Height = 90, Framed = true, PinH = ImageLayout.PinMargin }, 0, narrow);
            placed = First(fallback, out page);
            t.Check(placed != null && Near(placed.Rect.Right, fallback.Current.LeftPxFor(page) + fallback.Current.Setup.ContentWidthPx),
                "une marge trop étroite : l'image se range au bord extérieur de la colonne");
        }

        // ------------------------------------------------------------ C4 : dans la ligne

        private static void Inline(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 7), ".png");
            var document = new TextDocument();
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = "Avant " });
            var run = new TextRun { ImageId = id, Image = new ImageLayout { Width = 60, Height = 40, Framed = true, PinV = ImageLayout.PinLine } };
            paragraph.Runs.Add(run);
            paragraph.Runs.Add(new TextRun { Text = " après, sur la même ligne." });
            document.Paragraphs.Add(paragraph);
            var engine = Compose(project, document);
            int page;
            var placed = First(engine, out page);
            var line = engine.Current.Pages[0].Lines[0];
            t.Check(placed != null && placed.Inline && placed.Fixed && placed.Through, "une image dans la ligne : posée par la composition, le texte ne la contourne pas");
            t.Check(Near(placed.Rect.Width, 60) && Near(placed.Rect.Height, 40), "…à la taille de son cadre");
            t.Check(line.Line.Height >= 40 && Near(placed.Rect.Bottom, line.Y + line.Line.Ascent), "la ligne se hausse pour elle, qui se pose sur la ligne de base");
            var left = engine.Current.LeftPxFor(0);
            double before = -1, after = -1;
            foreach (var piece in line.Line.Pieces)
            {
                if (piece.Text == "Avant") before = left + piece.Origin.X;
                if (piece.Text == "après,") after = left + piece.Origin.X;
            }
            t.Check(before >= 0 && after > 0 && placed.Rect.X > before && after >= placed.Rect.Right - 0.5 && engine.Current.Pages[0].Lines.Count == 1,
                "le texte continue après elle, sur la même ligne");
            var free = Compose(project, PivotEdit.Clone(document));
            run.Image.PinV = null;
            var back = Compose(project, document);
            placed = First(back, out page);
            t.Check(placed != null && !placed.Inline && back.Current.Pages[0].Lines[0].Line.Height < 40, "l'ancrage retiré, la ligne reprend sa hauteur et l'image passe dessous");
            t.Check(free.Current.Pages.Count == 1, "(un document cloné se compose de même)");
        }

        // ------------------------------------------------------------ C2, C3 : les hors-texte

        private static void Plates(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 8), ".png");
            var plain = Compose(project, Document(4, null));
            var bleed = ImageLayout.BleedPx;

            var area = Compose(project, Document(4, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Plate = ImageLayout.PlateArea, Caption = "Seule" } }));
            t.Equal(plain.Current.Pages.Count + 1, area.Current.Pages.Count, "hors-texte : une page de plus");
            var page = area.Current.Pages[1];
            t.Check(page.IsPlate && page.Lines.Count == 0 && page.Images.Count == 1 && area.Current.Pages[0].Images.Count == 0,
                "…qui ne porte que l'image, juste après la page de son ancre");
            t.Equal(plain.Current.Pages[0].Lines.Count, area.Current.Pages[0].Lines.Count, "le texte de la page d'avant n'en est pas dérangé");
            var image = page.Images[0];
            var left = area.Current.LeftPxFor(1);
            var width = area.Current.Setup.ContentWidthPx;
            t.Check(image.Plate && image.Fixed && Near(image.Rect.Width, width) && Near(image.Rect.X, left), "dans les marges : elle prend toute la largeur de la zone de texte");
            t.Check(Near(image.Rect.Width / image.Rect.Height, 1.5) && image.CaptionLines != null && image.Hold.Bottom <= ContentBottom(area) + 0.5,
                "…à ses proportions, sa légende dessous, le tout dans la zone");

            var full = Compose(project, Document(4, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Plate = ImageLayout.PlatePage, Corner = 12, BorderWidth = 3, Shadow = 0.5, Rotation = 20 } }));
            image = full.Current.Pages[1].Images[0];
            t.Check(Near(image.Rect.X, -bleed) && Near(image.Rect.Y, -bleed) && Near(image.Rect.Right, full.Current.PageWidthPx + bleed) && Near(image.Rect.Bottom, full.Current.PageHeightPx + bleed),
                "pleine page : le cadre couvre la page et 5 mm de fond perdu de chaque côté");
            t.Check(Near(image.Frame.Rotation, 0) && Near(image.Frame.Corner, 0) && Near(image.Frame.BorderWidth, 0) && Near(image.Frame.Shadow, 0),
                "…sans rotation, coins, bordure ni ombre");
            t.Check(image.Frame.Content.Width >= image.Rect.Width - 0.5 && image.Frame.Content.Height >= image.Rect.Height - 0.5, "…l'image la remplit (rognée à ses proportions)");

            // Double page : l'ancre est sur une page de droite (folio 1) → les deux pages suivent aussitôt.
            var spread = Compose(project, Document(4, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Plate = ImageLayout.PlateSpread } }));
            t.Equal(plain.Current.Pages.Count + 2, spread.Current.Pages.Count, "double page : deux pages de plus");
            var leftSide = spread.Current.Pages[1].Images[0];
            var rightSide = spread.Current.Pages[2].Images[0];
            var pageWidth = spread.Current.PageWidthPx;
            t.Check(spread.Current.FolioOf(1) % 2 == 0 && spread.Current.Pages[1].IsPlate && spread.Current.Pages[2].IsPlate, "…qui commencent sur une page de gauche");
            t.Check(ReferenceEquals(leftSide.Run, rightSide.Run) && Near(leftSide.Rect.Width, 2 * pageWidth + 2 * bleed) && Near(leftSide.Rect.X, -bleed) && Near(rightSide.Rect.X, -bleed - pageWidth),
                "le même cadre, large de deux pages, vu de chacune : la moitié gauche puis la moitié droite");
            t.Check(leftSide.Look != rightSide.Look, "…deux dessins différents");

            // L'ancre sur une page de GAUCHE (folio 2) : la page suivante est une page de droite.
            var waitingDoc = Document(40, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Plate = ImageLayout.PlateSpread } });
            var waiting = Compose(project, waitingDoc, 1);
            var plainLong = Compose(project, Document(40, null), 1);
            t.Check(plainLong.Current.Pages.Count >= 2, "(le texte d'essai tient sur plusieurs pages)");
            t.Check(!waiting.Current.Pages[1].IsPlate && waiting.Current.Pages[1].Lines.Count > 0 && waiting.Current.Pages[2].IsPlate && waiting.Current.Pages[3].IsPlate,
                "ancrée sur une page de gauche, la double page ATTEND : le texte continue sur la page de droite, elle vient après");
            t.Check(waiting.Current.FolioOf(2) % 2 == 0, "…sur la page de gauche suivante");
            var lone = Compose(project, Document(1, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Plate = ImageLayout.PlateSpread } }), 1);
            t.Check(lone.Current.Pages.Count == 4 && lone.Current.Pages[1].Lines.Count == 0 && !lone.Current.Pages[1].IsPlate && lone.Current.Pages[2].IsPlate && lone.Current.Pages[3].IsPlate,
                "au bout du texte, une page blanche l'amène sur une page de gauche");

            // Deux hors-texte de suite gardent leur ordre.
            var twice = Document(4, new TextRun { ImageId = id, Image = new ImageLayout { Framed = true, Plate = ImageLayout.PlatePage, Name = "premier" } });
            twice.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Framed = true, Plate = ImageLayout.PlateArea, Name = "second" } });
            var both = Compose(project, twice);
            t.Check(both.Current.Pages.Count == plain.Current.Pages.Count + 2 && both.Current.Pages[1].Images[0].Run.Image.Name == "premier" && both.Current.Pages[2].Images[0].Run.Image.Name == "second",
                "deux hors-texte ancrés sur la même page : chacun sa page, dans l'ordre du texte");
        }

        // ------------------------------------------------------------ C1 : le fond perdu

        private static void Bleed(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 9), ".png");
            int page;
            var bleed = ImageLayout.BleedPx;
            t.Check(Near(bleed, 5 * PageSetup.PxPerMm), "le fond perdu d'une image : 5 mm");
            var framed = Compose(project, Document(3, new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 120, Framed = true, Free = true, X = -900, Y = -900 } }));
            var placed = First(framed, out page);
            t.Check(Near(placed.Rect.X, -bleed) && Near(placed.Rect.Y, -bleed), "un cadre libre mené au coin de la page le dépasse du fond perdu, pas davantage");
            var simple = Compose(project, Document(3, new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 120, Free = true, X = -900, Y = -900 } }));
            placed = First(simple, out page);
            t.Check(Near(placed.Rect.X, 0) && Near(placed.Rect.Y, 0), "une image SIMPLE en placement libre reste dans la page, comme avant");
            var inside = Compose(project, Document(3, new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 120, Framed = true, X = -900, Y = 10 } }));
            placed = First(inside, out page);
            t.Check(Near(placed.Rect.X, inside.Current.LeftPxFor(page)), "un cadre qui n'est pas libre reste dans la zone de texte");

            var saved = Platform.Images;
            Platform.Images = new FlatCodec();
            try
            {
                var spilled = Pdf(project, new PdfExportOptions(), new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 120, Framed = true, Free = true, X = -900, Y = -900 } });
                var kept = Pdf(project, new PdfExportOptions(), new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 120, Framed = true, Free = true, X = 40, Y = 40 } });
                t.Check(CountOf(Operators(spilled), " re W n") == 1 && CountOf(Operators(kept), " re W n") == 0, "PDF : une image qui dépasse la page est coupée au bord du fond perdu de l'export ; les autres ne sont pas touchées");
            }
            finally { Platform.Images = saved; }
        }

        // ------------------------------------------------------------ C6 : l'habillage au contour

        private static void Contour(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(64, 64, 10), ".png");
            var solid = project.AddImage(Png(64, 64, 11), ".png");
            project.FindImage(id).SetAlpha(Disc());
            project.FindImage(solid).SetAlpha(null);
            int page;
            Func<string, string, CompositionEngine> compose = delegate(string image, string wrap)
            {
                return Compose(project, Document(5, new TextRun { ImageId = image, Image = new ImageLayout { Width = 300, Height = 300, Framed = true, X = 0, Y = 60, Wrap = wrap } }));
            };
            var contour = compose(id, ImageLayout.WrapContour);
            var around = compose(id, ImageLayout.WrapAround);
            var placed = First(contour, out page);
            t.Check(placed != null && placed.Wrap && placed.ContourLefts != null && placed.ContourLefts.Length > 100, "au contour : l'image porte l'emprise de son tracé, bande par bande");
            double x0, x1, c0, c1;
            var middle = placed.ContourSpan(placed.Rect.Y + 150, 10, out c0, out c1);
            var high = placed.ContourSpan(placed.Rect.Y + 30, 10, out x0, out x1);
            t.Check(middle && high && c1 - c0 > x1 - x0 + 40, "le disque est plus large au milieu qu'en haut");
            t.Check(c0 >= placed.Rect.X - 1 && c1 <= placed.Rect.Right + 1 && c1 - c0 < 280, "…et plus étroit que son cadre");
            double none0, none1;
            t.Check(!placed.ContourSpan(placed.Rect.Y - 60, 10, out none0, out none1), "au-dessus de l'image, rien à contourner");

            // Le texte : près du haut du disque, la ligne commence plus à gauche qu'autour du cadre.
            Func<CompositionEngine, double, double> firstX = delegate(CompositionEngine engine, double y)
            {
                var best = double.MaxValue;
                foreach (var line in engine.Current.Pages[0].Lines)
                    if (line.Y <= y && line.Y + line.Line.Height > y)
                        foreach (var piece in line.Line.Pieces)
                            if (piece.Text != null && piece.Origin.X < best) best = piece.Origin.X;
                return best;
            };
            var top = contour.Current.TopPx;
            var nearTop = firstX(contour, top + 60 + 20);
            var boxTop = firstX(around, top + 60 + 20);
            var nearMiddle = firstX(contour, top + 60 + 150);
            t.Check(nearTop < boxTop - 30, "le texte serre le tracé : en haut du disque, la ligne entre dans le cadre");
            t.Check(nearMiddle > nearTop + 30, "…et s'écarte davantage à sa hauteur la plus large");
            t.Check(Total(contour) > 0 && Total(contour) == Total(around), "tout le texte est posé, sans ligne perdue (" + Total(contour) + " / " + Total(around) + ")");

            // Un côté trop étroit pour le texte le long du cadre reste FERMÉ : aucun mot ne s'y glisse au gré du tracé.
            var offset = Compose(project, Document(5, new TextRun { ImageId = id, Image = new ImageLayout { Width = 300, Height = 300, Framed = true, X = 30, Y = 60, Wrap = ImageLayout.WrapContour } }));
            var beside = First(offset, out page);
            var strays = 0;
            foreach (var line in offset.Current.Pages[0].Lines)
            {
                double s0, s1;
                if (!beside.ContourSpan(line.Y, line.Line.Height, out s0, out s1)) continue;
                foreach (var piece in line.Line.Pieces)
                    if (piece.Text != null && offset.Current.LeftPxFor(0) + piece.Origin.X < s0) strays++;
            }
            t.Equal(0, strays, "à 30 px du bord gauche, le côté gauche reste fermé : pas de mots égarés entre la marge et le tracé");

            var opaque = compose(solid, ImageLayout.WrapContour);
            placed = First(opaque, out page);
            var boxed = compose(solid, ImageLayout.WrapAround);
            t.Check(placed != null && placed.Wrap && placed.ContourLefts == null, "une image opaque n'a pas de tracé : le texte contourne son cadre");
            t.Check(Near(firstX(opaque, top + 60 + 20), firstX(boxed, top + 60 + 20)), "…exactement comme « de part et d'autre »");
            var simple = Compose(project, Document(5, new TextRun { ImageId = id, Image = new ImageLayout { Width = 300, Height = 300, X = 0, Y = 60, Wrap = ImageLayout.WrapContour } }));
            placed = First(simple, out page);
            t.Check(placed != null && !placed.Wrap && placed.ContourLefts == null, "sur une image SIMPLE, « au contour » dort : texte au-dessus et en dessous");

            // Déplacée, l'image garde son tracé (décalé), sans le recalculer.
            var moved = Compose(project, Document(5, new TextRun { ImageId = id, Image = new ImageLayout { Width = 300, Height = 300, Framed = true, X = 100, Y = 60, Wrap = ImageLayout.WrapContour } }));
            var shifted = First(moved, out page);
            double m0, m1;
            shifted.ContourSpan(shifted.Rect.Y + 150, 10, out m0, out m1);
            t.Check(Near(m0 - c0, 100) && Near(m1 - c1, 100), "le tracé suit le cadre quand il se déplace");
        }

        private static int Total(CompositionEngine engine)
        {
            var end = 0;
            foreach (var page in engine.Current.Pages)
                foreach (var line in page.Lines)
                    if (line.ParagraphIndex == engine.Current.Paragraphs.Count - 1) end = Math.Max(end, line.Line.End);
            return end;
        }

        // ------------------------------------------------------------ C7 : veuves et orphelines autour des images

        /// <summary>Un texte long dont le bas de la première page est occupé
        /// par une image habillée : les paragraphes qui franchissent la page
        /// passent par la voie ligne à ligne. words règle où tombe la coupure.</summary>
        private static CompositionEngine Tight(Project project, string id, int words, bool allow, out TextDocument document)
        {
            document = new TextDocument();
            var lead = new TextParagraph();
            var text = new StringBuilder();
            for (var i = 0; i < words; i++) text.Append("mot ");
            lead.Runs.Add(new TextRun { Text = text.ToString() });
            document.Paragraphs.Add(lead);
            for (var i = 0; i < 16; i++)
            {
                var paragraph = new TextParagraph { AllowWidows = allow };
                paragraph.Runs.Add(new TextRun { Text = Filler + Filler + Filler + Filler });
                if (i == 0) paragraph.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 140, Height = 520, Framed = true, X = 0, Y = 460, Wrap = ImageLayout.WrapAround } });
                document.Paragraphs.Add(paragraph);
            }
            return Compose(project, document);
        }

        /// <summary>Combien de paragraphes laissent UNE ligne seule de part ou d'autre d'un saut de page.</summary>
        private static int Stragglers(CompositionEngine engine)
        {
            var count = 0;
            var pages = engine.Current.Pages;
            for (var k = 0; k + 1 < pages.Count; k++)
            {
                if (pages[k].Lines.Count == 0 || pages[k + 1].Lines.Count == 0) continue;
                var p = pages[k].Lines[pages[k].Lines.Count - 1].ParagraphIndex;
                if (pages[k + 1].Lines[0].ParagraphIndex != p) continue; // le saut tombe entre deux paragraphes
                int here = 0, there = 0;
                var startsHere = false;
                foreach (var line in pages[k].Lines)
                    if (line.ParagraphIndex == p) { here++; if (line.Line.Start == 0) startsHere = true; }
                foreach (var line in pages[k + 1].Lines)
                    if (line.ParagraphIndex == p) there++;
                var endsThere = k + 2 >= pages.Count || pages[k + 2].Lines.Count == 0 || pages[k + 2].Lines[0].ParagraphIndex != p;
                if (startsHere && here == 1) count++;            // orpheline
                else if (endsThere && there == 1 && here > 1) count++; // veuve
            }
            return count;
        }

        private static void Widows(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 12), ".png");
            var loose = 0;
            var held = 0;
            var marks = 0;
            var disabled = 0;
            var lost = 0;
            for (var words = 0; words < 60; words += 3)
            {
                TextDocument document;
                var free = Tight(project, id, words, true, out document);
                var strict = Tight(project, id, words, false, out document);
                loose += Stragglers(free);
                held += Stragglers(strict);
                foreach (var page in strict.Current.Pages)
                    foreach (var mark in page.WidowMarks) if (!mark.Disabled) marks++;
                foreach (var page in free.Current.Pages)
                    foreach (var mark in page.WidowMarks) if (mark.Disabled) disabled++;
                if (Total(strict) != Total(free)) lost++;
            }
            t.Check(loose > 0, "sans contrôle (paragraphes qui l'autorisent), des lignes restent seules autour de l'image : " + loose);
            t.Equal(0, held, "avec le contrôle, plus aucune veuve ni orpheline à côté d'une image");
            t.Check(marks > 0, "…et chaque correction laisse sa marque de marge");
            t.Check(disabled > 0, "un paragraphe qui autorise l'aberration garde la marque, grisée, pour la rétablir");
            t.Equal(0, lost, "aucune ligne perdue dans l'opération");
        }

        // ------------------------------------------------------------ le .plot

        private static void Persistence(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c103-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var text = project.Category(Project.KeyWritings).Children[0];
                var id = project.AddImage(Png(600, 400, 13), ".png");
                var layout = new ImageLayout
                {
                    Width = 150, Height = 100, Framed = true, Wrap = ImageLayout.WrapContour, Numbered = true, Caption = "Gare",
                    Plate = ImageLayout.PlateSpread, PinV = ImageLayout.PinLine, PinH = ImageLayout.PinMargin
                };
                var simple = new ImageLayout { Width = 80, Height = 60, Numbered = true };
                var plain = new ImageLayout { Width = 80, Height = 60 };
                text.Document = TextDocument.FromPlainText("Images :");
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = layout });
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = simple });
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = plain });
                var path = Path.Combine(dir, "lot-c.plot");
                Marabook.Persistence.PlotFile.Save(project, path);
                var loaded = Marabook.Persistence.PlotFile.Load(path);
                var back = new List<ImageLayout>();
                foreach (var run in loaded.Category(Project.KeyWritings).Children[0].Document.Paragraphs[0].Runs)
                    if (run.ImageId != null) back.Add(run.Image);
                t.Check(back.Count == 3 && back[0].Wrap == ImageLayout.WrapContour && back[0].Numbered && back[0].Plate == ImageLayout.PlateSpread
                    && back[0].PinV == ImageLayout.PinLine && back[0].PinH == ImageLayout.PinMargin && layout.SameAs(back[0]),
                    "le .plot rend l'habillage au contour, la numérotation, le hors-texte et les deux ancrages");
                t.Check(back.Count == 3 && back[1].Numbered && !back[1].Framed, "une image simple numérotée le reste, sans devenir un cadre");
                string json = null;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                    foreach (var entry in zip.Entries)
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                        {
                            var content = reader.ReadToEnd();
                            if (content.Contains("\"iplate\"")) json = content;
                        }
                t.Check(json != null && CountOf(json, "\"iplate\"") == 1 && CountOf(json, "\"ipv\"") == 1 && CountOf(json, "\"iph\"") == 1 && CountOf(json, "\"inum\"") == 2,
                    "une image qui ne s'en sert pas n'écrit aucune de ces clés");
                t.Check(!layout.SameAs(new ImageLayout { Width = 150, Height = 100, Framed = true, Wrap = ImageLayout.WrapContour, Caption = "Gare" }), "…et deux placements qui n'en diffèrent que par là ne sont pas les mêmes");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        // ------------------------------------------------------------ les sections dépliantes du panneau

        private static void Folds(Harness t)
        {
            var saved = AppSettings.ImageFolds;
            try
            {
                AppSettings.ImageFolds = AppSettings.DefaultImageFolds;
                t.Check(AppSettings.ImageFoldOpen("frame") && AppSettings.ImageFoldOpen("texts") && !AppSettings.ImageFoldOpen("look") && !AppSettings.ImageFoldOpen("place"),
                    "le panneau s'ouvre sur « Cadre » et « Légende » ; le reste est replié");
                AppSettings.SetImageFold("look", true);
                AppSettings.SetImageFold("frame", false);
                AppSettings.SetImageFold("look", true);
                t.Check(AppSettings.ImageFoldOpen("look") && !AppSettings.ImageFoldOpen("frame") && AppSettings.ImageFolds == "texts,look", "chaque section se déplie et se replie, son état gardé une seule fois");
                AppSettings.SetImageFold("texts", false);
                AppSettings.SetImageFold("look", false);
                t.Check(AppSettings.ImageFolds == "" && !AppSettings.ImageFoldOpen(""), "tout replié : aucune section ouverte");
            }
            finally { AppSettings.ImageFolds = saved; }
        }
    }
}
