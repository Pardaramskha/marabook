using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Exchange;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>SONDE DES CORRECTIFS DU 28/12/2026 (2.1.0, Rémi) : l'onglet
    /// Édition d'un livre qui ne fige plus l'application à chaque lettre ;
    /// les gabarits de pages refaits (zones à la face du papier, zoom,
    /// annulation, faux texte, aperçu, miroir, polices proposées une fois) ;
    /// le séparateur de scène entre les écrits d'un export, sur demande.
    /// MARABOOK_PROBE_ONLY=retouches2812 la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbePatch2812(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- Édition sans ralentissement, gabarits refaits, séparateur de scène à l'export (2.1.0, 28/12)");
            var added = new List<BinderItem>();
            var skinBefore = AppSettings.Skin;
            var recentBefore = new List<string>(AppSettings.RecentFonts);
            try
            {
                shell.HideVeilForProbe();
                var writings = project.Category(Project.KeyWritings);
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre (sonde du 28/12)", Book = new BookInfo() };
                book.Parent = writings; writings.Children.Add(book); added.Add(book);
                var texts = new List<BinderItem>();
                for (var i = 1; i <= 3; i++)
                {
                    var text = new BinderItem { Kind = ItemKind.Text, Title = "Écrit " + i + " (sonde)", Document = TextDocument.FromPlainText("Texte de l'écrit " + i + "."), Page = book.Book.Template.Clone() };
                    text.Parent = book; book.Children.Add(text); texts.Add(text);
                }
                var gabarit = new BinderItem { Kind = ItemKind.PageTemplate, Title = "Roman (sonde)" };
                gabarit.Parent = book; book.Children.Add(gabarit);
                texts[0].PageTemplateId = gabarit.Id;
                texts[1].PageTemplateId = gabarit.Id;
                shell.Binder.ExpandForProbe(book.Id);
                await Settle();

                // ================================================== l'onglet Édition
                shell.Binder.SelectItem(book.Id);
                for (var i = 0; i < 3; i++) await Settle();
                var edition = shell.BookViewForProbe.EditionForProbe;
                var rebuildsBefore = shell.EditionRefreshesForProbe;
                var typed = "";
                foreach (var letter in "Les Marées")
                {
                    typed += letter;
                    edition.TitleForProbe.Text = typed;
                    await Task.Delay(15); // une frappe rapide : TextChanged part au tour de boucle suivant
                }
                Check(book.Book.Title == "Les Marées" && shell.DirtyForProbe, "Édition : chaque lettre tapée est dans le livre, le projet est marqué modifié");
                Check(shell.EditionRefreshesForProbe == rebuildsBefore, "…sans refaire la Pile ni le rail à chaque lettre : dix lettres, aucune reconstruction (avant : dix)");
                edition.SynopsisForProbe.Text = "Une ville attend la marée.";
                await Task.Delay(30);
                Check(book.Synopsis == "Une ville attend la marée." && shell.EditionRefreshesForProbe == rebuildsBefore, "le synopsis, pareil");
                await Task.Delay(650);
                await Settle();
                Check(shell.EditionRefreshesForProbe == rebuildsBefore + 1, "à la pause : la Pile et le rail rattrapent, UNE fois");
                book.Book.Title = "";

                // ================================================== les gabarits
                AppSettings.Skin = "modern";
                shell.ApplyAppearanceForProbe();
                shell.Binder.SelectItem(gabarit.Id);
                for (var i = 0; i < 3; i++) await Settle();
                var view = shell.TemplateViewForProbe;
                Check(view.IsVisible && view.ShowsItem(gabarit), "le gabarit s'ouvre dans sa vue");
                var footer = view.ZoneForProbe(true, false);
                var header = view.ZoneForProbe(false, true);
                Check(footer != null && header != null && view.ZoneForProbe(true, true) != null && view.ZoneForProbe(false, false) != null, "quatre zones : en-tête et pied, verso et recto");
                Check(footer.Classes.Contains("zone") && !footer.IsUndoEnabled, "une zone est un champ « papier » : sa face ne fonce plus au survol ni au clavier");
                var summary = view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return "template-summary".Equals(t.Tag); });
                Check(summary != null && summary.Text.Contains("appliqué à 2 écrits"), "la vue dit le format des pages et qui porte le gabarit (" + (summary == null ? "-" : summary.Text) + ")");
                Check(view.PageCountForProbe == 2, "en « Modifier » : une double page, verso puis recto");

                // — Le zoom.
                Check(view.ZoomControls.IsVisible && view.ZoomControls.GetVisualRoot() != null, "le zoom du gabarit est dans la barre d'état, en bas à droite");
                var fitted = view.ZoomForProbe;
                view.SetZoomForProbe(2);
                await Settle();
                var label = view.ZoomControls.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return "template-zoom-label".Equals(t.Tag); });
                Check(Math.Abs(view.ZoomForProbe - 2) < 0.001 && label != null && label.Text == "200 %", "on zoome : 200 %");
                view.SetZoomForProbe(99);
                Check(Math.Abs(view.ZoomForProbe - TemplateView.MaxZoom) < 0.001, "…borné à " + (TemplateView.MaxZoom * 100) + " %");
                view.SetZoomForProbe(0);
                await Settle();
                Check(Math.Abs(view.ZoomForProbe - fitted) < 0.01, "« Ajuster » ramène les pages à la place disponible (" + Math.Round(fitted * 100) + " %)");

                // — Écrire, annuler, rétablir.
                var historyBefore = shell.HistoryCountForProbe;
                footer.Focus();
                footer.Text = "{page}";
                view.CommitZones();
                await Settle();
                Check(gabarit.FooterRecto != null && gabarit.FooterRecto.Rich.ToPlainText() == "{page}", "un pied tapé est dans le gabarit");
                Check(shell.HistoryCountForProbe == historyBefore + 1, "…et c'est UNE étape de l'historique");
                view.ChooseFontForProbe("Georgia");
                await Settle();
                Check(gabarit.FooterRecto.Rich.Runs[0].FontFamily == "Georgia" && shell.HistoryCountForProbe == historyBefore + 2, "une police choisie : une autre étape");
                Check(shell.UndoForProbe(), "Ctrl+Z…");
                await Settle();
                Check(gabarit.FooterRecto != null && gabarit.FooterRecto.Rich.Runs[0].FontFamily == null, "…rend la police d'avant");
                footer = view.ZoneForProbe(true, false);
                Check(footer != null && footer.Text == "{page}", "la vue se refait d'après le gabarit : la zone garde son texte");
                Check(shell.UndoForProbe(), "Ctrl+Z encore…");
                await Settle();
                footer = view.ZoneForProbe(true, false);
                Check(gabarit.FooterRecto == null && footer != null && string.IsNullOrEmpty(footer.Text), "…et le pied est de nouveau vide, dans le gabarit comme à l'écran");
                shell.RedoForProbe();
                shell.RedoForProbe();
                await Settle();
                footer = view.ZoneForProbe(true, false);
                Check(gabarit.FooterRecto != null && gabarit.FooterRecto.Rich.Runs[0].FontFamily == "Georgia" && footer.Text == "{page}", "Ctrl+Y deux fois : le pied et sa police reviennent");

                // — Les variables d'un clic, le miroir.
                header = view.ZoneForProbe(true, true);
                header.Focus();
                var chip = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(view.RibbonForProbe).OfType<Button>().FirstOrDefault(delegate(Button b) { return "template-variable-titre".Equals(b.Tag); }); // l'onglet « Variables » du ruban (29/12)
                Check(chip != null && !chip.Focusable, "les variables sont des puces, qui laissent le clavier dans la zone");
                if (chip != null) chip.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                view.CommitZones();
                await Settle();
                Check(gabarit.HeaderRecto != null && gabarit.HeaderRecto.Rich.ToPlainText() == "{titre}", "un clic pose {titre} dans la zone où l'on écrit");
                footer = view.ZoneForProbe(true, false);
                footer.Focus();
                var right = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(view.RibbonForProbe).OfType<Button>().FirstOrDefault(delegate(Button b) { return "Aligné à droite".Equals(ToolTip.GetTip(b)); });
                if (right != null) right.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                view.MirrorForProbe(true);
                await Settle();
                Check(gabarit.FooterVerso != null && gabarit.FooterVerso.Rich.ToPlainText() == "{page}" && gabarit.FooterVerso.Rich.AlignOverride == "left" && gabarit.FooterRecto.Rich.AlignOverride == "right",
                    "« Recto → verso » : le folio à droite du recto passe à gauche du verso");
                Check(view.ZoneForProbe(false, false).Text == "{page}" && view.ZoneForProbe(false, true).Text == "{titre}", "…et les zones du verso le montrent");
                Check(shell.UndoForProbe() && gabarit.FooterVerso == null, "le miroir s'annule d'un seul Ctrl+Z");
                shell.RedoForProbe();
                await Settle();
                Shot(shell, "gabarit-modifier-modern.png");

                // — L'aperçu.
                view.SetPreviewForProbe(true);
                for (var i = 0; i < 2; i++) await Settle();
                Check(view.PreviewForProbe && view.PageCountForProbe == 3 && view.ZoneForProbe(true, false) == null, "« Aperçu » : la première page d'un chapitre puis une double page, plus rien à taper");
                Shot(shell, "gabarit-apercu-modern.png");
                view.SetPreviewForProbe(false);
                await Settle();
                Check(view.ZoneForProbe(true, false) != null && view.ZoneForProbe(true, false).Text == "{page}", "« Modifier » rend les zones, telles quelles");

                // — Les polices : proposées une fois, le rappel d'une récente marqué.
                // Une police QUE LA MACHINE A (29/12) : « Georgia » n'existe pas sous Linux, la sonde de GitHub y tombait.
                var picker = view.FontPickerForProbe;
                var fontName = picker.Items.OfType<FontCatalog.Entry>().Where(delegate(FontCatalog.Entry e) { return !e.IsRecentCopy && !string.IsNullOrEmpty(e.Name); }).Select(delegate(FontCatalog.Entry e) { return e.Name; }).Contains("Georgia")
                    ? "Georgia"
                    : picker.Items.OfType<FontCatalog.Entry>().Where(delegate(FontCatalog.Entry e) { return !e.IsRecentCopy && !string.IsNullOrEmpty(e.Name); }).Select(delegate(FontCatalog.Entry e) { return e.Name; }).Last();
                AppSettings.NoteRecentFont(fontName);
                picker.IsDropDownOpen = true;
                await Settle();
                var names = picker.SuggestedNamesForProbe;
                Check(names.Count(delegate(string n) { return n == fontName; }) == 1, "une police employée n'est proposée qu'UNE fois à la frappe (elle l'était deux)");
                var rows = picker.Items.OfType<FontCatalog.Entry>().Where(delegate(FontCatalog.Entry e) { return e.Name == fontName; }).ToList();
                Check(rows.Count == 2 && rows[0].IsRecentCopy && rows[0].Badge == FontOrder.Slot.RecentBadge && rows[1].Badge == "", "dans la liste : son rappel en tête est marqué « récente », sa ligne alphabétique non");
                Shot(shell, "gabarit-polices-modern.png");
                picker.IsDropDownOpen = false;
                await Settle();

                // — Sous Gardien du Feu : le texte d'une zone reste lisible.
                AppSettings.Skin = "museum-feu";
                shell.ApplyAppearanceForProbe();
                for (var i = 0; i < 2; i++) await Settle();
                footer = view.ZoneForProbe(true, false);
                if (footer != null) footer.Focus();
                await Settle();
                Shot(shell, "gabarit-modifier-museum.png");
                AppSettings.Skin = "modern";
                shell.ApplyAppearanceForProbe();
                await Settle();

                // ================================================== l'export
                var scope = shell.ScopeForProbe(book);
                var task = ExportManagerDialog.Ask(shell, project, scope, ExportPresets.WordA4, null);
                await Settle();
                var dialog = OpenWindow<ExportManagerDialog>();
                Check(dialog != null, "le gestionnaire d'export s'ouvre");
                if (dialog != null)
                {
                    var separators = dialog.ControlForProbe<CheckBox>("export-scene-separators");
                    var pageBreak = dialog.ControlForProbe<CheckBox>("export-page-break");
                    Check(separators != null && separators.IsChecked != true, "« Séparer les écrits par le séparateur de scène du livre » existe, DÉCOCHÉE");
                    Check(separators != null && pageBreak != null && pageBreak.IsChecked == true && !separators.IsEnabled, "une page par écrit : l'option est grisée, et dit pourquoi (" + dialog.TipForProbe("export-scene-separators") + ")");
                    if (pageBreak != null) pageBreak.IsChecked = false;
                    await Settle();
                    Check(separators != null && separators.IsEnabled && separators.IsChecked != true && !dialog.PresetForProbe.SeparatesTexts, "les écrits s'enchaînent : l'option se libère, toujours décochée — rien n'est ajouté");
                    Check((dialog.TipForProbe("export-scene-separators") ?? "").Contains("AJOUTE des caractères"), "son infobulle prévient : elle ajoute des caractères au texte exporté");
                    if (separators != null) separators.IsChecked = true;
                    await Settle();
                    Check(dialog.PresetForProbe.SceneSeparators && dialog.PresetForProbe.SeparatesTexts, "cochée : le préréglage la porte");
                    var request = dialog.RequestForProbe();
                    var flat = string.Join("|", ExportFlow.Build(project, ExportPlan.Build(project, request.ItemIds, request.Preset, request.Meta), request.Preset, request.Meta)[0].Document.Paragraphs.Select(delegate(TextParagraph p) { return p.StyleId == StyleSheet.SeparatorId ? "<sep>" : p.ToPlainText(); }).ToArray());
                    Check(flat.Split(new[] { "<sep>" }, StringSplitOptions.None).Length == 3, "l'export porte deux séparateurs pour trois écrits (" + flat + ")");
                    var tab = dialog.ControlForProbe<TabItem>("export-tab-structure");
                    if (tab != null) dialog.TabsForProbe.SelectedItem = tab;
                    await Settle();
                    Shot(dialog, "export-separateur.png");
                    dialog.Close();
                    await Settle();
                }
            }
            finally
            {
                AppSettings.Skin = skinBefore;
                shell.ApplyAppearanceForProbe();
                AppSettings.RecentFonts.Clear();
                AppSettings.RecentFonts.AddRange(recentBefore);
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                var first = project.Category(Project.KeyWritings).Children.FirstOrDefault(delegate(BinderItem each) { return each.Kind == ItemKind.Text; });
                if (first != null) shell.Binder.SelectItem(first.Id);
                await Settle();
            }
        }
    }
}
