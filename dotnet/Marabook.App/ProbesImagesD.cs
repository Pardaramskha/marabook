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
using Avalonia.VisualTree;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>La sonde du LOT D DES IMAGES (2.0.0, 05/12/2026) : la mise en
    /// page « revue ». D1 — de vraies colonnes à l'écran (ruban, gouttière,
    /// clic et flèches d'une colonne à l'autre), l'image dans sa colonne ou sur
    /// plusieurs, le PDF. D5 — la grille de lignes de base. D3 — la mosaïque. D4 — les emplacements d'image. D2 — les blocs de texte. Jouée avec MARABOOK_PROBE_ONLY=images, après le lot C.</summary>
    public static partial class Probes
    {
        /// <summary>Une image unie à un coin marqué, de la taille voulue : de quoi voir proportions et rognage.</summary>
        private static byte[] PlainPng(int width, int height, SKColor color)
        {
            using (var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(color);
                using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
                    canvas.DrawCircle(width * 0.5f, height * 0.5f, Math.Min(width, height) * 0.3f, paint);
                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }

        /// <summary>Les colonnes que portent les lignes d'une page.</summary>
        private static HashSet<int> ColumnsUsed(Composition composition, int pageIndex)
        {
            var used = new HashSet<int>();
            foreach (var placed in composition.Pages[pageIndex].Lines) used.Add(placed.Column);
            return used;
        }

        /// <summary>Les lignes dont l'encre sort de leur colonne.</summary>
        private static int ColumnStrays(Composition composition)
        {
            var setup = composition.Setup;
            var count = 0;
            foreach (var page in composition.Pages)
                foreach (var placed in page.Lines)
                {
                    double min = double.MaxValue, max = double.MinValue;
                    foreach (var piece in placed.Line.Pieces)
                    {
                        if (!piece.HasText) continue;
                        min = Math.Min(min, piece.Origin.X);
                        max = Math.Max(max, piece.Origin.X + piece.VisualWidth());
                    }
                    if (min > max) continue;
                    var x0 = setup.ColumnXPx(placed.Column);
                    if (min < x0 - 0.5 || max > x0 + setup.ColumnWidthPx + 0.5) count++;
                }
            return count;
        }

        /// <summary>Les lignes de la page qui mordent sur l'emprise d'une image.</summary>
        private static int LinesOver(Composition composition, int pageIndex, PlacedImage image)
        {
            var count = 0;
            var left = composition.LeftPxFor(pageIndex);
            foreach (var placed in composition.Pages[pageIndex].Lines)
            {
                double min = double.MaxValue, max = double.MinValue;
                foreach (var piece in placed.Line.Pieces)
                {
                    if (!piece.HasText) continue;
                    min = Math.Min(min, piece.Origin.X);
                    max = Math.Max(max, piece.Origin.X + piece.VisualWidth());
                }
                if (min > max) continue;
                if (placed.Y + placed.Line.Height <= image.Hold.Y + 0.5 || placed.Y >= image.Hold.Bottom - 0.5) continue;
                if (left + max <= image.Hold.X + 0.5 || left + min >= image.Hold.Right - 0.5) continue;
                count++;
            }
            return count;
        }

        private static async Task ProbeImagesRevue(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- images, lot D : la mise en page « revue » — colonnes du compositeur, image sur N colonnes (2.0.0, 05/12)");
            var added = new List<BinderItem>();
            var panelBefore = AppSettings.RightPanel;
            var lockedBefore = AppSettings.RailLocked;
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-images-d-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                AppSettings.RailLocked = false;
                shell.SetRightPanelForProbe(RightPanel.Inspector);
                var writings = project.Category(Project.KeyWritings);
                var text = new BinderItem { Kind = ItemKind.Text, Title = "Revue (sonde)", Document = new TextDocument() };
                for (var i = 0; i < 30; i++)
                {
                    var paragraph = new TextParagraph();
                    if (i % 6 == 3)
                    {
                        // Un intertitre : sa hauteur n'est pas celle du corps — de quoi décaler les colonnes.
                        paragraph.StyleId = "title2";
                        paragraph.Runs.Add(new TextRun { Text = "Un intertitre de revue" });
                        text.Document.Paragraphs.Add(paragraph);
                        continue;
                    }
                    paragraph.Runs.Add(new TextRun { Text = "Un paragraphe de revue, assez long pour faire plusieurs lignes dans une colonne étroite, afin qu'on voie le texte descendre une colonne puis reprendre en haut de la suivante. Le vent tournait sur la lande et les herbes hautes pliaient sous lui comme une mer lente." });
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
                var linesOne = composed.CurrentComposition.Pages[0].Lines.Count;

                // ------------------------------------------------ D1 : le ruban
                var columns = editor.ColumnsComboForProbe;
                var gutter = editor.GutterComboForProbe;
                Check(columns != null && columns.Items.Count == PageSetup.MaxColumns && gutter != null && !gutter.IsEnabled,
                    "le ruban offre une à quatre colonnes ; la gouttière est grisée tant qu'il n'y en a qu'une");
                columns.SelectedItem = 2;
                await Settle();
                var composition = composed.CurrentComposition;
                var setup = composition.Setup;
                Check(setup.ColumnCount == 2 && gutter.IsEnabled && ColumnsUsed(composition, 0).Count == 2, "deux colonnes choisies : la première page se remplit sur deux colonnes");
                Check(ColumnStrays(composition) == 0, "…chaque ligne dans la sienne");
                Check(composition.Pages[0].Lines.Count > linesOne * 1.6, "…et la page porte près de deux fois plus de lignes (" + composition.Pages[0].Lines.Count + " contre " + linesOne + ")");
                Shot(shell, "images-d1-deux-colonnes.png");
                var wide = gutter.Items.OfType<ComboBoxItem>().FirstOrDefault(delegate(ComboBoxItem item) { return item.Tag is double && Math.Abs((double)item.Tag - 10) < 0.01; });
                var xBefore = setup.ColumnXPx(1);
                gutter.SelectedItem = wide;
                await Settle();
                composition = composed.CurrentComposition;
                setup = composition.Setup;
                Check(wide != null && Math.Abs(setup.ColumnGapMm - 10) < 0.01 && setup.ColumnXPx(1) > xBefore + 5 && ColumnStrays(composition) == 0,
                    "la gouttière passe à 10 mm : les colonnes s'écartent et le texte se recompose");

                // ------------------------------------------------ D5 : la grille de lignes de base
                var baseline = editor.BaselineToggleForProbe;
                var baselineShow = editor.BaselineShowToggleForProbe;
                var baselineStep = editor.BaselineStepComboForProbe;
                Check(baseline != null && baselineShow != null && baselineStep != null && !baselineShow.IsEnabled && !baselineStep.IsEnabled,
                    "le ruban offre la grille de lignes ; « Voir la grille » et le pas sont grisés tant qu'elle est éteinte");
                Func<Composition, int> offGrid = delegate(Composition c)
                {
                    var bodyStep = c.GridStepPx > 0 ? c.GridStepPx : 19.2;
                    var count = 0;
                    foreach (var page in c.Pages)
                        foreach (var placed in page.Lines)
                        {
                            var steps = (placed.Y - c.TopPx) / bodyStep;
                            if (Math.Abs(steps - Math.Round(steps)) > 0.001) count++;
                        }
                    return count;
                };
                var looseLines = offGrid(composition);
                var linesBefore = composition.Pages[0].Lines.Count;
                Toggle(baseline, true);
                await Settle();
                composition = composed.CurrentComposition;
                setup = composition.Setup;
                Check(composition.Pages[0].Lines.Count >= linesBefore * 0.85, "au pas d'office, la grille garde l'interligne du corps : la page porte toujours autant de lignes ou presque (" + composition.Pages[0].Lines.Count + " contre " + linesBefore + ")");
                Check(setup.BaselineGrid && composition.GridStepPx > 10 && offGrid(composition) == 0 && looseLines > 0,
                    "la grille allumée : chaque ligne se pose sur un cran (" + looseLines + " lignes en étaient décalées par les intertitres)");
                Check(baselineShow.IsEnabled && baselineStep.IsEnabled && ColumnStrays(composition) == 0, "…« Voir la grille » et le pas s'ouvrent");
                Toggle(baselineShow, true);
                await Settle();
                Check(composed.CurrentComposition.Setup.ShowBaselineGrid, "« Voir la grille » : les lignes de base se dessinent sur la page");
                Shot(shell, "images-d5-grille-de-lignes.png");
                var sixteen = baselineStep.Items.OfType<ComboBoxItem>().FirstOrDefault(delegate(ComboBoxItem item) { return item.Tag is double && Math.Abs((double)item.Tag - 16) < 0.01; });
                baselineStep.SelectedItem = sixteen;
                await Settle();
                composition = composed.CurrentComposition;
                Check(sixteen != null && Math.Abs(composition.GridStepPx - 16 * 96.0 / 72.0) < 0.01 && offGrid(composition) == 0, "un pas de 16 pt : la grille s'élargit et le texte s'y repose (" + composition.GridStepPx.ToString("0.##") + " px)");
                baselineStep.SelectedIndex = 0;
                await Settle();
                Toggle(baselineShow, false);
                Toggle(baseline, false);
                await Settle();
                composition = composed.CurrentComposition;
                setup = composition.Setup;
                Check(!setup.BaselineGrid && Math.Abs(composition.GridStepPx) < 0.01 && offGrid(composition) == looseLines, "la grille éteinte, la page reprend sa composition d'avant");

                // ------------------------------------------------ correctifs du 06/12 : le pas « auto », les fonds perdus, la main
                var autoLabel = editor.BaselineAutoLabelForProbe;
                Check(autoLabel != null && autoLabel.StartsWith("Pas : auto (") && autoLabel.EndsWith(" pt)"), "le pas « auto » de la grille montre sa valeur entre parenthèses : « " + autoLabel + " »");
                var bleedToggle = editor.BleedToggleForProbe;
                var secondTop = composed.PageTopForProbe(1);
                Check(bleedToggle != null && bleedToggle.IsChecked != true && composed.BleedPx == 0, "le ruban offre « Fonds perdus », éteint d'office");
                Toggle(bleedToggle, true);
                await Settle();
                await Settle();
                Check(composed.CurrentComposition.Setup.ShowBleed && Math.Abs(composed.BleedPx - 3 * PageSetup.PxPerMm) < 0.01 && composed.PageTopForProbe(1) > secondTop + 8,
                    "« Fonds perdus » : un cadre à 3 mm autour de chaque page, les pages s'écartent pour lui faire place");
                editor.SelectRibbonTabForProbe("Mise en page");
                await Settle();
                Shot(shell, "images-correctifs-fonds-perdus.png");
                editor.SelectRibbonTabForProbe("Texte");
                Toggle(bleedToggle, false);
                await Settle();
                await Settle();
                Check(composed.BleedPx == 0 && Math.Abs(composed.PageTopForProbe(1) - secondTop) < 1.5, "…éteint, les pages reprennent leur place");
                var offsetBefore = composed.Offset;
                composed.PanForProbe(new Point(300, 300), new Point(300, 140));
                Check(composed.PanningForProbe && Math.Abs(composed.Offset.Y - (offsetBefore.Y + 160)) < 1.5, "le clic molette maintenu attrape la page : tirée de 160 px vers le haut, elle défile d'autant (" + (composed.Offset.Y - offsetBefore.Y).ToString("0") + " px)");
                composed.PanForProbe(new Point(300, 300), new Point(300, 9000));
                Check(Math.Abs(composed.Offset.Y) < 0.5, "…et s'arrête au bout du défilement");
                // Dans le vide (11/12) : au-delà du défilement, jusqu'à 60 % d'une page, dans toutes les directions.
                var voidY = Math.Min(0.6 * Math.Min(composed.CurrentComposition.PageHeightPx, 1123) * composed.ZoomForProbe, composed.Viewport.Height - 96); // sans jamais perdre la page de vue
                var voidX = Math.Min(0.6 * composed.CurrentComposition.PageWidthPx * composed.ZoomForProbe, composed.Viewport.Width - 96);
                Check(Math.Abs(composed.PanShiftForProbe.Y + voidY) < 1.5, "…puis la page descend dans le vide, jusqu'à 60 % de sa hauteur (" + composed.PanShiftForProbe.Y.ToString("0") + " px)");
                composed.EndPanForProbe();
                Check(!composed.PanningForProbe, "…relâché, la main rend la souris");
                var centredX = composed.Offset.X;
                composed.PanForProbe(new Point(300, 300), new Point(420, 300));
                Check(Math.Abs((composed.Offset.X + composed.PanShiftForProbe.X) - (centredX - 120)) < 1.5, "la main va aussi de côté : tirée de 120 px vers la droite, la page suit (" + composed.PanShiftForProbe.X.ToString("0") + " px hors défilement)");
                composed.PanForProbe(new Point(300, 300), new Point(-9000, 300));
                var maxPanX = Math.Max(0, composed.Extent.Width - composed.Viewport.Width);
                Check(Math.Abs(composed.Offset.X - maxPanX) < 0.5 && Math.Abs(composed.PanShiftForProbe.X - voidX) < 1.5, "…et de l'autre côté, jusqu'à 60 % de sa largeur hors champ");
                composed.EndPanForProbe();
                await Settle();
                await Settle();
                Check(composed.PanOffCentre && editor.CentreFloatWantedForProbe && editor.CentreFloatForProbe.IsVisible, "la page n'est plus à sa place : le bouton flottant « Recentrer la page » paraît, à côté de « Retour en haut »");
                Shot(shell, "main-dans-le-vide.png");
                editor.CentreFloatForProbe.FindDescendantOfType<Button>().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                var pagesMiddle = composed.PageRects(composed).Select(delegate(Rect page) { return page.X + page.Width / 2; }).DefaultIfEmpty(-1).First();
                var slack = Math.Max(0, composed.Extent.Width - composed.Viewport.Width) / 2 + 1.5; // le défilement ne va pas plus loin que ses bornes
                Check(composed.PanShiftForProbe == default(Vector) && !composed.PanOffCentre && !editor.CentreFloatWantedForProbe && Math.Abs(pagesMiddle - composed.Viewport.Width / 2) < slack + 12,
                    "…un clic dessus : la page revient du vide, au milieu de la fenêtre, et le bouton s'en va (milieu de la page à " + pagesMiddle.ToString("0") + " px, fenêtre de " + composed.Viewport.Width.ToString("0") + " px)");
                Shot(shell, "main-recentree.png");
                composed.Offset = offsetBefore;
                await Settle();

                // ------------------------------------------------ D1 : la souris et les flèches
                var left = composition.LeftPxFor(0);
                var firstOfSecond = composition.Pages[0].Lines.First(delegate(PlacedLine placed) { return placed.Column == 1; });
                var lastOfFirst = composition.Pages[0].Lines.Last(delegate(PlacedLine placed) { return placed.Column == 0; });
                int hitParagraph, hitOffset;
                var inSecond = new Point(left + setup.ColumnXPx(1) + 40, composed.PageTopForProbe(0) + firstOfSecond.Y + firstOfSecond.Line.Height / 2);
                Check(composed.HitTestForProbe(inSecond, out hitParagraph, out hitOffset) && hitParagraph == firstOfSecond.ParagraphIndex
                    && hitOffset >= firstOfSecond.Line.Start && hitOffset <= firstOfSecond.Line.End,
                    "un clic en haut de la deuxième colonne tombe dans sa première ligne, pas dans celle d'en face");
                var inFirst = new Point(left + 40, inSecond.Y);
                Check(composed.HitTestForProbe(inFirst, out hitParagraph, out hitOffset) && hitParagraph == composition.Pages[0].Lines[0].ParagraphIndex
                    && hitOffset <= composition.Pages[0].Lines[0].Line.End,
                    "…et le même clic en première colonne tombe dans la première ligne de la page");
                var lowSecond = new Point(left + setup.ColumnXPx(1) + 40, composed.PageTopForProbe(0) + lastOfFirst.Y + lastOfFirst.Line.Height / 2);
                Check(composed.HitTestForProbe(lowSecond, out hitParagraph, out hitOffset) && hitParagraph > lastOfFirst.ParagraphIndex,
                    "un clic en bas de la deuxième colonne vise la suite du texte, plus loin que le bas de la première");
                composed.PlaceCaretForProbe(lastOfFirst.ParagraphIndex, lastOfFirst.Line.Start + 4);
                composed.MoveVerticalForProbe(1);
                Check(composed.CaretParagraphIndex == firstOfSecond.ParagraphIndex && composed.CaretOffsetForProbe >= firstOfSecond.Line.Start
                    && composed.CaretOffsetForProbe <= firstOfSecond.Line.Start + 8,
                    "flèche bas depuis la dernière ligne d'une colonne : le caret passe en haut de la suivante, à la même place dans la ligne");
                composed.MoveVerticalForProbe(-1);
                Check(composed.CaretParagraphIndex == lastOfFirst.ParagraphIndex && Math.Abs(composed.CaretOffsetForProbe - (lastOfFirst.Line.Start + 4)) <= 1, "…et flèche haut le ramène d'où il vient");

                // ------------------------------------------------ D1 : l'image dans sa colonne
                var picture = Path.Combine(folder, "revue.png");
                File.WriteAllBytes(picture, CutOutPng(900));
                Check(composed.DropImageFiles(new[] { picture }, new Point(left + 60, composed.PageTopForProbe(0) + composition.TopPx + 120)) == 1, "une image large est déposée dans la première colonne");
                await Settle();
                var run = composed.SelectedImage;
                var panel = shell.ImagePanelForProbe;
                if (run == null || panel == null) { Check(false, "l'image déposée est sélectionnée, son panneau ouvert"); return; }
                int pageIndex;
                var placed = composed.SelectedPlacedImage(out pageIndex);
                composition = composed.CurrentComposition;
                setup = composition.Setup;
                left = composition.LeftPxFor(pageIndex);
                Check(placed != null && placed.Rect.Width <= setup.ColumnWidthPx + 0.5 && placed.Rect.X >= left - 0.5 && placed.Rect.Right <= left + setup.ColumnWidthPx + 0.5,
                    "elle est réduite à sa colonne (" + (placed == null ? 0 : placed.Rect.Width).ToString("0") + " px pour une colonne de " + setup.ColumnWidthPx.ToString("0") + ")");
                Check(LinesOver(composition, pageIndex, placed) == 0 && ColumnStrays(composition) == 0, "…et le texte des deux colonnes ne mord pas sur elle");
                Shot(shell, "images-d2-image-dans-sa-colonne.png");
                var span = Tagged<ComboBox>(panel, "image-span");
                Check(span != null && span.ItemCount == 2 && span.SelectedIndex == 0, "en mode simple, le panneau offre « Largeur dans les colonnes » : sa colonne, ou toute la largeur");
                span.SelectedIndex = 1;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                composition = composed.CurrentComposition;
                Check(run.EnsureImage().ColumnSpan == PageSetup.MaxColumns && !run.EnsureImage().Framed && placed != null && Math.Abs(placed.Rect.Width - setup.ContentWidthPx) < 0.6,
                    "« Toute la largeur » : l'image simple couvre les deux colonnes et leur gouttière, sans devenir un cadre");
                Check(LinesOver(composition, pageIndex, placed) == 0 && ColumnStrays(composition) == 0, "…les deux colonnes s'interrompent pour elle et reprennent dessous");
                Shot(shell, "images-d3-image-sur-toute-la-largeur.png");

                // Trois colonnes : le panneau suit, « 2 colonnes » s'offre.
                columns.SelectedItem = 3;
                await Settle();
                await Settle();
                panel = shell.ImagePanelForProbe;
                span = panel == null ? null : Tagged<ComboBox>(panel, "image-span");
                Check(span != null && span.ItemCount == 3 && span.SelectedIndex == 2, "à trois colonnes, le panneau se refait : sa colonne, 2 colonnes, toute la largeur (gardée)");
                if (span != null) span.SelectedIndex = 1;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                composition = composed.CurrentComposition;
                setup = composition.Setup;
                var twoWide = 2 * setup.ColumnWidthPx + setup.ColumnGapPx;
                Check(placed != null && Math.Abs(placed.Rect.Width - twoWide) < 0.6, "« 2 colonnes » : elle couvre deux colonnes sur trois (" + (placed == null ? 0 : placed.Rect.Width).ToString("0") + " px pour " + twoWide.ToString("0") + ")");
                var beside = 0;
                foreach (var line in composition.Pages[pageIndex].Lines)
                    if (line.Column == 2 && line.Y + line.Line.Height > placed.Hold.Y && line.Y < placed.Hold.Bottom) beside++;
                Check(beside > 0 && LinesOver(composition, pageIndex, placed) == 0 && ColumnStrays(composition) == 0, "…la troisième colonne coule à côté, sans s'interrompre");
                Shot(shell, "images-d4-image-sur-deux-colonnes-de-trois.png");

                // Le PDF réel des colonnes.
                try
                {
                    var pdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde" });
                    ProbePdfPage(pdf, "images-d-colonnes", pageIndex, composition.Pages.Count);
                }
                catch (Exception error) { Check(false, "le PDF des colonnes : " + error.Message); }

                // Annuler rend la largeur d'avant ; revenir à une colonne retire le choix.
                Check(composed.Undo(), "le choix de largeur s'annule");
                await Settle();
                run = FirstImageRun(text);
                Check(run != null && run.EnsureImage().ColumnSpan == PageSetup.MaxColumns, "…Ctrl+Z rend « toute la largeur »");
                composed.SelectImageRun(run);
                columns.SelectedItem = 1;
                await Settle();
                await Settle();
                panel = shell.ImagePanelForProbe;
                composition = composed.CurrentComposition;
                Check(composition.Setup.ColumnCount == 1 && !gutter.IsEnabled && (panel == null || Tagged<ComboBox>(panel, "image-span") == null),
                    "revenu à une colonne : la gouttière se grise, le panneau n'offre plus de largeur en colonnes");
                Check(ColumnsUsed(composition, 0).Count == 1 && ColumnStrays(composition) == 0, "…et la page reprend sa colonne unique");

                // ------------------------------------------------ D3 : la mosaïque
                composed.DeleteSelectedImage();
                await Settle();
                Check(FirstImageRun(text) == null, "l'image de la revue est retirée avant la mosaïque");
                var sizes = new[] { new[] { 900, 600 }, new[] { 600, 900 }, new[] { 900, 600 }, new[] { 800, 800 }, new[] { 1200, 600 } };
                var colors = new[] { new SKColor(200, 70, 50), new SKColor(40, 90, 160), new SKColor(60, 140, 90), new SKColor(190, 150, 40), new SKColor(120, 70, 150) };
                var tiles = new List<string>();
                for (var i = 0; i < sizes.Length; i++)
                {
                    var tile = Path.Combine(folder, "tuile-" + (i + 1) + ".png");
                    File.WriteAllBytes(tile, PlainPng(sizes[i][0], sizes[i][1], colors[i]));
                    tiles.Add(tile);
                }
                composed.PlaceCaretForProbe(1, 0);
                await Settle();
                var undoBefore = composed.UndoDepthForProbe;
                Check(composed.InsertMosaic(tiles.ToArray()) == 5, "cinq images choisies d'un coup entrent en mosaïque");
                await Settle();
                composition = composed.CurrentComposition;
                setup = composition.Setup;
                int mosaicPage;
                var primary = composed.SelectedPlacedImage(out mosaicPage);
                var mosaic = composition.Pages[mosaicPage].Images;
                left = composition.LeftPxFor(mosaicPage);
                Check(primary != null && mosaic.Count == 5 && composed.SelectedImageCount == 5 && composed.UndoDepthForProbe == undoBefore + 1,
                    "…toutes sur la même page, toutes sélectionnées, en un seul cran d'annulation");
                var kept = true;
                var rowsRight = new Dictionary<long, double>();
                for (var i = 0; i < mosaic.Count; i++)
                {
                    var image = mosaic[i];
                    var layout = image.Run.Image;
                    if (layout == null || layout.Framed) kept = false;
                    if (Math.Abs(image.Rect.Width / image.Rect.Height - (double)image.PixelWidth / image.PixelHeight) > 0.01) kept = false;
                    var key = (long)Math.Round(image.Rect.Y);
                    double right;
                    rowsRight[key] = rowsRight.TryGetValue(key, out right) ? Math.Max(right, image.Rect.Right) : image.Rect.Right;
                }
                Check(kept, "…chacune à ses proportions, restée image simple");
                var rightEdges = rowsRight.OrderBy(delegate(KeyValuePair<long, double> row) { return row.Key; }).Select(delegate(KeyValuePair<long, double> row) { return row.Value; }).ToList();
                Check(rightEdges.Count >= 2 && Math.Abs(rightEdges[0] - (left + setup.ContentWidthPx)) < 0.6,
                    "…en rangées qui remplissent la largeur de la zone de texte (" + rightEdges.Count + " rangées)");
                var crossing = 0;
                foreach (var image in mosaic) crossing += LinesOver(composition, mosaicPage, image);
                Check(crossing == 0, "…le texte coule au-dessus et en dessous, sans mordre sur elle");
                Shot(shell, "images-d6-mosaique-en-rangees.png");

                // En grille : des cases égales, les images deviennent des cadres.
                Check(editor.ArrangeMosaic(ImageMosaic.Grid), "« En grille » range les images sélectionnées en cases égales");
                await Settle();
                composition = composed.CurrentComposition;
                primary = composed.SelectedPlacedImage(out mosaicPage);
                mosaic = composition.Pages[mosaicPage].Images;
                var cells = mosaic.Count == 5;
                foreach (var image in mosaic)
                    if (Math.Abs(image.Rect.Width - mosaic[0].Rect.Width) > 0.6 || Math.Abs(image.Rect.Height - mosaic[0].Rect.Height) > 0.6 || image.Run.Image == null || !image.Run.Image.Framed) cells = false;
                Check(cells, "…cinq cadres de la même taille, que les images remplissent");
                panel = shell.ImagePanelForProbe;
                shell.SetImageFoldForProbe("place", true);
                await Settle();
                panel = shell.ImagePanelForProbe;
                var rowsButton = panel == null ? null : Tagged<Button>(panel, "image-mosaic-rows");
                var gridButton = panel == null ? null : Tagged<Button>(panel, "image-mosaic-grid");
                Check(rowsButton != null && gridButton != null && rowsButton.IsEnabled && gridButton.IsEnabled, "le panneau du cadre offre « En rangées » et « En grille » à plusieurs images sélectionnées");
                Shot(shell, "images-d7-mosaique-en-grille.png");
                try
                {
                    var pdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde" });
                    ProbePdfPage(pdf, "images-d-mosaique", mosaicPage, composition.Pages.Count);
                }
                catch (Exception error) { Check(false, "le PDF de la mosaïque : " + error.Message); }
                if (rowsButton != null) Click(rowsButton);
                await Settle();
                composition = composed.CurrentComposition;
                composed.SelectedPlacedImage(out mosaicPage);
                mosaic = composition.Pages[mosaicPage].Images;
                var heights = new HashSet<long>();
                foreach (var image in mosaic) heights.Add((long)Math.Round(image.Rect.Height));
                Check(mosaic.Count == 5 && heights.Count >= 2, "« En rangées » les remet en rangées, chacune aux proportions de son image");
                Check(composed.Undo() && composed.Undo() && composed.Undo(), "les trois gestes s'annulent un à un");
                await Settle();
                Check(FirstImageRun(text) == null, "…jusqu'à retirer la mosaïque entière");

                // ------------------------------------------------ D4 : les emplacements d'image
                var slotsButton = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(editor).OfType<Button>().FirstOrDefault(delegate(Button b) { return (b.Tag as string) == "image-slots-insert"; });
                Check(slotsButton != null && slotsButton.ContextMenu != null && slotsButton.ContextMenu.Items.Count == ImageMosaic.Presets.Length,
                    "le ruban Image offre « Emplacements » et ses gabarits (" + ImageMosaic.Presets.Length + ")");
                composed.PlaceCaretForProbe(1, 0);
                await Settle();
                undoBefore = composed.UndoDepthForProbe;
                Check(editor.InsertImageSlots("big-two"), "« Une grande, deux petites » pose ses emplacements au curseur");
                await Settle();
                composition = composed.CurrentComposition;
                int slotPage;
                composed.SelectedPlacedImage(out slotPage);
                var slots = composition.Pages[slotPage].Images;
                left = composition.LeftPxFor(slotPage);
                var allSlots = slots.Count == 3;
                crossing = 0;
                double slotsRight = 0;
                foreach (var image in slots)
                {
                    if (!image.Slot) allSlots = false;
                    crossing += LinesOver(composition, slotPage, image);
                    slotsRight = Math.Max(slotsRight, image.Rect.Right);
                }
                Check(allSlots && composed.SelectedImageCount == 3 && composed.UndoDepthForProbe == undoBefore + 1,
                    "…trois cadres vides, sélectionnés, en un cran d'annulation");
                Check(crossing == 0 && Math.Abs(slotsRight - (left + composition.Setup.ContentWidthPx)) < 0.6, "…qui remplissent la largeur de la zone de texte, le texte coulant autour");
                Shot(shell, "images-d8-emplacements-vides.png");

                // Deux fichiers déposés sur la grande case : elle et la suivante se remplissent.
                var big = slots.OrderByDescending(delegate(PlacedImage image) { return image.Rect.Width; }).First();
                var bigRect = big.Rect;
                var dropPoint = new Point(bigRect.X + bigRect.Width / 2, composed.PageTopForProbe(slotPage) + bigRect.Y + bigRect.Height / 2);
                Check(composed.DropImageFiles(new[] { tiles[1], tiles[0] }, dropPoint) == 2, "deux fichiers déposés sur un emplacement en remplissent deux");
                await Settle();
                composition = composed.CurrentComposition;
                slots = composition.Pages[slotPage].Images;
                var bigNow = slots.OrderByDescending(delegate(PlacedImage image) { return image.Rect.Width; }).First();
                Check(slots.Count == 3 && slots.Count(delegate(PlacedImage image) { return image.Slot; }) == 1 && !bigNow.Slot && bigNow.Readable
                    && Math.Abs(bigNow.Rect.Width - bigRect.Width) < 0.6 && Math.Abs(bigNow.Rect.Height - bigRect.Height) < 0.6 && Math.Abs(bigNow.Rect.Y - bigRect.Y) < 0.6,
                    "…l'emplacement visé d'abord, à sa place et à sa taille ; il en reste un vide");
                Check(bigNow.Frame != null && bigNow.Frame.Clips && bigNow.PixelHeight > bigNow.PixelWidth, "…une image en hauteur remplit le cadre en largeur : son surplus est rogné, rien n'est déformé");
                Shot(shell, "images-d9-emplacements-remplis.png");
                try
                {
                    var pdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde" });
                    var raw = System.Text.Encoding.GetEncoding(28591).GetString(pdf);
                    var count = raw.Split(new[] { "/Subtype /Image" }, StringSplitOptions.None).Length - 1;
                    Check(count == 2, "le PDF porte les deux images posées, pas l'emplacement resté vide (" + count + ")");
                    ProbePdfPage(pdf, "images-d-emplacements", slotPage, composition.Pages.Count);
                }
                catch (Exception error) { Check(false, "le PDF des emplacements : " + error.Message); }

                // Le dernier se remplit par « Remplacer l'image… » (ce que fait aussi le double-clic).
                var lastSlot = slots.First(delegate(PlacedImage image) { return image.Slot; });
                Check(composed.SelectImageRun(lastSlot.Run), "l'emplacement resté vide se sélectionne comme une image");
                await Settle();
                panel = shell.ImagePanelForProbe;
                Shot(shell, "images-d10-emplacement-selectionne.png");
                Check(editor.ReplaceSelectedImageWith(File.ReadAllBytes(tiles[2]), ".png", "tuile-3.png"), "« Remplacer l'image… » remplit l'emplacement sélectionné");
                await Settle();
                composition = composed.CurrentComposition;
                Check(composition.Pages[slotPage].Images.Count == 3 && !composition.Pages[slotPage].Images.Any(delegate(PlacedImage image) { return image.Slot; }),
                    "…il ne reste aucun emplacement vide");
                Check(composed.Undo() && composed.Undo() && composed.Undo(), "le remplissage, le dépôt et la pose s'annulent un à un");
                await Settle();
                Check(FirstImageRun(text) == null, "…jusqu'à retirer les emplacements");

                // ------------------------------------------------ D2 : les blocs de texte
                var blocksButton = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(editor).OfType<Button>()
                    .FirstOrDefault(delegate(Button b) { return (b.Tag as string) == "image-block-insert"; });
                Check(blocksButton != null && blocksButton.ContextMenu != null && blocksButton.ContextMenu.Items.Count == 3, "le ruban Image offre « Bloc de texte » : exergue, encadré, chapô");
                composed.PlaceCaretForProbe(2, 0);
                await Settle();
                undoBefore = composed.UndoDepthForProbe;
                Check(editor.InsertTextBlock(ImageLayout.BlockPull), "un exergue se pose au curseur");
                await Settle();
                composition = composed.CurrentComposition;
                int blockPage;
                var blockImage = composed.SelectedPlacedImage(out blockPage);
                left = composition.LeftPxFor(blockPage);
                Check(blockImage != null && blockImage.Block == ImageLayout.BlockPull && blockImage.CaptionLines != null && blockImage.CaptionLines.Count >= 1
                    && Math.Abs(blockImage.Rect.Width - composition.Setup.ContentWidthPx) < 0.6 && composed.UndoDepthForProbe == undoBefore + 1,
                    "…sélectionné, à la largeur de la zone de texte, son texte d'exemple composé, en un cran d'annulation");
                Check(LinesOver(composition, blockPage, blockImage) == 0, "…le texte courant passe au-dessus et en dessous");
                panel = shell.ImagePanelForProbe;
                var blockText = panel == null ? null : Tagged<TextBox>(panel, "image-block-text");
                var blockKind = panel == null ? null : Tagged<ComboBox>(panel, "image-block-kind");
                Check(blockText != null && blockKind != null && blockText.Text == TextBlocks.Sample(ImageLayout.BlockPull) && Tagged<ToggleButton>(panel, "image-mode-frame") == null,
                    "le rail montre le panneau du bloc : son genre et son texte, sans les réglages d'image");

                // Son texte se récrit dans le panneau ; rétréci et habillé, le texte courant coule à côté.
                Check(editor.EditSelectedImage(delegate(ImageLayout layout)
                {
                    layout.Text = "Le vent tournait sur la lande, et rien d'autre ne bougeait.";
                    layout.Width = 230;
                    layout.X = composition.Setup.ContentWidthPx - 230;
                    layout.Y = 260;
                    layout.Wrap = ImageLayout.WrapAround;
                }), "le texte, la largeur et l'habillage du bloc se règlent");
                await Settle();
                composition = composed.CurrentComposition;
                blockImage = composed.SelectedPlacedImage(out blockPage);
                var besideBlock = 0;
                foreach (var line in composition.Pages[blockPage].Lines)
                    if (line.Y + line.Line.Height > blockImage.Rect.Y + 1 && line.Y < blockImage.Rect.Bottom - 1) besideBlock++;
                Check(blockImage != null && Math.Abs(blockImage.Rect.Width - 230) < 0.6 && blockImage.CaptionLines.Count >= 3 && besideBlock >= 3 && LinesOver(composition, blockPage, blockImage) == 0,
                    "…un exergue étroit, à droite : son texte tient sur " + (blockImage == null ? 0 : blockImage.CaptionLines.Count) + " lignes, " + besideBlock + " lignes du texte courant coulent à côté");
                Shot(shell, "images-d11-exergue.png");

                // Un encadré et un chapô, puis le PDF.
                composed.PlaceCaretForProbe(0, 0);
                await Settle();
                Check(editor.InsertTextBlock(ImageLayout.BlockLead), "un chapô se pose en tête de l'écrit");
                await Settle();
                composed.PlaceCaretForProbe(6, 0);
                await Settle();
                Check(editor.InsertTextBlock(ImageLayout.BlockBox), "un encadré se pose plus bas");
                await Settle();
                Check(editor.EditSelectedImage(delegate(ImageLayout layout) { layout.Text = "Repères\nLa lande couvre trois mille hectares.\nOn n'y compte que deux hameaux."; }), "l'encadré reçoit un titre et deux paragraphes");
                await Settle();
                composition = composed.CurrentComposition;
                blockImage = composed.SelectedPlacedImage(out blockPage);
                Check(blockImage != null && blockImage.Block == ImageLayout.BlockBox && blockImage.CaptionLines.Count >= 3 && blockImage.CaptionLeft > blockImage.Rect.X + 5,
                    "…composés en retrait de son fond");
                var kinds = new List<string>();
                foreach (var page in composition.Pages) foreach (var image in page.Images) if (image.Block != null) kinds.Add(image.Block);
                Check(kinds.Count == 3 && kinds.Contains(ImageLayout.BlockLead) && kinds.Contains(ImageLayout.BlockPull) && kinds.Contains(ImageLayout.BlockBox), "l'écrit porte ses trois blocs");
                Shot(shell, "images-d12-encadre.png");

                // ------------------------------------------------ correctif du 06/12 : le bloc se tire en hauteur
                var blockHeightBefore = blockImage.Rect.Height;
                var blockWidthBefore = blockImage.Rect.Width;
                var bottomHandle = composed.ImagePointForProbe(0.5, 1).Value;
                Check(composed.ImagePressAt(bottomHandle), "la poignée du bas d'un bloc de texte se saisit");
                composed.ImageDragTo(new Point(bottomHandle.X, bottomHandle.Y + 70), false);
                composed.ImageReleaseAt(new Point(bottomHandle.X, bottomHandle.Y + 70));
                await Settle();
                blockImage = composed.SelectedPlacedImage(out blockPage);
                Check(blockImage != null && Math.Abs(blockImage.Rect.Height - (blockHeightBefore + 70)) < 3 && Math.Abs(blockImage.Rect.Width - blockWidthBefore) < 0.6 && !blockImage.BlockOverset && blockImage.Run.Image.BlockHeight > 0,
                    "…tirée de 70 px, le bloc grandit d'autant sans attendre son texte (" + (blockImage == null ? 0 : blockImage.Rect.Height).ToString("0") + " px contre " + blockHeightBefore.ToString("0") + "), sa largeur ne bouge pas");
                await Settle();
                panel = shell.ImagePanelForProbe;
                var blockHeightChoice = panel == null ? null : Tagged<ComboBox>(panel, "image-block-height");
                Check(blockHeightChoice != null && blockHeightChoice.SelectedIndex == 1, "…le panneau dit sa hauteur « Fixée »");
                Shot(shell, "images-correctifs-bloc-haut.png");
                bottomHandle = composed.ImagePointForProbe(0.5, 1).Value;
                Check(composed.ImagePressAt(bottomHandle), "la poignée se reprend");
                composed.ImageDragTo(new Point(bottomHandle.X, bottomHandle.Y - (blockHeightBefore + 70 - 34)), false);
                composed.ImageReleaseAt(new Point(bottomHandle.X, bottomHandle.Y - (blockHeightBefore + 70 - 34)));
                await Settle();
                blockImage = composed.SelectedPlacedImage(out blockPage);
                Check(blockImage != null && blockImage.Rect.Height < blockHeightBefore - 5 && blockImage.BlockOverset,
                    "…remontée sous son texte, le bloc garde la hauteur tirée (" + (blockImage == null ? 0 : blockImage.Rect.Height).ToString("0") + " px) et signale le texte en excès");
                Shot(shell, "images-correctifs-bloc-bas.png");
                panel = shell.ImagePanelForProbe;
                blockHeightChoice = panel == null ? null : Tagged<ComboBox>(panel, "image-block-height");
                if (blockHeightChoice != null) blockHeightChoice.SelectedIndex = 0;
                await Settle();
                blockImage = composed.SelectedPlacedImage(out blockPage);
                Check(blockImage != null && Math.Abs(blockImage.Rect.Height - blockHeightBefore) < 1.5 && !blockImage.BlockOverset && blockImage.Run.Image.BlockHeight == 0,
                    "« Suit le texte » au panneau : le bloc reprend la hauteur de son texte");
                try
                {
                    var pdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde" });
                    ProbePdfPage(pdf, "images-d-blocs", 0, composition.Pages.Count, false);
                }
                catch (Exception error) { Check(false, "le PDF des blocs : " + error.Message); }
                var flat = TextBlocks.Flatten(text.Document);
                Check(flat.Paragraphs.Count == text.Document.Paragraphs.Count && !TextBlocks.Any(flat) && Marabook.Exchange.MarkdownExchange.Export(text.Document).Contains("La lande couvre trois mille hectares."),
                    "hors de la page (Word, EPUB, Markdown), le texte des blocs rejoint celui de l'écrit");
                var undone = 0;
                while (FirstImageRun(text) != null && undone < 12 && composed.Undo()) undone++;
                await Settle();
                Check(FirstImageRun(text) == null, "tout s'annule jusqu'à retirer les blocs (" + undone + " crans)");
            }
            finally
            {
                AppSettings.RailLocked = lockedBefore;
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
