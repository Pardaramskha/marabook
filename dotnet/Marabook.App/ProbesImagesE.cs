using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>La sonde du LOT E DES IMAGES (2.0.0, 07/12/2026) : la gestion.
    /// Les retouches du mode cadre (curseurs du panneau, écran, PDF réel) ;
    /// les images liées (lien posé au dépôt, fichier modifié, mise à jour,
    /// annulation) ; la fenêtre « Images du projet » — médiathèque, filtres,
    /// « remplacer partout », contrôle en amont, aller à l'image — sous
    /// « Marabook modern » puis sous un skin Museum.
    /// Jouée avec MARABOOK_PROBE_ONLY=images, à la suite des autres lots.</summary>
    public static partial class Probes
    {
        private static TextRun ImageRunOf(BinderItem text, string imageId)
        {
            foreach (var paragraph in text.Document.Paragraphs)
                foreach (var candidate in paragraph.Runs)
                    if (candidate.ImageId == imageId) return candidate;
            return null;
        }

        private static int TaggedCount<T>(Control root, string tag) where T : Control
        {
            return root.GetVisualDescendants().OfType<T>().Count(delegate(T control) { return (control.Tag as string) == tag; });
        }

        private static string PdfOf(ComposedView composed)
        {
            return Encoding.Latin1.GetString(PdfWriter.Build(new[] { new PdfPart { Composition = composed.CurrentComposition } }, new PdfExportOptions()));
        }

        private static async Task ProbeImagesGestion(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- images, lot E : retouches, images liées, médiathèque, contrôle en amont (2.0.0, 07/12)");
            var added = new List<BinderItem>();
            var panelBefore = AppSettings.RightPanel;
            var lockedBefore = AppSettings.RailLocked;
            var linkBefore = AppSettings.LinkImages;
            var foldsBefore = AppSettings.ImageFolds;
            var skinBefore = AppSettings.Skin;
            var synchronousBefore = ImageCache.Synchronous;
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-images-e-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                ImageCache.Synchronous = true;
                AppSettings.RailLocked = false;
                shell.SetRightPanelForProbe(RightPanel.Inspector);
                var writings = project.Category(Project.KeyWritings);
                var text = new BinderItem { Kind = ItemKind.Text, Title = "Page d'album (sonde)", Document = new TextDocument() };
                for (var i = 0; i < 6; i++)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = "Un paragraphe de la page d'album, assez long pour faire plusieurs lignes dans la colonne et laisser aux images de quoi se poser, l'une au-dessus de l'autre, sans se gêner sur la page." });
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

                // ------------------------------------------------ E3 : le lien se pose au dépôt, si on l'a voulu
                var photo = Path.Combine(folder, "lande.jpg");
                File.WriteAllBytes(photo, ImageImport.Synthetic(2400, 1600, false, false));
                AppSettings.LinkImages = true;
                Check(composed.DropImageFiles(new[] { photo }, new Point(260, 260)) == 1, "une photo est déposée, le réglage « Lier les images insérées » allumé");
                await Settle();
                var bigId = composed.SelectedImage == null ? null : composed.SelectedImage.ImageId;
                var big = project.FindImage(bigId);
                Check(big != null && big.IsLinked && big.LinkPath == photo && ImageLinks.StateOf(big) == ImageLinks.Fresh, "elle retient son fichier : lien à jour");
                AppSettings.LinkImages = false;
                var sketch = Path.Combine(folder, "croquis.png");
                File.WriteAllBytes(sketch, ImageImport.Synthetic(300, 200, false, true));
                Check(composed.DropImageFiles(new[] { sketch }, new Point(260, 620)) == 1, "un croquis est déposé, le réglage éteint");
                await Settle();
                var smallId = composed.SelectedImage == null ? null : composed.SelectedImage.ImageId;
                var small = project.FindImage(smallId);
                Check(small != null && smallId != bigId && !small.IsLinked, "…il n'est lié à rien : le lien est une option, éteinte d'office");

                // ------------------------------------------------ E4 : les retouches du mode cadre
                composed.SelectImageRun(ImageRunOf(text, bigId));
                await Settle();
                var panel = shell.ImagePanelForProbe;
                var linkState = Tagged<TextBlock>(panel, "image-link-state");
                Check(linkState != null && linkState.Text.Contains("jour") && Tagged<Button>(panel, "image-unlink") != null && Tagged<Button>(panel, "image-library-open") != null,
                    "le panneau de l'image dit son fichier lié (« " + (linkState == null ? "-" : linkState.Text) + " ») et mène aux images du projet");
                Check(Tagged<Slider>(panel, "image-brightness") == null, "en mode simple, pas de retouches : le panneau reste celui d'avant");
                Click(Tagged<ToggleButton>(panel, "image-mode-frame"));
                await Settle();
                panel = shell.ImagePanelForProbe;
                shell.SetImageFoldForProbe("retouch", true);
                await Settle();
                var brightness = Tagged<Slider>(panel, "image-brightness");
                var contrast = Tagged<Slider>(panel, "image-contrast");
                var gray = Tagged<ToggleButton>(panel, "image-gray");
                var reset = Tagged<Button>(panel, "image-retouch-reset");
                Check(brightness != null && contrast != null && gray != null && reset != null && !reset.IsEnabled, "en mode cadre, le dépliant « Retouches » : luminosité, contraste, niveaux de gris, réinitialiser (éteint tant qu'il n'y a rien)");
                if (brightness == null || contrast == null || gray == null || reset == null) return;
                Check(PdfOf(composed).Contains("/DCTDecode"), "avant toute retouche, le JPEG entre tel quel dans le PDF");
                brightness.Value = 25;
                await Settle();
                contrast.Value = 40;
                await Settle();
                var layout = composed.SelectedImage.Image;
                int pageIndex;
                var placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Brightness == 25 && layout.Contrast == 40 && placed.Frame.Retouch != null && reset.IsEnabled, "les curseurs règlent le placement (" + layout.Brightness + ", " + layout.Contrast + ") — le fichier, lui, n'est pas touché");
                Check(project.FindImage(bigId) == big && composed.SelectedImage.ImageId == bigId, "…l'image du projet est toujours celle d'origine");
                var source = ImageCache.For(big);
                var retouched = source == null ? null : ImageCache.Retouched(big, source, placed.Frame.Retouch);
                Check(retouched != null && !ReferenceEquals(retouched, source) && retouched.PixelSize == source.PixelSize && ReferenceEquals(ImageCache.Retouched(big, source, placed.Frame.Retouch), retouched),
                    "l'écran dessine une version retouchée de la bitmap, gardée d'un tracé à l'autre");
                Shot(shell, "images-e1-retouches-couleur.png");
                Toggle(gray, true);
                await Settle();
                layout = composed.SelectedImage.Image;
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Gray && placed.Frame.Retouch != null && placed.Frame.Retouch.Gray, "« Niveaux de gris » : l'image passe en noir et blanc");
                var pdf = PdfOf(composed);
                Check(!pdf.Contains("/DCTDecode") && pdf.Contains("/DeviceGray"), "dans le PDF, l'image retouchée est réécrite sans perte, en gris");
                Shot(shell, "images-e2-retouches-gris.png");
                // Repassée en simple, les retouches dorment ; revenue en cadre, elles reviennent.
                Click(Tagged<ToggleButton>(shell.ImagePanelForProbe, "image-mode-simple"));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(placed.Frame.Retouch == null && composed.SelectedImage.Image.Gray, "repassée en image simple, les retouches dorment (gardées, pas appliquées)");
                Click(Tagged<ToggleButton>(shell.ImagePanelForProbe, "image-mode-frame"));
                await Settle();
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(placed.Frame.Retouch != null, "…et reviennent avec le cadre");
                shell.SetImageFoldForProbe("retouch", true);
                await Settle();
                Click(Tagged<Button>(shell.ImagePanelForProbe, "image-retouch-reset"));
                await Settle();
                layout = composed.SelectedImage.Image;
                placed = composed.SelectedPlacedImage(out pageIndex);
                Check(layout.Brightness == 0 && layout.Contrast == 0 && !layout.Gray && placed.Frame.Retouch == null && PdfOf(composed).Contains("/DCTDecode"),
                    "« Réinitialiser » : l'image revient telle qu'elle est dans le projet, et le PDF reprend ses octets");

                // ------------------------------------------------ E3 : le fichier change, on le reprend
                Check(shell.ChangedImageLinksForProbe == 0, "tant que le fichier n'a pas bougé, rien à reprendre");
                File.WriteAllBytes(photo, ImageImport.Synthetic(2000, 1500, false, false));
                File.SetLastWriteTimeUtc(photo, DateTime.UtcNow.AddMinutes(3));
                Check(shell.ChangedImageLinksForProbe == 1 && ImageLinks.StateOf(big) == ImageLinks.Changed, "le fichier retouché ailleurs : Marabook le voit");
                shell.CheckImageLinksForProbe();
                await Settle();
                await Settle();
                Check(shell.LinkNoticeKeyForProbe != null, "au retour dans la fenêtre, un toast propose de le reprendre");
                Shot(shell, "images-e3-fichier-modifie.png");
                var historyBefore = shell.HistoryCountForProbe;
                var updated = shell.UpdateLinkedImages(new[] { bigId }, true);
                await Settle();
                await Settle();
                string newId = null;
                foreach (var paragraph in text.Document.Paragraphs)
                    foreach (var candidate in paragraph.Runs)
                        if (candidate.ImageId != null && candidate.ImageId != smallId) newId = candidate.ImageId;
                var fresh = project.FindImage(newId);
                int freshWidth = 0, freshHeight = 0;
                if (fresh != null) fresh.TryGetSize(out freshWidth, out freshHeight);
                Check(updated == 1 && newId != null && newId != bigId && fresh != null && freshWidth == 2000 && freshHeight == 1500, "« Mettre à jour » : la nouvelle version du fichier prend la place de l'image (" + freshWidth + " × " + freshHeight + ")");
                Check(fresh != null && fresh.IsLinked && ImageLinks.StateOf(fresh) == ImageLinks.Fresh && shell.ChangedImageLinksForProbe == 0, "…elle est liée à son tour, lien à jour");
                var kept = ImageRunOf(text, newId);
                Check(kept != null && kept.Image != null && kept.Image.Framed && shell.HistoryCountForProbe == historyBefore + 1, "…son cadre est gardé, et la mise à jour fait UN cran d'annulation");
                shell.HistoryForProbe.Undo();
                await Settle();
                Check(ImageRunOf(text, bigId) != null && ImageRunOf(text, newId) == null, "Ctrl+Z rend l'image d'avant");
                shell.HistoryForProbe.Redo();
                await Settle();
                Check(ImageRunOf(text, newId) != null && ImageRunOf(text, bigId) == null, "Ctrl+Y la reprend");

                // ------------------------------------------------ E1 : la médiathèque
                var ribbonLibrary = editor.GetLogicalDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return (b.Tag as string) == "image-library"; });
                var ribbonPreflight = editor.GetLogicalDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return (b.Tag as string) == "image-preflight"; });
                Check(ribbonLibrary != null && ribbonPreflight != null, "le ruban Image porte « Images du projet » et « Contrôle des images »");
                Click(ribbonLibrary);
                await Settle();
                await Settle();
                var dialog = shell.ImageLibraryForProbe;
                Check(dialog != null && dialog.IsVisible && !dialog.PreflightShownForProbe, "« Images du projet » s'ouvre sur la médiathèque");
                if (dialog == null) return;
                var images = dialog.ImagesForProbe;
                var newEntry = images.FirstOrDefault(delegate(LibraryImage e) { return e.Id == newId; });
                var oldEntry = images.FirstOrDefault(delegate(LibraryImage e) { return e.Id == bigId; });
                var smallEntry = images.FirstOrDefault(delegate(LibraryImage e) { return e.Id == smallId; });
                Check(newEntry != null && newEntry.Uses.Count == 1 && newEntry.LinkState == ImageLinks.Fresh && newEntry.InTexts, "l'image posée y figure : un usage, son lien à jour");
                Check(oldEntry != null && oldEntry.Unused, "l'image d'avant la mise à jour y est dite inutilisée");
                Check(smallEntry != null && smallEntry.MinPpi > 0 && ImageQuality.Level(smallEntry.MinPpi) == ImageQuality.Low, "le croquis, posé trop grand, est en basse définition (" + (smallEntry == null ? "-" : smallEntry.MinPpi.ToString("0")) + " ppp)");
                Check(TaggedCount<Border>(dialog, "library-row") == images.Count && Tagged<TextBlock>(dialog, "library-total").Text.Contains("image"), "une carte par image (" + images.Count + ") : « " + Tagged<TextBlock>(dialog, "library-total").Text + " »");
                dialog.SelectForProbe(newId);
                await Settle();
                Check(Tagged<Button>(dialog, "library-replace") != null && Tagged<Button>(dialog, "library-go") != null && Tagged<Button>(dialog, "library-link") != null
                    && Tagged<Button>(dialog, "library-unlink") != null && Tagged<Button>(dialog, "library-save") != null,
                    "une image choisie se déplie : ses usages, « Remplacer partout… », « Relier… », « Délier », « Enregistrer… »");
                await Settle();
                await Settle();
                Shot(dialog, "images-e4-mediatheque.png");
                dialog.SetFilterForProbe("unused");
                await Settle();
                Check(TaggedCount<Border>(dialog, "library-row") == images.Count(delegate(LibraryImage e) { return e.Unused; }), "le filtre « Inutilisées » ne garde qu'elles");
                dialog.SetFilterForProbe("weak");
                await Settle();
                Check(TaggedCount<Border>(dialog, "library-row") >= 1 && TaggedCount<Border>(dialog, "library-row") < images.Count, "le filtre « Sous 300 ppp » garde le croquis");
                dialog.SetFilterForProbe("linked");
                await Settle();
                Check(TaggedCount<Border>(dialog, "library-row") == images.Count(delegate(LibraryImage e) { return e.Image.IsLinked; }), "le filtre « Liées » ne garde que les images liées");
                dialog.SetFilterForProbe("all");
                await Settle();

                // — Remplacer partout : un cran, qui se défait.
                historyBefore = shell.HistoryCountForProbe;
                var replaced = shell.ReplaceImageEverywhereWith(smallId, ImageImport.Synthetic(320, 240, false, true), ".png", "remplacante.png", null, "Image remplacée");
                await Settle();
                await Settle();
                Check(replaced && ImageRunOf(text, smallId) == null && shell.HistoryCountForProbe == historyBefore + 1, "« Remplacer partout » : le croquis laisse sa place, en un cran");
                var swapped = text.Document.Paragraphs.SelectMany(delegate(TextParagraph p) { return p.Runs; }).FirstOrDefault(delegate(TextRun r) { return r.Image != null && r.Image.Name == "remplacante.png"; });
                Check(swapped != null && dialog.ImagesForProbe.Any(delegate(LibraryImage e) { return e.Id == swapped.ImageId && !e.Unused; }), "…la médiathèque ouverte suit : la remplaçante y est, en usage");
                shell.HistoryForProbe.Undo();
                await Settle();
                await Settle();
                Check(ImageRunOf(text, smallId) != null && ImageRunOf(text, smallId).Image.Name == "croquis.png", "annulé : le croquis revient, avec son nom");

                // ------------------------------------------------ E2 : le contrôle en amont
                dialog.ShowTab(true);
                dialog.RunPreflightForProbe();
                await Settle();
                var issues = dialog.IssuesForProbe;
                Check(dialog.PreflightShownForProbe && issues.Any(delegate(ImageIssue i) { return i.Kind == ImagePreflight.Low && i.Run != null && i.Run.ImageId == smallId; }),
                    "le contrôle signale le croquis en basse définition");
                Check(issues.Count(delegate(ImageIssue i) { return i.Kind == ImagePreflight.Alt && i.Item == text; }) == 2, "…et les deux images sans texte alternatif");
                Check(issues.Any(delegate(ImageIssue i) { return i.Kind == ImagePreflight.Rgb; }) && Tagged<DockPanel>(dialog, "preflight-group:" + ImagePreflight.Rgb) != null,
                    "…les images en RVB, pour information");
                var verdict = Tagged<TextBlock>(dialog, "preflight-verdict").Text;
                Check(verdict.Contains("défaut") && verdict.Contains("avertissement"), "le bilan : « " + verdict + " »");
                var shownIssues = TaggedCount<Button>(dialog, "preflight-issue");
                Check(shownIssues > 0 && shownIssues == issues.Count(delegate(ImageIssue i) { return i.Level != ImagePreflight.Info; }), "les défauts et les avertissements sont dépliés, les informations repliées (" + shownIssues + " constats montrés)");
                await Settle();
                Shot(dialog, "images-e5-controle.png");
                dialog.OpenKindForProbe(ImagePreflight.Rgb);
                await Settle();
                Check(TaggedCount<Button>(dialog, "preflight-issue") == issues.Count, "une famille repliée se déplie d'un clic");
                dialog.Close();
                await Settle();
                Check(shell.ImageLibraryForProbe == null, "la fenêtre se ferme");

                // — Sous un skin Museum : la même fenêtre, habillée.
                AppSettings.Skin = "museum-feu";
                shell.ApplyAppearanceForProbe();
                await Settle();
                Click(ribbonPreflight);
                await Settle();
                await Settle();
                dialog = shell.ImageLibraryForProbe;
                Check(dialog != null && dialog.PreflightShownForProbe, "« Contrôle des images » ouvre la fenêtre sur le contrôle");
                if (dialog == null) return;
                dialog.RunPreflightForProbe();
                await Settle();
                Shot(dialog, "images-e6-controle-museum.png");
                dialog.ShowTab(false);
                dialog.SelectForProbe(smallId);
                await Settle();
                await Settle();
                Shot(dialog, "images-e7-mediatheque-museum.png");
                AppSettings.Skin = skinBefore;
                shell.ApplyAppearanceForProbe();
                await Settle();

                // — Un clic sur un constat : la fenêtre se ferme, l'image est sélectionnée.
                composed.DeselectImage(true);
                dialog.ShowTab(true);
                dialog.RunPreflightForProbe();
                await Settle();
                var first = dialog.IssuesForProbe.FirstOrDefault(delegate(ImageIssue i) { return i.Kind == ImagePreflight.Low; });
                var lowGroup = Tagged<DockPanel>(dialog, "preflight-group:" + ImagePreflight.Low);
                var card = lowGroup == null ? null : lowGroup.Parent as Control;
                Click(card == null ? null : Tagged<Button>(card, "preflight-issue"));
                for (var i = 0; i < 4; i++) await Settle();
                Check(first != null && shell.ImageLibraryForProbe == null && composed.SelectedImage != null && composed.SelectedImage.ImageId == smallId,
                    "un clic sur un constat ferme la fenêtre et sélectionne l'image dans son écrit");

                // — Délier, depuis le panneau.
                composed.SelectImageRun(ImageRunOf(text, newId));
                await Settle();
                Click(Tagged<Button>(shell.ImagePanelForProbe, "image-unlink"));
                await Settle();
                linkState = Tagged<TextBlock>(shell.ImagePanelForProbe, "image-link-state");
                Check(!fresh.IsLinked && linkState != null && linkState.Text.Contains("aucun"), "« Délier » retire le lien : l'image reste, son fichier n'est plus surveillé");
            }
            finally
            {
                var open = shell.ImageLibraryForProbe;
                if (open != null) open.Close();
                ImageCache.Synchronous = synchronousBefore;
                AppSettings.RailLocked = lockedBefore;
                AppSettings.LinkImages = linkBefore;
                AppSettings.ImageFolds = foldsBefore;
                if (AppSettings.Skin != skinBefore) { AppSettings.Skin = skinBefore; shell.ApplyAppearanceForProbe(); }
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
