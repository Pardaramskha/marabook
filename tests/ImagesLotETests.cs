using System;
using System.Collections.Generic;
using System.IO;
using Marabook.History;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C106 — le chantier des images, lot E (07/12/2026) : la gestion.
    /// E4 : les retouches légères (luminosité, contraste, niveaux de gris), non
    /// destructives, les mêmes à l'écran et dans le PDF. E3 : les images liées
    /// à leur fichier. E1 : l'inventaire de la médiathèque et « remplacer
    /// partout ». E2 : le contrôle en amont.</summary>
    public static class ImagesLotETests
    {
        public static void Run(Harness t)
        {
            t.Suite("C106 — images, lot E : retouches non destructives, images liées, médiathèque, remplacer partout, contrôle en amont (07/12)");
            Retouch(t);
            RetouchInPdf(t);
            Persistence(t);
            Links(t);
            Inventory(t);
            Swap(t);
            Preflight(t);
            PreflightPages(t);
        }

        // ------------------------------------------------------------ aides

        private static readonly byte[] PngHead = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };

        private static byte[] Png(int width, int height, int salt, int length = 40)
        {
            var bytes = new byte[length];
            Array.Copy(PngHead, bytes, PngHead.Length);
            bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16); bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
            bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16); bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;
            bytes[24] = 8; bytes[25] = 6;
            bytes[39] = (byte)salt;
            return bytes;
        }

        private static bool Near(double a, double b, double slack = 0.01) { return Math.Abs(a - b) <= slack; }

        private static BinderItem FirstText(Project project)
        {
            var item = project.Category(Project.KeyWritings).Children[0];
            item.Document = TextDocument.FromPlainText("Des images :");
            return item;
        }

        private static TextRun Place(BinderItem item, string id, double width, double height, string name = null)
        {
            var run = new TextRun { ImageId = id, Image = new ImageLayout { Width = width, Height = height, Name = name } };
            item.Document.Paragraphs[0].Runs.Add(run);
            return run;
        }

        // ------------------------------------------------------------ E4 : les retouches

        private static void Retouch(Harness t)
        {
            var simple = new ImageLayout { Brightness = 40, Gray = true };
            t.Check(ImageRetouch.Of(simple) == null, "une image SIMPLE n'est jamais retouchée : les retouches sont un réglage du mode cadre");
            t.Check(ImageRetouch.Of(new ImageLayout { Framed = true }) == null && ImageRetouch.Of(null) == null, "un cadre sans réglage n'a pas de retouche");
            var framed = new ImageLayout { Framed = true, Brightness = 40, Contrast = -20, Gray = true };
            var retouch = ImageRetouch.Of(framed);
            t.Check(retouch != null && retouch.Brightness == 40 && retouch.Contrast == -20 && retouch.Gray, "un cadre réglé porte ses retouches");
            t.Check(ImageRetouch.Of(new ImageLayout { Framed = true, Brightness = 900 }).Brightness == 100 && ImageRetouch.Clamp(double.NaN) == 0, "les réglages sont bornés à ±100");

            // — La table : identité sans réglage, monotone, bornée.
            var identity = new ImageRetouch { Gray = true }.Table();
            var same = true;
            for (var i = 0; i < 256; i++) if (identity[i] != i) same = false;
            t.Check(same, "sans luminosité ni contraste, la table laisse chaque valeur à sa place");
            foreach (var pair in new[] { new[] { 100.0, 100.0 }, new[] { -100.0, -100.0 }, new[] { 60.0, -40.0 }, new[] { -35.0, 80.0 } })
            {
                var table = new ImageRetouch { Brightness = pair[0], Contrast = pair[1] }.Table();
                var rising = true;
                for (var i = 1; i < 256; i++) if (table[i] < table[i - 1]) rising = false;
                t.Check(rising, "la table ne s'inverse jamais (luminosité " + pair[0] + ", contraste " + pair[1] + ")");
            }
            var bright = new ImageRetouch { Brightness = 100 }.Table();
            var dark = new ImageRetouch { Brightness = -100 }.Table();
            t.Check(bright[128] == 255 && bright[0] >= 127 && dark[127] == 0 && dark[255] <= 128, "à fond de course, la luminosité mène un gris moyen au blanc, ou au noir");
            var hard = new ImageRetouch { Contrast = 100 }.Table();
            var soft = new ImageRetouch { Contrast = -100 }.Table();
            t.Check(hard[64] < 64 && hard[192] > 192 && soft[0] > 60 && soft[255] < 195 && Math.Abs(hard[128] - 128) <= 2 && Math.Abs(soft[128] - 128) <= 1,
                "le contraste écarte ou rapproche les valeurs autour du gris moyen (" + hard[64] + ", " + hard[192] + " ; " + soft[0] + ", " + soft[255] + ")");

            // — Les pixels.
            var rgb = new byte[] { 200, 10, 10, 10, 200, 10 };
            new ImageRetouch { Gray = true }.Apply(rgb, 2);
            t.Check(rgb[0] == 67 && rgb[1] == 67 && rgb[2] == 67 && rgb[3] == 122 && rgb[4] == 122 && rgb[5] == 122, "les niveaux de gris prennent la luminance perçue (" + rgb[0] + ", " + rgb[3] + ")");
            var untouched = new byte[] { 1, 2, 3 };
            new ImageRetouch().Apply(untouched, 1);
            t.Check(untouched[0] == 1 && untouched[2] == 3, "sans retouche, les pixels ne bougent pas");
            var screen = new byte[] { 0, 0, 0, 0, 100, 0, 0, 128, 10, 20, 30, 255 };
            new ImageRetouch { Brightness = 50 }.ApplyPremultiplied(screen, 3, false);
            t.Check(screen[0] == 0 && screen[3] == 0 && screen[7] == 128 && screen[11] == 255, "à l'écran, l'alpha n'est jamais touché, un pixel transparent non plus");
            t.Check(screen[4] <= 128 && screen[5] <= 128 && screen[6] <= 128 && screen[5] > 0, "un pixel à demi transparent reste prémultiplié : aucun canal ne dépasse son alpha");
            t.Check(screen[8] == 10 + 64 && screen[9] == 20 + 64 && screen[10] == 30 + 64, "un pixel plein passe par la table (" + screen[8] + ")");

            // — Le placement.
            var twin = new ImageLayout { Framed = true, Brightness = 40, Contrast = -20, Gray = true };
            t.Check(framed.SameAs(twin), "deux placements aux mêmes retouches sont les mêmes");
            twin.Contrast = -21;
            t.Check(!framed.SameAs(twin), "…et ne le sont plus dès qu'un réglage diffère");
            t.Check(new ImageRetouch { Brightness = 10 }.Key != new ImageRetouch { Brightness = 10, Gray = true }.Key && retouch.Describe().Contains("niveaux de gris") && retouch.Describe().Contains("+40"),
                "la clé distingue les retouches ; elles se disent en clair (« " + retouch.Describe() + " »)");
        }

        private static void RetouchInPdf(Harness t)
        {
            var saved = Platform.Images;
            var codec = new ImagesLotATests.FakeCodec { Rgb = new byte[] { 200, 10, 10, 10, 200, 10, 10, 10, 200, 90, 90, 90 } };
            Platform.Images = codec;
            try
            {
                var options = new PdfExportOptions();
                var project = Project.CreateNew();
                var photo = ImagesLotATests.Jpeg(600, 400, 3, false, 0);
                var id = project.AddImage(photo, ".jpg");

                var plain = ImagesLotATests.Run(id, 150, 100);
                plain.Image.Framed = true;
                var pdf = ImagesLotATests.BuildPdf(project, options, plain);
                t.Check(pdf.Contains("/Filter /DCTDecode") && codec.Decodes == 0, "un cadre sans retouche : le JPEG entre toujours tel quel");

                var dormant = ImagesLotATests.Run(id, 150, 100);
                dormant.Image.Brightness = 30; // image simple : la retouche dort
                t.Check(ImagesLotATests.BuildPdf(project, options, dormant).Contains("/Filter /DCTDecode") && codec.Decodes == 0, "une image simple garde ses octets, même avec un réglage endormi");

                var brighter = ImagesLotATests.Run(id, 150, 100);
                brighter.Image.Framed = true;
                brighter.Image.Brightness = 30;
                var before = codec.Decodes;
                pdf = ImagesLotATests.BuildPdf(project, options, brighter);
                t.Check(!pdf.Contains("/DCTDecode") && codec.Decodes == before + 1 && pdf.Contains("/Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode"),
                    "retouchée, l'image est décodée, passée par la table et écrite sans perte");

                var gray = ImagesLotATests.Run(id, 150, 100);
                gray.Image.Framed = true;
                gray.Image.Gray = true;
                pdf = ImagesLotATests.BuildPdf(project, new PdfExportOptions { Cmyk = true }, gray);
                t.Check(pdf.Contains("/Width 2 /Height 2 /ColorSpace /DeviceGray") && !pdf.Contains("/DeviceCMYK /BitsPerComponent"), "en niveaux de gris, elle part sur le noir seul dans un PDF CMJN");

                // — La même image, deux retouches : deux images dans le PDF ; la même retouche deux fois : une seule.
                var other = ImagesLotATests.Run(id, 150, 100);
                other.Image.Framed = true;
                other.Image.Contrast = 50;
                var twin = ImagesLotATests.Run(id, 150, 100);
                twin.Image.Framed = true;
                twin.Image.Brightness = 30;
                t.Check(ImagesLotATests.CountOf(ImagesLotATests.BuildPdf(project, options, brighter, other), "/Subtype /Image") == 2, "la même image retouchée de deux façons : deux images dans le PDF");
                t.Check(ImagesLotATests.CountOf(ImagesLotATests.BuildPdf(project, options, brighter, twin), "/Subtype /Image") == 1, "la même retouche posée deux fois : une seule");
                t.Check(ImagesLotATests.CountOf(ImagesLotATests.BuildPdf(project, options, plain, brighter), "/Subtype /Image") == 2, "l'image telle quelle et sa version retouchée cohabitent");

                // — La transparence suit.
                codec.Alpha = new byte[] { 255, 128, 0, 255 };
                var drawingId = project.AddImage(new byte[] { 9, 9, 9, 9, 1 }, ".png");
                var drawing = ImagesLotATests.Run(drawingId, 100, 100);
                drawing.Image.Framed = true;
                drawing.Image.Contrast = 40;
                t.Check(ImagesLotATests.BuildPdf(project, options, drawing).Contains("/SMask "), "une image détourée retouchée garde son masque de transparence");
                codec.Alpha = null;
            }
            finally { Platform.Images = saved; }
        }

        // ------------------------------------------------------------ le .plot

        private static void Persistence(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c106-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var item = FirstText(project);
                var a = project.AddImage(Png(600, 400, 1), ".png");
                var b = project.AddImage(Png(600, 400, 2), ".png");
                var run = Place(item, a, 200, 100, "paysage.png");
                run.Image.Framed = true;
                run.Image.Brightness = -30;
                run.Image.Contrast = 45;
                run.Image.Gray = true;
                Place(item, b, 200, 100);
                var source = Path.Combine(dir, "paysage.png");
                File.WriteAllBytes(source, Png(600, 400, 1));
                ImageLinks.Link(project.FindImage(a), source);
                var path = Path.Combine(dir, "retouches.plot");
                PlotFile.Save(project, path);

                var warnings = new List<string>();
                var loaded = PlotFile.Load(path, warnings);
                var back = loaded.Category(Project.KeyWritings).Children[0].Document.Paragraphs[0].Runs;
                ImageLayout first = null, second = null;
                foreach (var r in back)
                {
                    if (r.ImageId == a) first = r.Image;
                    if (r.ImageId == b) second = r.Image;
                }
                t.Check(first != null && first.Brightness == -30 && first.Contrast == 45 && first.Gray, "le .plot rend les retouches d'un placement");
                t.Check(second != null && second.Brightness == 0 && second.Contrast == 0 && !second.Gray, "…et n'en invente pas aux autres");
                var linked = loaded.FindImage(a);
                t.Check(linked.IsLinked && linked.LinkPath == source && linked.LinkTime == project.FindImage(a).LinkTime && linked.LinkSize == 40 && ImageLinks.StateOf(linked) == ImageLinks.Fresh,
                    "le .plot rend le lien d'une image : chemin, date et poids");
                t.Check(!loaded.FindImage(b).IsLinked && warnings.Count == 0, "une image sans lien reste sans lien, sans avertissement");
                t.Check(!loaded.ReadOnlyNewerFormat, "le format du .plot n'a pas bougé : des clés facultatives");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ------------------------------------------------------------ E3 : les images liées

        private static void Links(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c106l-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var item = FirstText(project);
                var a = project.AddImage(Png(600, 400, 1), ".png");
                var b = project.AddImage(Png(600, 400, 2), ".png");
                Place(item, a, 200, 100);
                var image = project.FindImage(a);
                t.Check(ImageLinks.StateOf(image) == ImageLinks.None && !ImageLinks.Any(project) && ImageLinks.ChangedIds(project).Count == 0, "sans lien : rien à surveiller");
                var source = Path.Combine(dir, "a.png");
                File.WriteAllBytes(source, Png(600, 400, 1));
                ImageLinks.Link(image, source);
                t.Check(image.IsLinked && ImageLinks.StateOf(image) == ImageLinks.Fresh && ImageLinks.Any(project), "liée à son fichier : le lien est à jour");
                // Une date qui bouge d'une seconde (clé USB, dossier synchronisé) ne compte pas.
                File.SetLastWriteTimeUtc(source, new DateTime(image.LinkTime, DateTimeKind.Utc).AddSeconds(1));
                t.Check(ImageLinks.StateOf(image) == ImageLinks.Fresh, "une date arrondie d'une seconde n'est pas un changement");
                File.SetLastWriteTimeUtc(source, new DateTime(image.LinkTime, DateTimeKind.Utc).AddMinutes(5));
                t.Check(ImageLinks.StateOf(image) == ImageLinks.Changed, "le fichier réécrit plus tard : modifié");
                ImageLinks.Link(image, source);
                t.Check(ImageLinks.StateOf(image) == ImageLinks.Fresh, "relier remet le lien à jour");
                File.WriteAllBytes(source, Png(600, 400, 1, 64));
                File.SetLastWriteTimeUtc(source, new DateTime(image.LinkTime, DateTimeKind.Utc));
                t.Check(ImageLinks.StateOf(image) == ImageLinks.Changed, "un autre poids à la même date : modifié");
                var changed = ImageLinks.ChangedIds(project);
                t.Check(changed.Count == 1 && changed[0] == a, "le projet sait quelles images reprendre");
                // Une image liée mais inutilisée ne se signale pas.
                var other = Path.Combine(dir, "b.png");
                File.WriteAllBytes(other, Png(600, 400, 2));
                ImageLinks.Link(project.FindImage(b), other);
                File.WriteAllBytes(other, Png(600, 400, 2, 80));
                t.Check(ImageLinks.StateOf(project.FindImage(b)) == ImageLinks.Changed && ImageLinks.ChangedIds(project).Count == 1, "une image qui ne sert plus n'est pas signalée");
                File.Delete(source);
                t.Check(ImageLinks.StateOf(image) == ImageLinks.Missing && ImageLinks.ChangedIds(project).Count == 0, "le fichier disparu : introuvable — rien à reprendre");
                t.Check(ImageLinks.StateLabel(ImageLinks.Missing).Length > 0 && ImageLinks.StateLabel(ImageLinks.None) == "", "chaque état a son libellé");
                ImageLinks.Unlink(image);
                t.Check(!image.IsLinked && ImageLinks.StateOf(image) == ImageLinks.None, "délier retire le lien");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ------------------------------------------------------------ E1 : la médiathèque

        private static LibraryImage Find(List<LibraryImage> list, string id)
        {
            foreach (var entry in list) if (entry.Id == id) return entry;
            return null;
        }

        private static void Inventory(Harness t)
        {
            var project = Project.CreateNew();
            var item = FirstText(project);
            item.Title = "Chapitre un";
            item.Page = new PageSetup();
            var big = project.AddImage(Png(2400, 1600, 1, 9000), ".png");
            var small = project.AddImage(Png(600, 400, 2, 3000), ".png");
            var lone = project.AddImage(Png(100, 100, 3, 500), ".png");
            Place(item, big, 384, 256, "grande.png");
            Place(item, small, 192, 128, "petite.png"); // 600 px sur 2 pouces : 300 ppp
            Place(item, small, 384, 256);               // 600 px sur 4 pouces : 150 ppp
            item.ImageId = small;                       // et sa tuile

            var list = ImageLibrary.Inventory(project);
            t.Check(list.Count == 3 && list[0].Id == big && list[1].Id == small && list[2].Id == lone, "l'inventaire liste toutes les images, les plus lourdes d'abord");
            var entry = Find(list, small);
            t.Check(entry.Uses.Count == 3 && entry.InTexts && !entry.Unused && entry.Name == "petite.png" && entry.PixelWidth == 600 && entry.PixelHeight == 400,
                "une image connaît ses usages (" + entry.Uses.Count + "), son nom et ses dimensions");
            t.Check(Near(entry.MinPpi, 150, 1), "sa résolution est celle de sa pose la plus grande (" + entry.MinPpi.ToString("0.#") + " ppp)");
            t.Check(Near(Find(list, big).MinPpi, 600, 2) && Find(list, big).Weight == 9000, "une image bien définie le dit (" + Find(list, big).MinPpi.ToString("0.#") + " ppp), et pèse ce que pèse son fichier");
            var unused = Find(list, lone);
            t.Check(unused.Unused && unused.MinPpi == 0 && unused.Name == "image sans nom" && ImageLibrary.UsesLabel(unused) == "Inutilisée", "une image qui ne sert plus est dite inutilisée");
            t.Check(ImageLibrary.UsesLabel(entry).StartsWith("3 usages") && ImageLibrary.UsesLabel(Find(list, big)) == "Dans « Chapitre un »", "les usages se disent en clair (" + ImageLibrary.UsesLabel(entry) + ")");
            t.Check(ImageLibrary.WeightLabel(512 * 1024) == "512 Ko" && ImageLibrary.WeightLabel(3 * 1024 * 1024 + 419430) == "3,4 Mo" && ImageLibrary.WeightLabel(10) == "1 Ko", "les poids se lisent en Ko et en Mo");

            // — La corbeille : l'usage compte, mais ne fait pas la résolution.
            var trash = project.Category(Project.KeyTrash);
            var dropped = new BinderItem { Kind = ItemKind.Text, Title = "Jeté", Parent = trash, Page = new PageSetup() };
            dropped.Document = TextDocument.FromPlainText("x");
            trash.Children.Add(dropped);
            Place(dropped, big, 2000, 1333);
            list = ImageLibrary.Inventory(project);
            entry = Find(list, big);
            t.Check(entry.Uses.Count == 2 && entry.Uses[1].InTrash && Near(entry.MinPpi, 600, 2) && entry.Uses[1].Describe().EndsWith("(corbeille)"), "un usage dans la corbeille est compté et signalé, sans peser sur la résolution");
        }

        private static void Swap(Harness t)
        {
            var project = Project.CreateNew();
            var item = FirstText(project);
            var a = project.AddImage(Png(600, 300, 1), ".png");
            var b = project.AddImage(Png(400, 400, 2), ".png");
            var simple = Place(item, a, 200, 100, "avant.png");
            var framed = Place(item, a, 300, 150, "avant.png");
            framed.Image.Framed = true;
            framed.Image.Caption = "Une légende";
            var bare = new TextRun { ImageId = a };
            item.Document.Paragraphs[0].Runs.Add(bare);
            var elsewhere = Place(item, b, 50, 50, "autre.png");
            item.ImageId = a;
            var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = "Fiche" };
            sheet.Document = TextDocument.FromPlainText("Portrait : ![x](" + MarkdownDialect.ImageAddress(a) + ") et fin.");
            var sheets = project.Category(Project.KeyWritings);
            sheet.Parent = sheets;
            sheets.Children.Add(sheet);

            var swap = ImageSwap.Plan(project, a, b, "apres.png", 400, 400);
            t.Check(swap.Uses == 5 && swap.Items.Count == 2 && swap.Touches(item) && swap.Touches(sheet), "le plan trouve chaque usage : trois poses, une tuile, une fiche (" + swap.Uses + ")");
            t.Check(ImageSwap.Plan(project, a, a, null, 1, 1).Uses == 0 && ImageSwap.Plan(project, "fantome", b, null, 1, 1).Uses == 0, "rien à remplacer pour la même image, ni pour une image que personne ne cite");

            var history = new HistoryManager();
            history.Run(new ImageSwapAction(project, swap, "Image remplacée", "apres.png"));
            t.Check(simple.ImageId == b && framed.ImageId == b && bare.ImageId == b && item.ImageId == b && elsewhere.ImageId == b, "remplacée partout : poses et tuile");
            t.Check(sheet.Document.ToPlainText().Contains(MarkdownDialect.ImageAddress(b)) && !sheet.Document.ToPlainText().Contains(MarkdownDialect.ImageAddress(a)), "…et l'image citée en Markdown dans une fiche");
            t.Check(simple.Image.Width == 200 && Near(simple.Image.Height, 200) && simple.Image.Name == "apres.png", "une image simple garde sa largeur et prend les proportions de la nouvelle");
            t.Check(framed.Image.Width == 300 && framed.Image.Height == 150 && framed.Image.Framed && framed.Image.Caption == "Une légende" && framed.Image.Name == "apres.png", "un cadre garde sa forme et sa légende");
            t.Check(elsewhere.Image.Name == "autre.png" && elsewhere.Image.Width == 50, "les autres images ne sont pas touchées");
            var list = ImageLibrary.Inventory(project);
            t.Check(Find(list, a).Unused && Find(list, b).Uses.Count == 6, "l'image d'avant ne sert plus ; elle reste dans le projet pour l'annulation");

            history.Undo();
            t.Check(simple.ImageId == a && framed.ImageId == a && bare.ImageId == a && item.ImageId == a && elsewhere.ImageId == b, "annulé : chaque usage retrouve l'image d'avant");
            t.Check(simple.Image.Height == 100 && simple.Image.Name == "avant.png" && framed.Image.Name == "avant.png" && bare.Image == null, "…sa hauteur, son nom — et une pose sans réglage redevient sans réglage");
            t.Check(sheet.Document.ToPlainText().Contains(MarkdownDialect.ImageAddress(a)), "…et la fiche son adresse");
            history.Redo();
            t.Check(simple.ImageId == b && Near(simple.Image.Height, 200) && bare.ImageId == b, "refait : remplacée de nouveau");
        }

        // ------------------------------------------------------------ E2 : le contrôle en amont

        private static int Count(List<ImageIssue> issues, string kind)
        {
            var count = 0;
            foreach (var issue in issues) if (issue.Kind == kind) count++;
            return count;
        }

        private static void Preflight(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c106p-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var item = FirstText(project);
                item.Title = "Chapitre un";
                item.Page = new PageSetup();
                var fine = project.AddImage(Png(2400, 1600, 1), ".png");
                var soft = project.AddImage(Png(900, 600, 2), ".png");
                var rough = project.AddImage(Png(300, 200, 3), ".png");
                var good = Place(item, fine, 384, 256, "nette.png");
                good.Image.Alt = "Un phare sous l'orage";
                var under = Place(item, soft, 384, 256, "molle.png");   // 900 px sur 4 pouces : 225 ppp
                var low = Place(item, rough, 384, 256, "floue.png");    // 300 px sur 4 pouces : 75 ppp
                low.Image.Alt = "Une barque";
                var ghost = Place(item, "fantome", 100, 100, "perdue.png");
                var slot = new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout { Width = 100, Height = 100, Framed = true } };
                item.Document.Paragraphs[0].Runs.Add(slot);

                var texts = ImagePreflight.Texts(project, null);
                t.Check(texts.Count == 1 && texts[0] == item, "le contrôle regarde les écrits qui portent des images");
                var issues = ImagePreflight.Scan(project, texts);
                t.Check(Count(issues, ImagePreflight.Low) == 1 && Count(issues, ImagePreflight.Under) == 1, "basse définition sous 150 ppp, avertissement sous 300 ppp");
                ImageIssue lowIssue = null;
                foreach (var issue in issues) if (issue.Kind == ImagePreflight.Low) lowIssue = issue;
                t.Check(lowIssue.Run == low && lowIssue.Item == item && lowIssue.Name == "floue.png" && lowIssue.Level == ImagePreflight.Problem && lowIssue.Text.Contains("75 ppp") && lowIssue.Text.Contains("2,5 cm"),
                    "un constat dit son image, son écrit, et quoi viser (« " + lowIssue.Text + " »)");
                t.Check(Count(issues, ImagePreflight.Missing) == 1 && Count(issues, ImagePreflight.Slot) == 1, "une image introuvable est un défaut ; un emplacement vide est signalé");
                t.Check(Count(issues, ImagePreflight.Alt) == 1, "le texte alternatif manquant est signalé — pas pour l'image introuvable ni l'emplacement (" + Count(issues, ImagePreflight.Alt) + ")");
                t.Check(Count(issues, ImagePreflight.Rgb) == 3, "les images en RVB sont signalées, pour information (" + Count(issues, ImagePreflight.Rgb) + ")");
                t.Check(ImagePreflight.Summary(issues) == "2 défauts, 2 avertissements, 4 informations", "le bilan compte défauts, avertissements et informations (« " + ImagePreflight.Summary(issues) + " »)");
                var groups = ImagePreflight.Group(issues);
                t.Check(groups.Count == 6 && groups[0].Key == ImagePreflight.Missing && groups[1].Key == ImagePreflight.Low && groups[groups.Count - 1].Key == ImagePreflight.Rgb, "les constats sont rangés du plus grave au simple constat");
                foreach (var kind in ImagePreflight.Kinds)
                    t.Check(ImagePreflight.Title(kind, 1).Length > 0 && ImagePreflight.Title(kind, 2).Length > 0 && ImagePreflight.Advice(kind).Length > 20, "la famille « " + kind + " » a son titre et son conseil");
                t.Check(ImagePreflight.Summary(new List<ImageIssue>()) == "Rien à signaler", "sans constat : rien à signaler");

                // — Un JPEG en gris ou en CMJN n'est pas « en RVB » ; un lien modifié se voit.
                var grayId = project.AddImage(ImagesLotATests.Jpeg(2400, 1600, 1, false, 0), ".jpg");
                var gray = Place(item, grayId, 384, 256, "grise.jpg");
                gray.Image.Alt = "Gris";
                var source = Path.Combine(dir, "grise.jpg");
                File.WriteAllBytes(source, new byte[] { 1, 2, 3 });
                ImageLinks.Link(project.FindImage(grayId), source);
                File.WriteAllBytes(source, new byte[] { 1, 2, 3, 4 });
                issues = ImagePreflight.Scan(project, ImagePreflight.Texts(project, null));
                t.Check(Count(issues, ImagePreflight.Rgb) == 3 && Count(issues, ImagePreflight.LinkChanged) == 1, "un JPEG en gris n'est pas signalé en RVB ; son fichier lié modifié l'est");
                File.Delete(source);
                t.Check(Count(ImagePreflight.Scan(project, ImagePreflight.Texts(project, null)), ImagePreflight.LinkMissing) == 1, "…et son fichier disparu aussi");

                // — La portée et la corbeille.
                var trash = project.Category(Project.KeyTrash);
                var dropped = new BinderItem { Kind = ItemKind.Text, Title = "Jeté", Parent = trash };
                dropped.Document = TextDocument.FromPlainText("x");
                trash.Children.Add(dropped);
                Place(dropped, rough, 384, 256);
                t.Check(ImagePreflight.Texts(project, null).Count == 1, "la corbeille n'est pas contrôlée");
                t.Check(ImagePreflight.Texts(project, item).Count == 1 && ImagePreflight.Texts(project, dropped).Count == 1, "une portée ne regarde que ce qu'elle contient");
                t.Check(ImagePreflight.BleedOf(item) == 3, "le fond perdu attendu est de 3 mm d'office");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        private static CompositionEngine Compose(Project project, BinderItem item, PageSetup setup)
        {
            var engine = new CompositionEngine(item.Document, StyleSheet.CreateDefault(), setup, project, true, new StubGlyphMetrics());
            engine.ComposeAll();
            return engine;
        }

        private static void PreflightPages(Harness t)
        {
            var project = Project.CreateNew();
            var item = FirstText(project);
            var id = project.AddImage(Png(2400, 1600, 1), ".png");
            var setup = new PageSetup();
            var run = Place(item, id, 240, 160, "bord.png");
            run.Image.Free = true;
            run.Image.Y = 60;
            run.Image.X = 30;
            var composition = Compose(project, item, setup).Current;
            var left = composition.LeftPxFor(0);
            t.Check(ImagePreflight.ScanPages(item, composition, 3).Count == 0, "une image dans la page : rien à dire de sa place");

            // — Posée pile au bord de la page : il lui manque le fond perdu.
            run.Image.X = -left;
            composition = Compose(project, item, setup).Current;
            var issues = ImagePreflight.ScanPages(item, composition, 3);
            t.Check(issues.Count == 1 && issues[0].Kind == ImagePreflight.Edge && issues[0].Run == run && issues[0].Page == 1 && issues[0].Text.Contains("à gauche") && issues[0].Text.Contains("3 mm"),
                "une image au bord de la page sans fond perdu est signalée (" + (issues.Count > 0 ? issues[0].Text : "aucun constat") + ")");

            // — En cadre, étirée jusqu'au fond perdu : plus rien (une image simple, elle, s'arrête au bord de la page).
            run.Image.Framed = true;
            run.Image.X = -left - 3 * PageSetup.PxPerMm;
            composition = Compose(project, item, setup).Current;
            issues = ImagePreflight.ScanPages(item, composition, 3);
            t.Check(issues.Count == 0, "étirée jusqu'aux 3 mm de fond perdu, elle ne l'est plus (" + (issues.Count > 0 ? issues[0].Kind + " " + issues[0].Text + " x=" + composition.Pages[0].Images[0].Rect.X : "") + ")");
            // — Sans fond perdu demandé, le bord n'est pas un défaut.
            run.Image.X = -left;
            composition = Compose(project, item, setup).Current;
            t.Check(ImagePreflight.ScanPages(item, composition, 0).Count == 0, "sans fond perdu attendu, toucher le bord n'est pas signalé");
            t.Check(ImagePreflight.ScanPages(null, composition, 3).Count == 0 && ImagePreflight.ScanPages(item, null, 3).Count == 0, "rien à contrôler : rien à dire");
        }
    }
}
