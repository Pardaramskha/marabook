using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Marabook.Exchange;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>La sonde du LOT B DES IMAGES (2.0.0, 05/12/2026) : l'onglet
    /// « Image » du rail (il s'allume à la sélection, rend l'onglet d'avant,
    /// respecte le rail verrouillé) ; le panneau à DEUX MODES — simple, comme
    /// avant, et cadre ; les gestes du cadre sur la page (redimensionnement
    /// libre, recadrage, rotation, verrou) ; légende, crédit, habillages ; le
    /// chargement différé des images et leur aperçu ; le PDF réel du cadre.
    /// Jouée avec MARABOOK_PROBE_ONLY=images, à la suite du lot A.</summary>
    public static partial class Probes
    {
        private static T Tagged<T>(Control root, string tag) where T : Control
        {
            if (root == null) return null;
            return root.GetVisualDescendants().OfType<T>().FirstOrDefault(delegate(T control) { return (control.Tag as string) == tag; });
        }

        private static void Click(Control button)
        {
            if (button != null) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        /// <summary>Une bascule cliquée : son état change, puis son clic part (comme sous la souris).</summary>
        private static void Toggle(ToggleButton toggle, bool on)
        {
            if (toggle == null) return;
            toggle.IsChecked = on;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        /// <summary>L'image de l'écrit de la sonde : une annulation REMPLACE les runs du document, il faut la retrouver.</summary>
        private static TextRun FirstImageRun(BinderItem text)
        {
            foreach (var paragraph in text.Document.Paragraphs)
                foreach (var candidate in paragraph.Runs)
                    if (candidate.ImageId != null) return candidate;
            return null;
        }

        private static async Task ProbeImagesFrame(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- images, lot B : simple ou en cadre, onglet « Image » du rail, chargement différé (2.0.0, 05/12)");
            var added = new List<BinderItem>();
            var panelBefore = AppSettings.RightPanel;
            var lockedBefore = AppSettings.RailLocked;
            var synchronousBefore = ImageCache.Synchronous;
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-images-b-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                AppSettings.RailLocked = false;
                shell.SetRightPanelForProbe(RightPanel.Inspector);
                var writings = project.Category(Project.KeyWritings);
                var text = new BinderItem { Kind = ItemKind.Text, Title = "Page de revue (sonde)", Document = new TextDocument() };
                for (var i = 0; i < 7; i++)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = "Un paragraphe de la page de revue, assez long pour faire plusieurs lignes dans la colonne, afin que le texte ait à couler autour du cadre, à passer dessus ou dessous, et que la différence se voie d'un coup d'œil sur la page." });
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

                // ------------------------------------------------ l'onglet « Image » du rail
                Check(!shell.HasImagePanelForProbe && shell.RightStateForProbe.Contains("panneau=Inspector"), "sans image sélectionnée : le rail montre le Général (" + shell.RightStateForProbe + ")");
                var photo = Path.Combine(folder, "lande.jpg");
                File.WriteAllBytes(photo, ImageImport.Synthetic(1800, 1200, false, false));
                Check(composed.DropImageFiles(new[] { photo }, new Point(260, 300)) == 1, "une image est déposée dans l'écrit");
                await Settle();
                var run = composed.SelectedImage;
                var panel = shell.ImagePanelForProbe;
                Check(run != null && shell.HasImagePanelForProbe && shell.RightStateForProbe.Contains("panneau=Image") && panel != null && panel.IsVisible,
                    "l'image sélectionnée ouvre SON onglet du rail, à la place du Général (" + shell.RightStateForProbe + ")");
                Check(Tagged<StackPanel>(panel, "image-panel") != null && Tagged<StackPanel>(panel, "image-frame-settings") == null
                    && Tagged<ToggleButton>(panel, "image-mode-simple").IsChecked == true && Tagged<ToggleButton>(panel, "image-mode-frame").IsChecked != true,
                    "le panneau s'ouvre en mode SIMPLE : rien du cadre n'y paraît");
                Check(Tagged<TextBox>(panel, "image-caption") != null && Tagged<TextBox>(panel, "image-credit") != null && Tagged<TextBox>(panel, "image-alt") != null && Tagged<Button>(panel, "image-replace") != null,
                    "…avec la légende, le crédit, le texte alternatif et « Remplacer l'image… »");
                Shot(shell, "images-b1-onglet-image-simple.png");

                // Lâchée : l'onglet d'avant revient ; reprise : l'onglet Image revient.
                composed.DeselectImage(true);
                await Settle();
                Check(!shell.HasImagePanelForProbe && shell.RightStateForProbe.Contains("panneau=Inspector") && !panel.IsVisible, "image lâchée : le Général revient (" + shell.RightStateForProbe + ")");
                composed.SelectImageRun(run);
                await Settle();
                Check(shell.RightStateForProbe.Contains("panneau=Image"), "image reprise : son onglet revient");
                // Rail verrouillé : rien ne s'ouvre tout seul.
                composed.DeselectImage(true);
                await Settle();
                AppSettings.RailLocked = true;
                composed.SelectImageRun(run);
                await Settle();
                Check(shell.RightStateForProbe.Contains("panneau=Inspector") && shell.HasImagePanelForProbe, "rail verrouillé : l'onglet Image s'allume mais ne prend pas la place (" + shell.RightStateForProbe + ")");
                AppSettings.RailLocked = false;
                // Colonne repliée : elle le reste ; « Réglages de l'image… » l'ouvre.
                shell.SetRightPanelForProbe(RightPanel.None);
                composed.DeselectImage(true);
                await Settle();
                composed.SelectImageRun(run);
                await Settle();
                Check(shell.RightStateForProbe.Contains("panneau=None"), "colonne repliée : sélectionner une image ne la rouvre pas (" + shell.RightStateForProbe + ")");
                var menu = composed.BuildImageMenu();
                var entries = menu.Items.OfType<MenuItem>().ToList();
                Check(entries.Any(delegate(MenuItem item) { return (item.Header as string) == "Remplacer l'image…"; }), "le menu de l'image propose « Remplacer l'image… »");
                var settingsEntry = entries.FirstOrDefault(delegate(MenuItem item) { return (item.Header as string) == "Réglages de l'image…"; });
                if (settingsEntry != null) settingsEntry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Settle();
                Check(settingsEntry != null && shell.RightStateForProbe.Contains("panneau=Image"), "« Réglages de l'image… » (et le double-clic) ouvre le panneau, colonne repliée ou non (" + shell.RightStateForProbe + ")");
                panel = shell.ImagePanelForProbe;

                // ------------------------------------------------ l'image simple, comme avant
                var layout = run.EnsureImage();
                int pageIndex;
                var placed = composed.SelectedPlacedImage(out pageIndex);
                var ratio = placed.Rect.Height / placed.Rect.Width;
                var corner = composed.ImagePointForProbe(1, 1).Value;
                Check(composed.ImagePressAt(corner), "une poignée d'angle de l'image simple se saisit");
                composed.ImageDragTo(new Point(corner.X - 120, corner.Y - 20), false);
                composed.ImageReleaseAt(new Point(corner.X - 120, corner.Y - 20));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(placed != null && Math.Abs(placed.Rect.Height / placed.Rect.Width - ratio) < 0.01 && !layout.Framed, "tirée par un angle, une image simple garde ses proportions — comme avant");
                var simpleWidth = placed.Rect.Width;

                // — Légende et crédit, dans les deux modes ; une frappe suivie = un seul cran d'annulation.
                var undoBefore = composed.UndoDepthForProbe;
                var captionBox = Tagged<TextBox>(panel, "image-caption");
                captionBox.Text = "La lande";
                await Settle();
                captionBox.Text = "La lande, au matin";
                await Settle();
                Tagged<TextBox>(panel, "image-credit").Text = "© A. Nonyme";
                await Settle();
                Tagged<TextBox>(panel, "image-alt").Text = "Une lande sous un ciel bas";
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Caption == "La lande, au matin" && layout.Credit == "© A. Nonyme" && layout.Alt == "Une lande sous un ciel bas" && placed.CaptionLines != null && placed.CaptionLines.Count == 2,
                    "légende, crédit et texte alternatif saisis au panneau : la légende et le crédit sont composés sous l'image");
                Check(composed.UndoDepthForProbe == undoBefore + 3, "trois champs, trois crans d'annulation — une frappe suivie dans un champ n'en fait qu'un (" + (composed.UndoDepthForProbe - undoBefore) + ")");
                Shot(shell, "images-b2-simple-legende.png");

                // ------------------------------------------------ le mode cadre
                Click(Tagged<ToggleButton>(panel, "image-mode-frame"));
                await Settle();
                panel = shell.ImagePanelForProbe;
                Check(layout.Framed && Tagged<StackPanel>(panel, "image-frame-settings") != null && Tagged<ToggleButton>(panel, "image-mode-frame").IsChecked == true,
                    "« Cadre » : l'image passe en cadre, le panneau montre ses réglages");
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(Math.Abs(placed.Rect.Width - simpleWidth) < 0.5 && placed.Frame.Framed && !placed.Frame.Clips, "…sans que rien ne bouge sur la page");
                foreach (var tag in new[] { "image-x", "image-y", "image-w", "image-h", "image-rotation", "image-gap-left", "image-gap-right", "image-gap-top", "image-gap-bottom", "image-border", "image-corner" })
                    Check(Tagged<SpinnerField>(panel, tag) != null, "le champ « " + tag + " » est là");
                var widthField = Tagged<SpinnerField>(panel, "image-w");
                Check(widthField != null && Math.Abs(widthField.Value - placed.Rect.Width / PageSetup.PxPerMm) < 0.02, "la largeur du cadre se lit en millimètres (" + (widthField == null ? "-" : widthField.Value.ToString()) + " mm)");

                // — Le cadre se tire librement : son contenu le remplit, rogné.
                var heightBefore = placed.Rect.Height;
                var contentBefore = placed.ContentWidth;
                var side = composed.ImagePointForProbe(1, 0.5).Value;
                Check(composed.ImagePressAt(side), "la poignée de droite du cadre se saisit");
                composed.ImageDragTo(new Point(side.X - 110, side.Y), false);
                composed.ImageReleaseAt(new Point(side.X - 110, side.Y));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(Math.Abs(placed.Rect.Width - (simpleWidth - 110)) < 1.5 && Math.Abs(placed.Rect.Height - heightBefore) < 0.5, "tiré par un côté, le cadre change de proportions (" + placed.Rect.Width.ToString("0") + " × " + placed.Rect.Height.ToString("0") + ")");
                Check(placed.Frame.Clips && Math.Abs(placed.ContentWidth - contentBefore) < 1, "…son contenu garde sa taille et le remplit : ce qui dépasse est rogné, rien n'est perdu");
                var info = editor.SelectedImageInfo();
                Check(info != null && Math.Abs(info.Ppi - ImageQuality.EffectivePpi(1800, placed.ContentWidth)) < 0.5 && Math.Abs(info.Ppi - ImageQuality.EffectivePpi(1800, placed.Rect.Width)) > 5,
                    "les ppp du panneau se comptent sur le CONTENU, pas sur le cadre (" + (info == null ? "-" : ImageQuality.PpiLabel(info.Ppi)) + ")");
                await Settle();
                Check(Math.Abs(Tagged<SpinnerField>(panel, "image-w").Value - placed.Rect.Width / PageSetup.PxPerMm) < 0.02, "le panneau suit le geste : la largeur affichée est la nouvelle");

                // — Le recadrage : le contenu glisse dans son cadre.
                Toggle(Tagged<ToggleButton>(panel, "image-crop"), true);
                await Settle();
                Check(composed.ImageContentMode && composed.ImageOverlayForProbe().Contains("image-content-outline"), "« Recadrer » : le contour de l'image entière paraît en pointillé");
                var rectBefore = placed.Rect;
                var center = composed.ImagePointForProbe(0.5, 0.5).Value;
                composed.ImagePressAt(center);
                composed.ImageDragTo(new Point(center.X + 30, center.Y), false);
                composed.ImageReleaseAt(new Point(center.X + 30, center.Y));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.PanX < 0.49 && Math.Abs(placed.Rect.X - rectBefore.X) < 0.01 && Math.Abs(placed.Rect.Width - rectBefore.Width) < 0.01,
                    "glisser dans le cadre déplace le CONTENU (déplacement " + layout.PanX.ToString("0.00") + "), le cadre ne bouge pas");
                Shot(shell, "images-b3-cadre-recadrage.png");
                Click(Tagged<Button>(panel, "image-recenter"));
                await Settle();
                Check(Math.Abs(layout.PanX - 0.5) < 0.001 && Math.Abs(layout.Zoom - 1) < 0.001, "« Recentrer » remet le contenu au centre");
                composed.ImageContentMode = false;
                await Settle();
                Check(Tagged<ToggleButton>(panel, "image-crop").IsChecked != true && !composed.ImageOverlayForProbe().Contains("image-content-outline"), "le recadrage s'éteint, au panneau comme sur la page");

                // — Les réglages du panneau : curseur, liste, bascule.
                Tagged<Slider>(panel, "image-zoom").Value = 150;
                Tagged<Slider>(panel, "image-opacity").Value = 80;
                Tagged<Slider>(panel, "image-shadow").Value = 70;
                await Settle();
                Check(Math.Abs(layout.Zoom - 1.5) < 0.001 && Math.Abs(layout.Opacity - 0.8) < 0.001 && Math.Abs(layout.Shadow - 0.7) < 0.001, "les curseurs règlent le grossissement, l'opacité et l'ombre");
                Toggle(Tagged<ToggleButton>(panel, "image-flip-h"), true);
                Check(editor.EditSelectedImage(delegate(ImageLayout l) { l.Rotation = 8; l.Corner = 14; l.BorderWidth = 3; l.BorderColor = "#B4532A"; }), "rotation, coins et bordure se règlent");
                await Settle();
                Check(layout.FlipH && Math.Abs(Tagged<SpinnerField>(panel, "image-rotation").Value - 8) < 0.01, "…et le panneau les affiche (miroir allumé, rotation de 8°)");
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(placed.Hold.Width > placed.Rect.Width + 2 && Math.Abs(placed.Frame.Rotation - 8) < 0.01, "le cadre tourné occupe une emprise plus large que lui");
                var overlay = composed.ImageOverlayForProbe();
                Check(overlay.Count(delegate(string part) { return part == "poignée"; }) == 8 && overlay.Contains("image-frame-outline") && overlay.Contains("image-rotation-knob"), "ses huit poignées tournent avec lui, sa poignée de rotation au-dessus");
                Shot(shell, "images-b4-cadre-decor.png");

                // — Le toucher suit la rotation.
                Check(editor.EditSelectedImage(delegate(ImageLayout l) { l.Rotation = 90; l.Width = 220; l.Height = 90; l.X = 120; l.Y = 220; l.Zoom = 1; }), "un cadre couché, tourné d'un quart de tour");
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                var inside = composed.ImagePointForProbe(0.95, 0.5).Value;   // dans le cadre tourné, hors de son rectangle d'avant rotation
                var flatLeft = new Point(placed.Rect.X + 6, composed.ImagePointForProbe(0.5, 0.5).Value.Y); // dans le rectangle d'avant rotation, hors du cadre tourné
                composed.DeselectImage(true);
                Check(!composed.ImagePressAt(flatLeft), "un clic là où le cadre SERAIT sans sa rotation ne le touche pas");
                Check(composed.ImagePressAt(inside) && ReferenceEquals(composed.SelectedImage, run), "…un clic sur le cadre tourné le sélectionne");
                composed.ImageReleaseAt(inside);
                await Settle();

                // — Le verrou.
                panel = shell.ImagePanelForProbe;
                Toggle(Tagged<ToggleButton>(panel, "image-lock"), true);
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                var lockedRect = placed.Rect;
                var grab = composed.ImagePointForProbe(0.5, 0.5).Value;
                composed.ImagePressAt(grab);
                composed.ImageDragTo(new Point(grab.X + 60, grab.Y + 40), false);
                composed.ImageReleaseAt(new Point(grab.X + 60, grab.Y + 40));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Locked && placed != null && Math.Abs(placed.Rect.X - lockedRect.X) < 0.01 && Math.Abs(placed.Rect.Y - lockedRect.Y) < 0.01, "verrouillée : elle se sélectionne mais ne se glisse plus");
                Check(!composed.ImageOverlayForProbe().Contains("poignée"), "…et n'a plus de poignées");
                var deleteEntry = composed.BuildImageMenu().Items.OfType<MenuItem>().FirstOrDefault(delegate(MenuItem item) { return (item.Header as string) == "Supprimer l'image"; });
                Check(deleteEntry != null && !deleteEntry.IsEnabled, "…ni ne s'efface");
                Check(editor.EditSelectedImage(delegate(ImageLayout l) { l.Locked = false; l.Rotation = 0; l.Width = 240; l.Height = 240; l.X = 150; l.Y = 180; }), "déverrouillée depuis le panneau");
                await Settle();

                // — Derrière et devant le texte.
                var wrap = Tagged<ComboBox>(panel, "image-wrap");
                wrap.SelectedIndex = 3; // « au contour » s'est glissé avant (lot C)
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                var across = 0;
                foreach (var line in composed.CurrentComposition.Pages[pageIndex].Lines)
                    if (line.Y < placed.Rect.Bottom - 1 && line.Y + line.Line.Height > placed.Rect.Y + 1) across++;
                Check(layout.Wrap == ImageLayout.WrapBehind && placed.Through && !placed.Front && across >= 5, "« Derrière le texte » : le texte passe sur l'image, sans s'écarter (" + across + " lignes la traversent)");
                Shot(shell, "images-b5-derriere-le-texte.png");
                wrap.SelectedIndex = 4;
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(placed.Front && placed.Through, "« Devant le texte » : l'image est dessinée par-dessus les lignes");
                wrap.SelectedIndex = 1;
                Tagged<SpinnerField>(panel, "image-gap-left").Value = 0;
                Check(editor.EditSelectedImage(delegate(ImageLayout l) { l.GapRight = 60; l.GapBottom = 45; }, null), "des marges d'habillage côté par côté");
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Wrap == ImageLayout.WrapAround && Math.Abs(placed.GapRight - 60) < 0.01 && Math.Abs(Tagged<SpinnerField>(panel, "image-gap-right").Value - 60 / PageSetup.PxPerMm) < 0.02,
                    "…le compositeur les suit, le panneau les affiche en mm");
                Shot(shell, "images-b6-habillage-marges.png");

                // — Remplacer l'image : le cadre reste.
                var idBefore = run.ImageId;
                var replaced = editor.ReplaceSelectedImageWith(ImageImport.Synthetic(900, 1400, false, true), ".png", "portrait.png");
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(replaced && run.ImageId != idBefore && layout.Framed && layout.Caption == "La lande, au matin" && Math.Abs(placed.Rect.Width - 240) < 0.5 && Math.Abs(placed.Rect.Height - 240) < 0.5 && layout.Name == "portrait.png",
                    "« Remplacer l'image… » : une autre image dans le MÊME cadre, sa légende gardée");
                var undone = composed.Undo();
                await Settle();
                run = FirstImageRun(text);
                layout = run == null ? null : run.EnsureImage();
                Check(undone && run != null && run.ImageId == idBefore && layout.Framed, "…et Ctrl+Z rend l'ancienne");
                Check(ReferenceEquals(composed.SelectedImage, run) && shell.RightStateForProbe.Contains("panneau=Image"), "…l'image reste sélectionnée après l'annulation, son panneau ouvert");

                // — Retour au mode simple : les réglages du cadre dorment.
                panel = shell.ImagePanelForProbe;
                Click(Tagged<ToggleButton>(panel, "image-mode-simple"));
                await Settle();
                panel = shell.ImagePanelForProbe;
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(!layout.Framed && Tagged<StackPanel>(panel, "image-frame-settings") == null && placed.Frame.IsPlain && Math.Abs(placed.Rect.Height / placed.Rect.Width - 1200.0 / 1800) < 0.01,
                    "« Simple » : l'image redevient une image toute simple, à ses proportions, sans rien du cadre");
                Check(layout.Shadow > 0 && layout.BorderWidth > 0 && placed.Hold.Width < placed.Rect.Width + 0.5, "…ses réglages de cadre dorment, sans effet");
                undone = composed.Undo();
                await Settle();
                run = FirstImageRun(text);
                layout = run == null ? null : run.EnsureImage();
                Check(undone && layout != null && layout.Framed && ReferenceEquals(composed.SelectedImage, run), "Ctrl+Z la remet en cadre, toujours sélectionnée");
                panel = shell.ImagePanelForProbe;
                Check(Tagged<StackPanel>(panel, "image-frame-settings") != null, "…et le panneau remontre les réglages du cadre");
                Check(editor.EditSelectedImage(delegate(ImageLayout l) { l.Rotation = -6; l.Wrap = ImageLayout.WrapAround; l.GapRight = 18; l.GapBottom = 12; l.Zoom = 1.3; }), "le cadre d'essai du PDF : penché, arrondi, bordé, ombré, à 80 % d'opacité, légendé");
                await Settle();
                Shot(shell, "images-b7-cadre-final.png");

                // ------------------------------------------------ le chargement différé
                ImageCache.Synchronous = false;
                try
                {
                    var heavy = new ProjectImage { Bytes = ImageImport.Synthetic(2400, 1600, false, false), Extension = ".jpg" };
                    bool pending;
                    var first = ImageCache.Screen(heavy, out pending);
                    Check(first == null && pending && ImageCache.PendingCount >= 1, "une image jamais vue : la page n'attend pas — rien encore, le décodage part en arrière-plan");
                    var readySeen = 0;
                    Action onReady = delegate { readySeen++; };
                    ImageCache.Ready += onReady;
                    for (var i = 0; i < 100 && ImageCache.PendingCount > 0; i++) await Task.Delay(30);
                    await Settle();
                    ImageCache.Ready -= onReady;
                    var full = ImageCache.Screen(heavy, out pending);
                    Check(full != null && !pending && readySeen >= 1 && full.PixelSize.Width >= 1000, "décodée : la page est prévenue et la vraie image arrive (" + (full == null ? 0 : full.PixelSize.Width) + " px)");
                    Check(heavy.Preview != null && heavy.Preview.Length < 6000 && ClipboardImages.Sniff(heavy.Preview) == ".webp",
                        "…et son aperçu basse qualité est fabriqué : un WebP de " + (heavy.Preview == null ? 0 : heavy.Preview.Length) + " octets");
                    // Le projet rouvert : la même image arrive avec son aperçu — il s'affiche tout de suite.
                    var reopened = new ProjectImage { Bytes = heavy.Bytes, Extension = ".jpg", Preview = heavy.Preview };
                    var low = ImageCache.Screen(reopened, out pending);
                    Check(low != null && pending && low.PixelSize.Width <= 64 && low.PixelSize.Height <= 64, "projet rouvert : l'aperçu (" + (low == null ? 0 : low.PixelSize.Width) + " × " + (low == null ? 0 : low.PixelSize.Height) + " px) tient la place en attendant");
                    for (var i = 0; i < 100 && ImageCache.PendingCount > 0; i++) await Task.Delay(30);
                    await Settle();
                    Check(ImageCache.Screen(reopened, out pending) != null && !pending, "…puis la vraie image le remplace");
                }
                finally { ImageCache.Synchronous = true; }

                // ------------------------------------------------ le PDF réel du cadre
                try
                {
                    var composition = composed.CurrentComposition;
                    var latin = Encoding.GetEncoding(28591);
                    var rgbPdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde" });
                    var rgbText = latin.GetString(rgbPdf);
                    Check(rgbText.Contains("/ExtGState") && rgbText.Contains("/ca 0.8") && rgbText.Contains("/SMask"), "PDF : l'opacité du cadre est un état graphique, son ombre une image à masque doux");
                    var icc = IccProfiles.FindFogra39();
                    var xPdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde", Cmyk = true, PdfX = true, IccProfile = icc == null ? null : icc.Bytes });
                    var xText = latin.GetString(xPdf);
                    Check(!xText.Contains("/ExtGState") && !xText.Contains("/SMask") && !xText.Contains("/DeviceRGB"), "PDF/X-1a : ni transparence ni RVB — l'opacité et l'ombre sont fondues sur le blanc");
                    var report = PdfXInspector.Inspect(xPdf);
                    Check(report.Conforms, "PDF/X-1a : le fichier au cadre passe le contrôle de Marabook (" + string.Join(" ", report.Problems.ToArray()) + ")");
                    var shots = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
                    if (!string.IsNullOrEmpty(shots))
                    {
                        File.WriteAllBytes(Path.Combine(shots, "images-b-cadre-rvb.pdf"), rgbPdf);
                        File.WriteAllBytes(Path.Combine(shots, "images-b-cadre-pdfx.pdf"), xPdf);
                    }
                    var pdfiumFolder = Environment.GetEnvironmentVariable("MARABOOK_PROBE_PDFIUM");
                    if (string.IsNullOrEmpty(pdfiumFolder) || !Directory.Exists(pdfiumFolder))
                        Console.WriteLine("  PDFium n'est pas donné (MARABOOK_PROBE_PDFIUM) : le rendu réel du cadre n'est pas joué.");
                    else
                    {
                        var pdfiumBefore = Pdfium.FolderOverride;
                        Pdfium.FolderOverride = pdfiumFolder;
                        try
                        {
                            var files = new[] { rgbPdf, xPdf };
                            var names = new[] { "images-b-cadre-rvb", "images-b-cadre-pdfx" };
                            for (var f = 0; f < files.Length; f++)
                            {
                                int error;
                                using (var opened = Pdfium.Open(files[f], null, out error))
                                {
                                    Check(opened != null && opened.PageCount == composition.Pages.Count, "PDFium ouvre " + names[f] + ".pdf (" + (opened == null ? Pdfium.ErrorText(error) : opened.PageCount + " pages") + ")");
                                    if (opened == null) continue;
                                    int renderedWidth, renderedHeight;
                                    var pixels = opened.Render(0, 1100, out renderedWidth, out renderedHeight);
                                    var inked = 0;
                                    if (pixels != null)
                                        for (var i = 0; i < pixels.Length; i += 4)
                                            if (Math.Abs(pixels[i] - pixels[i + 2]) > 40) inked++;
                                    Check(pixels != null && inked > renderedWidth * renderedHeight / 200, "…sa page se dessine, cadre compris (" + (pixels == null ? 0 : inked * 100 / (renderedWidth * renderedHeight)) + " % de points de couleur)");
                                    if (pixels == null || string.IsNullOrEmpty(shots)) continue;
                                    using (var bitmap = new SKBitmap(new SKImageInfo(renderedWidth, renderedHeight, SKColorType.Bgra8888, SKAlphaType.Premul)))
                                    {
                                        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
                                        using (var image = SKImage.FromBitmap(bitmap))
                                        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                                            File.WriteAllBytes(Path.Combine(shots, names[f] + "-page1.png"), data.ToArray());
                                    }
                                }
                            }
                        }
                        finally { Pdfium.FolderOverride = pdfiumBefore; }
                    }
                }
                catch (Exception error) { Check(false, "le PDF du cadre : " + error.Message); }

                // ------------------------------------------------ l'écrit quitté : l'onglet Image ne reste pas
                shell.Binder.SelectItem(writings.Id);
                await Settle();
                Check(!shell.HasImagePanelForProbe && !shell.RightStateForProbe.Contains("panneau=Image") && AppSettings.RightPanel != RightPanel.Image,
                    "l'écrit quitté, l'onglet « Image » rend la main (" + shell.RightStateForProbe + ")");
            }
            catch (Exception error) { Check(false, "sonde des images, lot B : " + error); }
            finally
            {
                ImageCache.Synchronous = synchronousBefore;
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
