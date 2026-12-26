using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Marabook.Exchange;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C107 — le chantier des images, lot F (07/12/2026) : les exports.
    /// Le rendu d'un cadre en PNG (ce que reçoivent les formats qui ne savent
    /// ni rogner ni tourner). F3 : Word garde l'image et reçoit le cadre —
    /// rognage, rotation, décor, légendes — à l'aller comme au retour. F1 :
    /// l'EPUB en figures (taille relative, flottement, légende). F2 :
    /// OpenDocument et Markdown exportent enfin leurs images.</summary>
    public static class ImagesLotFTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C107 — images, lot F : rendu d'un cadre, Word aller et retour, EPUB en figures, OpenDocument et Markdown avec images (07/12)");
            Encoder(t);
            Render(t);
            Captions(t);
            Word(t);
            WordSections(t);
            EpubFigures(t);
            OpenDocument(t);
            Markdown(t);
        }

        // ------------------------------------------------------------ aides

        private static readonly byte[] PngHead = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };

        /// <summary>Un faux PNG : l'en-tête dit sa taille, le reste est du remplissage.</summary>
        private static byte[] Png(int width, int height, int salt)
        {
            var bytes = new byte[40];
            Array.Copy(PngHead, bytes, PngHead.Length);
            bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16); bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
            bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16); bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;
            bytes[24] = 8; bytes[25] = 6;
            bytes[39] = (byte)salt;
            return bytes;
        }

        /// <summary>Un codec d'essai : toute image se décode en 4 × 2 pixels — la moitié gauche rouge, la droite bleue.</summary>
        private sealed class HalvesCodec : IImageCodec
        {
            public bool TryGetSize(byte[] bytes, out int width, out int height)
            {
                return ImageHeader.TryReadSize(bytes, out width, out height) && height > 0;
            }
            public byte[] ToRgb24(byte[] bytes, double maxWidthPx, out int width, out int height) { width = 0; height = 0; return null; }
            public byte[] ToPng(byte[] bytes) { return null; }
            public byte[] Optimize(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }
            public byte[] Faithful(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }
            public byte[] ToRgb24Alpha(byte[] bytes, double maxWidthPx, out int width, out int height, out byte[] alpha)
            {
                width = 4;
                height = 2;
                alpha = null;
                var rgb = new byte[4 * 2 * 3];
                for (var y = 0; y < 2; y++)
                    for (var x = 0; x < 4; x++)
                    {
                        var o = (y * 4 + x) * 3;
                        if (x < 2) { rgb[o] = 200; rgb[o + 1] = 40; rgb[o + 2] = 0; }
                        else { rgb[o] = 0; rgb[o + 1] = 40; rgb[o + 2] = 200; }
                    }
                return rgb;
            }
        }

        /// <summary>Relit un PNG écrit par PngEncoder : RVBA 8 bits, lignes sans filtre.</summary>
        private static byte[] Decode(byte[] png, out int width, out int height)
        {
            width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            var data = new MemoryStream();
            var at = 8;
            while (at + 8 <= png.Length)
            {
                var length = (png[at] << 24) | (png[at + 1] << 16) | (png[at + 2] << 8) | png[at + 3];
                var type = Encoding.ASCII.GetString(png, at + 4, 4);
                if (type == "IDAT") data.Write(png, at + 8, length);
                at += 12 + length;
            }
            data.Position = 0;
            var raw = new MemoryStream();
            using (var zlib = new ZLibStream(data, CompressionMode.Decompress)) zlib.CopyTo(raw);
            var lines = raw.ToArray();
            var rgba = new byte[width * height * 4];
            for (var y = 0; y < height; y++) Array.Copy(lines, y * (width * 4 + 1) + 1, rgba, y * width * 4, width * 4);
            return rgba;
        }

        private static bool Near(double a, double b, double slack = 0.01) { return Math.Abs(a - b) <= slack; }

        private static string Entry(string path, string name)
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                var entry = zip.GetEntry(name);
                if (entry == null) return null;
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        private static bool WellFormed(string xml)
        {
            try { new XmlDocument().LoadXml(xml); return true; }
            catch (Exception) { return false; }
        }

        private static int Count(string text, string what)
        {
            var count = 0;
            for (var at = text.IndexOf(what, StringComparison.Ordinal); at >= 0; at = text.IndexOf(what, at + what.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        private static TextRun ImageOf(TextDocument document)
        {
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.ImageId != null) return run;
            return null;
        }

        private static string Temp(string name)
        {
            var folder = Path.Combine(Path.GetTempPath(), "marabook-lot-f-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, name);
        }

        private static void Clean(string path)
        {
            try { Directory.Delete(Path.GetDirectoryName(path), true); } catch (Exception) { }
        }

        // ------------------------------------------------------------ le PNG du cœur

        private static void Encoder(Harness t)
        {
            var pixels = new byte[] { 255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 255, 0, 10, 20, 30, 40 };
            var png = PngEncoder.Rgba(pixels, 2, 2);
            int width, height;
            t.Check(png != null && png[0] == 0x89 && png[1] == 'P' && ImageHeader.TryReadSize(png, out width, out height) && width == 2 && height == 2,
                "le cœur écrit un PNG : signature et taille dans l'en-tête");
            var back = Decode(png, out width, out height);
            var same = back.Length == pixels.Length;
            for (var i = 0; same && i < pixels.Length; i++) same = back[i] == pixels[i];
            t.Check(same, "…et ses pixels RVBA se relisent à l'identique");
            t.Check(ImageHeader.MayHaveAlpha(png), "…avec un canal alpha (fond transparent)");
            t.Check(PngEncoder.Rgba(pixels, 3, 2) == null && PngEncoder.Rgba(null, 2, 2) == null, "des pixels manquants : pas de PNG");
        }

        // ------------------------------------------------------------ le rendu d'un cadre

        private static byte[] RenderOf(ImageLayout layout, double width, double height, out int rasterWidth, out int rasterHeight)
        {
            var png = ImageExport.Render(Png(4, 2, 1), layout, width, height, out rasterWidth, out rasterHeight);
            if (png == null) return null;
            int w, h;
            return Decode(png, out w, out h);
        }

        private static void Render(Harness t)
        {
            var saved = Platform.Images;
            Platform.Images = new HalvesCodec();
            try
            {
                int w, h;
                // Un cadre carré sur une image deux fois plus large que haute : il n'en montre que la moitié.
                var left = RenderOf(new ImageLayout { Framed = true, PanX = 0 }, 100, 100, out w, out h);
                t.Check(w == 100 && h == 100, "un cadre de 100 × 100 se rend en 100 × 100 (l'image n'a pas plus de pixels à donner)");
                var mid = (50 * 100 + 50) * 4;
                t.Check(left[mid] == 200 && left[mid + 2] == 0 && left[mid + 3] == 255, "calé à gauche, le cadre rogné montre la moitié rouge");
                var right = RenderOf(new ImageLayout { Framed = true, PanX = 1 }, 100, 100, out w, out h);
                t.Check(right[mid] == 0 && right[mid + 2] == 200, "calé à droite, la moitié bleue");
                var mirrored = RenderOf(new ImageLayout { Framed = true, PanX = 0, FlipH = true }, 100, 100, out w, out h);
                t.Check(mirrored[mid] == 0 && mirrored[mid + 2] == 200, "en miroir, la gauche du cadre montre la droite de l'image");

                // « Adapter » : l'image entière flotte dans son cadre, le reste est transparent.
                var whole = RenderOf(new ImageLayout { Framed = true, Fit = ImageLayout.FitWhole }, 100, 100, out w, out h);
                t.Check(whole[(5 * 100 + 50) * 4 + 3] == 0 && whole[(50 * 100 + 20) * 4 + 3] == 255 && whole[(50 * 100 + 20) * 4] == 200 && whole[(50 * 100 + 80) * 4 + 2] == 200,
                    "« adapter » : l'image entière au milieu du cadre, du transparent au-dessus et en dessous");

                // La rotation : le PNG a la taille de l'emprise du cadre tourné.
                var turned = RenderOf(new ImageLayout { Framed = true, Rotation = 90 }, 100, 50, out w, out h);
                t.Check(w == 50 && h == 100, "un cadre de 100 × 50 tourné d'un quart de tour se rend en 50 × 100");
                t.Check(turned[(10 * 50 + 25) * 4] == 200 && turned[(90 * 50 + 25) * 4 + 2] == 200, "…la gauche de l'image passée en haut, sa droite en bas (sens horaire)");
                var tilted = RenderOf(new ImageLayout { Framed = true, Rotation = 45 }, 100, 100, out w, out h);
                t.Check(w == 142 && h == 142 && tilted[3] == 0 && tilted[(71 * 142 + 71) * 4 + 3] == 255, "à 45°, l'emprise grandit (142 px) et ses coins sont transparents");

                // Le décor.
                var round = RenderOf(new ImageLayout { Framed = true, Corner = 50 }, 100, 100, out w, out h);
                t.Check(round[3] == 0 && round[mid + 3] == 255, "des coins arrondis : le coin du PNG est transparent, le centre plein");
                var bordered = RenderOf(new ImageLayout { Framed = true, PanX = 0, BorderWidth = 10, BorderColor = "#00FF00" }, 100, 100, out w, out h);
                var edge = (50 * 100 + 3) * 4;
                t.Check(bordered[edge] == 0 && bordered[edge + 1] == 255 && bordered[edge + 2] == 0 && bordered[mid] == 200, "la bordure se rend à l'intérieur du cadre, dans sa couleur ; le centre garde l'image");
                var faded = RenderOf(new ImageLayout { Framed = true, Opacity = 0.5 }, 100, 100, out w, out h);
                t.Check(Math.Abs(faded[mid + 3] - 128) <= 1, "l'opacité passe dans l'alpha du PNG");
                var gray = RenderOf(new ImageLayout { Framed = true, Gray = true }, 100, 100, out w, out h);
                t.Check(gray[mid] == gray[mid + 1] && gray[mid + 1] == gray[mid + 2] && gray[mid] > 0, "les retouches sont rendues : niveaux de gris");

                // Ce qui décide du rendu.
                var project = Project.CreateNew();
                var id = project.AddImage(Png(4, 2, 1), ".png");
                var plain = new TextRun { ImageId = id, Image = new ImageLayout { Width = 100, Height = 50 } };
                var exported = ImageExport.For(plain, project, 600, null);
                t.Check(exported != null && !exported.Rendered && exported.Extension == ".png" && exported.Bytes.Length == 40 && Near(exported.Width, 100),
                    "une image simple part telle quelle : son fichier, sa taille");
                var same = new TextRun { ImageId = id, Image = new ImageLayout { Width = 100, Height = 50, Framed = true } };
                t.Check(!ImageExport.For(same, project, 600, null).Rendered, "un cadre qui ne change rien à l'image (même forme, ni rognage ni décor) part tel quel aussi");
                var shadowed = new TextRun { ImageId = id, Image = new ImageLayout { Width = 100, Height = 50, Framed = true, Shadow = 0.8 } };
                t.Check(!ImageExport.For(shadowed, project, 600, null).Rendered, "l'ombre seule ne fait pas rendre l'image (elle déborde du cadre)");
                var cropped = new TextRun { ImageId = id, Image = new ImageLayout { Width = 100, Height = 100, Framed = true, Rotation = 90 } };
                var rendered = ImageExport.For(cropped, project, 600, null);
                t.Check(rendered.Rendered && rendered.Extension == ".png" && ImageHeader.MayHaveAlpha(rendered.Bytes) && Near(rendered.Width, 100),
                    "un cadre rogné et tourné part RENDU, en PNG");
                var twin = new TextRun { ImageId = id, Image = cropped.Image.Clone() };
                t.Check(ImageExport.For(twin, project, 600, null).Key == rendered.Key && ImageExport.For(plain, project, 600, null).Key != rendered.Key,
                    "deux poses identiques ont la même clé (un seul fichier), une pose différente la sienne");
                t.Check(ImageExport.For(new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout() }, project, 600, null) == null
                    && ImageExport.For(new TextRun { ImageId = ImageLayout.BlockId, Image = new ImageLayout { Text = "Bloc" } }, project, 600, null) == null,
                    "un emplacement vide et un bloc de texte ne sont pas des images à exporter");

                // Sans décodeur : pas de rendu, l'image d'origine part quand même.
                Platform.Images = new HeaderImageCodec();
                int rw, rh;
                t.Check(ImageExport.Render(Png(4, 2, 1), cropped.Image, 100, 100, out rw, out rh) == null, "sans décodeur, pas de rendu…");
                var fallback = ImageExport.For(cropped, project, 600, null);
                t.Check(fallback != null && !fallback.Rendered && fallback.Bytes.Length == 40, "…et l'export garde l'image d'origine plutôt que de la perdre");
            }
            finally { Platform.Images = saved; }
        }

        // ------------------------------------------------------------ les légendes

        private static void Captions(Harness t)
        {
            var layout = new ImageLayout();
            ImageExport.SetCaption(layout, "Figure 3 — Le phare");
            t.Check(layout.Numbered && layout.Caption == "Le phare", "« Figure 3 — Le phare » redevient une légende numérotée « Le phare »");
            layout = new ImageLayout();
            ImageExport.SetCaption(layout, "Figure 12");
            t.Check(layout.Numbered && layout.Caption == null, "« Figure 12 » seule : numérotée, sans texte");
            layout = new ImageLayout();
            ImageExport.SetCaption(layout, "Figure de style");
            t.Check(!layout.Numbered && layout.Caption == "Figure de style", "« Figure de style » n'est pas un numéro");

            var document = new TextDocument();
            var first = new TextParagraph();
            first.Runs.Add(new TextRun { ImageId = "a", Image = new ImageLayout() });
            document.Paragraphs.Add(first);
            var caption = new TextParagraph { StyleId = StyleSheet.CaptionId };
            caption.Runs.Add(new TextRun { Text = "Figure 1 — Le port" });
            document.Paragraphs.Add(caption);
            var credit = new TextParagraph { StyleId = StyleSheet.CaptionId, AlignOverride = "right" };
            credit.Runs.Add(new TextRun { Text = "Photo A. Martin" });
            document.Paragraphs.Add(credit);
            var text = new TextParagraph();
            text.Runs.Add(new TextRun { Text = "La suite." });
            document.Paragraphs.Add(text);
            var orphan = new TextParagraph { StyleId = StyleSheet.CaptionId };
            orphan.Runs.Add(new TextRun { Text = "Une légende sans image" });
            document.Paragraphs.Add(orphan);
            ImageExport.AbsorbCaptions(document, delegate(TextParagraph p) { return p.StyleId == StyleSheet.CaptionId; });
            var image = first.Runs[0].Image;
            t.Check(document.Paragraphs.Count == 3 && image.Caption == "Le port" && image.Numbered && image.Credit == "Photo A. Martin",
                "au retour, la légende et le crédit qui suivent une image lui reviennent et quittent le texte");
            t.Check(document.Paragraphs[2] == orphan, "…une « légende » qui ne suit aucune image reste un paragraphe");

            var figures = new TextDocument();
            var p1 = new TextParagraph();
            var one = new TextRun { ImageId = "a", Image = new ImageLayout { Numbered = true, Caption = "Un" } };
            var none = new TextRun { ImageId = "b", Image = new ImageLayout { Caption = "Sans numéro" } };
            var two = new TextRun { ImageId = "c", Image = new ImageLayout { Numbered = true } };
            p1.Runs.Add(one); p1.Runs.Add(none); p1.Runs.Add(two);
            figures.Paragraphs.Add(p1);
            var numbers = ImageExport.Figures(figures);
            t.Check(ImageExport.CaptionOf(one, numbers) == "Figure 1 — Un" && ImageExport.CaptionOf(none, numbers) == "Sans numéro" && ImageExport.CaptionOf(two, numbers) == "Figure 2",
                "les figures se numérotent dans l'ordre du texte, comme sur la page");
        }

        // ------------------------------------------------------------ Word, aller et retour

        private static void Word(Harness t)
        {
            var saved = Platform.Images;
            Platform.Images = new HalvesCodec();
            var path = Temp("cadre.docx");
            try
            {
                var project = Project.CreateNew();
                var id = project.AddImage(Png(400, 400, 1), ".png");
                var other = project.AddImage(Png(300, 200, 2), ".png");
                var document = new TextDocument();
                var p1 = new TextParagraph();
                p1.Runs.Add(new TextRun { Text = "Avant. " });
                var framed = new TextRun
                {
                    ImageId = id,
                    Image = new ImageLayout
                    {
                        Width = 200, Height = 100, Framed = true, Zoom = 2, PanX = 0.25, PanY = 0.75, Rotation = 30, FlipH = true,
                        BorderWidth = 2, BorderColor = "#336699", Corner = 10, Shadow = 0.5, Opacity = 0.8,
                        Brightness = 20, Contrast = -30, Gray = true, Alt = "Un phare", Caption = "Le phare", Credit = "Photo A. Martin", Numbered = true,
                        Wrap = ImageLayout.WrapBehind, PinV = ImageLayout.PinTop, PinH = ImageLayout.PinOuter
                    }
                };
                p1.Runs.Add(framed);
                document.Paragraphs.Add(p1);
                var p2 = new TextParagraph();
                p2.Runs.Add(new TextRun { ImageId = other, Image = new ImageLayout { Width = 150, Height = 100, Caption = "Sans cadre" } });
                document.Paragraphs.Add(p2);
                var p3 = new TextParagraph();
                p3.Runs.Add(new TextRun { Text = "Après." });
                document.Paragraphs.Add(p3);

                Docx.Export(document, project.Styles, path, new PageSetup(), null, project);
                var xml = Entry(path, "word/document.xml");
                t.Check(WellFormed(xml) && WellFormed(Entry(path, "word/styles.xml")), "le document Word et sa feuille de styles sont bien formés");
                t.Check(xml.Contains("<a:srcRect l=\"37500\" t=\"56250\" r=\"12500\" b=\"18750\"/>"),
                    "F3 — le ROGNAGE part en a:srcRect (les parts cachées de chaque bord ; le miroir échange gauche et droite)");
                t.Check(xml.Contains("<a:xfrm rot=\"1800000\" flipH=\"1\">"), "…la ROTATION et le miroir dans a:xfrm (30° = 1 800 000)");
                t.Check(xml.Contains("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 10000\"/>") && xml.Contains("<a:ln w=\"19050\"><a:solidFill><a:srgbClr val=\"336699\"/>")
                    && xml.Contains("<a:outerShdw ") && xml.Contains("<a:alpha val=\"30000\"/>"),
                    "…le DÉCOR : coins arrondis, bordure à sa couleur, ombre portée");
                t.Check(xml.Contains("<a:alphaModFix amt=\"80000\"/>") && xml.Contains("<a:grayscl/>") && xml.Contains("<a:lum bright=\"10000\" contrast=\"-20000\"/>"),
                    "…l'opacité et les retouches (gris, luminosité, contraste) dans a:blip");
                t.Check(xml.Contains("behindDoc=\"1\"") && xml.Contains("<wp:wrapNone/>") && xml.Contains("<wp:align>outside</wp:align>") && xml.Contains("<wp:align>top</wp:align>"),
                    "…le placement : derrière le texte, collée en haut, du côté extérieur");
                t.Check(xml.Contains("<w:pStyle w:val=\"caption\"/></w:pPr><w:r><w:t xml:space=\"preserve\">Figure 1 — Le phare</w:t>")
                    && xml.Contains("<w:pStyle w:val=\"caption\"/><w:jc w:val=\"right\"/></w:pPr><w:r><w:t xml:space=\"preserve\">Photo A. Martin</w:t>")
                    && xml.IndexOf("Avant. ", StringComparison.Ordinal) < xml.IndexOf("Le phare</w:t>", StringComparison.Ordinal)
                    && xml.IndexOf("Photo A. Martin", StringComparison.Ordinal) < xml.IndexOf("Sans cadre", StringComparison.Ordinal),
                    "…les LÉGENDES : un paragraphe « Légende » sous celui de l'image, le crédit à droite");
                t.Check(Entry(path, "word/styles.xml").Contains("w:styleId=\"caption\""), "…et le style des légendes part avec le document, même si le projet ne l'avait pas");
                t.Check(Count(xml, "<a:srcRect") == 1 && Count(xml, "roundRect") == 1, "une image simple n'a ni rognage ni décor");

                // Le retour, dans un projet neuf.
                var target = Project.CreateNew();
                var back = Docx.Import(path, target.Styles, target);
                t.Check(back.Paragraphs.Count == 3, "au retour, les paragraphes de légende ont quitté le texte (trois paragraphes, comme au départ)");
                var read = ImageOf(back).Image;
                t.Check(read.Framed && read.Fit == ImageLayout.FitFill && Near(read.Zoom, 2) && Near(read.PanX, 0.25) && Near(read.PanY, 0.75),
                    "F3, le retour — le rognage redevient ajustement, grossissement et position");
                t.Check(Near(read.Rotation, 30) && read.FlipH && !read.FlipV, "…la rotation et le miroir");
                t.Check(Near(read.BorderWidth, 2) && read.BorderColor == "#336699" && Near(read.Corner, 10) && Near(read.Shadow, 0.5) && Near(read.Opacity, 0.8),
                    "…la bordure, les coins, l'ombre et l'opacité");
                t.Check(Near(read.Brightness, 20, 0.1) && Near(read.Contrast, -30, 0.1) && read.Gray, "…les retouches");
                t.Check(read.Wrap == ImageLayout.WrapBehind && read.PinV == ImageLayout.PinTop && read.PinH == ImageLayout.PinOuter, "…le placement");
                t.Check(read.Caption == "Le phare" && read.Numbered && read.Credit == "Photo A. Martin" && read.Alt == "Un phare",
                    "…la légende numérotée, le crédit et le texte alternatif");
                TextRun second = null;
                foreach (var run in back.Paragraphs[1].Runs) if (run.ImageId != null) second = run;
                t.Check(second != null && !second.Image.Framed && second.Image.Caption == "Sans cadre" && !second.Image.Numbered && Near(second.Image.Width, 150),
                    "une image simple revient simple, avec sa légende");

                // « Adapter » : l'image flotte dans son cadre — un rognage négatif, qui revient aussi.
                var fit = new TextDocument();
                var pf = new TextParagraph();
                pf.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 100, Framed = true, Fit = ImageLayout.FitWhole } });
                fit.Paragraphs.Add(pf);
                Docx.Export(fit, project.Styles, path, new PageSetup(), null, project);
                t.Check(Entry(path, "word/document.xml").Contains("<a:srcRect l=\"-50000\" t=\"0\" r=\"-50000\" b=\"0\"/>"), "« adapter » : un rognage négatif (l'image flotte dans son cadre)");
                var fitBack = ImageOf(Docx.Import(path, Project.CreateNew().Styles, target)).Image;
                t.Check(fitBack.Framed && fitBack.Fit == ImageLayout.FitWhole && Near(fitBack.Zoom, 1) && Near(fitBack.PanX, 0.5), "…qui revient en « adapter », centré");

                // Dans la ligne : le wp:inline de Word.
                var inline = new TextDocument();
                var pi = new TextParagraph();
                pi.Runs.Add(new TextRun { Text = "Une lettrine " });
                pi.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 20, Height = 20, Framed = true, PinV = ImageLayout.PinLine } });
                inline.Paragraphs.Add(pi);
                Docx.Export(inline, project.Styles, path, new PageSetup(), null, project);
                var inlineXml = Entry(path, "word/document.xml");
                t.Check(WellFormed(inlineXml) && inlineXml.Contains("<wp:inline ") && !inlineXml.Contains("<wp:anchor"), "une image « dans la ligne » part en wp:inline");

                // Sans magasin d'images, rien ne change : ni image ni légende.
                Docx.Export(document, project.Styles, path, new PageSetup(), null, null);
                var bare = Entry(path, "word/document.xml");
                t.Check(!bare.Contains("<w:drawing>") && !bare.Contains("Le phare"), "sans projet, ni image ni légende (comme avant)");
            }
            finally { Platform.Images = saved; Clean(path); }
        }

        private static void WordSections(Harness t)
        {
            var path = Temp("sections.docx");
            try
            {
                var project = Project.CreateNew();
                var id = project.AddImage(Png(300, 200, 3), ".png");
                var document = new TextDocument();
                var p1 = new TextParagraph();
                p1.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Caption = "Fin de section" } });
                document.Paragraphs.Add(p1);
                var p2 = new TextParagraph();
                p2.Runs.Add(new TextRun { Text = "Seconde section." });
                document.Paragraphs.Add(p2);
                var extras = new DocxExtras();
                extras.Sections.Add(new DocxSection { StartParagraph = 0, Setup = new PageSetup() });
                extras.Sections.Add(new DocxSection { StartParagraph = 1, Setup = new PageSetup { MarginLeftMm = 40 } });
                Docx.Export(document, project.Styles, path, new PageSetup(), null, project, extras);
                var xml = Entry(path, "word/document.xml");
                var caption = xml.IndexOf("Fin de section", StringComparison.Ordinal);
                var firstSection = xml.IndexOf("<w:sectPr", StringComparison.Ordinal);
                var captionParagraph = xml.LastIndexOf("<w:p>", caption, StringComparison.Ordinal);
                t.Check(WellFormed(xml) && Count(xml, "<w:sectPr") == 2 && firstSection > captionParagraph && firstSection < caption && !xml.Contains("<!--section-->"),
                    "une image légendée en fin de section : la fin de section passe au paragraphe de légende (la légende reste dans SA section)");
            }
            finally { Clean(path); }
        }

        // ------------------------------------------------------------ EPUB

        private static void EpubFigures(Harness t)
        {
            var saved = Platform.Images;
            Platform.Images = new HalvesCodec();
            var path = Temp("figures.epub");
            try
            {
                var project = Project.CreateNew();
                var column = project.Page.ContentWidthPx;
                var id = project.AddImage(Png(400, 400, 1), ".png");
                var writings = project.Category(Project.KeyWritings);
                writings.Children.Clear();
                var folder = new BinderItem { Kind = ItemKind.Folder, Title = "Recueil" };
                var first = new BinderItem { Kind = ItemKind.Text, Title = "Un", Document = new TextDocument() };
                var second = new BinderItem { Kind = ItemKind.Text, Title = "Deux", Document = new TextDocument() };
                folder.Children.Add(first);
                folder.Children.Add(second);
                writings.Children.Add(folder);
                project.RelinkParents();

                // Chapitre 1 : une image seule, légendée ; une image habillée, à gauche, dans un paragraphe de texte.
                var alone = new TextParagraph();
                alone.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = column / 2, Height = column / 2, Alt = "Un phare", Caption = "Le phare", Credit = "Photo A. Martin", Numbered = true } });
                first.Document.Paragraphs.Add(alone);
                var wrapped = new TextParagraph();
                wrapped.Runs.Add(new TextRun { Text = "Le texte habille. " });
                wrapped.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = column / 4, Height = column / 4, X = 0, Y = 40, Wrap = ImageLayout.WrapAround } });
                first.Document.Paragraphs.Add(wrapped);
                var rightSide = new TextParagraph();
                rightSide.Runs.Add(new TextRun { Text = "À droite. " });
                rightSide.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = column / 4, Height = column / 4, X = column * 0.75, Y = 40, Wrap = ImageLayout.WrapAround } });
                first.Document.Paragraphs.Add(rightSide);
                var inline = new TextParagraph();
                inline.Runs.Add(new TextRun { Text = "Dans la ligne " });
                inline.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 24, Height = 24, Framed = true, PinV = ImageLayout.PinLine } });
                first.Document.Paragraphs.Add(inline);
                var slot = new TextParagraph();
                slot.Runs.Add(new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout { Width = 100, Height = 100, Caption = "Emplacement" } });
                first.Document.Paragraphs.Add(slot);

                // Chapitre 2 : un cadre rogné et tourné, posé deux fois ; sa figure porte le numéro 2.
                var crop = new ImageLayout { Width = column / 2, Height = column / 4, Framed = true, Zoom = 2, Rotation = 10, Numbered = true };
                var c1 = new TextParagraph();
                c1.Runs.Add(new TextRun { ImageId = id, Image = crop });
                second.Document.Paragraphs.Add(c1);
                var c2 = new TextParagraph();
                c2.Runs.Add(new TextRun { ImageId = id, Image = crop.Clone() });
                second.Document.Paragraphs.Add(c2);

                Epub.Write(path, project, folder, Epub.DefaultOptions(project, folder));
                string ch1 = null, ch2 = null;
                var names = new List<string>();
                var malformed = 0;
                using (var zip = ZipFile.OpenRead(path))
                    foreach (var entry in zip.Entries)
                    {
                        names.Add(entry.FullName);
                        if (!entry.FullName.EndsWith(".xhtml")) continue;
                        string text;
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) text = reader.ReadToEnd();
                        if (!WellFormed(text)) malformed++;
                        if (text.Contains("Le texte habille.")) ch1 = text;
                        else if (text.Contains("Figure 2")) ch2 = text;
                    }
                t.Check(malformed == 0 && ch1 != null && ch2 != null, "l'EPUB à figures est bien formé, ses deux chapitres retrouvés");
                if (ch1 == null || ch2 == null) return;
                t.Check(ch1.Contains("<figure class=\"fig\" style=\"width: 50%;\"><img src=\"images/img1.png\" alt=\"Un phare\"/>"),
                    "F1 — la TAILLE RELATIVE : une image large de la moitié du texte prend 50 % de la largeur de la liseuse");
                t.Check(ch1.Contains("<figcaption>Figure 1 — Le phare<span class=\"credit\">Photo A. Martin</span></figcaption></figure>"),
                    "…la LÉGENDE (numérotée) et le crédit en figcaption");
                var figure = ch1.IndexOf("<figure class=\"fig fig-left\" style=\"width: 25%;\">", StringComparison.Ordinal);
                t.Check(figure >= 0 && figure < ch1.IndexOf("<p class=\"s-body\">Le texte habille. </p>", StringComparison.Ordinal),
                    "…le FLOTTEMENT : une image habillée à gauche flotte à gauche, sa figure juste avant le paragraphe (jamais dedans)");
                t.Check(ch1.Contains("<figure class=\"fig fig-right\""), "…à droite de la colonne, elle flotte à droite");
                t.Check(ch1.Contains("<img class=\"inline\" src=\"images/img1.png\" alt=\"\" style=\"width: "), "une image « dans la ligne » reste dans son paragraphe");
                t.Check(!ch1.Contains("Emplacement"), "un emplacement vide ne part pas, sa légende non plus");
                t.Check(Count(ch2, "<img src=\"images/fig1.png\"") == 2 && names.Contains("OEBPS/images/fig1.png") && !names.Contains("OEBPS/images/fig2.png"),
                    "un cadre rogné et tourné part RENDU (images/fig1.png), une seule fois pour deux poses identiques");
                t.Check(ch2.Contains("<figcaption>Figure 2</figcaption>") && ch2.Contains("<figcaption>Figure 3</figcaption>"), "les numéros de figure courent d'un chapitre à l'autre");
                var css = Entry(path, "OEBPS/style.css");
                t.Check(css.Contains("figure.fig-left { float: left;") && css.Contains("figcaption {") && css.Contains("font-style: italic;"), "la CSS porte les figures flottantes et le style des légendes");
                var opf = Entry(path, "OEBPS/content.opf");
                t.Check(opf.Contains("images/fig1.png") && opf.Contains("images/img1.png"), "le manifeste déclare l'image d'origine et l'image rendue");
            }
            finally { Platform.Images = saved; Clean(path); }
        }

        // ------------------------------------------------------------ OpenDocument

        private static void OpenDocument(Harness t)
        {
            var saved = Platform.Images;
            Platform.Images = new HalvesCodec();
            var path = Temp("images.odt");
            try
            {
                var project = Project.CreateNew();
                var id = project.AddImage(Png(400, 400, 1), ".png");
                var document = new TextDocument();
                var p1 = new TextParagraph();
                p1.Runs.Add(new TextRun { Text = "Avant. " });
                p1.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 192, Height = 96, Alt = "Un phare & une <balise>", Caption = "Le phare", Credit = "Photo A. Martin", Numbered = true } });
                document.Paragraphs.Add(p1);
                var p2 = new TextParagraph();
                p2.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 100, Height = 100, Framed = true, Rotation = 90, X = 0, Y = 0, Wrap = ImageLayout.WrapAround } });
                p2.Runs.Add(new TextRun { Text = "Habillée." });
                document.Paragraphs.Add(p2);

                Odt.Export(document, project.Styles, path, project, new PageSetup());
                var content = Entry(path, "content.xml");
                var manifest = Entry(path, "META-INF/manifest.xml");
                t.Check(WellFormed(content) && WellFormed(manifest) && WellFormed(Entry(path, "styles.xml")), "l'OpenDocument à images est bien formé");
                t.Check(Entry(path, "Pictures/image1.png") != null && manifest.Contains("manifest:full-path=\"Pictures/image1.png\" manifest:media-type=\"image/png\""),
                    "F2 — OpenDocument : l'image part dans Pictures/, déclarée au manifeste");
                t.Check(content.Contains("text:anchor-type=\"paragraph\" svg:width=\"5.08cm\" svg:height=\"2.54cm\"") && content.Contains("<draw:image xlink:href=\"Pictures/image1.png\""),
                    "…dans un cadre à sa taille (192 × 96 px = 5,08 × 2,54 cm)");
                t.Check(content.Contains("<svg:title>Un phare &amp; une &lt;balise&gt;</svg:title>"), "…avec son texte alternatif, échappé");
                t.Check(content.Contains("<text:p text:style-name=\"US_caption\">Figure 1 — Le phare</text:p>") && content.Contains(">Photo A. Martin</text:p>")
                    && Entry(path, "styles.xml").Contains("style:name=\"US_caption\""),
                    "…sa légende et son crédit en paragraphes, au style des légendes");
                t.Check(Entry(path, "Pictures/image2.png") != null && content.Contains("style:wrap=\"right\"") && content.Contains("style:horizontal-pos=\"left\""),
                    "un cadre tourné part RENDU (un second fichier) ; habillé à gauche, le texte passe à sa droite");

                var target = Project.CreateNew();
                var back = Odt.Import(path, target.Styles, target);
                var read = ImageOf(back);
                t.Check(read != null && Near(read.Image.Width, 192, 0.5) && Near(read.Image.Height, 96, 0.5) && read.Image.Alt == "Un phare & une <balise>",
                    "au retour, l'image revient avec sa taille et son texte alternatif");
                t.Check(read != null && read.Image.Caption == "Le phare" && read.Image.Numbered && read.Image.Credit == "Photo A. Martin" && back.Paragraphs.Count == 2,
                    "…sa légende et son crédit, qui quittent le texte");

                Odt.Export(document, project.Styles, path);
                t.Check(!Entry(path, "content.xml").Contains("draw:frame") && Entry(path, "Pictures/image1.png") == null, "sans projet, pas d'image (comme avant)");
            }
            finally { Platform.Images = saved; Clean(path); }
        }

        // ------------------------------------------------------------ Markdown

        private static void Markdown(Harness t)
        {
            var saved = Platform.Images;
            Platform.Images = new HalvesCodec();
            var path = Temp("Mon livre.md");
            try
            {
                var project = Project.CreateNew();
                var id = project.AddImage(Png(400, 400, 1), ".png");
                var document = new TextDocument();
                var p1 = new TextParagraph();
                p1.Runs.Add(new TextRun { Text = "Avant. " });
                p1.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 200, Alt = "Un [phare]", Caption = "Le \"grand\" phare", Credit = "Photo A. Martin", Numbered = true } });
                document.Paragraphs.Add(p1);
                var p2 = new TextParagraph();
                p2.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 200 } });
                document.Paragraphs.Add(p2);
                var p3 = new TextParagraph();
                p3.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 100, Height = 100, Framed = true, Rotation = 90 } });
                document.Paragraphs.Add(p3);

                var images = new MarkdownExchange.Images { Project = project, Folder = "Mon livre-images" };
                var markdown = MarkdownExchange.Export(document, images);
                t.Check(markdown.Contains("Avant. ![Un (phare)](Mon%20livre-images/image1.png \"Figure 1 — Le 'grand' phare · Photo A. Martin\")"),
                    "F2 — Markdown : l'image est citée, avec son texte alternatif, et sa légende (numéro, crédit) en titre");
                t.Check(markdown.Contains("![](Mon%20livre-images/image1.png)\n") && images.Files.Count == 2 && images.Files[0].Key == "image1.png",
                    "…la même image posée deux fois ne part qu'une fois");
                t.Check(markdown.Contains("![](Mon%20livre-images/image2.png)") && ImageHeader.MayHaveAlpha(images.Files[1].Value), "…un cadre tourné part rendu, dans son propre fichier");
                File.WriteAllText(path, markdown, new UTF8Encoding(false));
                images.WriteBeside(path);
                var folder = Path.Combine(Path.GetDirectoryName(path), "Mon livre-images");
                t.Check(File.Exists(Path.Combine(folder, "image1.png")) && File.Exists(Path.Combine(folder, "image2.png")), "les fichiers s'écrivent dans le dossier posé à côté du .md");

                var target = Project.CreateNew();
                var back = MarkdownExchange.Import(File.ReadAllText(path), Path.GetDirectoryName(path), target);
                var read = ImageOf(back);
                t.Check(read != null && read.Image.Alt == "Un (phare)" && read.Image.Numbered && read.Image.Caption == "Le 'grand' phare · Photo A. Martin",
                    "au retour, le texte alternatif et la légende reviennent avec l'image");

                t.Check(!MarkdownExchange.Export(document).Contains("!["), "sans magasin d'images, Markdown ne cite rien (comme avant)");
                var empty = new MarkdownExchange.Images { Project = project, Folder = "vide-images" };
                MarkdownExchange.Export(TextDocument.FromPlainText("Du texte seul."), empty);
                empty.WriteBeside(path);
                t.Check(!Directory.Exists(Path.Combine(Path.GetDirectoryName(path), "vide-images")), "un texte sans image ne crée pas de dossier");
            }
            finally { Platform.Images = saved; Clean(path); }
        }
    }
}
