using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « refonte3112 » (31/12/2026, Rémi) : les onglets « Correction » et « Maquette prépresse »
    /// du Livre, « Ignorer » et son menu « ⋮ » dans la page Correction, des infobulles qui tiennent à l'écran.</summary>
    public static partial class Probes
    {
        private static async Task ProbeRefonte3112(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- refonte du 31/12 : onglets Correction et Maquette prépresse du Livre, « Ignorer » et « ⋮ », infobulles courtes");
            var editor = shell.Editor;
            var writings = project.Category(Project.KeyWritings);
            var appBefore = AppSettings.AppCorrection;
            var projectProfile = project.ProofProfile;
            var proofBefore = AppSettings.ProofEnabled;
            var bridgeBefore = editor.BookBridgeAllowed;
            var ignoredBefore = new List<string>(project.ProofIgnored);
            var notebookBefore = new List<NotebookEntry>(project.Notebook);
            var tabsBefore = AppSettings.TabsEnabled;
            BinderItem book = null, outside = null;
            var bookView = shell.BookViewForProbe;
            var page = bookView.Correction;
            try
            {
                project.ProofProfile = null;
                AppSettings.ProjectCorrection = null;
                AppSettings.AppCorrection = ProofProfile.SpellingOnly();
                AppSettings.ProofEnabled = true;
                editor.BookBridgeAllowed = false;
                book = new BinderItem { Kind = ItemKind.Book, Title = "Les Marées lentes (sonde)", Parent = writings, Book = new BookInfo() };
                writings.Children.Add(book);
                var one = SceneText("La digue (sonde)", "Le vent porta un bruyt sourd.", "Puis un autre bruyt, plus loin.");
                var two = SceneText("Le phare (sonde)", "Encore ce bruyt, et une lumièrre.");
                var draft = SceneText("Brouillon gardé (sonde)", "Un brouyon de chapitre.");
                foreach (var text in new[] { one, two, draft }) { text.Parent = book; book.Children.Add(text); }
                outside = SceneText("Hors du livre (sonde)", "Un ordinatuer ronronne.");
                outside.Parent = writings;
                writings.Children.Add(outside);
                shell.Binder.Rebuild();
                // ---- un écrit exclu des relevés de correction de son livre
                Func<BinderItem, MenuItem> excludeEntry = delegate(BinderItem item)
                {
                    var menu = shell.Binder.NodeMenuForProbe(item.Id);
                    return menu == null ? null : menu.Items.OfType<MenuItem>().FirstOrDefault(delegate(MenuItem m) { return "Exclure des relevés de correction".Equals(m.Header as string); });
                };
                var entryOff = excludeEntry(draft);
                Check(entryOff != null && entryOff.Icon == null && excludeEntry(outside) == null,
                    "clic droit sur un écrit d'un livre : « Exclure des relevés de correction », sans coche ; rien hors d'un livre");
                shell.Binder.SetProofExcluded(draft, true);
                await Settle();
                var entryOn = excludeEntry(draft);
                Check(ProofScope.IsExcluded(draft) && book.Book.ProofExcluded.Count == 1 && entryOn != null && entryOn.Icon != null, "…exclu, la ligne porte sa coche");
                // La sonde complète joue toutes les cibles dans la même application : une cible d'avant a pu
                // laisser le livre sur un autre onglet, et la page sur un autre livre. On repart de « Textes ».
                bookView.SelectedTab = 0;
                shell.Binder.SelectItem(book.Id, true);
                for (var i = 0; i < 3; i++) await Settle();

                // ---- les onglets du livre
                var tabs = bookView.TabsForProbe as TabControl;
                var labels = tabs.Items.OfType<TabItem>().Select(delegate(TabItem t) { return t.Tag as string; }).ToArray();
                Check(string.Join(" | ", labels).EndsWith("Statistiques | Correction | " + BookPrepressTab.Label + " | Publication"),
                    "les onglets du livre : " + string.Join(" | ", labels));
                Check(!bookView.PublicationForProbe.GetType().GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                    .Any(delegate(System.Reflection.MethodInfo m) { return m.Name == "RunPrintCheck"; }) && bookView.PrepressForProbe != null,
                    "le contrôle avant impression a quitté Publication pour « " + BookPrepressTab.Label + " »");

                // ---- l'onglet Correction : la page, bornée à ce livre
                Check(!page.RunningForProbe && (page.AlertsForProbe == null || !ReferenceEquals(page.ScopeForProbe, book)), "la correction du livre n'est pas lue tant que son onglet n'est pas montré");
                Check(bookView.SelectTabForTutorial("Correction"), "le livre a son onglet « Correction »");
                var done = await BookSettled(page, 25000);
                Check(done && page.LastTextsForProbe == 2, "l'onglet lit les écrits de CE livre (" + page.LastTextsForProbe + "), pas ceux du projet ni l'écrit exclu");
                Check(page.SubtitleForProbe.Contains("2 écrits") && page.SubtitleForProbe.Contains("1 exclu"), "…et le dit : « " + page.SubtitleForProbe + " »");
                var findings = page.FindingsForProbe.Concat(page.NamesForProbe.SelectMany(delegate(UnknownName n) { return n.Alerts; })).ToList();
                Check(findings.Any(delegate(BookAlert a) { return a.Text == "bruyt"; }) && !findings.Any(delegate(BookAlert a) { return a.Text == "ordinatuer" || a.Text == "brouyon"; }),
                    "…« bruyt » est relevé ; « ordinatuer » (hors du livre) et « brouyon » (exclu) ne le sont pas");
                Shot(bookView, "livre-correction.png");

                // ---- « Ignorer » et « ⋮ »
                foreach (var name in page.NamesForProbe.ToList()) page.ToFixForProbe(name); // les mots inconnus rangés aux Relevés
                page.ShowTab(CorrectionPage.TabFindings, false);
                page.OpenGroupsForProbe();
                await Settle();
                Shot(bookView, "livre-correction-releves.png");
                var bruyt = page.FindingsForProbe.Where(delegate(BookAlert a) { return a.Text == "bruyt"; }).ToList();
                Check(bruyt.Count == 3 && page.TaggedForProbe("book-ignore") == page.FindingsForProbe.Count && page.TaggedForProbe("book-ignore-more") == page.FindingsForProbe.Count,
                    "chaque passage des Relevés porte « Ignorer » et « ⋮ » (" + page.TaggedForProbe("book-ignore") + " pour " + page.FindingsForProbe.Count + " alertes)");
                if (bruyt.Count == 3)
                {
                    var choices = page.IgnoreChoices(bruyt[0]);
                    Check(string.Join(" | ", choices.Select(delegate(DismissChoice c) { return c.Long; }).ToArray()) == "Ignorer dans cet écrit | Ignorer dans tout le projet | Ajouter au dictionnaire du projet",
                        "le menu « ⋮ » d'un mot inconnu : " + string.Join(" | ", choices.Select(delegate(DismissChoice c) { return c.Long; }).ToArray()));
                    var first = bruyt.First(delegate(BookAlert a) { return a.ItemId == one.Id; });
                    Check(page.IgnoreHere(first) && one.ProofHere.Count == 1 && one.ProofIgnored.Count == 0
                        && page.FindingsForProbe.Count(delegate(BookAlert a) { return a.Text == "bruyt"; }) == 2,
                        "« Ignorer » : ce passage seulement, noté dans l'écrit ; les deux autres restent");
                    Check(page.Dismissed().Any(delegate(DismissedEntry e) { return e.Scope == DismissedEntry.ScopeHere && e.Label.Contains("bruyt"); }), "…et l'onglet « Écartés » le garde");
                    var second = page.FindingsForProbe.First(delegate(BookAlert a) { return a.Text == "bruyt" && a.ItemId == one.Id; });
                    Check(page.IgnoreInItem(second) && one.ProofIgnored.Contains("bruyt")
                        && page.FindingsForProbe.Count(delegate(BookAlert a) { return a.Text == "bruyt"; }) == 1,
                        "« ⋮ › Ignorer dans cet écrit » : le mot se tait dans cet écrit, pas dans l'autre");
                    var third = page.FindingsForProbe.First(delegate(BookAlert a) { return a.Text == "bruyt"; });
                    Check(page.IgnoreInProject(third) && project.ProofIgnored.Contains("bruyt") && !page.FindingsForProbe.Any(delegate(BookAlert a) { return a.Text == "bruyt"; }),
                        "« ⋮ › Ignorer dans tout le projet » : le mot se tait partout");
                    page.Analyze();
                    await BookSettled(page, 25000);
                    Check(!page.AlertsForProbe.Any(delegate(BookAlert a) { return a.Text == "bruyt"; }) && page.AlertsForProbe.Any(delegate(BookAlert a) { return a.Text == "lumièrre"; }),
                        "…et une nouvelle lecture du livre ne le ramène pas");
                }

                // ---- les infobulles tiennent à l'écran
                var longest = "";
                foreach (var control in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(page).OfType<Control>()
                    .Concat(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(bookView.PrepressForProbe).OfType<Control>()))
                {
                    var tip = ToolTip.GetTip(control) as string;
                    if (tip == null) continue;
                    foreach (var line in tip.Split('\n')) if (line.Length > longest.Length) longest = line;
                }
                Check(longest.Length <= 100, "aucune infobulle de la Correction ni de la Maquette prépresse ne dépasse cent signes par ligne (la plus longue : " + longest.Length + ")");

                // ---- un passage s'ouvre en vue scindée ; à l'étroit, dans un nouvel onglet
                var lum = page.FindingsForProbe.FirstOrDefault(delegate(BookAlert a) { return a.Text == "lumièrre"; });
                if (lum != null)
                {
                    AppSettings.TabsEnabled = true;
                    shell.ApplyTabsSettingsForProbe();
                    await Settle();
                    var widthBefore = shell.Width;
                    shell.Width = 1900; // un écran de 1920 : la zone centrale passe le seuil
                    for (var i = 0; i < 3; i++) await Settle();
                    page.OpenGroupsForProbe();
                    page.OpenAlert(two, lum);
                    await ProbeUntil(delegate { return shell.SplitOpen && shell.SplitForProbe.TextForProbe.SelectedPlainText() == "lumièrre"; }, 4000);
                    Check(shell.SplitOpen && shell.SplitItem == two && shell.CurrentForProbe == book && page.IsEffectivelyVisible
                        && shell.SplitForProbe.TextForProbe.SelectedPlainText() == "lumièrre",
                        "fenêtre de 1 900 px : le passage s'ouvre en vue scindée, sélectionné, la page Correction reste à gauche");
                    Shot(shell, "correction-vue-scindee.png");
                    shell.CloseSplit();
                    await Settle();
                    shell.Width = widthBefore;
                    for (var i = 0; i < 3; i++) await Settle();
                    var tabCount = shell.TabsForProbe.Count;
                    page.OpenAlert(two, lum);
                    await ProbeUntil(delegate { return shell.CurrentForProbe == two; }, 4000);
                    Check(!shell.SplitOpen && shell.CurrentForProbe == two && shell.TabsForProbe.Count == tabCount + 1,
                        "fenêtre de " + (int)widthBefore + " px, trop étroite : le passage s'ouvre dans un nouvel onglet (" + tabCount + " → " + shell.TabsForProbe.Count + ")");
                    shell.CloseActiveTabForProbe();
                    await Settle();
                    shell.CorrectionSplitForced = null;
                }

                // ---- l'écrit exclu revient
                shell.Binder.SetProofExcluded(draft, false);
                await Settle();
                page.Analyze();
                await BookSettled(page, 25000);
                Check(page.LastTextsForProbe == 3 && page.AlertsForProbe.Any(delegate(BookAlert a) { return a.Text == "brouyon"; }), "l'écrit remis dans les relevés est relu avec le livre");

                // ---- les réglages : ceux de la page des Outils
                page.ShowTab(CorrectionPage.TabSettings);
                for (var i = 0; i < 3; i++) await Settle();
                Check(shell.CorrectionPageForProbe.IsVisible && shell.CorrectionPageForProbe.TabForProbe == CorrectionPage.TabSettings,
                    "« Réglages de correction », depuis le livre, ouvre la page Correction des Outils sur ses réglages");
            }
            finally
            {
                page.CancelForProbe();
                shell.CorrectionSplitForced = null;
                if (shell.SplitOpen) shell.CloseSplit();
                AppSettings.TabsEnabled = tabsBefore;
                shell.ApplyTabsSettingsForProbe();
                shell.CorrectionPageForProbe.CancelForProbe();
                editor.BookBridgeAllowed = bridgeBefore;
                AppSettings.AppCorrection = appBefore;
                project.ProofProfile = projectProfile;
                AppSettings.ProjectCorrection = projectProfile;
                AppSettings.ProofEnabled = proofBefore;
                project.ProofIgnored.Clear();
                project.ProofIgnored.AddRange(ignoredBefore);
                project.Notebook.Clear();
                project.Notebook.AddRange(notebookBefore);
                if (book != null) writings.Children.Remove(book);
                if (outside != null) writings.Children.Remove(outside);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(writings.Id, true);
                await Settle();
            }
        }
    }
}
