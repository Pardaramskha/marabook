using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>La sonde de la SUITE DES IMAGES (2.0.0, 05/12/2026) : les
    /// correctifs du lot B (ombre et bordure au tracé d'un PNG détouré,
    /// curseur d'ombre ramené à zéro, sections dépliantes du panneau), B2 bis
    /// (poignée de rotation), B3 bis (légende numérotée, table des
    /// illustrations) et le lot C — ancrages, image dans la ligne, hors-texte
    /// (pleine page, double page), fond perdu, habillage au contour, repères
    /// magnétiques, alignement et répartition de plusieurs images. Jouée avec
    /// MARABOOK_PROBE_ONLY=images, après les lots A et B.</summary>
    public static partial class Probes
    {
        /// <summary>Un PNG DÉTOURÉ : un disque et un triangle sur fond transparent.</summary>
        private static byte[] CutOutPng(int size)
        {
            using (var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                using (var paint = new SKPaint { Color = new SKColor(200, 70, 50), IsAntialias = true })
                {
                    canvas.DrawCircle(size * 0.5f, size * 0.40f, size * 0.34f, paint);
                    paint.Color = new SKColor(40, 90, 160);
                    using (var path = new SKPath())
                    {
                        path.MoveTo(size * 0.5f, size * 0.52f);
                        path.LineTo(size * 0.96f, size * 0.97f);
                        path.LineTo(size * 0.04f, size * 0.97f);
                        path.Close();
                        canvas.DrawPath(path, paint);
                    }
                }
                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }

        /// <summary>Le rendu réel d'une page d'un PDF par PDFium, gardé en PNG dans le dossier des captures.</summary>
        private static void ProbePdfPage(byte[] pdf, string name, int pageIndex, int expectedPages, bool colored = true)
        {
            var shots = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
            if (!string.IsNullOrEmpty(shots)) File.WriteAllBytes(Path.Combine(shots, name + ".pdf"), pdf);
            var pdfiumFolder = Environment.GetEnvironmentVariable("MARABOOK_PROBE_PDFIUM");
            if (string.IsNullOrEmpty(pdfiumFolder) || !Directory.Exists(pdfiumFolder))
            {
                Console.WriteLine("  PDFium n'est pas donné (MARABOOK_PROBE_PDFIUM) : le rendu réel de " + name + " n'est pas joué.");
                return;
            }
            var pdfiumBefore = Pdfium.FolderOverride;
            Pdfium.FolderOverride = pdfiumFolder;
            try
            {
                int error;
                using (var opened = Pdfium.Open(pdf, null, out error))
                {
                    Check(opened != null && opened.PageCount == expectedPages, "PDFium ouvre " + name + ".pdf (" + (opened == null ? Pdfium.ErrorText(error) : opened.PageCount + " pages") + ")");
                    if (opened == null) return;
                    int width, height;
                    var pixels = opened.Render(pageIndex, 1100, out width, out height);
                    var inked = 0;
                    if (pixels != null)
                        for (var i = 0; i < pixels.Length; i += 4)
                            if (Math.Abs(pixels[i] - pixels[i + 2]) > 40) inked++;
                    // colored : la page porte une image en couleurs ; sinon (des blocs de texte), il suffit qu'elle se dessine.
                    if (colored) Check(pixels != null && inked > width * height / 400, "…sa page " + (pageIndex + 1) + " se dessine, image comprise (" + (pixels == null ? 0 : inked * 100 / (width * height)) + " % de couleur)");
                    else Check(pixels != null, "…sa page " + (pageIndex + 1) + " se dessine");
                    if (pixels == null || string.IsNullOrEmpty(shots)) return;
                    using (var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul)))
                    {
                        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
                        using (var image = SKImage.FromBitmap(bitmap))
                        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                            File.WriteAllBytes(Path.Combine(shots, name + "-page" + (pageIndex + 1) + ".png"), data.ToArray());
                    }
                }
            }
            finally { Pdfium.FolderOverride = pdfiumBefore; }
        }

        private static string CaptionTextOf(PlacedImage image)
        {
            var text = new StringBuilder();
            if (image == null || image.CaptionLines == null) return "";
            foreach (var placed in image.CaptionLines)
                foreach (var piece in placed.Line.Pieces)
                    if (piece.Text != null) text.Append(piece.Text).Append(' ');
            return text.ToString();
        }

        private static async Task ProbeImagesPage(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- images, suite : tracé des PNG détourés, sections dépliantes, rotation à la poignée, légendes numérotées, lot C (2.0.0, 05/12)");
            var added = new List<BinderItem>();
            var panelBefore = AppSettings.RightPanel;
            var lockedBefore = AppSettings.RailLocked;
            var foldsBefore = AppSettings.ImageFolds;
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-images-c-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                AppSettings.RailLocked = false;
                AppSettings.ImageFolds = AppSettings.DefaultImageFolds;
                shell.SetRightPanelForProbe(RightPanel.Inspector);
                var writings = project.Category(Project.KeyWritings);
                var text = new BinderItem { Kind = ItemKind.Text, Title = "Mise en page (sonde)", Document = new TextDocument() };
                for (var i = 0; i < 16; i++)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = "Un paragraphe de la mise en page, assez long pour faire plusieurs lignes dans la colonne, afin que le texte ait à couler autour des images, à suivre leur contour, et que la page en compte assez pour qu'on voie où elles se posent. Le vent tournait sur la lande et les herbes hautes pliaient sous lui comme une mer lente." });
                    text.Document.Paragraphs.Add(paragraph);
                }
                text.Parent = writings;
                writings.Children.Add(text);
                added.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                await Settle();
                await Settle();
                var composed = shell.Composed;
                var editor = shell.Editor;
                if (composed == null || editor == null || !editor.IsVisible) { Check(false, "l'écrit de la sonde est ouvert dans l'éditeur"); return; }
                var pagesBefore = composed.CurrentComposition.Pages.Count;

                var cutout = Path.Combine(folder, "detouree.png");
                File.WriteAllBytes(cutout, CutOutPng(900));
                Check(composed.DropImageFiles(new[] { cutout }, new Point(260, 300)) == 1, "un PNG détouré est déposé dans l'écrit");
                await Settle();
                var run = composed.SelectedImage;
                var panel = shell.ImagePanelForProbe;
                if (run == null || panel == null) { Check(false, "l'image déposée est sélectionnée, son panneau ouvert"); return; }
                Click(Tagged<ToggleButton>(panel, "image-mode-frame"));
                await Settle();
                panel = shell.ImagePanelForProbe;
                var layout = run.EnsureImage();
                int pageIndex;
                Check(layout.Framed && editor.EditSelectedImage(delegate(ImageLayout l) { l.Width = 220; l.Height = 220; l.X = 20; l.Y = 90; l.Wrap = ImageLayout.WrapAround; }), "elle passe en cadre, posée dans la page");
                await Settle();

                // ------------------------------------------------ les sections dépliantes
                Func<string, bool> open = delegate(string key)
                {
                    var body = Tagged<StackPanel>(shell.ImagePanelForProbe, "image-fold-body-" + key);
                    return body != null && body.IsVisible;
                };
                var keys = new[] { "frame", "content", "place", "wrap", "look", "texts" };
                Check(keys.All(delegate(string key) { return Tagged<Border>(panel, "image-fold-" + key) != null; }), "le mode cadre range ses réglages en six sections à en-tête");
                Check(open("frame") && open("texts") && !open("content") && !open("place") && !open("wrap") && !open("look"),
                    "…« Cadre » et « Légende et description » ouvertes, les autres repliées : la colonne tient dans le rail");
                Shot(shell, "images-c0-sections-repliees.png");
                shell.SetImageFoldForProbe("look", true);
                shell.SetImageFoldForProbe("frame", false);
                await Settle();
                Check(open("look") && !open("frame") && AppSettings.ImageFoldOpen("look") && !AppSettings.ImageFoldOpen("frame"), "une section se déplie et se replie, son état est gardé dans les réglages");
                composed.DeselectImage(true);
                await Settle();
                composed.SelectImageRun(run);
                await Settle();
                panel = shell.ImagePanelForProbe;
                Check(open("look") && !open("frame"), "…et retrouvé quand le panneau se rouvre");
                shell.SetImageFoldForProbe("frame", true);
                shell.SetImageFoldForProbe("place", true);
                shell.SetImageFoldForProbe("wrap", true);
                await Settle();

                // ------------------------------------------------ l'ombre et la bordure au tracé
                var stored = project.FindImage(run.ImageId);
                Check(stored != null && stored.Alpha() != null, "l'image détourée a un plan de transparence");
                Tagged<Slider>(panel, "image-shadow").Value = 80;
                Check(editor.EditSelectedImage(delegate(ImageLayout l) { l.BorderWidth = 4; l.BorderColor = "#1F3A5F"; }), "une ombre portée et une bordure lui sont données");
                await Settle();
                var placed = composed.SelectedPlacedImage(out pageIndex);
                var decor = ImageDecor.For(stored, placed.Frame);
                Check(decor != null && decor.Shadow != null && decor.Ring != null, "à l'écran, l'ombre et la bordure sont celles du TRACÉ de l'image, pas du cadre");
                var opaqueStored = new ProjectImage { Bytes = ImageImport.Synthetic(300, 300, false, false), Extension = ".jpg" };
                Check(ImageDecor.For(opaqueStored, placed.Frame) == null, "…une image opaque garde l'ombre et la bordure de son cadre");
                Shot(shell, "images-c1-ombre-et-bordure-au-trace.png");

                // Le curseur d'ombre ramené à zéro À PETITS PAS : l'ombre s'en va.
                var shadow = Tagged<Slider>(panel, "image-shadow");
                foreach (var step in new[] { 40.0, 3.0, 0.9, 0.6, 0.3, 0.0 })
                {
                    shadow.Value = step;
                    await Settle();
                }
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Shadow == 0 && placed.Frame.Shadow == 0, "le curseur d'ombre ramené à zéro à petits pas : l'ombre est bien retirée (" + layout.Shadow + ")");
                decor = ImageDecor.For(stored, placed.Frame);
                Check(decor == null || decor.Shadow == null, "…et plus rien ne la dessine");
                shadow.Value = 60;
                await Settle();

                // ------------------------------------------------ B2 bis : la poignée de rotation
                var overlay = composed.ImageOverlayForProbe();
                Check(overlay.Contains("image-rotation-knob") && overlay.Count(delegate(string part) { return part == "poignée"; }) == 8, "un cadre sélectionné montre sa poignée de rotation, au-dessus de ses huit poignées");
                placed = composed.SelectedPlacedImage(out pageIndex);
                var center = composed.ImagePointForProbe(0.5, 0.5).Value;
                var knob = composed.ImagePointForProbe(0.5, -22 / placed.Rect.Height).Value;
                Check(composed.ImagePressAt(knob), "la poignée de rotation se saisit");
                var angle = 30 * Math.PI / 180;
                var target = new Point(center.X + 160 * Math.Sin(angle), center.Y - 160 * Math.Cos(angle));
                composed.ImageDragTo(target, false);
                composed.ImageReleaseAt(target);
                await Settle();
                Check(Math.Abs(layout.Rotation - 30) < 0.6, "glissée, elle tourne le cadre autour de son centre (" + layout.Rotation.ToString("0.#") + "° pour 30°)");
                Check(Math.Abs(Tagged<SpinnerField>(shell.ImagePanelForProbe, "image-rotation").Value - layout.Rotation) < 0.01, "…et le panneau suit");
                // Tourné, le cadre a pu être repoussé dans la zone de texte : son centre se relit.
                center = composed.ImagePointForProbe(0.5, 0.5).Value;
                knob = composed.ImagePointForProbe(0.5, -22 / placed.Rect.Height).Value;
                Check(composed.ImagePressAt(knob), "la poignée a tourné avec le cadre : elle se ressaisit là où elle est");
                angle = -52 * Math.PI / 180;
                target = new Point(center.X + 160 * Math.Sin(angle), center.Y - 160 * Math.Cos(angle));
                composed.ImageDragTo(target, true);
                composed.ImageReleaseAt(target);
                await Settle();
                Check(Math.Abs(layout.Rotation + 45) < 0.01, "Maj enfoncée, la rotation va par crans de 15° (" + layout.Rotation.ToString("0.#") + "°)");
                Check(composed.Undo() && composed.Undo(), "chaque rotation est un cran d'annulation");
                await Settle();
                run = FirstImageRun(text);
                layout = run.EnsureImage();
                Check(Math.Abs(layout.Rotation) < 0.01, "…Ctrl+Z deux fois rend le cadre droit");
                panel = shell.ImagePanelForProbe;

                // ------------------------------------------------ B3 bis : la légende numérotée
                Tagged<TextBox>(panel, "image-caption").Text = "Le phare et la mer";
                await Settle();
                Toggle(Tagged<ToggleButton>(panel, "image-numbered"), true);
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Numbered && placed.Figure == 1 && CaptionTextOf(placed).Contains("Figure") && CaptionTextOf(placed).Contains("phare"), "« Numéroter » : la légende devient « Figure 1 — … » (" + CaptionTextOf(placed).Trim() + ")");
                Check(Tagged<Button>(panel, "image-caption-style") != null, "« Style des légendes… » est offert sous la légende");
                Shot(shell, "images-c2-legende-numerotee.png");

                // ------------------------------------------------ C6 : l'habillage au contour
                var wrap = Tagged<ComboBox>(panel, "image-wrap");
                wrap.SelectedIndex = 2;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Wrap == ImageLayout.WrapContour && placed.Wrap && placed.ContourLefts != null, "« Texte au contour de l'image » : le texte suit le tracé du PNG détouré");
                double high0, high1, low0, low1;
                var narrow = placed.ContourSpan(placed.Rect.Y + placed.Rect.Height * 0.10, 8, out high0, out high1);
                var wide = placed.ContourSpan(placed.Rect.Y + placed.Rect.Height * 0.92, 8, out low0, out low1);
                Check(narrow && wide && (low1 - low0) > (high1 - high0) + 30, "…plus serré en haut du disque qu'à la base du triangle (" + (high1 - high0).ToString("0") + " px puis " + (low1 - low0).ToString("0") + " px)");
                Shot(shell, "images-c3-habillage-au-contour.png");

                // Le PDF réel du tracé : RVB et PDF/X.
                try
                {
                    var composition = composed.CurrentComposition;
                    var rgbPdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde" });
                    Check(Encoding.GetEncoding(28591).GetString(rgbPdf).Contains("/SMask"), "PDF : l'ombre et le liseré du tracé sont portés par des masques doux");
                    ProbePdfPage(rgbPdf, "images-c-trace-rvb", pageIndex, composition.Pages.Count);
                    var icc = IccProfiles.FindFogra39();
                    var xPdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde", Cmyk = true, PdfX = true, IccProfile = icc == null ? null : icc.Bytes });
                    var xText = Encoding.GetEncoding(28591).GetString(xPdf);
                    Check(!xText.Contains("/SMask") && !xText.Contains("/ExtGState") && !xText.Contains("/DeviceRGB"), "PDF/X-1a : le tracé, son ombre et son liseré sont fondus sur le blanc — ni masque, ni transparence, ni RVB");
                    var report = PdfXInspector.Inspect(xPdf);
                    Check(report.Conforms, "PDF/X-1a : le fichier passe le contrôle de Marabook (" + string.Join(" ", report.Problems.ToArray()) + ")");
                    ProbePdfPage(xPdf, "images-c-trace-pdfx", pageIndex, composition.Pages.Count);
                }
                catch (Exception error) { Check(false, "le PDF du tracé : " + error.Message); }

                // ------------------------------------------------ C4 : les ancrages
                var top = composed.CurrentComposition.TopPx;
                var left = composed.CurrentComposition.LeftPxFor(pageIndex);
                var contentWidth = composed.CurrentComposition.Setup.ContentWidthPx;
                var contentBottom = composed.CurrentComposition.PageHeightPx - composed.CurrentComposition.BottomPx;
                var pinV = Tagged<ComboBox>(panel, "image-pin-v");
                var pinH = Tagged<ComboBox>(panel, "image-pin-h");
                pinV.SelectedIndex = 1;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.PinV == ImageLayout.PinTop && Math.Abs(placed.Hold.Y - top) < 0.05, "ancrage « en haut de la page » : l'image monte au haut de la zone de texte");
                decor = ImageDecor.For(stored, placed.Frame);
                var decorArea = decor == null ? new Rect() : decor.AreaFor(placed.Frame);
                Check(decor != null && decorArea.X < placed.Rect.X && decorArea.Y < placed.Rect.Y && decorArea.Right > placed.Rect.Right && decorArea.Bottom > placed.Rect.Bottom && decorArea.Y > placed.Rect.Y - 40,
                    "…son ombre et son liseré la suivent là où elle est posée");
                var grab = composed.ImagePointForProbe(0.5, 0.5).Value;
                composed.ImagePressAt(grab);
                composed.ImageDragTo(new Point(grab.X + 40, grab.Y + 200), false);
                composed.ImageReleaseAt(new Point(grab.X + 40, grab.Y + 200));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(Math.Abs(placed.Hold.Y - top) < 0.05 && Math.Abs(placed.Rect.X - (left + 60)) < 0.6, "un ancrage TIENT : glissée, elle ne bouge que sur l'axe libre");
                pinV.SelectedIndex = 2;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(Math.Abs(placed.Hold.Bottom - contentBottom) < 0.05, "« en bas de la page » : son emprise, légende comprise, finit au bas de la zone de texte");
                pinH.SelectedIndex = 1;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.PinH == ImageLayout.PinOuter && Math.Abs(placed.Hold.Right - (left + contentWidth)) < 0.05, "« bord extérieur » : à droite sur cette page de droite");
                Shot(shell, "images-c4-ancree-en-bas-a-l-exterieur.png");
                pinH.SelectedIndex = 3;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(placed.Rect.X >= left + contentWidth && placed.Rect.Right <= composed.CurrentComposition.PageWidthPx, "« dans la marge extérieure » : elle tient hors de la colonne, réduite à la marge (" + placed.Rect.Width.ToString("0") + " px)");
                pinH.SelectedIndex = 0;
                pinV.SelectedIndex = 3;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.PinV == ImageLayout.PinLine && placed.Inline && placed.Fixed, "« dans la ligne » : l'image devient un caractère de sa ligne");
                PlacedLine? carrier = null;
                foreach (var line in composed.CurrentComposition.Pages[pageIndex].Lines)
                    foreach (var piece in line.Line.Pieces)
                        if (piece.IsAnchor && ReferenceEquals(piece.AnchorRun, run)) carrier = line;
                Check(carrier.HasValue && carrier.Value.Line.Height >= placed.Rect.Height - 0.5 && Math.Abs(placed.Rect.Bottom - (carrier.Value.Y + carrier.Value.Line.Ascent)) < 0.6, "…sa ligne s'est haussée, elle est posée sur la ligne de base");
                grab = composed.ImagePointForProbe(0.5, 0.5).Value;
                var rectBefore = placed.Rect;
                composed.ImagePressAt(grab);
                composed.ImageDragTo(new Point(grab.X + 80, grab.Y + 60), false);
                composed.ImageReleaseAt(new Point(grab.X + 80, grab.Y + 60));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(Math.Abs(placed.Rect.X - rectBefore.X) < 0.05 && Math.Abs(placed.Rect.Y - rectBefore.Y) < 0.05 && !layout.Y.HasValue || layout.IsInline && Math.Abs(placed.Rect.X - rectBefore.X) < 0.05,
                    "…et ne se glisse pas : c'est le texte qui la porte");
                Shot(shell, "images-c5-dans-la-ligne.png");
                pinV.SelectedIndex = 0;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(!placed.Inline && layout.PinV == null, "l'ancrage « libre » la rend à la page");

                // ------------------------------------------------ C2, C3 : les hors-texte
                var plate = Tagged<ComboBox>(panel, "image-plate");
                plate.SelectedIndex = 2;
                await Settle();
                var composition2 = composed.CurrentComposition;
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Plate == ImageLayout.PlatePage && composition2.Pages.Count == pagesBefore + 1 && placed.Plate && composition2.Pages[pageIndex].IsPlate && composition2.Pages[pageIndex].Lines.Count == 0,
                    "« Pleine page, à fond perdu » : l'image a sa page à elle, juste après celle de son ancre (page " + (pageIndex + 1) + " sur " + composition2.Pages.Count + ")");
                Check(placed.Rect.X < -1 && placed.Rect.Right > composition2.PageWidthPx + 1 && placed.Rect.Y < -1 && placed.Rect.Bottom > composition2.PageHeightPx + 1, "…qu'elle couvre jusqu'au fond perdu");
                overlay = composed.ImageOverlayForProbe();
                Check(overlay.Contains("image-frame-outline") && !overlay.Contains("poignée") && !overlay.Contains("image-rotation-knob"), "sélectionnée, elle montre son contour à la page, sans poignées");
                var plateCenter = new Point(composition2.PageWidthPx / 2, composed.PageTopForProbe(pageIndex) + composition2.PageHeightPx / 2);
                rectBefore = placed.Rect;
                Check(composed.ImagePressAt(plateCenter), "un clic sur la page la sélectionne");
                composed.ImageDragTo(new Point(plateCenter.X + 90, plateCenter.Y + 70), false);
                composed.ImageReleaseAt(new Point(plateCenter.X + 90, plateCenter.Y + 70));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(Math.Abs(placed.Rect.X - rectBefore.X) < 0.05 && Math.Abs(placed.Rect.Width - rectBefore.Width) < 0.05, "…mais elle ne se glisse ni ne se redimensionne : sa page décide");
                composed.SelectImageRun(run);
                await Settle();
                Shot(shell, "images-c6-pleine-page.png");
                try
                {
                    var bled = PdfWriter.Build(new[] { new PdfPart { Composition = composed.CurrentComposition } }, new PdfExportOptions { Title = "Sonde", BleedMm = 3, CropMarks = true });
                    ProbePdfPage(bled, "images-c-pleine-page-fond-perdu", pageIndex, composed.CurrentComposition.Pages.Count);
                }
                catch (Exception error) { Check(false, "le PDF de la pleine page : " + error.Message); }

                plate.SelectedIndex = 3;
                await Settle();
                composition2 = composed.CurrentComposition;
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Plate == ImageLayout.PlateSpread && composition2.Pages.Count == pagesBefore + 2 && composition2.FolioOf(pageIndex) % 2 == 0
                    && composition2.Pages[pageIndex].IsPlate && composition2.Pages[pageIndex + 1].IsPlate,
                    "« Double page » : deux pages, la première à gauche (folio " + composition2.FolioOf(pageIndex) + ")");
                Check(ReferenceEquals(composition2.Pages[pageIndex + 1].Images[0].Run, run) && Math.Abs(placed.Rect.Width - (2 * composition2.PageWidthPx + 2 * ImageLayout.BleedPx)) < 0.05, "…le même cadre, large de deux pages");
                Shot(shell, "images-c7-double-page.png");
                try
                {
                    var spreadPdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition2 } }, new PdfExportOptions { Title = "Sonde" });
                    ProbePdfPage(spreadPdf, "images-c-double-page", pageIndex, composition2.Pages.Count);
                    ProbePdfPage(spreadPdf, "images-c-double-page", pageIndex + 1, composition2.Pages.Count);
                }
                catch (Exception error) { Check(false, "le PDF de la double page : " + error.Message); }

                plate.SelectedIndex = 1;
                await Settle();
                composition2 = composed.CurrentComposition;
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Plate == ImageLayout.PlateArea && composition2.Pages.Count == pagesBefore + 1 && placed.Rect.X >= composition2.LeftPxFor(pageIndex) - 0.05 && placed.CaptionLines != null,
                    "« Seule sur sa page, dans les marges » : dans la zone de texte, sa légende dessous");
                Shot(shell, "images-c8-seule-sur-sa-page.png");
                plate.SelectedIndex = 0;
                await Settle();
                Check(layout.Plate == null && composed.CurrentComposition.Pages.Count == pagesBefore, "« Dans le texte » la remet dans la page, les pages en plus s'en vont");

                // ------------------------------------------------ C1 : le fond perdu
                Click(Tagged<Button>(panel, "image-bleed-left"));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Free && Math.Abs(placed.Rect.X + ImageLayout.BleedPx) < 0.05, "« ← Gauche » : le cadre s'étire jusqu'au fond perdu, 5 mm au-delà du bord de la page (" + placed.Rect.X.ToString("0.#") + " px)");
                Check(Tagged<ToggleButton>(shell.ImagePanelForProbe, "image-free").IsChecked == true, "…l'image est devenue libre dans la page");
                Shot(shell, "images-c9-fond-perdu-a-gauche.png");
                Check(composed.Undo(), "le fond perdu s'annule d'un cran");
                await Settle();
                run = FirstImageRun(text);
                layout = run.EnsureImage();
                panel = shell.ImagePanelForProbe;

                // ------------------------------------------------ C5 : repères magnétiques, alignement, répartition
                Check(editor.EditSelectedImage(delegate(ImageLayout l) { l.Wrap = ImageLayout.WrapAround; l.Width = 110; l.Height = 110; l.X = 10; l.Y = 120; l.Free = false; l.Numbered = false; l.Caption = null; l.Shadow = 0; l.BorderWidth = 0; }),
                    "l'image est ramenée à un petit cadre pour les essais d'alignement");
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                left = composed.CurrentComposition.LeftPxFor(pageIndex);
                grab = composed.ImagePointForProbe(0.5, 0.5).Value;
                var areaCenter = left + contentWidth / 2;
                var aim = new Point(areaCenter + 3, grab.Y + 60);
                composed.ImagePressAt(grab);
                composed.ImageDragTo(aim, false, true);
                var guides = composed.ImageOverlayForProbe().Count(delegate(string part) { return part == "image-guide"; });
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(guides >= 1 && Math.Abs(placed.Rect.X + placed.Rect.Width / 2 - areaCenter) < 0.05, "glissée à 3 px du centre de la zone de texte, elle s'y aimante, et le repère se dessine (" + guides + ")");
                await Settle();
                Shot(shell, "images-c10-repere-magnetique.png");
                composed.ImageReleaseAt(aim);
                await Settle();
                Check(composed.ImageOverlayForProbe().All(delegate(string part) { return part != "image-guide"; }), "le repère s'efface au lâcher");
                grab = composed.ImagePointForProbe(0.5, 0.5).Value;
                composed.ImagePressAt(grab);
                composed.ImageDragTo(new Point(grab.X + 3, grab.Y + 31), false, false);
                composed.ImageReleaseAt(new Point(grab.X + 3, grab.Y + 31));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(Math.Abs(placed.Rect.X + placed.Rect.Width / 2 - (areaCenter + 3)) < 0.05, "Ctrl enfoncé (aimant lâché), elle va où on la mène");

                // Deux autres images, pour aligner et répartir.
                var first = run;
                var photo = Path.Combine(folder, "deux.jpg");
                File.WriteAllBytes(photo, ImageImport.Synthetic(600, 400, false, false));
                Check(composed.DropImageFiles(new[] { photo }, new Point(300, 380)) == 1, "une deuxième image est déposée");
                await Settle();
                var second = composed.SelectedImage;
                Click(Tagged<ToggleButton>(shell.ImagePanelForProbe, "image-mode-frame"));
                await Settle();
                editor.EditSelectedImage(delegate(ImageLayout l) { l.Width = 90; l.Height = 70; l.X = 200; l.Y = 260; l.Wrap = ImageLayout.WrapAround; });
                await Settle();
                Check(composed.DropImageFiles(new[] { photo }, new Point(300, 520)) == 1, "une troisième image est déposée");
                await Settle();
                var third = composed.SelectedImage;
                Click(Tagged<ToggleButton>(shell.ImagePanelForProbe, "image-mode-frame"));
                await Settle();
                editor.EditSelectedImage(delegate(ImageLayout l) { l.Width = 100; l.Height = 80; l.X = 420; l.Y = 400; l.Wrap = ImageLayout.WrapAround; });
                await Settle();
                Check(second != null && third != null && !ReferenceEquals(second, third), "trois cadres sont posés sur la page");
                composed.SelectImageRun(first);
                await Settle();
                Check(composed.SelectedImageCount == 1, "une image sélectionnée");
                Check(composed.ImagePressAt(composed.ImageCenterForProbe(second).Value, true) && composed.SelectedImageCount == 2 && ReferenceEquals(composed.SelectedImage, first),
                    "Ctrl + clic sur une autre image l'ajoute à la sélection, la première reste la première");
                await Settle();
                panel = shell.ImagePanelForProbe;
                Check(composed.ImageOverlayForProbe().Contains("image-extra-outline"), "…son contour se dessine en pointillé");
                Shot(shell, "images-c11-deux-images-selectionnees.png");
                Check(Tagged<Button>(panel, "image-distribute-h").IsEnabled == false, "« Répartir » attend trois images");
                Click(Tagged<Button>(panel, "image-align-top"));
                await Settle();
                Func<TextRun, PlacedImage> find = delegate(TextRun wanted)
                {
                    foreach (var page in composed.CurrentComposition.Pages)
                        foreach (var image in page.Images)
                            if (ReferenceEquals(image.Run, wanted)) return image;
                    return null;
                };
                var a = find(first);
                var b = find(second);
                Check(a != null && b != null && Math.Abs(a.Hold.Y - b.Hold.Y) < 0.05, "« Haut » aligne les deux images ENTRE ELLES, sur la plus haute");
                Check(composed.ImagePressAt(composed.ImageCenterForProbe(third).Value, true) && composed.SelectedImageCount == 3, "une troisième rejoint la sélection");
                await Settle();
                panel = shell.ImagePanelForProbe;
                Check(Tagged<Button>(panel, "image-distribute-h").IsEnabled, "…et « Répartir » s'allume");
                Click(Tagged<Button>(panel, "image-align-top"));
                await Settle();
                Click(Tagged<Button>(panel, "image-distribute-h"));
                await Settle();
                var three = new List<PlacedImage> { find(first), find(second), find(third) };
                three.Sort(delegate(PlacedImage x, PlacedImage y) { return x.Hold.X.CompareTo(y.Hold.X); });
                var gap1 = three[1].Hold.X - three[0].Hold.Right;
                var gap2 = three[2].Hold.X - three[1].Hold.Right;
                Check(Math.Abs(gap1 - gap2) < 0.1 && Math.Abs(three[0].Hold.Y - three[2].Hold.Y) < 0.05, "« Répartir ↔ » : des intervalles égaux entre les trois, alignées en haut (" + gap1.ToString("0.#") + " px et " + gap2.ToString("0.#") + " px)");
                Shot(shell, "images-c12-alignees-et-reparties.png");
                Check(composed.ImagePressAt(composed.ImageCenterForProbe(second).Value, true) && composed.SelectedImageCount == 2, "Ctrl + clic sur une image de la sélection l'en retire");
                composed.DeselectImage(true);
                await Settle();

                // ------------------------------------------------ B3 bis : la table des illustrations
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre de la sonde", Book = new BookInfo() };
                var chapter = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre illustré", Document = new TextDocument(), Parent = book };
                for (var i = 0; i < 30; i++)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = "Un paragraphe du chapitre illustré, assez long pour faire plusieurs lignes dans la colonne du livre, et que les images y tombent sur des pages différentes." });
                    if (i == 1) paragraph.Runs.Add(new TextRun { ImageId = first.ImageId, Image = new ImageLayout { Width = 120, Height = 120, Caption = "Le phare", Credit = "Sonde", Numbered = true } });
                    if (i == 28) paragraph.Runs.Add(new TextRun { ImageId = first.ImageId, Image = new ImageLayout { Width = 120, Height = 120, Caption = "La jetée", Numbered = true } });
                    if (i == 29) paragraph.Runs.Add(new TextRun { ImageId = first.ImageId, Image = new ImageLayout { Width = 60, Height = 60 } });
                    chapter.Document.Paragraphs.Add(paragraph);
                }
                book.Children.Add(chapter);
                book.Parent = writings;
                writings.Children.Add(book);
                added.Add(book);
                var entries = shell.CollectFiguresForProbe(book);
                Check(entries.Count == 2 && entries[0].Label.Contains("Figure") && entries[0].Label.Contains("1") && entries[0].Label.Contains("phare") && entries[0].Credit == "Sonde"
                    && entries[1].Label.Contains("2") && entries[1].Label.Contains("jetée"),
                    "la table des illustrations relève les images à légende du livre, numérotées dans l'ordre (" + entries.Count + ")");
                Check(entries.Count == 2 && entries[0].Folio >= 1 && entries[1].Folio > entries[0].Folio, "…avec le folio de la page qui les porte (" + (entries.Count == 2 ? entries[0].Folio + " puis " + entries[1].Folio : "?") + ")");
                var table = ExtraPages.Create(ExtraPages.KindFigures, book, project);
                Check(table != null && table.Title == "Table des illustrations" && ExtraPages.IsDynamic(table), "« Table des illustrations » se crée comme une annexe rebâtie d'après le livre");

                // ------------------------------------------------ l'écrit quitté
                shell.Binder.SelectItem(writings.Id);
                await Settle();
                Check(!shell.HasImagePanelForProbe, "l'écrit quitté, l'onglet « Image » rend la main");
            }
            catch (Exception error) { Check(false, "sonde des images, suite : " + error); }
            finally
            {
                AppSettings.RailLocked = lockedBefore;
                AppSettings.ImageFolds = foldsBefore;
                try { Directory.Delete(folder, true); } catch { }
                var home = project.Category(Project.KeyWritings);
                shell.Binder.SelectItem(home.Id);
                await Settle();
                foreach (var item in added)
                    if (item != null && item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                shell.SetRightPanelForProbe(panelBefore == RightPanel.Image ? RightPanel.Inspector : panelBefore);
                await Settle();
            }
        }
    }
}
