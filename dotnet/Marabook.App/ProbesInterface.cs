using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>SONDE DE L'INTERFACE ALLÉGÉE (2.0.0, 26/12/2026) : l'Univers qui se
    /// déverrouille à cinq personnages, la Pile qui se souvient de ses sections, le
    /// ruban rangé, les retours et les alertes accordés. Les critères se jouent par
    /// de vrais clics (ProbeInput) là où un bouton existe.
    /// MARABOOK_PROBE_ONLY=interface la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeInterface(MainWindow shell)
        {
            shell.HideVeilForProbe();
            await Settle();
            // Les essais ouvrent des projets neufs : celui de la sonde revient à la fin, pour les sondes qui suivent.
            var before = shell.Project;
            var back = Path.Combine(Path.GetTempPath(), "marabook-sonde-interface-retour-" + Guid.NewGuid().ToString("N"));
            try
            {
                await ProbeUniverseLock(shell);
                await ProbePileSections(shell);
                await ProbeRibbonLot3(shell);
                await ProbeRibbonLot4(shell);
                await ProbeBackButtons(shell);
                await ProbeAlerts(shell);
                await ProbeProfileTips(shell);
                await ProbeMacMenu(shell);
                await ProbeHelpLot9(shell);
            }
            finally
            {
                if (before != null && !ReferenceEquals(shell.Project, before))
                {
                    Directory.CreateDirectory(back);
                    await shell.CreateProjectAt(before, Path.Combine(back, "Sonde" + PlotFile.Extension));
                    for (var i = 0; i < 3; i++) await Settle();
                    ProbeDeleteAtExit(back); // pas tout de suite : le projet rendu y vit, et le garde-fou du disque le dirait disparu
                }
            }
        }

        // ================================================================ lot 5 : un seul bouton « Retour »

        private static List<Button> ProbeBacks(Visual root)
        {
            var list = new List<Button>();
            foreach (var visual in root.GetVisualDescendants())
            {
                var button = visual as Button;
                if (button == null || !button.IsEffectivelyVisible) continue;
                if (Equals(button.Tag, Buttons.BackTag) || Equals(button.Tag, "atelier-back")) list.Add(button);
            }
            return list;
        }

        /// <summary>Ouvre une page et contrôle son bouton de retour : un seul, le modèle commun, à gauche, le nom
        /// de l'endroit ; puis le clique.</summary>
        private static async Task ProbeBack(MainWindow shell, string what, string place, Func<bool> arrived, string shot)
        {
            for (var i = 0; i < 4; i++) await Settle();
            var backs = ProbeBacks(shell);
            if (backs.Count != 1) { Check(false, what + " : un seul bouton de retour (" + backs.Count + ")"); return; }
            var back = backs[0];
            var name = Buttons.BackPlace(back);
            var tip = ToolTip.GetTip(back) as string;
            var row = back.Content as StackPanel;
            var arrow = row != null && row.Children.Count == 2 && !(row.Children[0] is TextBlock);
            var label = row == null || row.Children.Count < 2 ? null : row.Children[1] as TextBlock;
            Check(name == place && arrow, what + " : la flèche et le nom de l'endroit où l'on revient (« ← " + name + " »)");
            Check(Math.Abs(back.Bounds.Height - Buttons.Bar) < 0.6 && back.Margin == new Thickness(0, 0, 12, 0) && back.Padding == new Thickness(8, 0, 10, 0)
                && label != null && label.MaxWidth == Buttons.BackNameMax && label.TextTrimming == Avalonia.Media.TextTrimming.CharacterEllipsis,
                what + " : même hauteur (" + back.Bounds.Height.ToString("0") + " px), mêmes marges, nom abrégé au-delà de " + Buttons.BackNameMax + " px");
            Check(tip != null && tip.StartsWith("Revenir ") && Avalonia.Automation.AutomationProperties.GetName(back) == "Retour : " + place, what + " : infobulle « " + tip + " », nom pour les lecteurs d'écran");
            // à gauche du bandeau : rien d'autre (bouton, titre) avant lui sur sa ligne
            var origin = back.TranslatePoint(new Point(0, 0), shell);
            var before = 0;
            var parent = back.GetVisualParent() as Panel;
            if (parent != null && origin.HasValue)
                foreach (var sibling in parent.Children)
                {
                    if (ReferenceEquals(sibling, back) || !sibling.IsEffectivelyVisible || sibling.Bounds.Width < 1) continue;
                    var at = sibling.TranslatePoint(new Point(0, 0), shell);
                    if (at.HasValue && at.Value.X < origin.Value.X - 0.5 && Math.Abs(at.Value.Y - origin.Value.Y) < back.Bounds.Height) before++;
                }
            Check(before == 0, what + " : le bouton est le premier à gauche de son bandeau");
            if (shot != null) Shot(shell, shot);
            Check(ProbeInput.Click(back), what + " : le bouton se clique");
            for (var i = 0; i < 4; i++) await Settle();
            Check(arrived(), what + " : on revient à « " + place + " »");
        }

        private static async Task ProbeBackButtons(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 5 : un seul bouton « Retour »");
            var project = shell.Project;
            var profileBefore = AppSettings.Profile;
            var made = new List<BinderItem>();
            try
            {
                AppSettings.Profile = null; // tout est ouvert
                Profiles.Notify();
                shell.Binder.Rebuild();
                await Settle();
                // — une fiche : le nom de sa catégorie
                var character = ProbeCharacterCategory(project);
                var sheets = project.Category(Project.KeySheets);
                shell.Binder.SelectItem(sheets.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                var sheet = shell.SheetLibraryForProbe.CreateSheetIn(character, "Ysolde de la sonde du retour");
                made.Add(sheet);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(sheet.Id, true);
                var home = sheet.Parent;
                await ProbeBack(shell, "fiche", home.Title, delegate { return ReferenceEquals(shell.CurrentForProbe, home); }, "interface-retour-fiche");
                // — le tableau d'une catégorie de fiches : le nom de ce qu'il y a au-dessus
                var above = home.Parent ?? sheets;
                // — un nom très long s'abrège, l'infobulle le donne en entier
                var longName = "Les très honorables personnages secondaires de la troisième partie du cycle";
                var folder = new BinderItem { Kind = ItemKind.Folder, Title = longName, Parent = home };
                home.Children.Add(folder);
                made.Add(folder);
                var deep = new BinderItem { Kind = ItemKind.Sheet, Title = "Fiche au fond", Parent = folder, TemplateId = sheet.TemplateId };
                folder.Children.Add(deep);
                shell.Binder.Rebuild();
                // — le tableau d'un dossier de fiches : le nom de ce qu'il y a au-dessus
                shell.Binder.SelectItem(folder.Id, true);
                await ProbeBack(shell, "dossier de fiches", home.Title, delegate { return ReferenceEquals(shell.CurrentForProbe, home); }, "interface-retour-dossier");
                shell.Binder.SelectItem(deep.Id, true);
                for (var i = 0; i < 4; i++) await Settle();
                var longBacks = ProbeBacks(shell);
                var longLabel = longBacks.Count == 1 ? ((StackPanel)longBacks[0].Content).Children[1] as TextBlock : null;
                Check(longLabel != null && longLabel.Text == longName && longLabel.Bounds.Width <= Buttons.BackNameMax + 0.5 && longLabel.TextLayout != null && longLabel.TextLayout.TextLines.Any(delegate(Avalonia.Media.TextFormatting.TextLine l) { return l.HasCollapsed; })
                    && (ToolTip.GetTip(longBacks[0]) as string) == "Revenir à « " + longName + " »",
                    "un nom trop long s'abrège avec « … » (" + (longLabel == null ? "-" : longLabel.Bounds.Width.ToString("0")) + " px) ; l'infobulle donne le nom entier");
                Shot(shell, "interface-retour-nom-long");
                // — dans une fenêtre étroite, le titre de la fiche s'abrège : il ne passe plus sur les boutons de droite
                var widthBefore = shell.Width;
                var titleBefore = sheet.Title;
                sheet.Title = "Ysolde de la sonde du retour, dite la Très Longue";
                shell.Width = 1000;
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(sheet.Id, true);
                for (var i = 0; i < 5; i++) await Settle();
                Check(shell.Sheet.BannerCompactForProbe, "à 1000 px, Pile et rail ouverts, « Mode wiki » et « Généalogie » passent en icônes");
                Check(shell.Sheet.TitleWidthForProbe > 100 && shell.Sheet.TitleOverToolsForProbe <= 0.5, "…et le titre de la fiche garde sa place : il s'abrège avant les boutons du bandeau (large de " + shell.Sheet.TitleWidthForProbe.ToString("0") + " px, dépassement : " + shell.Sheet.TitleOverToolsForProbe.ToString("0") + " px)");
                Shot(shell, "interface-retour-fenetre-etroite");
                sheet.Title = titleBefore;
                shell.Width = widthBefore;
                shell.Binder.Rebuild();
                for (var i = 0; i < 3; i++) await Settle();
                // — frise, plan, carte : le nom de leur page (le projet neuf de la sonde reçoit le décor de l'aide)
                MainWindow.SeedHelpStageForProbe(project);
                var plans = project.Category(Project.KeyPlans);
                var plan = new BinderItem { Title = "Plan de la sonde du retour", Kind = ItemKind.Plan, Parent = plans, Plan = new PlanInfo() };
                plans.Children.Add(plan);
                made.Add(plan);
                shell.Binder.Rebuild();
                await Settle();
                var kinds = new[] { ItemKind.Timeline, ItemKind.Plan, ItemKind.Map };
                var roots = new[] { Project.KeyTimelines, Project.KeyPlans, Project.KeyMaps };
                var places = new[] { "Chronologie", "Plans", "Cartes" };
                for (var k = 0; k < kinds.Length; k++)
                {
                    var root = project.Category(roots[k]);
                    var kind = kinds[k];
                    var item = project.AllItems().FirstOrDefault(delegate(BinderItem i) { return i.Kind == kind && i.RootCategory() != null && i.RootCategory().CategoryKey != Project.KeyTrash; });
                    if (item == null) { Check(false, places[k] + " : le projet de la sonde n'a pas d'élément de ce genre"); continue; }
                    shell.Binder.SelectItem(item.Id, true);
                    await ProbeBack(shell, places[k].ToLowerInvariant(), places[k], delegate { return ReferenceEquals(shell.CurrentForProbe, root); }, "interface-retour-" + places[k].ToLowerInvariant());
                }
                // — l'Atelier : un outil ramène à l'Atelier
                shell.ShowAtelier();
                // Une cible jouée avant celle-ci peut avoir laissé l'Atelier sur un outil : on part de son accueil.
                shell.AtelierForProbe.ShowForProbe(AtelierView.ToolHome);
                for (var i = 0; i < 3; i++) await Settle();
                var atelierBacks = ProbeBacks(shell);
                Check(atelierBacks.Count == 0, "l'accueil de l'Atelier n'a pas de bouton de retour" + (atelierBacks.Count == 0 ? "" : " (trouvé dans : "
                    + string.Join(" › ", atelierBacks[0].GetVisualAncestors().Take(6).Select(delegate(Visual v) { return v.GetType().Name; })) + ")"));
                shell.AtelierForProbe.ShowForProbe(AtelierView.ToolConjugator);
                var box = AtelierView.ParentOf(AtelierView.ToolConjugator);
                await ProbeBack(shell, "outil de l'Atelier", AtelierView.ScreenByKey(box).Title, delegate { return shell.AtelierForProbe.ToolForProbe == box; }, "interface-retour-atelier");
                await ProbeBack(shell, "boîte de l'Atelier", "Atelier", delegate { return shell.AtelierForProbe.ToolForProbe == AtelierView.ToolHome; }, null);
            }
            finally
            {
                foreach (var item in made) if (item.Parent != null) item.Parent.Children.Remove(item);
                AppSettings.Profile = profileBefore;
                Profiles.Notify();
                shell.Binder.Rebuild();
                var homeRoot = project.Category(Project.KeyHome);
                if (homeRoot != null) shell.Binder.SelectItem(homeRoot.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
            }
        }

        // ================================================================ lot 6 : une seule icône d'alerte

        private static async Task ProbeAlerts(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 6 : une seule icône d'alerte");
            // — la fabrique : trois gravités
            var check = Alerts.Make(12, AlertLevel.Check, "Une raison.");
            var blocking = Alerts.Make(12, AlertLevel.Blocking);
            var info = Alerts.Make(12, AlertLevel.Info);
            Check(Alerts.IconOf(AlertLevel.Check) == "warning-fill" && Alerts.IconOf(AlertLevel.Blocking) == "warning-fill" && Alerts.IconOf(AlertLevel.Info) == "info-bold"
                && ReferenceEquals(Alerts.BrushOf(AlertLevel.Check), Chrome.Warn) && ReferenceEquals(Alerts.BrushOf(AlertLevel.Blocking), Chrome.Danger) && ReferenceEquals(Alerts.BrushOf(AlertLevel.Info), Chrome.Accent),
                "la règle : à vérifier = triangle + Chrome.Warn ; bloquant = triangle + Chrome.Danger ; information = « i » + Chrome.Accent");
            Check(Equals(check.Tag, Alerts.Tag) && (ToolTip.GetTip(check) as string) == "Une raison." && ToolTip.GetTip(blocking) == null && info != null,
                "une raison : l'infobulle la dit telle quelle ; sans raison, pas d'infobulle");
            Check(Alerts.Reasons(new[] { "Première.", " ", "Seconde." }) == "• Première.\n• Seconde.", "plusieurs raisons : une par ligne, à puce");

            var project = shell.Project;
            var binder = shell.Binder;
            var book = project.AllItems().FirstOrDefault(delegate(BinderItem i) { return i.Kind == ItemKind.Book && i.Book != null && i.RootCategory() != null && i.RootCategory().CategoryKey != Project.KeyTrash; });
            var chapter = book == null ? null : project.AllItems().FirstOrDefault(delegate(BinderItem i) { return i.Kind == ItemKind.Text && ReferenceEquals(i.EnclosingBook(), book) && ReferenceEquals(i.Parent, book) && !i.IsInsideOutOfBook(); });
            var madeBook = false;
            if (book == null || chapter == null)
            {
                var writings = project.Category(Project.KeyWritings);
                book = new BinderItem { Kind = ItemKind.Book, Title = "Livre de la sonde des alertes", Book = new BookInfo(), Parent = writings };
                writings.Children.Add(book);
                chapter = SceneText("Chapitre de la sonde des alertes", "Un paragraphe de livre.");
                chapter.Parent = book;
                book.Children.Add(chapter);
                madeBook = true;
            }
            var profileBefore = AppSettings.Profile;
            var totalBefore = binder.BookPageTotal;
            var oddBefore = binder.ChapterOddEnd;
            var corkOddBefore = shell.BookViewForProbe.ChapterOddEnd;
            var pageBefore = chapter.Page;
            var flowBefore = book.Book.FlowWarnings;
            try
            {
                AppSettings.Profile = null;
                Profiles.Notify();
                // Les deux raisons d'un livre à la fois : un document qui s'écarte du gabarit, et un total de pages
                // impair (le compte des pages est remplacé par un nombre fixe : c'est l'affichage qu'on essaie).
                var stray = (chapter.Page ?? project.Page).Clone();
                stray.MarginTopMm += 7;
                chapter.Page = stray;
                book.Book.FlowWarnings = true;
                binder.BookPageTotal = delegate(BinderItem b) { return ReferenceEquals(b, book) ? 201 : 0; };
                binder.ChapterOddEnd = delegate(BinderItem i) { return ReferenceEquals(i, chapter) ? 7 : 0; };
                shell.BookViewForProbe.ChapterOddEnd = binder.ChapterOddEnd;
                binder.Rebuild();
                binder.SelectItem(book.Id, true);
                for (var i = 0; i < 5; i++) await Settle();
                string tip;
                var count = binder.AlertCountForProbe(book.Id, out tip);
                Check(count == 1 && tip != null && tip.StartsWith("• ") && tip.Contains("gabarit") && tip.Contains("impaire") && tip.Split('\n').Length == 2,
                    "Pile : un livre aux deux raisons porte UN SEUL triangle, dont l'infobulle liste les deux (" + count + ")");
                Check(binder.HasFlowDotForProbe(book.Id) && binder.HasFlowDotForProbe(chapter.Id), "…et la sonde d'enchaînement des pages le reconnaît toujours, sur le livre comme sur le chapitre");
                var row = binder.HeaderForProbe(book.Id);
                var rowTitle = row == null ? null : row.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return t.Text == book.Title; });
                var rowAlert = row == null ? null : row.GetVisualDescendants().OfType<Control>().FirstOrDefault(delegate(Control c) { return Equals(c.Tag, "flow-odd") || Equals(c.Tag, Alerts.Tag); });
                var titleAt = rowTitle == null ? null : rowTitle.TranslatePoint(new Point(rowTitle.Bounds.Width, 0), shell);
                var alertAt = rowAlert == null ? null : rowAlert.TranslatePoint(new Point(0, 0), shell);
                Check(titleAt.HasValue && alertAt.HasValue && alertAt.Value.X >= titleAt.Value.X - 0.5, "…le triangle est APRÈS le titre");
                Check(row != null && !row.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Any(delegate(Avalonia.Controls.Shapes.Ellipse e) { return e.Width == 7 && ToolTip.GetTip(e) != null; }), "…et le rond orange a disparu");
                Shot(shell, "interface-alerte-pile");
                // le tableau du livre : la tuile du chapitre
                var tile = shell.BookViewForProbe.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return t.Text == chapter.Title && t.IsEffectivelyVisible; });
                var bar = tile == null ? null : tile.GetVisualParent() as Panel;
                var alerts = bar == null ? new List<Control>() : bar.Children.OfType<Control>().Where(delegate(Control c) { return Equals(c.Tag, "flow-odd") || Equals(c.Tag, Alerts.Tag); }).ToList();
                var tileTip = alerts.Count == 0 ? null : ToolTip.GetTip(alerts[0]) as string;
                Check(alerts.Count == 1 && tileTip != null && tileTip.Split('\n').Length == 2 && tileTip.Contains("mise en page du livre") && tileTip.Contains("impaire"),
                    "tableau : la tuile du chapitre aux deux raisons porte UN SEUL triangle, dont l'infobulle liste les deux (" + alerts.Count + ")");
                Check(bar != null && alerts.Count == 1 && bar.Children.IndexOf(alerts[0]) > bar.Children.IndexOf(tile), "…après le titre, qui n'est plus coupé par deux icônes");
                Shot(shell.BookViewForProbe, "interface-alerte-tuile");
            }
            finally
            {
                chapter.Page = pageBefore;
                book.Book.FlowWarnings = flowBefore;
                if (madeBook && book.Parent != null) book.Parent.Children.Remove(book);
                binder.BookPageTotal = totalBefore;
                binder.ChapterOddEnd = oddBefore;
                shell.BookViewForProbe.ChapterOddEnd = corkOddBefore;
                AppSettings.Profile = profileBefore;
                Profiles.Notify();
                binder.Rebuild();
                var homeRoot = project.Category(Project.KeyHome);
                if (homeRoot != null) binder.SelectItem(homeRoot.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
            }
            // — le bouton « Veuves/Orphelines » n'alerte de rien : plus de triangle
            var widows = FindButton(shell, "Veuves/Orphelines");
            Check(shell.Editor.WidowsIconForProbe == "paragraph-bold", "le bouton « Veuves/Orphelines » du ruban porte le « ¶ » de ses marqueurs, plus le triangle" + (widows == null ? "" : ""));
            // — les avis et les dialogues
            var notice = NoticeToast.Build(AlertLevel.Blocking, "Titre", "Corps", "Oui", null, "Non", null);
            var glyph = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(notice).OfType<Control>().FirstOrDefault(delegate(Control c) { return Equals(c.Tag, Alerts.Tag); });
            var path = glyph as Avalonia.Controls.Shapes.Path;
            Check(glyph != null && (path == null || ReferenceEquals(path.Fill, Chrome.Danger)), "un avis bloquant porte le triangle dans la couleur de danger");
            var band = AstrolabeUi.Notice("Texte", false);
            Check(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(band).OfType<Control>().Count(delegate(Control c) { return Equals(c.Tag, Alerts.Tag); }) == 1, "le bandeau de l'Astrolabe passe par la même fabrique");
        }

        // ================================================================ lot 7 : les infobulles des profils

        private static async Task ProbeProfileTips(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 7 : les infobulles des profils");
            var chooser = new ProfileChooser(true);
            var window = new Window { Width = 900, Height = 640, Content = chooser };
            window.Show();
            for (var i = 0; i < 3; i++) await Settle();
            try
            {
                var bare = 0;
                var helped = 0;
                foreach (var profile in Profiles.All)
                {
                    var frame = chooser.FrameForProbe(profile.Key);
                    if (frame == null) continue;
                    if (ToolTip.GetTip(frame) == null) bare++;
                    if (Avalonia.Automation.AutomationProperties.GetHelpText(frame) == profile.Help && !string.IsNullOrEmpty(profile.Help)) helped++;
                }
                Check(bare == Profiles.All.Length && helped == bare && bare >= 4, "les " + bare + " tuiles de profil n'ont plus d'infobulle ; leur texte reste pour les lecteurs d'écran (" + helped + ")");
                var tips = window.GetVisualDescendants().OfType<Control>().Count(delegate(Control c) { return c.IsEffectivelyVisible && ToolTip.GetTip(c) != null; });
                Check(tips >= 1, "les autres infobulles du sélecteur restent (" + tips + ", dont celle du nom d'auteur·ice)");
                Shot(window, "interface-profils");
            }
            finally { window.Close(); await Settle(); }
        }

        // ================================================================ les neuf skins, clair et sombre ; le zoom

        /// <summary>MARABOOK_PROBE_ONLY=interface-skins : le ruban étroit, l'écran verrouillé, un bandeau avec retour et
        /// une tuile en alerte, sous les neuf skins, en clair et en sombre ; puis le ruban à 1280 px au zoom maximal.</summary>
        private static async Task ProbeInterfaceSkins(MainWindow shell)
        {
            shell.HideVeilForProbe();
            await Settle();
            Console.WriteLine("-- interface : les neuf skins en clair et en sombre, le zoom maximal");
            var project = shell.Project;
            var editor = shell.Editor;
            var binder = shell.Binder;
            string skinBefore = AppSettings.Skin, accentBefore = AppSettings.AccentColor, profileBefore = AppSettings.Profile;
            var darkBefore = AppSettings.DarkTheme;
            var zoomBefore = AppSettings.UiZoom;
            double width = shell.Width, height = shell.Height;
            var totalBefore = binder.BookPageTotal;
            var oddBefore = binder.ChapterOddEnd;
            var bookOddBefore = shell.BookViewForProbe.ChapterOddEnd;
            var writings = project.Category(Project.KeyWritings);
            var lines = new List<string>();
            for (var i = 0; i < 12; i++) lines.Add("Paragraphe " + (i + 1) + " — la pluie tombait sur les toits de Mànis, et personne ne songeait à compter les corneilles.");
            var text = SceneText("Écrit de la sonde des skins", lines.ToArray());
            text.Parent = writings;
            writings.Children.Add(text);
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre de la sonde des skins", Book = new BookInfo(), Parent = writings };
            writings.Children.Add(book);
            var chapter = SceneText("Chapitre en alerte", "Un paragraphe de livre.");
            chapter.Parent = book;
            book.Children.Add(chapter);
            var stray = project.Page.Clone();
            stray.MarginTopMm += 7;
            chapter.Page = stray;
            BinderItem sheet = null;
            try
            {
                AppSettings.Profile = null;
                Profiles.Notify();
                binder.BookPageTotal = delegate(BinderItem b) { return ReferenceEquals(b, book) ? 201 : 0; };
                binder.ChapterOddEnd = delegate(BinderItem i) { return ReferenceEquals(i, chapter) ? 7 : 0; };
                shell.BookViewForProbe.ChapterOddEnd = binder.ChapterOddEnd;
                var sheets = project.Category(Project.KeySheets);
                binder.SelectItem(sheets.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                sheet = shell.SheetLibraryForProbe.CreateSheetIn(ProbeCharacterCategory(project), "Ysolde des skins");
                binder.Rebuild();
                await Settle();
                var astrolabe = project.Category(Project.KeyAstrolabe);
                var failures = new List<string>();
                var done = 0;
                foreach (var id in Skins.Ids)
                    foreach (var dark in new[] { false, true })
                    {
                        var label = id + (dark ? "-sombre" : "-clair");
                        AppSettings.Skin = id;
                        AppSettings.AccentColor = null;
                        AppSettings.DarkTheme = dark;
                        shell.ApplyAppearanceForProbe();
                        for (var i = 0; i < 4; i++) await Settle();
                        // — le ruban, à trois largeurs : deux étages, et tout reste sous la main
                        binder.SelectItem(text.Id, true);
                        for (var i = 0; i < 3; i++) await Settle();
                        foreach (var w in new[] { 1280, 1000, 800 })
                        {
                            shell.Width = w;
                            shell.Height = 700;
                            for (var i = 0; i < 5; i++) await Settle();
                            foreach (var head in new[] { "Texte", "Mise en page" })
                            {
                                if (!await ProbeOpenRibbonTab(shell, head)) { failures.Add(label + " " + w + " : onglet " + head + " inatteignable"); continue; }
                                var panel = editor.ActiveRibbonPanelForProbe;
                                var bar = editor.RibbonBarForTutorial;
                                var strip = editor.RibbonStripForProbe;
                                if (bar.Bounds.Height > strip.Bounds.Height + panel.LineHeight + 16) failures.Add(label + " " + w + " " + head + " : ruban de " + bar.Bounds.Height.ToString("0") + " px");
                                foreach (var command in ProbeRibbonCommands(panel))
                                {
                                    if (panel.InOverflow(command) || ProbeAtHand(command)) continue;
                                    for (var i = 0; i < 3; i++) await Settle();
                                    if (!panel.InOverflow(command) && !ProbeAtHand(command)) failures.Add(label + " " + w + " " + head + " : " + ProbeCommandName(command));
                                }
                                if (w == 800 && head == "Texte") Shot(bar, "skins-ruban-" + label);
                            }
                            await ProbeOpenRibbonTab(shell, "Texte");
                        }
                        shell.Width = 1000;
                        for (var i = 0; i < 4; i++) await Settle();
                        // — l'écran verrouillé
                        UniverseLock.Staged = UniverseLock.State.Locked;
                        binder.Rebuild();
                        binder.SelectItem(astrolabe.Id, true);
                        for (var i = 0; i < 4; i++) await Settle();
                        var lockScreen = shell.GetVisualDescendants().OfType<LockScreen>().FirstOrDefault(delegate(LockScreen l) { return l.IsEffectivelyVisible; });
                        if (lockScreen == null || !binder.UniverseLockRowForProbe) failures.Add(label + " : pas d'écran verrouillé");
                        else Shot(shell, "skins-verrou-" + label);
                        UniverseLock.Staged = null;
                        binder.Rebuild();
                        // — un bandeau avec retour
                        binder.SelectItem(sheet.Id, true);
                        for (var i = 0; i < 4; i++) await Settle();
                        var backs = ProbeBacks(shell);
                        if (backs.Count != 1 || Math.Abs(backs[0].Bounds.Height - Buttons.Bar) > 0.6 || !ProbeAtHand(backs[0])) failures.Add(label + " : bouton de retour (" + backs.Count + ")");
                        else Shot(backs[0].GetVisualAncestors().OfType<Border>().FirstOrDefault(delegate(Border b) { return b.Bounds.Width > 400; }) ?? (Control)shell, "skins-retour-" + label);
                        // — une tuile en alerte
                        binder.SelectItem(book.Id, true);
                        for (var i = 0; i < 5; i++) await Settle();
                        var tile = shell.BookViewForProbe.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return t.Text == chapter.Title && t.IsEffectivelyVisible; });
                        var titleBar = tile == null ? null : tile.GetVisualParent() as Panel;
                        var alert = titleBar == null ? null : titleBar.Children.OfType<Control>().FirstOrDefault(delegate(Control c) { return Equals(c.Tag, "flow-odd") || Equals(c.Tag, Alerts.Tag); });
                        var path = alert as Avalonia.Controls.Shapes.Path;
                        if (alert == null || (path != null && !ReferenceEquals(path.Fill, Chrome.Warn))) failures.Add(label + " : triangle de la tuile");
                        else Shot(tile.GetVisualAncestors().OfType<Border>().FirstOrDefault(delegate(Border b) { return b.Bounds.Width > 150 && b.Bounds.Height > 80; }) ?? (Control)shell, "skins-tuile-" + label);
                        done++;
                    }
                Check(done == 18 && failures.Count == 0, "les neuf skins, en clair et en sombre (" + done + ") : ruban sur deux étages à 1280, 1000 et 800 px, écran verrouillé, bouton de retour et triangle de la tuile"
                    + (failures.Count == 0 ? "" : " — " + string.Join(" ; ", failures.Take(10).ToArray())));

                // ---------------------------------------------------------------- le zoom maximal, à 1280 px
                AppSettings.Skin = null;
                AppSettings.DarkTheme = false;
                AppSettings.UiZoom = AppSettings.UiZoomMax;
                shell.ApplyAppearanceForProbe();
                shell.Width = 1280;
                shell.Height = 720;
                binder.SelectItem(text.Id, true);
                for (var i = 0; i < 6; i++) await Settle();
                var zoomFailures = new List<string>();
                var tallest = 0.0;
                foreach (var head in editor.RibbonTabHeadersForProbe.Split('|'))
                {
                    if (!await ProbeOpenRibbonTab(shell, head)) { zoomFailures.Add("onglet " + head); continue; }
                    var panel = editor.ActiveRibbonPanelForProbe;
                    var bar = editor.RibbonBarForTutorial;
                    if (bar.Bounds.Height > tallest) tallest = bar.Bounds.Height;
                    if (bar.Bounds.Height > editor.RibbonStripForProbe.Bounds.Height + panel.LineHeight + 16) zoomFailures.Add(head + " : " + bar.Bounds.Height.ToString("0") + " px");
                    var later = new List<Control>();
                    foreach (var command in ProbeRibbonCommands(panel))
                    {
                        if (panel.InOverflow(command)) { later.Add(command); continue; }
                        if (ProbeAtHand(command)) continue;
                        for (var i = 0; i < 3; i++) await Settle();
                        if (panel.InOverflow(command)) later.Add(command); else if (!ProbeAtHand(command)) zoomFailures.Add(head + " › " + ProbeCommandName(command));
                    }
                    if (later.Count > 0)
                    {
                        if (!ProbeInput.Click(panel.MoreButton)) zoomFailures.Add(head + " › ⋮");
                        for (var i = 0; i < 3; i++) await Settle();
                        foreach (var command in later) if (!ProbeAtHand(command)) zoomFailures.Add(head + " › volet › " + ProbeCommandName(command));
                        if (head == "Texte") Shot(shell, "interface-zoom-200-volet");
                        panel.CloseDrawer();
                        for (var i = 0; i < 2; i++) await Settle();
                    }
                }
                await ProbeOpenRibbonTab(shell, "Texte");
                Shot(shell, "interface-zoom-200");
                Check(zoomFailures.Count == 0, "zoom de l'interface à " + (AppSettings.UiZoomMax * 100).ToString("0") + " %, fenêtre de 1280 px : le ruban reste sur deux étages (" + tallest.ToString("0") + " px avant mise à l'échelle) et chaque commande s'atteint, volet compris"
                    + (zoomFailures.Count == 0 ? "" : " — " + string.Join(" ; ", zoomFailures.Take(10).ToArray())));
            }
            finally
            {
                UniverseLock.Staged = null;
                AppSettings.UiZoom = zoomBefore;
                AppSettings.Skin = skinBefore;
                AppSettings.AccentColor = accentBefore;
                AppSettings.DarkTheme = darkBefore;
                AppSettings.Profile = profileBefore;
                shell.ApplyAppearanceForProbe();
                Profiles.Notify();
                shell.Width = width;
                shell.Height = height;
                binder.BookPageTotal = totalBefore;
                binder.ChapterOddEnd = oddBefore;
                shell.BookViewForProbe.ChapterOddEnd = bookOddBefore;
                writings.Children.Remove(text);
                writings.Children.Remove(book);
                if (sheet != null && sheet.Parent != null) sheet.Parent.Children.Remove(sheet);
                binder.Rebuild();
                var home = project.Category(Project.KeyHome);
                if (home != null) binder.SelectItem(home.Id, true);
                for (var i = 0; i < 4; i++) await Settle();
            }
        }

        // ================================================================ lot 9 : les tutoriels et l'aide

        private static async Task ProbeHelpLot9(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 9 : les tutoriels et l'aide");
            var book = MainWindow.HelpBookNow();
            // — chaque image citée existe, et aucune ne traîne dans le dossier
            var cited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var missing = new List<string>();
            foreach (var image in book.Images())
            {
                if (image.File.StartsWith("tb-", StringComparison.Ordinal)) continue; // celles d'un DLC
                cited.Add(image.File);
                if (MainWindow.TutorialAsset(Path.Combine("images", image.File)) == null) missing.Add(image.File);
            }
            var folder = Path.GetDirectoryName(MainWindow.TutorialAsset(Path.Combine("images", "t-bienvenue.jpg")) ?? "");
            var stray = new List<string>();
            if (!string.IsNullOrEmpty(folder))
                foreach (var file in Directory.GetFiles(folder))
                {
                    var name = Path.GetFileName(file);
                    if (name.StartsWith(".", StringComparison.Ordinal) || name.StartsWith("_", StringComparison.Ordinal)) continue;
                    if (!cited.Contains(name)) stray.Add(name);
                }
            Check(missing.Count == 0 && cited.Count >= 92, "les " + cited.Count + " images citées par le tutoriel et l'aide existent" + (missing.Count == 0 ? "" : " — manquent : " + string.Join(", ", missing.ToArray())));
            Check(stray.Count == 0, "aucune image du dossier n'est sans emploi" + (stray.Count == 0 ? "" : " — " + string.Join(", ", stray.ToArray())));
            // — le tutoriel, de bout en bout, aux trois niveaux
            var earned = AppSettings.Achievements.ContainsKey(Achievements.Tutorial);
            var names = new[] { "", "Écrivain·e", "Éditeur·ice", "Cinglé·e" };
            for (var level = 1; level <= 3; level++)
            {
                var steps = book.Tutorial(level);
                Check(shell.StartTutorial() && shell.HelpWindowForProbe != null, names[level] + " : le tutoriel s'ouvre");
                await Settle();
                var window = shell.HelpWindowForProbe;
                if (window == null) continue;
                window.ChooseLevelForProbe(level);
                await Settle();
                var walked = 0;
                var withoutPicture = new List<string>();
                var titles = new List<string>();
                for (var i = 0; i < steps.Count; i++)
                {
                    if (window.IndexForProbe != i) break;
                    walked++;
                    titles.Add(window.StepTitleForProbe);
                    if (steps[i].Images.Count > 0 && !window.PictureShownForProbe) withoutPicture.Add(window.StepTitleForProbe);
                    if (window.StepTitleForProbe == "Un univers à déverrouiller") Shot(window, "interface-tutoriel-univers");
                    if (i < steps.Count - 1) { window.NextForProbe(); await Settle(); }
                }
                Check(walked == steps.Count && withoutPicture.Count == 0 && (window.NextLabelForProbe ?? "").StartsWith("Terminer"),
                    names[level] + " : les " + steps.Count + " étapes se suivent jusqu'à « Terminer », chacune avec son image" + (withoutPicture.Count == 0 ? "" : " — sans image : " + string.Join(", ", withoutPicture.ToArray())));
                var world = titles.IndexOf("Créer un monde");
                var locked = titles.IndexOf("Un univers à déverrouiller");
                if (level == 1) Check(world >= 0 && locked == world + 1, "Écrivain·e : après « Créer un monde », l'étape « Un univers à déverrouiller » dit comment l'ouvrir");
                else if (level == 2) Check(world < 0 && locked < 0, "Éditeur·ice : ni « Créer un monde » ni l'étape du verrou");
                else Check(world >= 0 && locked < 0, "Cinglé·e : « Créer un monde », sans l'étape du verrou (l'Univers est ouvert d'office)");
                window.NextForProbe(); // Terminer
                await Settle();
                Check(shell.HelpWindowForProbe == null, names[level] + " : « Terminer » ferme le tutoriel");
            }
            if (!earned) AppSettings.Achievements.Remove(Achievements.Tutorial);
            // — la FAQ : les deux questions nouvelles
            var asked = new List<string>();
            foreach (var section in book.Faq) foreach (var question in section.Steps) asked.Add(question.Title);
            Check(asked.Contains("Pourquoi l'Univers est-il verrouillé ?") && asked.Contains("Où est passé un outil du ruban ?"), "la FAQ répond à « Pourquoi l'Univers est-il verrouillé ? » et à « Où est passé un outil du ruban ? »");
        }

        // ================================================================ lot 8 : le menu de l'application sur Mac

        private static async Task ProbeMacMenu(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 8 : le menu de l'application sur Mac");
            // Ce qu'Avalonia ajoute au menu de l'application, tel qu'il le nomme : nos libellés le remplacent.
            var menu = new NativeMenu();
            menu.Add(new NativeMenuItem(MacAppMenu.About));
            menu.Add(new NativeMenuItem("Services"));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(new NativeMenuItem("Hide Marabook") { Gesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.H, Avalonia.Input.KeyModifiers.Meta) });
            var others = new NativeMenuItem("Hide Others") { Gesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Q, Avalonia.Input.KeyModifiers.Meta | Avalonia.Input.KeyModifiers.Alt) };
            menu.Add(others);
            menu.Add(new NativeMenuItem("Show All"));
            menu.Add(new NativeMenuItemSeparator());
            var clicked = 0;
            var quit = new NativeMenuItem("Quit") { Gesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Q, Avalonia.Input.KeyModifiers.Meta) };
            quit.Click += delegate { clicked++; };
            menu.Add(quit);
            MacAppMenu.Localize(menu);
            MacAppMenu.Localize(menu); // deux fois : sans effet la seconde
            var heads = string.Join(" | ", menu.Items.OfType<NativeMenuItem>().Where(delegate(NativeMenuItem i) { return !(i is NativeMenuItemSeparator); }).Select(delegate(NativeMenuItem i) { return i.Header; }).ToArray());
            Check(heads == "À propos de Marabook | Services | Masquer Marabook | Masquer les autres | Tout afficher | Quitter Marabook", "le menu dit : " + heads);
            Check(others.Gesture != null && others.Gesture.Key == Avalonia.Input.Key.H && others.Gesture.KeyModifiers == (Avalonia.Input.KeyModifiers.Meta | Avalonia.Input.KeyModifiers.Alt), "« Masquer les autres » porte ⌥⌘H (plus ⌥⌘Q)");
            Check(quit.Gesture != null && quit.Gesture.Key == Avalonia.Input.Key.Q && quit.Gesture.KeyModifiers == Avalonia.Input.KeyModifiers.Meta, "« Quitter Marabook » garde ⌘Q et son action d'origine");
            var real = Application.Current == null ? null : NativeMenu.GetMenu(Application.Current);
            if (!AppPlatform.IsMac)
            {
                Check(real == null, "hors Mac, l'application ne pose aucun menu natif");
                return;
            }
            var realHeads = real == null ? "" : string.Join(" | ", real.Items.OfType<NativeMenuItem>().Where(delegate(NativeMenuItem i) { return !(i is NativeMenuItemSeparator); }).Select(delegate(NativeMenuItem i) { return i.Header; }).ToArray());
            Check(real != null && realHeads.StartsWith(MacAppMenu.About) && !realHeads.Contains("Avalonia"), "sur Mac, le menu de l'application est le nôtre : « " + realHeads + " »");
            // Avec une vraie fenêtre (--visible), Avalonia a ajouté ses éléments : ils doivent être en français.
            if (real == null || real.Items.Count <= 1)
            {
                Console.WriteLine("  [note] sans écran, Avalonia n'ajoute pas ses éléments au menu : la liste réelle et « Quitter » se contrôlent avec --visible");
                return;
            }
            Check(realHeads == "À propos de Marabook | Services | Masquer Marabook | Masquer les autres | Tout afficher | Quitter Marabook", "…et rien de plus, en français : « " + realHeads + " »");
            var realOthers = real.Items.OfType<NativeMenuItem>().FirstOrDefault(delegate(NativeMenuItem i) { return i.Header == "Masquer les autres"; });
            Check(realOthers != null && realOthers.Gesture != null && realOthers.Gesture.Key == Avalonia.Input.Key.H, "…« Masquer les autres » y porte ⌥⌘H");
            // « Quitter Marabook », projet modifié : l'action d'origine d'Avalonia passe par la fermeture de la fenêtre,
            // donc par l'avertissement de travail non enregistré. On répond « Annuler » : rien ne se ferme.
            var realQuit = real.Items.OfType<NativeMenuItem>().LastOrDefault(delegate(NativeMenuItem i) { return i.Header == "Quitter Marabook"; });
            var bridge = realQuit as INativeMenuItemExporterEventsImplBridge;
            if (bridge == null) { Check(false, "l'élément « Quitter Marabook » se déclenche"); return; }
            shell.MarkDirtyForProbe();
            var before = ProbeOpenWindows().Count;
            bridge.RaiseClicked();
            for (var i = 0; i < 8; i++) await Settle();
            var asked = ProbeOpenWindows().OfType<MessageDialog>().FirstOrDefault();
            Check(shell.IsVisible && asked != null, "« Quitter Marabook », projet modifié : la fenêtre reste et l'avertissement de travail non enregistré s'ouvre");
            if (asked != null)
            {
                Shot(asked, "interface-menu-quitter");
                var cancel = FindButton(asked, "Annuler");
                Check(cancel != null && ProbeInput.Click(cancel), "…on répond « Annuler »");
                for (var i = 0; i < 6; i++) await Settle();
                Check(shell.IsVisible && ProbeOpenWindows().Count == before, "…et Marabook reste ouvert, projet intact");
            }
            // « À propos de Marabook » ouvre notre fenêtre
            var realAbout = real.Items.OfType<NativeMenuItem>().FirstOrDefault() as INativeMenuItemExporterEventsImplBridge;
            if (realAbout != null)
            {
                realAbout.RaiseClicked();
                for (var i = 0; i < 6; i++) await Settle();
                var about = ProbeOpenWindows().OfType<AboutDialog>().FirstOrDefault();
                Check(about != null, "« À propos de Marabook » ouvre notre fenêtre À propos");
                if (about != null) { about.Close(); for (var i = 0; i < 3; i++) await Settle(); }
            }
        }

        /// <summary>Un dossier temporaire de la sonde, retiré quand le programme s'arrête.</summary>
        private static void ProbeDeleteAtExit(string folder)
        {
            AppDomain.CurrentDomain.ProcessExit += delegate { try { Directory.Delete(folder, true); } catch { } };
        }

        private static Control ProbeTagged(Visual root, string tag)
        {
            foreach (var visual in root.GetVisualDescendants())
            {
                var control = visual as Control;
                if (control != null && control.IsEffectivelyVisible && Equals(control.Tag, tag)) return control;
            }
            return null;
        }

        private static SheetCategory ProbeCharacterCategory(Project project)
        {
            foreach (var category in project.SheetCategories)
                if (!category.IsSub && Achievements.IsCharacterCategory(category.Name)) return category;
            return null;
        }

        private static string ProbePdfSignature(ComposedView composed)
        {
            var pdf = Marabook.Print.PdfWriter.Build(new[] { new Marabook.Print.PdfPart { Composition = composed.CurrentComposition } }, new Marabook.Print.PdfExportOptions { Title = "Sonde" });
            var text = System.Text.Encoding.GetEncoding(28591).GetString(pdf);
            // sans ce qui change d'une fabrication à l'autre (dates, identifiant)
            text = System.Text.RegularExpressions.Regex.Replace(text, @"/(CreationDate|ModDate) ?\([^)]*\)", "");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"/ID ?\[[^\]]*\]", "");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"<xmp:[A-Za-z]+Date>[^<]*</xmp:[A-Za-z]+Date>|<xmpMM:[A-Za-z]+ID>[^<]*</xmpMM:[A-Za-z]+ID>", "");
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return composed.CurrentComposition.Pages.Count + " p. " + BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.GetEncoding(28591).GetBytes(text))).Substring(0, 23);
        }

        private static ComposedView ProbeComposed(MainWindow shell)
        {
            return shell.GetVisualDescendants().OfType<ComposedView>().FirstOrDefault(delegate(ComposedView v) { return v.IsEffectivelyVisible; });
        }

        private static async Task ProbeCloseDialogs(MainWindow shell)
        {
            foreach (var window in ProbeOpenWindows()) if (!ReferenceEquals(window, shell) && window.IsVisible && window.Owner != null) window.Close();
            for (var i = 0; i < 2; i++) await Settle();
        }

        /// <summary>Les commandes d'un panneau du ruban : boutons, bascules, listes et champs visibles.</summary>
        private static List<Control> ProbeRibbonCommands(RibbonPanel panel)
        {
            var list = new List<Control>();
            foreach (var logical in Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(panel))
            {
                var control = logical as Control;
                if (control == null || !(control is Button || control is ComboBox || control is TextBox)) continue;
                if (Equals(control.Tag, RibbonPanel.MoreTag)) continue;
                var shown = true;
                for (Avalonia.LogicalTree.ILogical l = control; l != null && !ReferenceEquals(l, panel); l = l.LogicalParent)
                    if (l is Control && !((Control)l).IsVisible) shown = false;
                if (shown && control.TemplatedParent == null) list.Add(control);
            }
            return list;
        }

        private static string ProbeCommandName(Control control)
        {
            var name = Avalonia.Automation.AutomationProperties.GetName(control);
            if (!string.IsNullOrEmpty(name)) return name;
            var tip = ToolTip.GetTip(control) as string;
            return control.GetType().Name + (tip == null ? "" : " « " + (tip.Length > 30 ? tip.Substring(0, 30) : tip) + " »");
        }

        /// <summary>Le contrôle est-il sous la main ? Atteignable — ou, s'il est grisé par l'état du moment (aucune
        /// image choisie, une seule colonne), visible et dans sa fenêtre : le griser n'est pas le perdre.</summary>
        private static bool ProbeAtHand(Control control)
        {
            TopLevel top; Point centre;
            if (control.IsEffectivelyEnabled) return ProbeInput.Reachable(control, out top, out centre);
            top = TopLevel.GetTopLevel(control);
            if (top == null || !control.IsEffectivelyVisible) return false;
            var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top);
            return point != null && point.Value.X >= 0 && point.Value.Y >= 0 && point.Value.X <= top.ClientSize.Width && point.Value.Y <= top.ClientSize.Height;
        }

        /// <summary>Clique une commande du ruban comme le ferait la main : dans la rangée si elle y est, sinon en
        /// ouvrant d'abord le volet « ⋮ » — qui reste ouvert (à l'appelant de le fermer).</summary>
        private static async Task<bool> ProbeRibbonClick(MainWindow shell, Control command)
        {
            var panel = shell.Editor.ActiveRibbonPanelForProbe;
            if (panel != null && panel.InOverflow(command) && !panel.DrawerOpen)
            {
                if (!ProbeInput.Click(panel.MoreButton)) return false;
                for (var i = 0; i < 3; i++) await Settle();
            }
            var done = ProbeInput.Click(command);
            for (var i = 0; i < 2; i++) await Settle();
            return done;
        }

        /// <summary>Ouvre un onglet du ruban comme le ferait la main : son chip s'il se voit, sinon le menu « … ».</summary>
        private static async Task<bool> ProbeOpenRibbonTab(MainWindow shell, string header)
        {
            var editor = shell.Editor;
            var strip = editor.RibbonStripForProbe;
            foreach (var hidden in strip.HiddenTabs)
            {
                if ((hidden.Header as string) != header) continue;
                if (!ProbeInput.Click(strip.MoreButton)) return false;
                for (var i = 0; i < 2; i++) await Settle();
                var menu = strip.MoreButton.ContextMenu;
                var entry = menu == null ? null : menu.Items.OfType<MenuItem>().FirstOrDefault(delegate(MenuItem m) { return (m.Header as string) == header; });
                if (entry == null) return false;
                entry.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                menu.Close();
                for (var i = 0; i < 3; i++) await Settle();
                return editor.SelectedRibbonTabForProbe == header;
            }
            var tab = shell.GetVisualDescendants().OfType<TabItem>().FirstOrDefault(delegate(TabItem t) { return (t.Header as string) == header && t.IsEffectivelyVisible; });
            if (tab == null || !ProbeInput.Click(tab)) return false;
            for (var i = 0; i < 3; i++) await Settle();
            return editor.SelectedRibbonTabForProbe == header;
        }

        private static async Task ProbeRibbonLot4(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 4 : le ruban tient sur une ligne, avec un menu « … » et un volet « ⋮ »");
            var project = shell.Project;
            var editor = shell.Editor;
            var writings = project.Category(Project.KeyWritings);
            var lines = new List<string>();
            for (var i = 0; i < 40; i++) lines.Add("Paragraphe " + (i + 1) + " — la pluie tombait sur les toits de Mànis, et personne ne songeait à compter les corneilles.");
            var text = SceneText("Écrit de la sonde du ruban", lines.ToArray());
            text.Parent = writings;
            writings.Children.Add(text);
            var width = shell.Width;
            var height = shell.Height;
            var profileBefore = AppSettings.Profile;
            try
            {
                AppSettings.Profile = null; // tout le ruban : le cas le plus chargé
                Profiles.Notify();
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id, true);
                for (var i = 0; i < 5; i++) await Settle();
                var bar = editor.RibbonBarForTutorial;
                var measures = new List<string>();
                foreach (var size in new[] { new Size(1440, 900), new Size(1280, 720), new Size(1000, 700), new Size(800, 700) })
                {
                    shell.Width = size.Width;
                    shell.Height = size.Height;
                    for (var i = 0; i < 6; i++) await Settle();
                    var label = size.Width + " × " + size.Height;
                    var strip = editor.RibbonStripForProbe;
                    var heads = editor.RibbonTabHeadersForProbe.Split('|');
                    var tallest = 0.0;
                    var commands = 0;
                    var inDrawer = 0;
                    var unreachable = new List<string>();
                    var menuUsed = 0;
                    foreach (var head in heads)
                    {
                        var wasHidden = strip.HiddenTabs.Any(delegate(TabItem t) { return (t.Header as string) == head; });
                        if (wasHidden) menuUsed++;
                        if (!await ProbeOpenRibbonTab(shell, head)) { unreachable.Add("onglet " + head); continue; }
                        var chip = shell.GetVisualDescendants().OfType<TabItem>().FirstOrDefault(delegate(TabItem t) { return (t.Header as string) == head; });
                        TopLevel top; Point centre;
                        if (chip == null || !ProbeInput.Reachable(chip, out top, out centre)) unreachable.Add("onglet " + head + " (actif mais pas dans la rangée)");
                        if (bar.Bounds.Height > tallest) tallest = bar.Bounds.Height;
                        var panel = editor.ActiveRibbonPanelForProbe;
                        if (panel == null) { unreachable.Add("panneau de " + head); continue; }
                        var all = ProbeRibbonCommands(panel);
                        commands += all.Count;
                        var later = new List<Control>();
                        foreach (var command in all)
                        {
                            if (panel.InOverflow(command)) { later.Add(command); continue; }
                            if (ProbeAtHand(command)) continue;
                            // La rangée finit de se poser. Tant qu'il faut, et non trois tours (31/12/2026) : sur un
                            // poste chargé (Mac Intel de GitHub), le ruban n'avait pas encore rangé la commande dans
                            // son volet, et la sonde la disait hors d'atteinte.
                            for (var i = 0; i < 60 && !panel.InOverflow(command) && !ProbeAtHand(command); i++) await Settle();
                            if (panel.InOverflow(command)) later.Add(command);
                            else if (!ProbeAtHand(command)) unreachable.Add(head + " › " + ProbeCommandName(command) + " (x " + (command.TranslatePoint(new Point(0, 0), shell) ?? new Point(-1, -1)).X.ToString("0") + ", large de " + command.Bounds.Width.ToString("0") + ", panneau " + panel.Bounds.Width.ToString("0") + ")");
                        }
                        Check(later.Count > 0 == panel.MoreShown && panel.MoreButton.IsVisible == panel.MoreShown, label + ", " + head + " : le bouton « ⋮ » n'apparaît que s'il contient quelque chose (" + later.Count + " commande(s) dans le volet)");
                        if (later.Count > 0)
                        {
                            inDrawer += later.Count;
                            if (!ProbeInput.Click(panel.MoreButton)) unreachable.Add(head + " › bouton ⋮");
                            for (var i = 0; i < 3; i++) await Settle();
                            foreach (var command in later)
                                if (!panel.DrawerOpen || !ProbeAtHand(command)) unreachable.Add(head + " › volet › " + ProbeCommandName(command));
                            if (head == "Texte" || head == "Mise en page")
                            {
                                var drawer = later[0].GetVisualAncestors().OfType<Border>().FirstOrDefault(delegate(Border b) { return Equals(b.Tag, "ribbon-drawer"); });
                                Shot(drawer, "interface-ruban-" + size.Width + "-volet-" + (head == "Texte" ? "texte" : "mise-en-page"));
                            }
                            panel.CloseDrawer();
                            for (var i = 0; i < 3; i++) await Settle();
                            var back = 0;
                            foreach (var command in later) if (Avalonia.LogicalTree.LogicalExtensions.GetLogicalAncestors(command).Contains(panel)) back++;
                            Check(back == later.Count && !panel.DrawerOpen, label + ", " + head + " : le volet fermé, ses " + later.Count + " commandes reprennent leur place dans le ruban (" + back + ")");
                        }
                        if (head == "Texte" || head == "Mise en page") Shot(shell, "interface-ruban-" + size.Width + "-" + (head == "Texte" ? "texte" : "mise-en-page"));
                    }
                    await ProbeOpenRibbonTab(shell, "Texte");
                    var composed = ProbeComposed(shell);
                    var sheetTop = composed == null ? -1 : composed.TranslatePoint(new Point(0, 0), shell).Value.Y;
                    var stripHeight = strip.Bounds.Height;
                    var floors = (int)Math.Round((tallest - stripHeight) / (RibbonPanel.MoreWidth + 24)) + 1;
                    measures.Add(label + " : ruban " + tallest.ToString("0") + " px (onglets " + stripHeight.ToString("0") + " px + outils), feuille à " + sheetTop.ToString("0") + " px, " + commands + " commandes dont " + inDrawer + " par le volet, " + menuUsed + " onglet(s) par le menu, axe en icônes : " + (strip.Compact ? "oui" : "non"));
                    Check(tallest <= stripHeight + 56 + 16, label + " : le ruban fait deux étages sur tous les onglets (" + tallest.ToString("0") + " px, dont " + stripHeight.ToString("0") + " px d'onglets)");
                    Check(unreachable.Count == 0, label + " : chacune des " + commands + " commandes reste atteignable" + (unreachable.Count == 0 ? "" : " — sauf : " + string.Join(" ; ", unreachable.Take(12).ToArray())));
                }
                foreach (var measure in measures) Console.WriteLine("  [mesure] " + measure);

                // ---------------------------------------------------------------- fenêtre étroite : les commandes marchent
                shell.Width = 800;
                shell.Height = 700;
                for (var i = 0; i < 6; i++) await Settle();
                var narrow = editor.RibbonStripForProbe;
                Check(narrow.MoreShown && narrow.MoreButton.IsVisible && narrow.HiddenTabs.Count > 0 && Avalonia.Automation.AutomationProperties.GetName(narrow.MoreButton) == "Autres onglets"
                    && (ToolTip.GetTip(narrow.MoreButton) as string) == "Autres onglets",
                    "à 800 px, le bouton « … » des onglets est là, nommé « Autres onglets » (" + narrow.HiddenTabs.Count + " onglets dans son menu)");
                Check(narrow.Compact, "…et Pages, Brouillon et Calme sont passés en icônes");
                // — un onglet caché, choisi dans le menu, devient visible ; l'actif se voit toujours
                var wanted = narrow.HiddenTabs[narrow.HiddenTabs.Count - 1].Header as string;
                Check(await ProbeOpenRibbonTab(shell, wanted), "« " + wanted + " », choisi dans le menu « … », s'ouvre");
                var chosenChip = shell.GetVisualDescendants().OfType<TabItem>().FirstOrDefault(delegate(TabItem t) { return (t.Header as string) == wanted; });
                Check(chosenChip != null && ProbeAtHand(chosenChip) && !narrow.HiddenTabs.Contains(chosenChip), "…et son chip est dans la rangée");
                // — l'onglet Image, caché, s'ouvre par son rang (la sélection d'une image), puis rend la place
                await ProbeOpenRibbonTab(shell, "Texte");
                var imageChip = shell.GetVisualDescendants().OfType<TabItem>().FirstOrDefault(delegate(TabItem t) { return (t.Header as string) == "Image"; });
                var imageWasHidden = narrow.HiddenTabs.Contains(imageChip);
                var indexBefore = editor.RibbonIndexForProbe;
                editor.RibbonIndexForProbe = 1;
                for (var i = 0; i < 3; i++) await Settle();
                Check(editor.SelectedRibbonTabForProbe == "Image" && ProbeAtHand(imageChip), "l'onglet Image, " + (imageWasHidden ? "caché" : "visible") + ", s'ouvre par son rang et se voit dans la rangée");
                editor.RibbonIndexForProbe = indexBefore;
                for (var i = 0; i < 3; i++) await Settle();
                var texteChip = shell.GetVisualDescendants().OfType<TabItem>().FirstOrDefault(delegate(TabItem t) { return (t.Header as string) == "Texte"; });
                Check(editor.SelectedRibbonTabForProbe == "Texte" && ProbeAtHand(texteChip), "…puis rend la place à l'onglet précédent");

                // — une bascule de Mise en page, par le volet : elle agit, et son état se voit dans le volet
                await ProbeOpenRibbonTab(shell, "Mise en page");
                var pagePanel4 = editor.ActiveRibbonPanelForProbe;
                var numbers = editor.LineNumbersToggleForProbe;
                Check(pagePanel4.InOverflow(numbers) && Avalonia.Automation.AutomationProperties.GetName(pagePanel4.MoreButton) == "Plus d'outils" && (ToolTip.GetTip(pagePanel4.MoreButton) as string) == "Plus d'outils",
                    "à 800 px, « Numéros de ligne » est dans le volet ; son bouton « ⋮ » se nomme « Plus d'outils »");
                Check(await ProbeRibbonClick(shell, numbers), "« Numéros de ligne » se clique dans le volet");
                var setup = text.Page ?? project.Page;
                Check(setup.LineNumbers && numbers.IsChecked == true && pagePanel4.DrawerOpen, "…la page prend ses numéros de ligne, la bascule se coche, le volet reste ouvert");
                Check(await ProbeRibbonClick(shell, numbers) && !setup.LineNumbers && numbers.IsChecked != true, "…un second clic les retire");
                pagePanel4.CloseDrawer();
                for (var i = 0; i < 2; i++) await Settle();

                // — une commande qui agit sur le texte, par le volet : la sélection reste, le clavier revient à la page
                await ProbeOpenRibbonTab(shell, "Texte");
                var composed4 = ProbeComposed(shell);
                composed4.FocusSurface();
                await Settle();
                ProbeInput.Press(shell, Avalonia.Input.Key.A, ProbeCommand);
                for (var i = 0; i < 2; i++) await Settle();
                var bold = editor.BoldToggleForProbe;
                var textPanel = editor.ActiveRibbonPanelForProbe;
                var plain = ProbePdfSignature(composed4);
                Check(composed4.HasSelectionForProbe && textPanel.InOverflow(bold), "tout l'écrit est sélectionné ; « Gras » est dans le volet");
                Check(await ProbeRibbonClick(shell, bold), "« Gras » se clique dans le volet");
                for (var i = 0; i < 2; i++) await Settle();
                var focused = shell.FocusManager == null ? null : shell.FocusManager.GetFocusedElement() as Visual;
                Check(ProbePdfSignature(composed4) != plain && bold.IsChecked == true, "…le texte passe en gras et la bascule le montre");
                Check(composed4.HasSelectionForProbe, "…la sélection est gardée");
                Check(focused != null && (ReferenceEquals(focused, composed4) || composed4.IsVisualAncestorOf(focused)), "…et le clavier est rendu à la page (" + (focused == null ? "rien" : focused.GetType().Name) + ")");
                textPanel.CloseDrawer();
                for (var i = 0; i < 2; i++) await Settle();

                // — rien n'oscille : la répartition ne dépend que de la largeur, en rétrécissant comme en élargissant
                var states = new Dictionary<int, string>();
                var unstable = new List<string>();
                var widths = new List<int>();
                for (var w = 1100; w >= 780; w -= 9) widths.Add(w);
                for (var w = 780; w <= 1100; w += 9) widths.Add(w);
                foreach (var w in widths)
                {
                    shell.Width = w;
                    for (var i = 0; i < 4; i++) await Settle();
                    var first = editor.RibbonStripForProbe.HiddenTabs.Count + " onglets, " + editor.ActiveRibbonPanelForProbe.OverflowCount + " sections, icônes " + editor.RibbonStripForProbe.Compact
                        + ", … " + editor.RibbonStripForProbe.MoreButton.IsVisible + ", ⋮ " + editor.ActiveRibbonPanelForProbe.MoreButton.IsVisible;
                    for (var i = 0; i < 3; i++) await Settle();
                    var second = editor.RibbonStripForProbe.HiddenTabs.Count + " onglets, " + editor.ActiveRibbonPanelForProbe.OverflowCount + " sections, icônes " + editor.RibbonStripForProbe.Compact
                        + ", … " + editor.RibbonStripForProbe.MoreButton.IsVisible + ", ⋮ " + editor.ActiveRibbonPanelForProbe.MoreButton.IsVisible;
                    if (first != second) unstable.Add(w + " px : " + first + " puis " + second);
                    string known;
                    if (states.TryGetValue(w, out known) && known != second) unstable.Add(w + " px : « " + known + " » en rétrécissant, « " + second + " » en élargissant");
                    states[w] = second;
                    if (editor.RibbonBarForTutorial.Bounds.Height > 34 + 56 + 16) unstable.Add(w + " px : ruban de " + editor.RibbonBarForTutorial.Bounds.Height.ToString("0") + " px");
                }
                Check(unstable.Count == 0, "de 1100 à 780 px et retour, par pas de 9 px : la répartition ne dépend que de la largeur, rien n'oscille (" + states.Count + " largeurs)"
                    + (unstable.Count == 0 ? "" : " — " + string.Join(" ; ", unstable.Take(6).ToArray())));
            }
            finally
            {
                shell.Width = width;
                shell.Height = height;
                AppSettings.Profile = profileBefore;
                Profiles.Notify();
                var home = project.Category(Project.KeyHome);
                if (home != null) shell.Binder.SelectItem(home.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                writings.Children.Remove(text);
                shell.Binder.Rebuild();
                await Settle();
            }
        }

        private static async Task ProbeRibbonLot3(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 3 : Gabarit rejoint Prépresse, Mise en page s'allège");
            var profileBefore = AppSettings.Profile;
            var hiddenBefore = new List<string>(AppSettings.HiddenFeatures);
            var project = shell.Project;
            var editor = shell.Editor;
            var writings = project.Category(Project.KeyWritings);
            var lines = new List<string>();
            for (var i = 0; i < 60; i++) lines.Add("Paragraphe " + (i + 1) + " — la pluie tombait sur les toits de Mànis, et personne, cette nuit-là, ne songeait à compter les corneilles qui revenaient une à une vers la tour du guet.");
            var loose = SceneText("Écrit hors livre de la sonde d'interface", lines.ToArray());
            loose.Parent = writings;
            writings.Children.Add(loose);
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre de la sonde d'interface", Book = new BookInfo(), Parent = writings };
            writings.Children.Add(book);
            var chapter = SceneText("Chapitre de la sonde d'interface", "Un paragraphe de livre.");
            chapter.Parent = book;
            book.Children.Add(chapter);
            try
            {
                AppSettings.Profile = Profiles.Publisher;
                Profiles.Notify();
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(loose.Id, true);
                for (var i = 0; i < 5; i++) await Settle();

                // — Prépresse : l'onglet Gabarit a disparu, ses deux boutons ont leur section, Prépresse reste le dernier
                var heads = editor.RibbonTabHeadersForProbe;
                Check(!heads.Contains("Gabarit") && heads.EndsWith("|Prépresse"), "l'onglet Gabarit a disparu, Prépresse reste le dernier onglet (" + heads + ")");
                editor.SelectRibbonTabForProbe("Prépresse");
                for (var i = 0; i < 2; i++) await Settle();
                var header = FindButton(shell, "Éditer l'en-tête…");
                var footer = FindButton(shell, "Éditer le pied de page…");
                var preview = FindButton(shell, "Aperçu des pages");
                var export = FindButton(shell, "Exporter l'écrit…");
                Check(header != null && footer != null && header.IsEffectivelyVisible && footer.IsEffectivelyVisible && preview != null && export != null
                    && header.TranslatePoint(new Point(0, 0), shell).Value.X > export.TranslatePoint(new Point(0, 0), shell).Value.X
                    && export.TranslatePoint(new Point(0, 0), shell).Value.X > preview.TranslatePoint(new Point(0, 0), shell).Value.X,
                    "Prépresse porte « Éditer l'en-tête… » et « Éditer le pied de page… », dans leur section, après l'aperçu, l'impression et l'export");
                Shot(shell, "interface-prepresse-hors-livre");
                foreach (var button in new[] { header, footer })
                {
                    var windowsBefore = ProbeOpenWindows().Count;
                    Check(ProbeInput.Click(button), "hors livre, le bouton se clique");
                    for (var i = 0; i < 3; i++) await Settle();
                    var dialog = ProbeOpenWindows().OfType<HeaderFooterDialog>().FirstOrDefault(delegate(HeaderFooterDialog w) { return w.IsVisible; });
                    Check(dialog != null && ProbeOpenWindows().Count == windowsBefore + 1, "…et ouvre sa fenêtre (« " + (dialog == null ? "aucune" : dialog.Title) + " »)");
                    await ProbeCloseDialogs(shell);
                }

                // — dans un livre : cette section seule est grisée, avec l'infobulle ; le reste de Prépresse marche
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(chapter.Id, true);
                for (var i = 0; i < 5; i++) await Settle();
                editor.SelectRibbonTabForProbe("Prépresse");
                for (var i = 0; i < 2; i++) await Settle();
                header = FindButton(shell, "Éditer l'en-tête…");
                footer = FindButton(shell, "Éditer le pied de page…");
                preview = FindButton(shell, "Aperçu des pages");
                export = FindButton(shell, "Exporter l'écrit…");
                var print = FindButton(shell, "Imprimer");
                var pdfButton = FindButton(shell, "Exporter en PDF…");
                var section = editor.DecorSectionForProbe;
                Check(!header.IsEffectivelyEnabled && !footer.IsEffectivelyEnabled && section.Opacity < 1 && (ToolTip.GetTip(section) as string) == "Réglés au niveau du livre (Gabarits & Format)",
                    "dans un livre, les deux boutons sont grisés, avec l'infobulle « Réglés au niveau du livre (Gabarits & Format) »");
                Check(preview.IsEffectivelyEnabled && export.IsEffectivelyEnabled && print.IsEffectivelyEnabled && pdfButton.IsEffectivelyEnabled, "…et l'aperçu, l'impression et les exports restent actifs");
                var before = ProbeOpenWindows().Count;
                ProbeInput.Click(header);
                for (var i = 0; i < 2; i++) await Settle();
                Check(ProbeOpenWindows().Count == before, "…un clic sur le bouton grisé n'ouvre rien");
                Shot(shell, "interface-prepresse-livre");

                // — Mise en page : en Éditeur·ice, les trois outils d'imprimeur y sont
                shell.Binder.SelectItem(loose.Id, true);
                for (var i = 0; i < 5; i++) await Settle();
                editor.SelectRibbonTabForProbe("Mise en page");
                for (var i = 0; i < 2; i++) await Settle();
                var pagePanel = editor.ActiveRibbonPanelForProbe;
                var pageCommands = ProbeRibbonCommands(pagePanel);
                Check(editor.PrintMarksShownForProbe && pageCommands.Contains(editor.BleedToggleForProbe) && pageCommands.Contains(editor.BaselineToggleForProbe)
                    && pageCommands.Contains(editor.BaselineShowToggleForProbe) && pageCommands.Contains(editor.BaselineStepComboForProbe),
                    "Éditeur·ice : Mise en page a « Fonds perdus », « Grille de lignes », son pas et « Voir la grille »");
                Shot(shell, "interface-mise-en-page-editeur");
                // l'écrit est calé sur la grille, qui se voit, et le fond perdu aussi — par les vrais boutons
                Check(await ProbeRibbonClick(shell, editor.BaselineToggleForProbe), "« Grille de lignes » se clique");
                for (var i = 0; i < 3; i++) await Settle();
                Check(await ProbeRibbonClick(shell, editor.BaselineShowToggleForProbe), "« Voir la grille » se clique");
                for (var i = 0; i < 2; i++) await Settle();
                Check(await ProbeRibbonClick(shell, editor.BleedToggleForProbe), "« Fonds perdus » se clique");
                for (var i = 0; i < 3; i++) await Settle();
                var page = loose.Page ?? project.Page;
                var composed = ProbeComposed(shell);
                Check(page.BaselineGrid && page.ShowBaselineGrid && page.ShowBleed && composed != null && composed.CurrentComposition.GridStepPx > 0 && composed.BleedPx > 0,
                    "l'écrit est calé sur la grille de lignes, repères visibles (pas " + (composed == null ? 0 : composed.CurrentComposition.GridStepPx).ToString("0.##") + " px, fond perdu " + (composed == null ? 0 : composed.BleedPx).ToString("0.#") + " px)");
                var twice = ProbePdfSignature(composed) == ProbePdfSignature(composed);
                var signature = ProbePdfSignature(composed);
                Check(twice, "(témoin : deux PDF du même écrit ont la même empreinte)");

                // — Écrivain·e : les trois outils disparaissent aussitôt, sans trou ; la composition ne bouge pas
                Profiles.Choose(Profiles.Writer);
                for (var i = 0; i < 4; i++) await Settle();
                editor.ActiveRibbonPanelForProbe.CloseDrawer();
                for (var i = 0; i < 2; i++) await Settle();
                pageCommands = ProbeRibbonCommands(editor.ActiveRibbonPanelForProbe);
                Check(!editor.PrintMarksShownForProbe && !pageCommands.Contains(editor.BleedToggleForProbe) && !pageCommands.Contains(editor.BaselineToggleForProbe)
                    && !pageCommands.Contains(editor.BaselineShowToggleForProbe) && !pageCommands.Contains(editor.BaselineStepComboForProbe),
                    "Écrivain·e : les trois outils et la liste du pas disparaissent aussitôt de Mise en page");
                Check(pageCommands.Contains(FindButton(shell, "Numéros de ligne")) && pageCommands.Contains(FindButton(shell, "Folio")),
                    "…le reste de l'onglet est là (repères de marges, numéros de ligne, folio)");
                Shot(shell, "interface-mise-en-page-ecrivain");
                composed = ProbeComposed(shell);
                page = loose.Page ?? project.Page;
                Check(page.BaselineGrid && page.ShowBaselineGrid && page.ShowBleed && composed.CurrentComposition.GridStepPx > 0, "l'écrit garde ses réglages et sa composition calée sur la grille");
                Check(composed.BleedPx == 0 && !ComposedRenderer.ShowPrintMarks, "…seuls les repères dessinés à l'écran s'effacent (fond perdu et grille)");
                var after = ProbePdfSignature(composed);
                Check(after == signature, "le PDF est identique avant et après le changement de profil (" + signature + " / " + after + ")");
                Profiles.Choose(Profiles.Publisher);
                for (var i = 0; i < 4; i++) await Settle();
                composed = ProbeComposed(shell);
                Check(editor.PrintMarksShownForProbe && composed.BleedPx > 0 && ProbePdfSignature(composed) == signature && editor.BaselineToggleForProbe.IsChecked == true,
                    "revenu en Éditeur·ice : les outils reviennent, cochés, les repères aussi, le PDF toujours identique");

                // — « Moi-même » a la case « Repères d'impression »
                Profiles.Choose(Profiles.Everything);
                Profiles.Choose(Profiles.Custom);
                Profiles.SetHidden(Profiles.PrintMarks, true);
                for (var i = 0; i < 3; i++) await Settle();
                var feature = Profiles.FindFeature(Profiles.PrintMarks);
                Check(feature != null && feature.Label == "Repères d'impression" && feature.Group == "Éditeur de texte" && !editor.PrintMarksShownForProbe, "« Moi-même » a la case « Repères d'impression » (groupe Éditeur de texte) : décochée, les outils se cachent");
                Profiles.SetHidden(Profiles.PrintMarks, false);
                for (var i = 0; i < 3; i++) await Settle();
                Check(editor.PrintMarksShownForProbe, "…cochée, ils reviennent");
                Profiles.Choose(Profiles.Everything);
                for (var i = 0; i < 3; i++) await Settle();
                Check(editor.PrintMarksShownForProbe, "Cinglé·e garde tout");
            }
            finally
            {
                await ProbeCloseDialogs(shell);
                AppSettings.Profile = profileBefore;
                Profiles.LoadHidden(hiddenBefore);
                Profiles.Notify();
                var home = project.Category(Project.KeyHome);
                if (home != null) shell.Binder.SelectItem(home.Id, true);
                await Settle();
                writings.Children.Remove(loose);
                writings.Children.Remove(book);
                shell.Binder.Rebuild();
                await Settle();
            }
        }

        private static async Task ProbePileSections(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 2 : la Pile se souvient de ses sections");
            var before = AppSettings.PileCollapsed;
            var liveBefore = new List<string>(BinderView.CollapsedSections);
            try
            {
                // — toute première ouverture
                AppSettings.PileCollapsed = null;
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Count == 1 && BinderView.CollapsedSections.Contains("Outils") && !shell.Binder.TopRowsForProbe().Contains("Atelier"),
                    "toute première ouverture : Outils est repliée, les autres sections ouvertes");

                // — dépliée d'office pour montrer l'Atelier : rien ne s'enregistre
                shell.Binder.SelectItem(shell.Binder.AtelierItem.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(!BinderView.CollapsedSections.Contains("Outils") && AppSettings.PileCollapsed == null, "ouvrir l'Atelier déplie Outils sans rien enregistrer");
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Contains("Outils"), "…relancée, l'application la retrouve repliée");

                // — un clic sur le nom : ouverte, et elle le reste
                var name = ProbeTagged(shell.Binder, "section:Outils");
                Check(name != null && ProbeInput.Click(name), "le nom de la section Outils se clique");
                for (var i = 0; i < 2; i++) await Settle();
                Check(!BinderView.CollapsedSections.Contains("Outils") && AppSettings.PileCollapsed != null && AppSettings.PileCollapsed.Count == 0 && shell.Binder.TopRowsForProbe().Contains("Atelier"),
                    "un clic sur son nom l'ouvre, et l'état se range dans les réglages");
                AppSettings.PileCollapsed = null;
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(!BinderView.CollapsedSections.Contains("Outils") && shell.Binder.TopRowsForProbe().Contains("Atelier"), "j'ouvre Outils, je relance : elle est ouverte");

                // — un autre clic : fermée, et elle le reste
                name = ProbeTagged(shell.Binder, "section:Outils");
                Check(name != null && ProbeInput.Click(name), "le nom se clique à nouveau");
                for (var i = 0; i < 2; i++) await Settle();
                AppSettings.PileCollapsed = null;
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Contains("Outils") && !shell.Binder.TopRowsForProbe().Contains("Atelier"), "je la ferme, je relance : elle est fermée");

                // — le même mécanisme pour une autre section, et un nom inconnu ignoré
                name = ProbeTagged(shell.Binder, "section:Structure");
                Check(name != null && ProbeInput.Click(name), "le nom de la section Structure se clique");
                for (var i = 0; i < 2; i++) await Settle();
                AppSettings.PileCollapsed.Add("Section inconnue");
                AppSettings.Save();
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Count == 2 && BinderView.CollapsedSections.Contains("Structure") && BinderView.CollapsedSections.Contains("Outils") && !shell.Binder.TopRowsForProbe().Contains("Plans"),
                    "Structure repliée d'un clic revient repliée, Outils aussi ; un nom de section inconnu est ignoré");
                Shot(shell.Binder, "interface-pile-sections");
            }
            finally
            {
                AppSettings.PileCollapsed = before;
                AppSettings.Save();
                BinderView.CollapsedSections.Clear();
                foreach (var kept in liveBefore) BinderView.CollapsedSections.Add(kept);
                shell.Binder.Rebuild();
                await Settle();
            }
        }

        private static async Task ProbeUniverseLock(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 1 : l'Univers se déverrouille à cinq personnages");
            var profileBefore = AppSettings.Profile;
            var hiddenBefore = new List<string>(AppSettings.HiddenFeatures);
            var unlockedBefore = AppSettings.UniverseUnlocked;
            var everythingBefore = AppSettings.EverythingUnlocked;
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-interface-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                AppSettings.UniverseUnlocked = false;
                AppSettings.EverythingUnlocked = false;
                Profiles.Choose(Profiles.Writer);
                var created = await shell.CreateProjectAt(Project.CreateNew(), Path.Combine(folder, "Univers" + PlotFile.Extension));
                for (var i = 0; i < 4; i++) await Settle();
                var project = shell.Project;
                var rows = shell.Binder.TopRowsForProbe();
                Check(created && rows.Contains("verrou:Univers") && !rows.Contains("Astrolabe") && !rows.Contains("Chronologie") && !rows.Contains("Cartes"),
                    "Écrivain·e, projet neuf : l'Univers tient en une ligne verrouillée, sans ses trois pages (" + string.Join(" | ", rows.ToArray()) + ")");

                // — un clic sur la ligne : l'écran verrouillé
                var line = ProbeTagged(shell.Binder, "section-lock:Univers");
                Check(line != null && ProbeInput.Click(line), "la ligne verrouillée se clique");
                for (var i = 0; i < 3; i++) await Settle();
                var screen = shell.UniverseLockForProbe;
                Check(screen.IsEffectivelyVisible && screen.TitleForProbe == "Univers verrouillé"
                    && screen.PhraseForProbe == "Créez cinq fiches de personnages pour ouvrir l'Astrolabe, la Chronologie et les Cartes." && screen.CountForProbe == "0 sur 5",
                    "…et ouvre l'écran verrouillé : cadenas, titre, phrase, compte (« " + screen.TitleForProbe + " », " + screen.CountForProbe + ")");
                Check(!shell.AstrolabeHubForProbe.IsVisible, "…à la place de la page, qui ne se montre pas");
                Shot(shell, "interface-univers-verrouille");

                // — « Aller aux Fiches »
                Check(ProbeInput.Click(screen.ButtonForProbe), "« Aller aux Fiches » se clique");
                for (var i = 0; i < 3; i++) await Settle();
                var library = shell.SheetLibraryForProbe;
                Check(library.IsEffectivelyVisible && !screen.IsVisible, "…et mène à la bibliothèque des fiches");

                // — quatre personnages : toujours fermé ; le cinquième ouvre, sous les yeux, avec un seul avis
                var character = ProbeCharacterCategory(project);
                var avis = shell.UniverseAvisForProbe;
                foreach (var name in new[] { "Alba", "Bren", "Corvin", "Dara" })
                {
                    library.CreateSheetIn(character, name);
                    for (var i = 0; i < 2; i++) await Settle();
                }
                shell.Binder.Rebuild();
                await Settle();
                Check(shell.Binder.UniverseLockRowForProbe && !AppSettings.UniverseUnlocked && shell.UniverseAvisForProbe == avis, "quatre personnages : l'Univers reste verrouillé, sans avis");
                shell.Binder.SelectItem(project.Category(Project.KeyTimelines).Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(screen.IsEffectivelyVisible && screen.CountForProbe == "4 sur 5", "la Chronologie demandée par la bande rend l'écran verrouillé, au compte « 4 sur 5 » (" + screen.CountForProbe + ")");
                library.CreateSheetIn(character, "Edel");
                for (var i = 0; i < 6; i++) await Settle();
                rows = shell.Binder.TopRowsForProbe();
                Check(AppSettings.UniverseUnlocked && !shell.Binder.UniverseLockRowForProbe && rows.Contains("Univers") && rows.Contains("Astrolabe") && rows.Contains("Chronologie") && rows.Contains("Cartes"),
                    "le cinquième personnage ouvre la section aussitôt : ses trois pages sont dans la Pile (" + string.Join(" | ", rows.ToArray()) + ")");
                Check(shell.UniverseAvisForProbe == avis + 1 && shell.ToastsForProbe >= 1, "…et un seul avis le dit (" + (shell.UniverseAvisForProbe - avis) + ")");
                library.CreateSheetIn(character, "Fenn");
                shell.Binder.Rebuild();
                for (var i = 0; i < 4; i++) await Settle();
                Check(shell.UniverseAvisForProbe == avis + 1, "un sixième personnage ne le redit pas");
                shell.Binder.SelectItem(project.Category(Project.KeyAstrolabe).Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(shell.AstrolabeHubForProbe.IsEffectivelyVisible && !screen.IsVisible, "l'Astrolabe s'ouvre");
                Shot(shell, "interface-univers-ouvert");

                // — acquis pour de bon : relu des réglages, vrai dans un projet neuf, sans redire l'avis
                AppSettings.UniverseUnlocked = false;
                AppSettings.Load();
                Profiles.Notify();
                Check(AppSettings.UniverseUnlocked, "l'ouverture est rangée dans les réglages de l'application : relue, elle tient");
                await shell.CreateProjectAt(Project.CreateNew(), Path.Combine(folder, "Suivant" + PlotFile.Extension));
                for (var i = 0; i < 4; i++) await Settle();
                project = shell.Project;
                Check(!shell.Binder.UniverseLockRowForProbe && shell.Binder.TopRowsForProbe().Contains("Astrolabe") && shell.UniverseAvisForProbe == avis + 1, "un projet neuf le trouve toujours ouvert, sans nouvel avis");

                // — les portes dérobées, l'Univers refermé pour l'essai
                AppSettings.UniverseUnlocked = false;
                Profiles.Notify();
                await Settle();
                Check(shell.Binder.UniverseLockRowForProbe, "(l'Univers refermé pour l'essai des portes)");
                foreach (var key in new[] { Project.KeyAstrolabe, Project.KeyTimelines, Project.KeyMaps })
                {
                    shell.Binder.SelectItem(project.Category(Project.KeyHome).Id, true);
                    for (var i = 0; i < 2; i++) await Settle();
                    shell.Binder.SelectItem(project.Category(key).Id, true);
                    for (var i = 0; i < 3; i++) await Settle();
                    Check(screen.IsEffectivelyVisible && !shell.AstrolabeHubForProbe.IsVisible, "la page « " + project.Category(key).Title + " » demandée par son nom (recherche rapide, onglet, historique) rend l'écran verrouillé");
                }
                // un monde dans le projet : l'Univers se montre dans CE projet, et la page demandée remplace l'écran
                project.Worlds.Add(new World { Name = "Monde de la sonde" });
                Profiles.Notify();
                for (var i = 0; i < 4; i++) await Settle();
                Check(!shell.Binder.UniverseLockRowForProbe && !screen.IsVisible && !AppSettings.UniverseUnlocked, "un projet qui contient un monde montre l'Univers, sans rien acquérir — et l'écran verrouillé s'efface");
                project.Worlds.Clear();
                Profiles.Notify();
                for (var i = 0; i < 4; i++) await Settle();
                Check(shell.Binder.UniverseLockRowForProbe && screen.IsEffectivelyVisible, "le monde retiré, la page ouverte redevient l'écran verrouillé");

                // — « Moi-même » hérite de l'état fermé : la section ne paraît pas, la porte rend l'écran « masqué »
                Profiles.Choose(Profiles.Custom);
                for (var i = 0; i < 4; i++) await Settle();
                rows = shell.Binder.TopRowsForProbe();
                Check(!rows.Contains("Univers") && !rows.Contains("verrou:Univers") && !rows.Contains("Astrolabe"), "« Moi-même », venu d'Écrivain·e fermé : la section Univers ne paraît pas");
                var masked = shell.UniverseHiddenForProbe;
                Check(masked.IsEffectivelyVisible && masked.TitleForProbe == "Univers masqué" && masked.CountForProbe == null, "…et la page ouverte devient l'écran « Univers masqué », qui renvoie aux Préférences (visible " + masked.IsVisible + ", verrou " + screen.IsVisible + ", courant " + (shell.CurrentForProbe == null ? "aucun" : shell.CurrentForProbe.Title) + ")");
                shell.Binder.SelectItem(project.Category(Project.KeyHome).Id, true);
                for (var i = 0; i < 2; i++) await Settle();
                shell.Binder.SelectItem(project.Category(Project.KeyMaps).Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(masked.IsEffectivelyVisible, "une page de l'Univers masqué, demandée par la bande, y mène aussi");
                Profiles.SetHidden(Profiles.Universe, false);
                for (var i = 0; i < 4; i++) await Settle();
                Check(shell.Binder.TopRowsForProbe().Contains("Astrolabe") && !masked.IsVisible, "la case « Univers » cochée, la section revient et l'écran s'efface");

                // — les autres profils ne ferment rien
                foreach (var profile in new[] { Profiles.Publisher, Profiles.Everything })
                {
                    Profiles.Choose(profile);
                    for (var i = 0; i < 3; i++) await Settle();
                    Check(shell.Binder.TopRowsForProbe().Contains("Astrolabe") && !shell.Binder.UniverseLockRowForProbe, Profiles.Find(profile).Name + " : l'Univers est ouvert");
                }
                AppSettings.Profile = null;
                Profiles.Notify();
                await Settle();
                Check(shell.Binder.TopRowsForProbe().Contains("Astrolabe"), "sans profil choisi : ouvert");
            }
            finally
            {
                AppSettings.Profile = profileBefore;
                Profiles.LoadHidden(hiddenBefore);
                AppSettings.UniverseUnlocked = unlockedBefore;
                AppSettings.EverythingUnlocked = everythingBefore;
                AppSettings.Save();
                Profiles.Notify();
                shell.ClearToastsForProbe();
                await Settle();
                ProbeDeleteAtExit(folder); // pas tout de suite : le projet ouvert y vit encore
            }
        }
    }
}
