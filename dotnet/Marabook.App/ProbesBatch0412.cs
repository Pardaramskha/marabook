using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>SONDE DU LOT DU 04/12/2026 (Rémi), les mini-features : « Trimmer » dans le ruban ; la recherche
    /// réordonnée (amplitude, puis ce qu'on cherche, puis le remplacement) et son élément désigné en
    /// autocomplète ; le Journal sans sprints ni réglage d'objectif ; la fenêtre « Objectif journalier » ;
    /// Publication › Tailles qui ne coupe plus son libellé. MARABOOK_PROBE_ONLY=lot0412 la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeBatch0412(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- lot du 04/12 : Trimmer, recherche réordonnée, Journal allégé, objectif journalier, Tailles (2.0.0)");
            DailyGoalDialog goal = null;
            List<TextParagraph> original = null;
            BinderItem restored = null;
            try
            {
                shell.HideVeilForProbe();
                var editor = shell.Editor;

                // ================================================== Trimmer
                var texts = project.AllItems().Where(delegate(BinderItem item) { return item.Kind == ItemKind.Text && item.RootCategory().CategoryKey == Project.KeyWritings && item.Document.Paragraphs.Count > 1; }).ToList();
                var text = texts.FirstOrDefault(delegate(BinderItem item) { return item.Document.Paragraphs.Count - Trimmer.CountEmpty(item.Document) > 1; });
                Check(text != null, "un écrit de plusieurs paragraphes pour l'essai");
                if (text != null)
                {
                    // L'écrit tel qu'il est, pour le rendre à la fin ; puis sans ses lignes vides, pour partir d'un compte net.
                    original = new List<TextParagraph>(text.Document.Paragraphs);
                    restored = text;
                    int dropped;
                    var clean = Trimmer.Kept(text.Document, out dropped);
                    text.Document.Paragraphs.Clear();
                    text.Document.Paragraphs.AddRange(clean);
                    var before = text.Document.Paragraphs.Count;
                    var words = text.Document.ToPlainText().Replace("\r", "").Replace("\n", "");
                    for (var i = before - 1; i >= 1; i--) text.Document.Paragraphs.Insert(i, new TextParagraph());
                    text.Document.Paragraphs.Add(new TextParagraph());
                    shell.Binder.SelectItem(text.Id, true);
                    for (var i = 0; i < 5; i++) await Settle();
                    var button = editor.GetLogicalDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "ribbon-trimmer".Equals(b.Tag); });
                    Check(button != null && button.GetLogicalDescendants().OfType<TextBlock>().Any(delegate(TextBlock block) { return block.Text == "Trimmer"; }), "ruban › Formatage : le bouton « Trimmer »");
                    Check(text.Document.Paragraphs.Count == before * 2, "l'écrit porte " + before + " lignes vides (comme après un import Word)");
                    editor.TrimmerQuietForProbe = true;
                    var removed = editor.RunTrimmer();
                    for (var i = 0; i < 3; i++) await Settle();
                    Check(removed == before && text.Document.Paragraphs.Count == before && Trimmer.CountEmpty(text.Document) == 0, "Trimmer : les " + removed + " lignes vides s'en vont d'un coup");
                    Check(text.Document.ToPlainText().Replace("\r", "").Replace("\n", "") == words, "…le texte, lui, n'a pas bougé d'une lettre");
                    Check(editor.RunTrimmer() == 0, "…une seconde passe n'a plus rien à retirer");
                    editor.TrimmerQuietForProbe = false;
                }

                // ================================================== la recherche
                var panel = shell.SearchPanelForProbe;
                var order = panel.GetLogicalDescendants().OfType<Control>().ToList();
                Func<string, int> at = delegate(string tag) { return order.FindIndex(delegate(Control control) { return tag.Equals(control.Tag); }); };
                var boxes = panel.GetLogicalDescendants().OfType<TextBox>().ToList();
                var target = panel.GetLogicalDescendants().OfType<ComboBox>().FirstOrDefault(delegate(ComboBox c) { return "search-target".Equals(c.Tag); });
                Check(boxes.Count >= 2 && at("search-target") >= 0 && at("search-target") < at("search-rule-query") && at("search-rule-query") < order.IndexOf(boxes[0])
                    && order.IndexOf(boxes[0]) < at("search-rule-replace") && at("search-rule-replace") < order.IndexOf(boxes[1]),
                    "la recherche : l'amplitude tout en haut, un filet, le champ de recherche, un filet, le remplacement");
                panel.Scope = SearchScope.Chosen;
                await Settle();
                Check(target != null && target.IsEditable && target.IsVisible && target.Items.Count > 0 && target.Items.OfType<string>().Count() == target.Items.Count, "l'élément désigné est un champ où l'on tape (autocomplète), rempli des livres et des écrits (" + (target == null ? 0 : target.Items.Count) + ")");
                var labels = target == null ? new List<string>() : target.Items.OfType<string>().Select(delegate(string label) { return label.Trim(); }).ToList();
                Check(labels.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == labels.Count, "…chaque ligne a un titre à elle : la frappe désigne sans ambiguïté");
                if (text != null)
                {
                    panel.ChosenItem = text;
                    Check(ReferenceEquals(panel.ChosenItem, text) && target != null && target.SelectedIndex >= 0 && (target.Text ?? "").Trim() == labels[target.SelectedIndex], "…désigner un écrit pose son titre dans le champ (« " + (target == null ? "" : target.Text) + " »)");
                }
                panel.Scope = SearchScope.Project;
                panel.SetProject(project); // l'élément désigné par la sonde ne reste pas pour les suivantes
                await Settle();

                // ================================================== le Journal
                var journal = shell.GetLogicalDescendants().OfType<JournalView>().FirstOrDefault() ?? shell.JournalViewForProbe;
                var said = journal == null ? new List<string>() : journal.GetLogicalDescendants().OfType<TextBlock>().Select(delegate(TextBlock block) { return block.Text ?? ""; }).ToList();
                Check(journal != null && !said.Contains("Mots journaliers à écrire") && !said.Contains("Sprints") && !said.Contains("Démarrer un sprint") && !journal.GetLogicalDescendants().OfType<SpinnerField>().Any(),
                    "le Journal n'a plus ni la section Sprints ni le réglage de l'objectif journalier");

                // ================================================== l'objectif journalier
                goal = DailyGoalDialog.BuildForProbe(shell, 750);
                goal.Show(shell);
                for (var i = 0; i < 2; i++) await Settle();
                var field = goal.GetVisualDescendants().OfType<SpinnerField>().FirstOrDefault();
                var buttons = goal.GetVisualDescendants().OfType<Button>().Select(delegate(Button b) { return (b.Content as string) ?? string.Join("", b.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock block) { return block.Text; })); }).ToList();
                Check(goal.Title == "Objectif journalier" && field != null && Math.Abs(field.Value - 750) < 0.01 && buttons.Contains("Enregistrer") && buttons.Contains("Annuler"),
                    "« Objectif journalier » : sa fenêtre, l'objectif du projet dans le champ, « Enregistrer » et « Annuler »");
                Shot(goal, "lot0412-objectif.png");
                goal.Close();
                goal = null;
                await Settle();

                // ================================================== le bandeau du Livre : une seule hauteur
                var anyBook = project.AllItems().FirstOrDefault(delegate(BinderItem item) { return item.Kind == ItemKind.Book; });
                var bookPage = shell.BookViewForProbe;
                var pageTabs = bookPage == null ? null : bookPage.TabsForProbe as TabControl;
                if (anyBook != null && pageTabs != null)
                {
                    shell.Binder.SelectItem(anyBook.Id, true);
                    for (var i = 0; i < 4; i++) await Settle();
                    var heights = new List<double>();
                    var tabWas = pageTabs.SelectedIndex;
                    for (var i = 0; i < pageTabs.ItemCount; i++)
                    {
                        pageTabs.SelectedIndex = i;
                        for (var k = 0; k < 2; k++) await Settle();
                        var banner = bookPage.BannerForProbe;
                        heights.Add(banner == null ? -1 : Math.Round(banner.Bounds.Height, 1));
                    }
                    pageTabs.SelectedIndex = tabWas;
                    await Settle();
                    Check(heights.Count >= 4 && heights.Distinct().Count() == 1 && heights[0] > 40, "Livre : le bandeau du titre garde la même hauteur d'un onglet à l'autre, boutons ou non (" + string.Join(" | ", heights.Select(delegate(double h) { return h.ToString("0.#"); }).ToArray()) + ")");
                }

                // ================================================== Statistiques › Tailles (venues de Publication le 29/12)
                var book = project.AllItems().FirstOrDefault(delegate(BinderItem item) { return item.Kind == ItemKind.Book; });
                var tab = shell.GetLogicalDescendants().OfType<BookStatsTab>().FirstOrDefault();
                if (book == null || tab == null) Console.WriteLine("  (pas de livre ou d'onglet Statistiques à portée : les Tailles ne sont pas jouées)");
                else
                {
                    tab.Load(book, project, null);
                    tab.Refresh();
                    await Settle();
                    var label = tab.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock block) { return "size-label".Equals(block.Tag) && (block.Text ?? "").StartsWith("Hors récit"); });
                    var grid = label == null ? null : label.Parent as Grid;
                    Check(label != null && grid != null && grid.ColumnDefinitions[0].Width.IsAuto && grid.ColumnDefinitions[0].MinWidth >= 260 && label.TextTrimming == Avalonia.Media.TextTrimming.None,
                        "Statistiques › Tailles : la colonne des libellés prend la largeur du plus long — « Hors récit (liminaires, pages de fin, annexes…) » n'est plus coupé");
                }
            }
            catch (Exception error)
            {
                Check(false, "la sonde du lot du 04/12 est allée au bout (" + error.GetType().Name + " : " + error.Message + ")");
            }
            finally
            {
                if (goal != null) goal.Close();
                if (restored != null && original != null)
                {
                    restored.Document.Paragraphs.Clear();
                    restored.Document.Paragraphs.AddRange(original);
                    shell.Binder.SelectItem(project.Category(Project.KeyHome).Id);
                }
                await Settle();
            }
        }
    }
}
