using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C102 — le chantier des images, lot B (05/12/2026) : le cadre.
    /// Deux modes voulus par Rémi — l'image SIMPLE, inchangée, et l'image EN
    /// CADRE (avancé). La géométrie du cadre et de son contenu (remplir,
    /// adapter, grossissement, déplacement, miroirs, rotation, emprise) ;
    /// le compositeur (emprise tournée, marges par côté, derrière et devant
    /// le texte, légende et crédit) ; l'aller-retour du .plot, aperçu basse
    /// qualité compris ; le PDF (opacité, ombre, PDF/X sans transparence) ;
    /// l'onglet « Image » du rail.</summary>
    public static class ImagesLotBTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C102 — images, lot B : simple ou en cadre, rognage, rotation, légende, onglet du rail (05/12)");
            Frames(t);
            Modes(t);
            Composer(t);
            Persistence(t);
            Pdf(t);
            Rail(t);
            WordAlt(t);
        }

        /// <summary>Le texte alternatif d'une image passe dans le fichier Word (« descr »), échappé.</summary>
        private static void WordAlt(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c102-docx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var id = project.AddImage(Png(600, 400, 9), ".png");
                var document = new TextDocument();
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = "Avant " });
                paragraph.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Name = "chat.png", Width = 100, Height = 50, X = 10, Y = 20, Alt = "Un chat \"noir\" & blanc" } });
                paragraph.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Name = "muet.png", Width = 100, Height = 50, X = 10, Y = 120 } });
                document.Paragraphs.Add(paragraph);
                var path = Path.Combine(dir, "alt.docx");
                Marabook.Exchange.Docx.Export(document, StyleSheet.CreateDefault(), path, new PageSetup(), null, project);
                string xml = null;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                using (var reader = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8))
                    xml = reader.ReadToEnd();
                t.Check(xml.Contains("name=\"chat.png\" descr=\"Un chat &quot;noir&quot; &amp; blanc\"/>"), "Word : le texte alternatif est écrit dans « descr », échappé");
                t.Check(xml.Contains("name=\"muet.png\"/>") && CountOf(xml, " descr=") == 1, "…et une image sans description n'en porte pas");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static bool Near(double a, double b, double tolerance = 0.01)
        {
            return Math.Abs(a - b) <= tolerance;
        }

        // ------------------------------------------------------------ la géométrie

        private static void Frames(Harness t)
        {
            // — Une image simple : le cadre EST l'image.
            var plain = ImageFrame.Of(new ImageLayout(), new Box(10, 20, 300, 200), 600, 400);
            t.Check(plain.IsPlain && !plain.Framed && !plain.Clips && Near(plain.Content.Width, 300), "une image simple : contenu = cadre, rien à rogner");
            var ignored = ImageFrame.Of(new ImageLayout { Rotation = 30, Corner = 12, Shadow = 1, Opacity = 0.3, FlipH = true, Zoom = 3 }, new Box(0, 0, 300, 200), 600, 400);
            t.Check(ignored.IsPlain, "…et les réglages d'un cadre DORMENT tant que l'image est simple");

            // — Remplir : l'image couvre le cadre, le surplus est rogné.
            var fill = ImageFrame.Of(new ImageLayout { Framed = true }, new Box(0, 0, 200, 200), 600, 400);
            t.Check(Near(fill.Content.Width, 300) && Near(fill.Content.Height, 200) && fill.Clips, "remplir : 600 × 400 dans un carré de 200 → contenu de 300 × 200, rogné");
            t.Check(Near(fill.Content.X, -50) && Near(fill.SourceX, 1.0 / 6) && Near(fill.SourceWidth, 2.0 / 3) && Near(fill.SourceHeight, 1),
                "…centré : un sixième caché de chaque côté");
            t.Check(!fill.IsPlain, "un cadre qui rogne ne se dessine pas comme une image simple");
            var exact = ImageFrame.Of(new ImageLayout { Framed = true }, new Box(0, 0, 300, 200), 600, 400);
            t.Check(exact.IsPlain && exact.Framed, "un cadre aux proportions de l'image, sans décor : aussi simple à dessiner qu'une image simple");

            // — Adapter : l'image tient entière.
            var whole = ImageFrame.Of(new ImageLayout { Framed = true, Fit = ImageLayout.FitWhole }, new Box(0, 0, 200, 200), 600, 400);
            t.Check(Near(whole.Content.Width, 200) && Near(whole.Content.Height, 400.0 / 3) && !whole.Clips && Near(whole.Content.Y, (200 - 400.0 / 3) / 2),
                "adapter : l'image entière, centrée, du vide dessus et dessous");

            // — Grossissement et déplacement du contenu.
            var zoomed = ImageFrame.Of(new ImageLayout { Framed = true, Zoom = 2, PanX = 0, PanY = 1 }, new Box(0, 0, 300, 200), 600, 400);
            t.Check(Near(zoomed.Content.Width, 600) && Near(zoomed.Content.X, 0) && Near(zoomed.Content.Y, -200), "grossi deux fois, calé à gauche et en bas");
            t.Check(Near(zoomed.SourceX, 0) && Near(zoomed.SourceY, 0.5) && Near(zoomed.SourceWidth, 0.5) && Near(zoomed.SourceHeight, 0.5), "…le quart bas gauche de l'image");
            var capped = ImageFrame.Of(new ImageLayout { Framed = true, Zoom = 50 }, new Box(0, 0, 300, 200), 600, 400);
            t.Check(Near(capped.Content.Width, 300 * ImageFrame.MaxZoom), "le grossissement est borné");
            double panX, panY;
            fill.PanBy(25, 0, 0.5, 0.5, out panX, out panY);
            t.Check(Near(panX, 0.25) && Near(panY, 0.5), "glisser le contenu de 25 px à droite : la moitié du jeu de 100 px (0,5 → 0,25) ; sans jeu vertical, rien ne bouge");
            fill.PanBy(500, 0, 0.5, 0.5, out panX, out panY);
            t.Check(Near(panX, 0), "…jamais plus loin que le bord de l'image");
            var mirrored = ImageFrame.Of(new ImageLayout { Framed = true, FlipH = true, PanX = 0 }, new Box(0, 0, 200, 200), 600, 400);
            t.Check(Near(mirrored.SourceX, 1.0 / 3), "en miroir, ce qu'on voit à gauche vient de la droite de l'image");

            // — Rotation : l'emprise, et le repère du cadre.
            t.Check(Near(ImageFrame.Normalize(270), -90) && Near(ImageFrame.Normalize(-190), 170) && Near(ImageFrame.Normalize(360), 0), "une rotation se ramène entre -180 et 180");
            var quarter = ImageFrame.RotatedBounds(new Box(0, 0, 300, 100), 90);
            t.Check(Near(quarter.Width, 100) && Near(quarter.Height, 300) && Near(quarter.X, 100) && Near(quarter.Y, -100), "tourné d'un quart de tour : l'emprise échange ses côtés, autour du même centre");
            var tilted = ImageFrame.RotatedBounds(new Box(0, 0, 100, 100), 45);
            t.Check(Near(tilted.Width, 100 * Math.Sqrt(2), 0.05), "un carré à 45° : une emprise en diagonale");
            t.Check(Near(ImageFrame.FitFactor(300, 100, 90, 200, 200), 2.0 / 3), "FitFactor : tournée d'un quart de tour, c'est sa LARGEUR qui doit tenir en hauteur");
            t.Check(Near(ImageFrame.FitFactor(100, 100, 0, 200, 200), 1), "…et rien ne grossit une image qui tient");
            var turned = ImageFrame.Of(new ImageLayout { Framed = true, Rotation = 90 }, new Box(100, 100, 200, 100), 400, 200);
            var local = turned.ToFrameSpace(200, 60);
            t.Check(Near(local.X, 110) && Near(local.Y, 150), "un point de la page ramené dans le repère du cadre tourné");
            var back = turned.ToPageSpace(local.X, local.Y);
            t.Check(Near(back.X, 200) && Near(back.Y, 60), "…et l'aller-retour rend le point");

            // — Le décor est borné.
            var decorated = ImageFrame.Of(new ImageLayout { Framed = true, Corner = 500, BorderWidth = 3, Shadow = 4, Opacity = -1 }, new Box(0, 0, 300, 200), 600, 400);
            t.Check(Near(decorated.Corner, 100) && Near(decorated.Shadow, 1) && Near(decorated.Opacity, 0) && decorated.BorderColor == ImageFrame.DefaultBorderColor,
                "coins bornés à la moitié du petit côté, ombre et opacité entre 0 et 1, bordure noire par défaut");

            // — L'ombre : un masque flou, plus grand que le cadre.
            int width, height, pad;
            var alpha = ImageFrame.ShadowAlpha(60, 40, 0, ImageFrame.ShadowBlur, out width, out height, out pad);
            t.Check(alpha != null && alpha.Length == width * height && width > 60 && height > 40 && pad > 0, "l'ombre : un masque plus grand que le cadre, de son flou");
            t.Check(alpha[(height / 2) * width + width / 2] > 240 && alpha[0] < 10, "…pleine au centre, éteinte au coin");
        }

        // ------------------------------------------------------------ les deux modes

        private static void Modes(Harness t)
        {
            var layout = new ImageLayout { Width = 300, Height = 200 };
            t.Check(!layout.Framed && !layout.IsLocked && !layout.IsThrough && !layout.HasCaption, "une image naît SIMPLE");
            layout.Wrap = ImageLayout.WrapBehind;
            t.Equal(ImageLayout.WrapExclude, layout.ActiveWrap, "« derrière le texte » ne vaut que pour un cadre : une image simple écarte le texte");
            layout.Locked = true;
            t.Check(!layout.IsLocked, "…comme le verrou");
            t.Check(Near(layout.GapOf(0, 6), 6), "…et ses marges sont celles d'usage");
            layout.GapLeft = 20;
            t.Check(Near(layout.GapOf(0, 6), 6), "une marge réglée dort tant que l'image est simple");

            layout.SetFramed(true, 600, 400);
            t.Check(layout.Framed && layout.IsLocked && layout.IsThrough && !layout.IsFront && Near(layout.GapOf(0, 6), 20) && Near(layout.GapOf(1, 6), 6),
                "en cadre : le verrou, « derrière le texte » et la marge réglée se réveillent");
            layout.Wrap = ImageLayout.WrapFront;
            t.Check(layout.IsFront && layout.IsThrough && !layout.IsWrap, "« devant le texte » : le texte ne s'écarte pas non plus");

            // Retour à l'image simple : elle reprend ses proportions.
            layout.Width = 200;
            layout.Height = 200;
            layout.SetFramed(false, 600, 400);
            t.Check(!layout.Framed && Near(layout.Width, 200) && Near(layout.Height, 200 * 400 / 600.0), "redevenue simple : à la même largeur, aux proportions de l'image");

            var a = new ImageLayout { Framed = true, Caption = "Une légende", Rotation = 12 };
            var b = a.Clone();
            t.Check(a.SameAs(b), "un clone est le même placement");
            b.Rotation = 13;
            t.Check(!a.SameAs(b), "…jusqu'à ce qu'un réglage du cadre change");
            b = a.Clone();
            b.Credit = "© Quelqu'un";
            t.Check(!a.SameAs(b) && b.HasCaption, "…ou son crédit");
        }

        // ------------------------------------------------------------ le compositeur

        private static readonly byte[] PngHead = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };

        /// <summary>Un en-tête PNG de la taille voulue : le compositeur n'en lit que les dimensions.</summary>
        private static byte[] Png(int width, int height, int salt)
        {
            var bytes = new byte[40];
            Array.Copy(PngHead, bytes, PngHead.Length);
            bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16); bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
            bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16); bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;
            bytes[24] = 8; bytes[25] = 2;
            bytes[39] = (byte)salt;
            return bytes;
        }

        private const string Filler = "Le vent tournait sur la lande et les herbes hautes pliaient sous lui comme une mer lente. ";

        private static CompositionEngine Compose(Project project, TextRun image, int paragraphs = 6)
        {
            var document = new TextDocument();
            for (var i = 0; i < paragraphs; i++)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = Filler + Filler + Filler });
                if (i == 0 && image != null) paragraph.Runs.Add(image);
                document.Paragraphs.Add(paragraph);
            }
            var engine = new CompositionEngine(document, StyleSheet.CreateDefault(), new PageSetup(), project, true, new StubGlyphMetrics());
            engine.ComposeAll();
            return engine;
        }

        private static PlacedImage First(CompositionEngine engine)
        {
            foreach (var page in engine.Current.Pages)
                if (page.Images.Count > 0) return page.Images[0];
            return null;
        }

        /// <summary>Les lignes de la première page qui croisent cette bande verticale.</summary>
        private static int LinesAcross(CompositionEngine engine, double top, double bottom)
        {
            var count = 0;
            foreach (var line in engine.Current.Pages[0].Lines)
                if (line.Y < bottom - 0.5 && line.Y + line.Line.Height > top + 0.5) count++;
            return count;
        }

        private static string Shape(CompositionEngine engine)
        {
            var text = new StringBuilder();
            foreach (var page in engine.Current.Pages)
            {
                text.Append('[');
                foreach (var line in page.Lines) text.Append(line.Y.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(line.Line.Start).Append(' ');
                text.Append(']');
            }
            return text.ToString();
        }

        private static void Composer(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 1), ".png");
            var left = new PageSetup().MarginLeftMm * PageSetup.PxPerMm;
            var top = new PageSetup().MarginTopMm * PageSetup.PxPerMm;

            // — L'image SIMPLE : comme avant le lot B.
            var simpleRun = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60 } };
            var simple = Compose(project, simpleRun);
            var placed = First(simple);
            t.Check(placed != null && Near(placed.Rect.Width, 150) && Near(placed.Rect.Height, 100) && Near(placed.Rect.X, left) && Near(placed.Rect.Y, top + 60),
                "une image simple se pose où elle était posée");
            t.Check(Near(placed.Hold.X, placed.Rect.X) && Near(placed.Hold.Width, 150) && Near(placed.Hold.Height, 100) && placed.Frame.IsPlain
                && !placed.Through && !placed.Front && placed.CaptionLines == null,
                "…son emprise est son rectangle, sans cadre ni légende");
            t.Check(Near(placed.GapLeft, 6) && Near(placed.GapTop, 6) && Near(placed.ContentWidth, 150) && placed.PixelWidth == 600 && placed.PixelHeight == 400,
                "…ses marges sont celles d'usage, et le compositeur connaît ses pixels");
            var simpleShape = Shape(simple);
            t.Equal(0, LinesAcross(simple, placed.Rect.Y, placed.Rect.Bottom), "le texte passe au-dessus et en dessous (habillage d'usage)");

            // Les réglages d'un cadre, écrits mais endormis, ne changent RIEN à la page.
            var dormant = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Rotation = 30, Zoom = 2, GapBottom = 40, Wrap = ImageLayout.WrapBehind, Corner = 8 } };
            t.Equal(simpleShape, Shape(Compose(project, dormant)), "des réglages de cadre endormis ne déplacent pas une ligne");

            // — Le cadre : rognage, sans que le texte bouge.
            var framedRun = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Framed = true, Zoom = 2 } };
            var framed = Compose(project, framedRun);
            placed = First(framed);
            t.Check(placed.Frame.Framed && placed.Frame.Clips && Near(placed.ContentWidth, 300) && Near(placed.Rect.Width, 150), "en cadre, grossi deux fois : le cadre garde 150 px, son contenu en fait 300");
            t.Equal(simpleShape, Shape(framed), "…le texte ne voit que le cadre");
            t.Check(Near(ImageQuality.EffectivePpi(600, placed.ContentWidth), 192, 0.5), "les ppp se comptent sur le CONTENU : 600 px sur 300 px de page = 192 ppp");

            // — Marges par côté.
            var gapRun = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Framed = true, GapBottom = 60, GapTop = 0 } };
            var gapped = Compose(project, gapRun);
            placed = First(gapped);
            t.Check(Near(placed.GapBottom, 60) && Near(placed.GapTop, 0) && Near(placed.GapLeft, 6), "les marges d'habillage se règlent côté par côté");
            t.Equal(0, LinesAcross(gapped, placed.Rect.Y, placed.Rect.Bottom + 59), "…le texte reprend 60 px sous le cadre");
            t.Check(Shape(gapped) != simpleShape, "…et la page n'est plus la même");

            // — De part et d'autre.
            var wrapRun = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Framed = true, Wrap = ImageLayout.WrapAround } };
            var wrapped = Compose(project, wrapRun);
            placed = First(wrapped);
            t.Check(LinesAcross(wrapped, placed.Rect.Y, placed.Rect.Bottom) > 0, "« de part et d'autre » : des lignes coulent à côté du cadre");

            // — Derrière et devant le texte : le texte ne s'écarte pas.
            var none = Shape(Compose(project, null));
            foreach (var wrap in new[] { ImageLayout.WrapBehind, ImageLayout.WrapFront })
            {
                var throughRun = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Framed = true, Wrap = wrap } };
                var through = Compose(project, throughRun);
                placed = First(through);
                t.Check(placed.Through && placed.Front == (wrap == ImageLayout.WrapFront), "« " + wrap + " » : l'image traverse le texte");
                t.Check(LinesAcross(through, placed.Rect.Y, placed.Rect.Bottom) >= 4, "…les lignes passent sur toute la largeur, comme sans image");
                t.Equal(CountLines(none), CountLines(Shape(through)), "…autant de lignes par page que sans image");
            }

            // — Rotation : l'emprise est celle du cadre tourné.
            var turnedRun = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 60, X = 100, Y = 80, Framed = true, Rotation = 90 } };
            var turned = Compose(project, turnedRun);
            placed = First(turned);
            t.Check(Near(placed.Hold.Width, 60) && Near(placed.Hold.Height, 150) && Near(placed.Rect.Width, 150), "tourné d'un quart de tour : une emprise de 60 × 150 pour un cadre de 150 × 60");
            t.Check(Near(placed.Hold.X + placed.Hold.Width / 2, placed.Rect.X + 75) && Near(placed.Hold.Y + 75, placed.Rect.Y + 30), "…autour du même centre");
            t.Equal(0, LinesAcross(turned, placed.Hold.Y, placed.Hold.Bottom), "…et c'est elle que le texte contourne");

            // — Légende et crédit.
            var captionRun = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Caption = "La lande, au matin", Credit = "© A. Nonyme" } };
            var captioned = Compose(project, captionRun);
            placed = First(captioned);
            t.Check(placed.CaptionLines != null && placed.CaptionLines.Count == 2, "légende et crédit : deux lignes sous l'image — pour une image simple aussi");
            t.Check(placed.CaptionLines[0].Y >= placed.Rect.Bottom + 3.9 && placed.CaptionLines[1].Y > placed.CaptionLines[0].Y, "…sous l'image, la légende puis le crédit");
            t.Check(placed.Hold.Height > 100 + placed.CaptionLines[0].Line.Height && Near(placed.Rect.Height, 100), "l'emprise compte la légende, l'image garde sa taille");
            t.Equal(0, LinesAcross(captioned, placed.Hold.Y, placed.Hold.Bottom), "le texte laisse la place de la légende");
            // Les espaces ne sont pas des pièces : on compare sans eux.
            t.Check(CaptionText(placed, 0) == "Lalande,aumatin" && CaptionText(placed, 1) == "©A.Nonyme", "les deux textes y sont");
            var alone = new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Credit = "© A. Nonyme" } };
            t.Equal(1, First(Compose(project, alone)).CaptionLines.Count, "un crédit sans légende : une seule ligne");

            // — Une légende ne fait jamais sortir l'image de la page.
            var tall = new TextRun { ImageId = id, Image = new ImageLayout { Width = 400, Height = 3000, X = 0, Y = 0, Framed = true, Caption = "Haute" } };
            placed = First(Compose(project, tall));
            var page = new PageSetup();
            var areaBottom = (page.PageHeightMm - page.MarginBottomMm) * PageSetup.PxPerMm;
            t.Check(placed.Hold.Bottom <= areaBottom + 0.5 && placed.CaptionLines != null && placed.CaptionLines[0].Y + placed.CaptionLines[0].Line.Height <= areaBottom + 0.5,
                "une image trop haute est réduite pour que sa légende tienne dans la zone de texte");

            // — Un changement d'apparence seul redessine la page.
            var before = First(Compose(project, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Framed = true } })).Look;
            var after = First(Compose(project, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, X = 0, Y = 60, Framed = true, Opacity = 0.5 } })).Look;
            t.Check(before != after, "l'apparence d'un cadre fait partie de ce que la page compare");
        }

        private static int CountLines(string shape)
        {
            var count = 0;
            foreach (var c in shape) if (c == ':') count++;
            return count;
        }

        private static string CaptionText(PlacedImage placed, int index)
        {
            var text = new StringBuilder();
            foreach (var piece in placed.CaptionLines[index].Line.Pieces) text.Append(piece.Text);
            return text.ToString().Replace(" ", "").Replace(((char)0xA0).ToString(), "");
        }

        // ------------------------------------------------------------ le .plot

        private static void Persistence(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c102-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var text = project.Category(Project.KeyWritings).Children[0];
                var id = project.AddImage(Png(600, 400, 2), ".png");
                var orphan = project.AddImage(Png(300, 300, 3), ".png");
                project.FindImage(id).Preview = new byte[] { 1, 2, 3, 4, 5 };
                project.FindImage(orphan).Preview = new byte[] { 9, 9 };
                var layout = new ImageLayout
                {
                    Name = "lande.png", Width = 150, Height = 100, X = 12.5, Y = 60, Wrap = ImageLayout.WrapFront,
                    Alt = "Une lande sous le vent", Caption = "La lande, au matin", Credit = "© A. Nonyme",
                    Framed = true, Fit = ImageLayout.FitWhole, Zoom = 1.75, PanX = 0.2, PanY = 0.9, Rotation = -12.5, FlipH = true, FlipV = true, Locked = true,
                    GapLeft = 3, GapTop = 0, GapRight = 14.5, GapBottom = 22,
                    BorderWidth = 2.5, BorderColor = "#336699", Corner = 9, Shadow = 0.4, Opacity = 0.65
                };
                var plain = new ImageLayout { Width = 80, Height = 60 };
                text.Document = TextDocument.FromPlainText("Images :");
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = layout });
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = plain });
                var path = Path.Combine(dir, "cadre.plot");
                Marabook.Persistence.PlotFile.Save(project, path);
                var loaded = Marabook.Persistence.PlotFile.Load(path);
                var runs = loaded.Category(Project.KeyWritings).Children[0].Document.Paragraphs[0].Runs;
                ImageLayout first = null, second = null;
                foreach (var run in runs)
                {
                    if (run.ImageId == null) continue;
                    if (first == null) first = run.Image; else second = run.Image;
                }
                t.Check(first != null && layout.SameAs(first), "le .plot rend le cadre tel quel : ajustement, grossissement, déplacement, rotation, miroirs, verrou, marges, bordure, coins, ombre, opacité, habillage");
                t.Check(first != null && first.Alt == "Une lande sous le vent" && first.Caption == "La lande, au matin" && first.Credit == "© A. Nonyme", "…avec son texte alternatif, sa légende et son crédit");
                t.Check(first != null && first.GapTop.HasValue && Near(first.GapTop.Value, 0) && Near(first.GapRight.Value, 14.5), "une marge réglée à zéro n'est pas une marge absente");
                t.Check(second != null && (second.SameAs(plain) || (!second.Framed && second.GapLeft == null && Near(second.Zoom, 1) && Near(second.Opacity, 1) && second.Caption == null)),
                    "une image simple revient simple, sans rien d'un cadre");
                var image = loaded.FindImage(id);
                t.Check(image != null && image.Preview != null && image.Preview.Length == 5 && image.Preview[4] == 5, "l'aperçu basse qualité d'une image voyage dans le .plot");

                // Une image simple n'écrit AUCUNE des clés du cadre.
                string json = null;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                    foreach (var entry in zip.Entries)
                    {
                        if (!entry.FullName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                        {
                            var content = reader.ReadToEnd();
                            if (content.Contains("\"iframe\"")) json = content;
                        }
                    }
                t.Check(json != null && CountOf(json, "\"iframe\"") == 1 && CountOf(json, "\"izoom\"") == 1 && CountOf(json, "\"iop\"") == 1,
                    "seule l'image en cadre écrit les clés du cadre : un .plot sans cadre ne grossit pas d'un octet");
                var previews = 0;
                var orphanPreview = false;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                    foreach (var entry in zip.Entries)
                        if (entry.FullName.StartsWith("previews/", StringComparison.Ordinal))
                        {
                            previews++;
                            if (entry.FullName.Contains(orphan)) orphanPreview = true;
                        }
                t.Check(previews == 1 && !orphanPreview, "un aperçu par image ÉCRITE : une image orpheline n'en laisse pas");

                var textsOnly = Path.Combine(dir, "textes.plot");
                Marabook.Persistence.PlotFile.Save(project, textsOnly, true);
                var kept = 0;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(textsOnly))
                    foreach (var entry in zip.Entries)
                        if (entry.FullName.StartsWith("previews/", StringComparison.Ordinal)) kept++;
                t.Equal(0, kept, "« textes seuls » : pas d'images, donc pas d'aperçus");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static int CountOf(string text, string what)
        {
            var count = 0;
            for (var i = text.IndexOf(what, StringComparison.Ordinal); i >= 0; i = text.IndexOf(what, i + what.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        // ------------------------------------------------------------ PDF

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

        private static string BuildPdf(Project project, PdfExportOptions options, TextRun image)
        {
            var engine = Compose(project, image, 2);
            return Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { new PdfPart { Composition = engine.Current } }, options));
        }

        private static void Pdf(Harness t)
        {
            var saved = Platform.Images;
            Platform.Images = new FlatCodec();
            try
            {
                var icc = IccProfiles.Embedded();
                var rgb = new PdfExportOptions();
                var pdfx = new PdfExportOptions { Cmyk = true, PdfX = true, Title = "Essai", IccProfile = icc == null ? null : icc.Bytes };
                var project = Project.CreateNew();
                var id = project.AddImage(Png(600, 400, 4), ".png");

                var simple = BuildPdf(project, rgb, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100 } });
                t.Check(!simple.Contains("/ExtGState") && CountOf(simple, "/Subtype /Image") == 1, "une image simple : une image dans le PDF, sans état de transparence");
                var dormant = BuildPdf(project, rgb, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Opacity = 0.4, Shadow = 1, Rotation = 20 } });
                t.Equal(simple.Length, dormant.Length, "des réglages de cadre endormis : le même PDF, à l'octet près en longueur");

                var faded = BuildPdf(project, rgb, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Opacity = 0.4 } });
                t.Check(faded.Contains("/ExtGState") && faded.Contains("/ca 0.4") && faded.Contains("/CA 0.4"), "un cadre à 40 % d'opacité : un état graphique /ca 0.4");
                var twice = BuildPdf(project, rgb, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Opacity = 0.4, Caption = "Légende" } });
                t.Equal(1, CountOf(twice, "/Type /ExtGState"), "…déclaré une fois");

                var shadowed = BuildPdf(project, rgb, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Shadow = 0.8 } });
                t.Check(CountOf(shadowed, "/Subtype /Image") >= 3 && shadowed.Contains("/SMask"), "une ombre portée : une image de plus, portée par son masque doux");

                var turned = BuildPdf(project, rgb, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Rotation = 15, Corner = 10, BorderWidth = 2, BorderColor = "#336699", Zoom = 1.5 } });
                t.Check(turned.StartsWith("%PDF-") && CountOf(turned, "/Subtype /Image") == 1 && turned.Length > simple.Length, "tourné, arrondi, bordé, rogné : toujours UNE image, et des tracés en plus");

                // PDF/X-1a interdit la transparence : opacité et ombre sont fondues sur le blanc.
                var flat = BuildPdf(project, pdfx, new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, Framed = true, Opacity = 0.4, Shadow = 0.8 } });
                t.Check(!flat.Contains("/ExtGState") && !flat.Contains("/SMask") && !flat.Contains("/ca "), "PDF/X-1a : ni état de transparence ni masque — l'opacité et l'ombre sont fondues sur le blanc");
                t.Check(CountOf(flat, "/Subtype /Image") >= 2 && flat.Contains("/DeviceCMYK"), "…l'ombre y est une image opaque, en encres");
            }
            finally { Platform.Images = saved; }
        }

        // ------------------------------------------------------------ le rail

        private static void Rail(Harness t)
        {
            var offered = RightPanels.Offered(ItemKind.Text);
            t.Check(offered.Length > 1 && offered[0] == RightPanel.Inspector && offered[1] == RightPanel.Image, "un écrit offre l'onglet « Image », juste sous le Général");
            foreach (var kind in new[] { ItemKind.Sheet, ItemKind.Book, ItemKind.Map, ItemKind.Folder, ItemKind.Category })
                t.Check(Array.IndexOf(RightPanels.Offered(kind), RightPanel.Image) < 0, kind + " : pas d'onglet « Image » (il n'y a d'image en cadre que dans un écrit)");
            t.Check(!RightPanels.Available(RightPanel.Image, false, true, ItemKind.Text), "sans image sélectionnée : l'onglet est là, grisé");
            t.Check(RightPanels.Available(RightPanel.Image, false, true, ItemKind.Text, false, false, false, false, false, true), "une image sélectionnée : il s'ouvre");
            t.Check(!RightPanels.Available(RightPanel.Image, false, true, ItemKind.Sheet, false, false, false, false, false, true)
                && !RightPanels.Available(RightPanel.Image, true, true, ItemKind.Text, false, false, false, false, false, true),
                "…jamais hors d'un écrit, ni en mode calme");
            t.Check(RightPanels.DescribesCurrent(RightPanel.Image), "il décrit ce qu'on a sous la main : rangé avec le Général, au-dessus du filet des outils");
            t.Check(RightPanels.Name(RightPanel.Image) == "image" && RightPanels.Parse("image") == RightPanel.Image, "son nom persisté");
        }
    }
}
