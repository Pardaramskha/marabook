using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>SONDE DE LA TABLE DES MATIÈRES (2.1.0, 28/12/2026, Rémi) : son
    /// menu du rail tant qu'on est dedans (et plus ensuite), la page fabriquée
    /// — une tabulation par ligne, le numéro au bord droit —, la mise à jour
    /// automatique, la table débrayée qui dit ce qui a changé (panneau,
    /// pastille de l'onglet, bouton), les réglages, la liste à cocher ; et le
    /// dépôt d'un écrit ENTRE deux dossiers de la Pile.
    /// MARABOOK_PROBE_ONLY=tdm la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeToc(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- la table des matières réglable, le dépôt entre deux dossiers (2.1.0)");
            var added = new List<BinderItem>();
            var panelBefore = AppSettings.RightPanel;
            var lockedBefore = AppSettings.RailLocked;
            try
            {
                shell.HideVeilForProbe();
                AppSettings.RailLocked = false;
                shell.SetRightPanelForProbe(RightPanel.Inspector);
                var writings = project.Category(Project.KeyWritings);
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre (sonde de la table)", Book = new BookInfo() };
                book.Parent = writings; writings.Children.Add(book); added.Add(book);
                Func<BinderItem, string, BinderItem> text = delegate(BinderItem parent, string title)
                {
                    var item = new BinderItem { Kind = ItemKind.Text, Title = title, Document = TextDocument.FromPlainText("Léa dort dans la maison du littoral."), Page = book.Book.Template.Clone() };
                    item.Parent = parent; parent.Children.Add(item);
                    return item;
                };
                Func<string, BinderItem> folder = delegate(string title)
                {
                    var item = new BinderItem { Kind = ItemKind.Folder, Title = title };
                    item.Parent = book; book.Children.Add(item);
                    return item;
                };
                var toc = ExtraPages.Create(ExtraPages.KindToc, book, project);
                toc.Page = book.Book.Template.Clone();
                toc.Parent = book; book.Children.Add(toc);
                var prologue = text(book, "Prologue (sonde)");
                var partOne = folder("Première partie (sonde)");
                var one = text(partOne, "Un (sonde)");
                var two = text(partOne, "Deux (sonde)");
                var partTwo = folder("Seconde partie (sonde)");
                var three = text(partTwo, "Trois (sonde)");
                var epilogue = text(book, "Épilogue (sonde), un titre assez long pour voir courir les points");
                shell.Binder.ExpandForProbe(book.Id);
                await Settle();

                // ================================================== un écrit ordinaire : pas de menu
                shell.Binder.SelectItem(prologue.Id);
                for (var i = 0; i < 3; i++) await Settle();
                Check(!shell.HasTocPanelForProbe && !shell.RightStateForProbe.Contains("panneau=Toc"), "un écrit ordinaire : pas de menu « Table des matières » au rail");
                Check(!shell.Editor.ReadOnlyForProbe, "…et il se tape");

                // ================================================== on ouvre la table
                shell.Binder.SelectItem(toc.Id);
                for (var i = 0; i < 3; i++) await Settle();
                Check(shell.HasTocPanelForProbe, "la table ouverte : son menu est au rail");
                Check(shell.RightStateForProbe.Contains("panneau=Toc") && AppSettings.RightPanel == RightPanel.Toc, "colonne de droite ouverte : il prend sa place d'office (" + shell.RightStateForProbe + ")");
                Check(shell.TocPanelForProbe != null && shell.TocPanelForProbe.IsVisible && shell.TocPanelForProbe.Bounds.Width > 100, "son panneau est affiché");
                Check(shell.Editor.ReadOnlyForProbe, "la page se lit et se copie : elle ne se tape plus");
                var shown = ExtraPages.TocShown(toc.Document);
                Check(shown.Count == 5 && shown[0].Title == "Prologue (sonde)" && shown[0].Folio == 3 && shown[4].Folio == 11,
                    "cinq lignes, chacune à son folio (chaque écrit ouvre un recto : 3, 5, 7, 9, 11) — " + string.Join(", ", shown.Select(delegate(TocLine line) { return line.Folio.ToString(); }).ToArray()));
                var entryId = ExtraPages.TocStyleId(toc, ExtraPages.TocEntryRole);
                var first = toc.Document.Paragraphs.First(delegate(TextParagraph p) { return p.StyleId == entryId; });
                Check(first.ToPlainText() == "Prologue (sonde)\t3", "une ligne = le titre, une tabulation, la page — plus de points comptés à la main");
                Check(!shell.TocDriftForProbe.Any && !shell.TocBadgeShownForProbe, "fraîchement ouverte : à jour, pas de pastille sur l'onglet");
                var box = Tagged<Border>(shell.TocPanelForProbe, "toc-status-fresh");
                Check(box != null, "le panneau le dit en tête, en vert");

                // — La composition réelle : le numéro touche le bord droit, à toutes les lignes.
                var setup = toc.Page;
                var engine = new Print.CompositionEngine(Links.Strip(toc.Document), project.Styles.EffectiveFor(toc), setup, project, true, new AvaloniaFontEngine());
                engine.ComposeAll();
                var edges = new List<double>();
                var dotted = 0;
                foreach (var paragraph in engine.Current.Paragraphs)
                    foreach (var line in paragraph.Lines)
                    {
                        if (!line.Pieces.Exists(delegate(Print.ComposedPiece piece) { return piece.Leader != null; })) continue;
                        double right = 0;
                        foreach (var piece in line.Pieces)
                            if (!piece.IsSpace) right = Math.Max(right, piece.Origin.X + piece.VisualWidth());
                        edges.Add(right);
                        if (line.Pieces.Exists(delegate(Print.ComposedPiece piece) { return piece.SourceStart < 0 && piece.HasText && piece.Text.StartsWith(". "); })) dotted++;
                    }
                Check(edges.Count == 5 && edges.All(delegate(double edge) { return Math.Abs(edge - setup.ContentWidthPx) < 0.6; }),
                    "composée avec les vraies polices : les cinq numéros de page touchent le bord droit (" + string.Join(" / ", edges.Select(delegate(double edge) { return edge.ToString("0.#"); }).ToArray()) + " pour " + setup.ContentWidthPx.ToString("0.#") + ")");
                Check(dotted == 5, "…et chaque ligne porte ses points de conduite (" + dotted + ")");
                Shot(shell.Editor, "tdm-page.png");
                Shot(shell.TocPanelForProbe, "tdm-panneau.png");

                // ================================================== la mise à jour automatique
                one.Title = "Premier (sonde)";
                shell.WatchTocForProbe();
                await Settle();
                Check(ExtraPages.TocShown(toc.Document).Exists(delegate(TocLine line) { return line.Title == "Premier (sonde)"; }) && !shell.TocDriftForProbe.Any,
                    "un écrit renommé : la table se refait toute seule");
                var extra = text(partTwo, "Quatre (sonde)");
                shell.WatchTocForProbe();
                await Settle();
                shown = ExtraPages.TocShown(toc.Document);
                Check(shown.Count == 6 && shown[4].Title == "Quatre (sonde)" && shown[4].Folio == 11 && shown[5].Folio == 13, "un écrit de plus : sa ligne arrive, et l'épilogue passe de la page 11 à la 13");

                // ================================================== débrayée : elle dit ce qui a changé
                shell.SetTocForProbe(delegate(TocSettings settings) { settings.Auto = false; });
                await Settle();
                partTwo.Children.Remove(extra);
                one.Title = "Un (sonde)";
                shell.WatchTocForProbe();
                await Settle();
                Check(ExtraPages.TocShown(toc.Document).Count == 6 && shell.TocDriftForProbe.Any, "mise à jour automatique décochée : la page ne bouge pas");
                Check(shell.TocDriftForProbe.Changes.Count == 4, "…et le panneau liste ce qui a changé : une page décalée, un écrit parti, un renommé (" + string.Join(" | ", shell.TocDriftForProbe.Changes.ToArray()) + ")");
                Check(shell.TocBadgeShownForProbe, "la pastille d'alerte est sur l'onglet du rail : on le voit sans ouvrir le panneau");
                Check(Tagged<Border>(shell.TocPanelForProbe, "toc-status-stale") != null, "l'état passe en alerte, en tête du panneau");
                var changes = Tagged<StackPanel>(shell.TocPanelForProbe, "toc-changes");
                var update = Tagged<Button>(shell.TocPanelForProbe, "toc-update");
                Check(changes != null && changes.IsVisible && changes.Children.Count == 4 && update != null && update.IsVisible && update.IsEnabled, "les écarts sont écrits ligne à ligne, le bouton « Mettre à jour la table » est là");
                Shot(shell.TocPanelForProbe, "tdm-panneau-a-mettre-a-jour.png");
                if (update != null) update.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                shown = ExtraPages.TocShown(toc.Document);
                Check(shown.Count == 5 && shown[1].Title == "Un (sonde)" && !shell.TocDriftForProbe.Any && !shell.TocBadgeShownForProbe, "un clic : la table est refaite, la pastille s'éteint");
                update = Tagged<Button>(shell.TocPanelForProbe, "toc-update");
                Check(update != null && update.IsVisible && !update.IsEnabled, "le bouton reste, grisé : rien à refaire");

                // ================================================== les réglages
                shell.SetTocForProbe(delegate(TocSettings settings) { settings.Leader = TocSettings.LeaderDashes; settings.ShowParts = true; settings.Title = "Sommaire"; settings.Size = 18; settings.Gap = 6; });
                for (var i = 0; i < 2; i++) await Settle();
                var style = project.Styles.Find(entryId);
                Check(style.TabLeader == "- " && style.FontSize == 18 && style.SpaceAfter == 6, "le signe, la taille et l'espace entre les lignes se règlent");
                var partId = ExtraPages.TocStyleId(toc, ExtraPages.TocPartRole);
                Check(toc.Document.Paragraphs.Count(delegate(TextParagraph p) { return p.StyleId == partId; }) == 2, "« Afficher les parties » : les deux dossiers du livre en intertitres");
                Check(toc.Document.Paragraphs.Exists(delegate(TextParagraph p) { return p.ToPlainText() == "SOMMAIRE"; }), "le titre de la page se choisit");
                Check(shell.DirtyForProbe, "un réglage marque le projet modifié");
                var combo = Tagged<ComboBox>(shell.TocPanelForProbe, "toc-leader");
                Check(combo != null && combo.ItemCount == TocSettings.Leaders.Length && combo.SelectedIndex == Array.IndexOf(TocSettings.Leaders, TocSettings.LeaderDashes), "le panneau montre le signe choisi, parmi " + TocSettings.Leaders.Length);
                Shot(shell.Editor, "tdm-page-parties-tirets.png");
                Shot(shell.TocPanelForProbe, "tdm-panneau-regle.png");

                // ================================================== la liste à cocher
                var boxes = shell.TocPanelForProbe.GetVisualDescendants().OfType<CheckBox>().Where(delegate(CheckBox each) { return (each.Tag as string ?? "").StartsWith("toc-item-"); }).ToList();
                Check(boxes.Count == 5 && boxes.All(delegate(CheckBox each) { return each.IsChecked == true; }), "la liste à cocher : les cinq écrits du livre, tous cochés — la table elle-même n'y est pas (" + boxes.Count + ")");
                var twoBox = boxes.FirstOrDefault(delegate(CheckBox each) { return (string)each.Tag == "toc-item-" + two.Id; });
                if (twoBox != null) twoBox.IsChecked = false;
                for (var i = 0; i < 2; i++) await Settle();
                Check(two.OffToc && !ExtraPages.TocShown(toc.Document).Exists(delegate(TocLine line) { return line.Title == "Deux (sonde)"; }), "un écrit décoché sort de la table aussitôt — même débrayée, c'est un geste sur elle");
                Check(Chaptering.Of(two).OffToc, "…c'est le réglage « Afficher dans la table des matières » de son chapitrage");
                Check(shell.UndoForProbe(), "le geste s'annule");
                for (var i = 0; i < 2; i++) await Settle();
                Check(!two.OffToc && ExtraPages.TocShown(toc.Document).Exists(delegate(TocLine line) { return line.Title == "Deux (sonde)"; }), "annulé : l'écrit revient dans la table");
                var none = Tagged<Button>(shell.TocPanelForProbe, "toc-none");
                if (none != null) none.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for (var i = 0; i < 2; i++) await Settle();
                Check(ExtraPages.TocShown(toc.Document).Count == 0 && one.OffToc && epilogue.OffToc, "« Tout décocher » : la table se vide");
                var all = Tagged<Button>(shell.TocPanelForProbe, "toc-all");
                if (all != null) all.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for (var i = 0; i < 2; i++) await Settle();
                Check(ExtraPages.TocShown(toc.Document).Count(delegate(TocLine line) { return !line.IsPart; }) == 5, "« Tout cocher » : elle se remplit");

                // ================================================== on quitte la table
                shell.Binder.SelectItem(prologue.Id);
                for (var i = 0; i < 3; i++) await Settle();
                Check(!shell.HasTocPanelForProbe && AppSettings.RightPanel == RightPanel.Inspector && shell.RightStateForProbe.Contains("panneau=Inspector"),
                    "la table quittée : son menu disparaît, l'onglet d'avant revient (" + shell.RightStateForProbe + ")");
                Check(!shell.Editor.ReadOnlyForProbe, "…et l'écrit ouvert se tape");
                // Rail verrouillé : rien ne s'ouvre tout seul.
                AppSettings.RailLocked = true;
                shell.Binder.SelectItem(toc.Id);
                for (var i = 0; i < 3; i++) await Settle();
                Check(shell.HasTocPanelForProbe && AppSettings.RightPanel == RightPanel.Inspector, "rail verrouillé : l'onglet est là, mais rien ne s'ouvre tout seul");
                AppSettings.RailLocked = false;

                // ================================================== la Pile : un écrit ENTRE deux dossiers
                Check(BinderView.DropAllowedForProbe(two, partOne, PileDrop.Zone.After) && BinderView.DropAllowedForProbe(two, partTwo, PileDrop.Zone.Before),
                    "un écrit rangé dans un dossier peut se déposer APRÈS ce dossier, ou AVANT le suivant");
                Check(!BinderView.DropAllowedForProbe(two, partOne, PileDrop.Zone.Inside), "le reposer dans son propre dossier ne fait toujours rien");
                Check(!BinderView.DropAllowedForProbe(partOne, one, PileDrop.Zone.Before) && !BinderView.DropAllowedForProbe(partOne, one, PileDrop.Zone.Inside), "un dossier ne se dépose pas dans lui-même");
                Check(!BinderView.DropAllowedForProbe(two, writings, PileDrop.Zone.Before), "une racine de la Pile n'a pas de voisins");
                shell.Binder.DropForProbe(two, partTwo, PileDrop.Zone.Before);
                await Settle();
                var at = book.Children.IndexOf(two);
                Check(two.Parent == book && at > 0 && book.Children[at - 1] == partOne && book.Children[at + 1] == partTwo && partOne.Children.Count == 1,
                    "déposé au bord haut du second dossier : l'écrit est ENTRE les deux, plus dans l'un d'eux");
                Check(!BinderView.DropAllowedForProbe(two, partTwo, PileDrop.Zone.Before), "il y est déjà : le même dépôt ne fait plus rien");
                Check(shell.UndoForProbe() && two.Parent == partOne && partOne.Children.Count == 2, "le déplacement s'annule");
                shell.Binder.DropForProbe(one, partTwo, PileDrop.Zone.After);
                await Settle();
                Check(one.Parent == book && book.Children.IndexOf(one) == book.Children.IndexOf(partTwo) + 1, "au bord bas d'un dossier : juste après lui");
                shell.Binder.DropForProbe(one, partOne, PileDrop.Zone.Inside);
                await Settle();
                Check(one.Parent == partOne, "au milieu d'un dossier : dedans, comme toujours");
            }
            finally
            {
                AppSettings.RailLocked = lockedBefore;
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                var first = project.Category(Project.KeyWritings).Children.FirstOrDefault(delegate(BinderItem each) { return each.Kind == ItemKind.Text; });
                if (first != null) shell.Binder.SelectItem(first.Id);
                await Settle();
                shell.SetRightPanelForProbe(panelBefore == RightPanel.Toc || panelBefore == RightPanel.Image ? RightPanel.Inspector : panelBefore);
            }
        }
    }
}
