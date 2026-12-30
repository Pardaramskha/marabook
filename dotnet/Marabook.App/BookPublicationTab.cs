using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>L'onglet « Publication » de la page livre (22/09) : le bouton
    /// principal « Publier », puis la CHECK-LIST du livre — chapitres
    /// terminés, liminaires obligatoires, gabarit et mise en page, métadonnées
    /// d'édition. Les tailles (mots, signes et pages du récit, du hors-récit
    /// et du livre entier) et le détail texte par texte ont leur onglet,
    /// « Statistiques » (27/11 ; les Tailles y sont montées le 29/12). C'est
    /// ici que vivra le bouton de création d'EPUB. Les pages sont comptées à
    /// l'affichage de l'onglet (Refresh), jamais à la sélection du livre.</summary>
    public class BookPublicationTab : StackPanel
    {
        private BinderItem _item;
        private Project _project;
        private Func<BinderItem, int> _pageCounter;
        private readonly StackPanel _checklist;
        // LE CONTRÔLE AVANT IMPRESSION (2.2.0, lot 9) : sous la check-list, à la demande (il met le livre en
        // pages) — Print.PrintCheck fait le travail, ici on montre.
        private readonly StackPanel _printList;
        private readonly TextBlock _printStatus;
        private readonly Button _printRun;
        private List<Marabook.Print.PrintPoint> _printPoints;
        private bool _printRunning, _printShowDismissed;
        /// <summary>La mise en pages d'un écrit, telle que le PDF la sortira (posée par la fenêtre).</summary>
        public Func<BinderItem, Marabook.Print.Composition> ComposeText;
        /// <summary>« Y aller » : ouvrir cet écrit, le curseur à ce paragraphe.</summary>
        public event Action<BinderItem, int> OpenParagraphRequested;
        /// <summary>Un point écarté ou rétabli : le projet a changé.</summary>
        public event Action PrintDismissedChanged;

        public event Action<BinderItem> PublishRequested;
        public event Action<BinderItem> EpubRequested; // « Créer un EPUB » (22/09)
        /// <summary>La rangée « Publier… », « Créer un EPUB… » — posée dans le bandeau du livre par BookView.</summary>
        internal readonly StackPanel Actions;

        public BookPublicationTab()
        {
            Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 24);
            MaxWidth = 760;
            HorizontalAlignment = HorizontalAlignment.Left;

            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            // NB : le gabarit de bouton du thème peint son propre fond — ne
            // jamais forcer Background/Foreground ici (bouton « tout blanc »).
            var publish = Buttons.IconText("play-fill", "Publier…",
                "Ouvre le gestionnaire d'export, le livre déjà coché et le préréglage « BAT Imprimeur » choisi : "
                + "pagination continue, gabarits appliqués, CMJN FOGRA39, traits de coupe", Buttons.Bar, Buttons.Look.Primary);
            publish.Click += delegate
            {
                var handler = PublishRequested;
                if (handler != null && _item != null) handler(_item);
            };
            actions.Children.Add(publish);
            var epub = Buttons.IconText("book-open-text-bold", "Créer un EPUB…", "Ouvre le gestionnaire d'export, le livre déjà coché et le préréglage « EPUB Publiable » choisi", Buttons.Bar, Buttons.Look.Outline);
            epub.Margin = new Thickness(8, 0, 0, 0);
            epub.Click += delegate
            {
                var handler = EpubRequested;
                if (handler != null && _item != null) handler(_item);
            };
            actions.Children.Add(epub);
            // « Publier… » et « Créer un EPUB… » montent dans le bandeau du livre (01/12/2026, Rémi) : la
            // page Livre les y pose ; l’onglet commence à sa check-list.
            Actions = actions;

            Children.Add(BookPanelParts.Caption("Check-list", 0));
            _checklist = new StackPanel();
            Children.Add(_checklist);

            Children.Add(BookPanelParts.Caption("Contrôle avant impression", 22));
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
            _printRun = Buttons.IconText("magnifying-glass-bold", "Contrôler le livre",
                "Met le livre en pages et relève ce que rien d'autre ne signale : titre seul en bas de page, page vide, mot coupé entre deux pages, "
                + "numéro sur une page sans folio, mentions légales ; et aussi ligne aux espaces trop larges, fin de paragraphe réduite à un bout de mot, "
                + "ornement seul en bas de page, numéro ou titre courant sur une page blanche, dernière page de moins de trois lignes, nombre de pages "
                + "qui n'est pas un multiple de quatre, police des pages de titre, image en couleur, espaces mêlées dans les guillemets. "
                + "Le contrôle prévient ; il n'empêche jamais d'exporter", Buttons.Bar, Buttons.Look.Outline);
            _printRun.Click += delegate { RunPrintCheck(); };
            bar.Children.Add(_printRun);
            _printStatus = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
            bar.Children.Add(_printStatus);
            Children.Add(bar);
            _printList = new StackPanel();
            Children.Add(_printList);
        }

        // ------------------------------------------------------------ le contrôle avant impression

        /// <summary>Lance le contrôle : un écrit après l'autre, la main rendue à l'interface entre deux.</summary>
        internal async void RunPrintCheck()
        {
            if (_printRunning || _item == null) return;
            var book = _item;
            var texts = new List<BinderItem>();
            BookFlow.Texts(book, texts);
            _printRunning = true;
            _printRun.IsEnabled = false;
            var points = new List<Marabook.Print.PrintPoint>();
            var pages = new Dictionary<string, int>(StringComparer.Ordinal);
            try
            {
                for (var i = 0; i < texts.Count; i++)
                {
                    _printStatus.Text = "Contrôle… écrit " + (i + 1) + " sur " + texts.Count;
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(delegate { }, Avalonia.Threading.DispatcherPriority.Background);
                    if (_item != book) return; // un autre livre a pris la place
                    points.AddRange(Marabook.Print.PrintCheck.RunText(texts[i], _project, ComposeText, pages));
                }
                points.AddRange(Marabook.Print.PrintCheck.ScanLegal(book, texts));
                points.AddRange(Marabook.Print.PrintCheck.ScanBook(book, _project, texts, pages));
                points.Sort(delegate(Marabook.Print.PrintPoint a, Marabook.Print.PrintPoint b) { return b.Level.CompareTo(a.Level); });
                _printPoints = points;
                _printStatus.Text = "Contrôlé à " + DateTime.Now.ToString("HH:mm") + " — " + texts.Count + " écrit" + (texts.Count > 1 ? "s" : "");
                RebuildPrintList();
            }
            finally
            {
                _printRunning = false;
                _printRun.IsEnabled = true;
            }
        }

        private void RebuildPrintList()
        {
            _printList.Children.Clear();
            if (_printPoints == null || _item == null) return;
            var open = new List<Marabook.Print.PrintPoint>();
            var dismissed = new List<Marabook.Print.PrintPoint>();
            foreach (var point in _printPoints)
                (Marabook.Print.PrintCheck.IsDismissed(_item, point) ? dismissed : open).Add(point);
            if (open.Count == 0)
            {
                var none = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var check = Icons.Make("check-square-bold", 14, Chrome.Ok) as Control;
                if (check != null) { check.Margin = new Thickness(0, 3, 8, 0); DockPanel.SetDock(check, Dock.Left); none.Children.Add(check); }
                none.Children.Add(new TextBlock { Text = dismissed.Count == 0 ? "Rien à signaler." : "Rien d'autre à signaler.", Foreground = Chrome.Ink });
                _printList.Children.Add(none);
            }
            foreach (var point in open) _printList.Children.Add(PrintRow(point, false));
            if (dismissed.Count > 0)
            {
                var toggle = Buttons.Text((_printShowDismissed ? "Masquer" : "Voir") + " les " + (dismissed.Count > 1 ? dismissed.Count + " points écartés" : "points écartés (1)"),
                    "Les points écartés le restent pour ce livre, d'un contrôle à l'autre", Buttons.Compact, Buttons.Look.Calm);
                toggle.HorizontalAlignment = HorizontalAlignment.Left;
                toggle.Margin = new Thickness(0, 8, 0, 2);
                toggle.Click += delegate { _printShowDismissed = !_printShowDismissed; RebuildPrintList(); };
                _printList.Children.Add(toggle);
                if (_printShowDismissed)
                    foreach (var point in dismissed) _printList.Children.Add(PrintRow(point, true));
            }
        }

        private Control PrintRow(Marabook.Print.PrintPoint point, bool dismissed)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), Tag = "print-" + point.Kind, Opacity = dismissed ? 0.7 : 1 };
            var icon = Alerts.Make(14, point.Level == Marabook.Print.PrintCheck.Fault ? AlertLevel.Blocking
                : point.Level == Marabook.Print.PrintCheck.Verify ? AlertLevel.Check : AlertLevel.Info);
            if (icon != null)
            {
                icon.VerticalAlignment = VerticalAlignment.Top;
                icon.Margin = new Thickness(0, 3, 8, 0);
                DockPanel.SetDock(icon, Dock.Left);
                row.Children.Add(icon);
            }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(actions, Dock.Right);
            if (point.Item != null)
            {
                var go = Buttons.Text("Y aller", "Ouvre l'écrit à l'endroit concerné", Buttons.Compact, Buttons.Look.Outline);
                go.Tag = "Y aller";
                go.Click += delegate
                {
                    var handler = OpenParagraphRequested;
                    if (handler != null) handler(point.Item, Math.Max(0, point.Paragraph));
                };
                actions.Children.Add(go);
            }
            var set = Buttons.Text(dismissed ? "Rétablir" : "Écarter", dismissed ? "Remet ce point dans la liste" : "Ce point ne sera plus signalé pour ce livre", Buttons.Compact, Buttons.Look.Calm);
            set.Margin = new Thickness(6, 0, 0, 0);
            set.Tag = dismissed ? "Rétablir" : "Écarter";
            set.Click += delegate
            {
                if (dismissed) Marabook.Print.PrintCheck.Restore(_item, point);
                else Marabook.Print.PrintCheck.Dismiss(_item, point);
                var handler = PrintDismissedChanged;
                if (handler != null) handler();
                RebuildPrintList();
            };
            actions.Children.Add(set);
            row.Children.Add(actions);
            var lines = new StackPanel();
            var head = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Chrome.Ink };
            head.Inlines.Add(new Avalonia.Controls.Documents.Run(Marabook.Print.PrintCheck.LevelLabel(point.Level) + " — ") { FontWeight = FontWeight.SemiBold });
            head.Inlines.Add(new Avalonia.Controls.Documents.Run(point.Text));
            lines.Children.Add(head);
            if (!string.IsNullOrEmpty(point.Advice))
                lines.Children.Add(new TextBlock { Text = point.Advice, Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(lines);
            return row;
        }

        // — Sonde (lot 9).
        internal List<Marabook.Print.PrintPoint> PrintPointsForProbe { get { return _printPoints; } }
        internal bool PrintRunningForProbe { get { return _printRunning; } }
        internal int PrintRowsForProbe()
        {
            var count = 0;
            foreach (var child in _printList.Children)
            {
                var row = child as DockPanel;
                if (row != null && (row.Tag as string ?? "").StartsWith("print-", StringComparison.Ordinal)) count++;
            }
            return count;
        }
        internal bool PrintClickForProbe(string kind, string label)
        {
            foreach (var child in _printList.Children)
            {
                var row = child as DockPanel;
                if (row == null || (row.Tag as string) != "print-" + kind) continue;
                foreach (var part in row.Children)
                {
                    var actions = part as StackPanel;
                    if (actions == null || actions.Orientation != Orientation.Horizontal) continue;
                    foreach (var action in actions.Children)
                    {
                        var button = action as Button;
                        if (button != null && (button.Tag as string) == label)
                        {
                            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                            return true;
                        }
                    }
                }
            }
            return false;
        }
        internal void PrintShowDismissedForProbe() { _printShowDismissed = true; RebuildPrintList(); }

        public void Load(BinderItem book, Project project, Func<BinderItem, int> pageCounter)
        {
            if (_item != book)
            {
                // Un autre livre : le contrôle d'avant ne le concerne pas.
                _printPoints = null;
                _printList.Children.Clear();
                _printStatus.Text = "Pas encore contrôlé.";
            }
            _item = book;
            _project = project;
            _pageCounter = pageCounter;
            if (book != null && book.Book == null) book.Book = new BookInfo();
        }

        public void Clear() { _item = null; _printPoints = null; _printList.Children.Clear(); _printStatus.Text = ""; }

        /// <summary>Recalcule la check-list (à l'affichage de l'onglet). Les Tailles
        /// sont parties en tête de l'onglet Statistiques (29/12, Rémi).</summary>
        public void Refresh()
        {
            Problems = 0;
            _checklist.Children.Clear();
            if (_item == null || _item.Book == null) return;
            var book = _item.Book;
            var culture = CultureInfo.CurrentCulture;

            // — Chapitres.
            var progress = BookProgress.Of(_item);
            var notDone = new List<string>();
            var story = new List<BinderItem>();
            BookProgress.StoryTexts(_item, story);
            // Les CHAPITRES (chapitrage du 02/12) : le récit moins ce qui n'en est pas un (intertextes…).
            var chapters = new List<BinderItem>();
            BookProgress.Chapters(_item, chapters);
            foreach (var text in chapters) if (text.Status != "done") notDone.Add(text.Title);
            Row(chapters.Count > 0 && notDone.Count == 0,
                chapters.Count == 0 ? "Aucun chapitre dans le livre"
                    : notDone.Count == 0 ? "Les " + chapters.Count + " chapitres sont notés « Terminé »"
                    : progress.Done + " / " + chapters.Count + " chapitres notés « Terminé »",
                notDone.Count == 0 ? null : "À finir : " + Join(notDone, 5));
            if (progress.HasGoal)
                Row(progress.Present >= progress.Goal,
                    "Objectif de chapitres : " + progress.Present + " / " + progress.Goal, null);

            // — Liminaires obligatoires : page de titre et table des matières.
            var front = 0; var back = 0; var annex = 0;
            var hasTitle = false; var hasToc = false;
            foreach (var item in Descendants(_item))
            {
                if (item.Kind != ItemKind.Text) continue;
                var section = ExtraPages.SectionOf(item); // sa place : null = corps du texte
                if (section == null) continue;
                if (section == ExtraPages.SectionBack) back++;
                else if (section == ExtraPages.SectionAnnex) annex++;
                else front++;
                if (item.ExtraKind == ExtraPages.KindTitle) hasTitle = true;
                if (item.IsToc || item.ExtraKind == ExtraPages.KindToc || item.ExtraKind == ExtraPages.KindTocBack) hasToc = true;
            }
            // La check-list d'édition (page de titre, table des matières, gabarits,
            // format, enchaînements, métadonnées, couverture) se tait pour un
            // profil qui ne publie pas (1.1.0) : l'écrivain·e garde l'avancement et les tailles.
            var edition = Profiles.Enabled(Profiles.BookChecklistEdition);
            if (edition)
            {
                Row(hasTitle, hasTitle ? "Page de titre présente" : "Pas de page de titre", hasTitle ? null : "Textes › Nouvelle liminaire › Page de titre");
                Row(hasToc, hasToc ? "Table des matières présente" : "Pas de table des matières", hasToc ? null : "Textes › Nouvelle liminaire › Table des matières");
                Info(front + " liminaire" + (front > 1 ? "s" : "") + ", " + back + " page" + (back > 1 ? "s" : "") + " de fin, " + annex + " annexe" + (annex > 1 ? "s" : ""));
            }

            // — Gabarit et mise en page.
            if (edition) ChecklistEdition(book);

        }

        /// <summary>Les lignes d'édition de la check-list : gabarits, format,
        /// enchaînement des pages, métadonnées, couverture.</summary>
        private void ChecklistEdition(BookInfo book)
        {
            var templates = 0;
            foreach (var child in _item.Children) if (child.Kind == ItemKind.PageTemplate) templates++;
            Row(templates > 0, templates > 0 ? templates + " gabarit" + (templates > 1 ? "s" : "") + " de pages" : "Aucun gabarit de pages (en-têtes, pieds, folios)", templates > 0 ? null : "Gabarits & Format › Nouveau gabarit");
            // Critique (18/10) : un texte hors gabarit sort en rouge.
            var divergent = BookFormatPanel.DivergentCount(_item, _project);
            Row(divergent == 0, divergent == 0 ? "Tous les textes suivent le format du livre" : divergent + " texte" + (divergent > 1 ? "s ne suivent" : " ne suit") + " pas le format du livre",
                divergent == 0 ? null : "Icône orange à côté de leur titre → clic droit › Appliquer le gabarit du livre", true, "template-row");
            // L'enchaînement des pages (18/10), si le livre veut l'avertissement :
            // critique aussi — un chapitre ou le livre finissant sur une page impaire.
            if (BookFlow.Enabled(_item) && _pageCounter != null)
            {
                var flow = BookFlow.Analyse(_item, _pageCounter);
                var odd = flow.OddChapters;
                var names = new List<string>();
                foreach (var text in odd) names.Add(text.Title + " (p. " + flow.LastPage[text.Id] + ")");
                var constat = odd.Count == 0 ? "Enchaînement des pages : chaque chapitre finit sur une page paire"
                    : odd.Count == 1 ? "Enchaînement des pages : un chapitre finit sur une page impaire"
                    : "Enchaînement des pages : " + odd.Count + " chapitres finissent sur une page impaire";
                if (flow.BookEndsOdd) constat += " — le livre aussi (" + flow.Total + " pages)";
                Row(odd.Count == 0, constat,
                    odd.Count == 0 ? null : "Pastille à côté de leur titre (Pile, Textes) → clic droit › Unifier ajoute une page blanche : " + Join(names, 5),
                    true, "flow-row");
            }

            // — Métadonnées d'édition.
            var missing = new List<string>();
            var author = book.AuthorOverride.Trim().Length > 0 ? book.AuthorOverride
                : _project != null && _project.Author.Trim().Length > 0 ? _project.Author : Defaults.Author;
            if (author.Trim().Length == 0) missing.Add("auteur·ice");
            if (book.Isbn.Trim().Length == 0) missing.Add("ISBN");
            if (book.Publisher.Trim().Length == 0) missing.Add("éditeur");
            if (book.Year.Trim().Length == 0) missing.Add("année");
            if (book.Genre.Trim().Length == 0) missing.Add("genre");
            if (book.Audience.Trim().Length == 0) missing.Add("public cible");
            if (book.Themes.Count == 0) missing.Add("thématiques");
            if (book.Pitch.Trim().Length == 0) missing.Add("accroche");
            if (book.BackCover.Trim().Length == 0) missing.Add("quatrième de couverture");
            Row(missing.Count == 0, missing.Count == 0 ? "Métadonnées d'édition complètes" : "Métadonnées d'édition incomplètes",
                missing.Count == 0 ? null : "Manque : " + Join(missing, 9) + " (onglet Édition)");
            Row(_item.ImageId != null, _item.ImageId != null ? "Couverture posée" : "Pas de couverture", _item.ImageId != null ? null : "Onglet Édition › Couverture");
        }

        // — Sonde (18/10).
        internal int DividersForProbe()
        {
            var count = 0;
            foreach (var child in _checklist.Children) if ((child.Tag as string) == "checklist-divider") count++;
            return count;
        }
        internal int RowsForProbe()
        {
            var count = 0;
            foreach (var child in _checklist.Children) if (child is DockPanel) count++;
            return count;
        }
        /// <summary>La ligne étiquetée : null si absente ; sinon vrai si elle est en rouge (critique et en défaut).</summary>
        internal bool? RowIsRedForProbe(string tag)
        {
            foreach (var child in _checklist.Children)
            {
                var row = child as DockPanel;
                if (row == null || (row.Tag as string) != tag) continue;
                foreach (var part in row.Children)
                {
                    var lines = part as StackPanel;
                    if (lines == null || lines.Children.Count == 0) continue;
                    var text = lines.Children[0] as TextBlock;
                    return text != null && ReferenceEquals(text.Foreground, Chrome.Danger);
                }
                return false;
            }
            return null;
        }

        /// <summary>Une ligne de la check-list : coche verte ou alerte orange,
        /// le constat, et le remède en dessous. Les lignes sont séparées par
        /// un filet discret (18/10) ; une ligne CRITIQUE en défaut (gabarit,
        /// enchaînement) sort en rouge — les autres restent orange, elles
        /// n'empêchent pas la publication.</summary>
        /// <summary>Les lignes de la check-list qui ne sont pas au vert, à la dernière mise à jour (« S'offrir un monde », 26/11).</summary>
        public int Problems { get; private set; }

        /// <summary>La check-list d'un livre, jouée hors de l'écran : le nombre de ses lignes qui ne sont pas au vert.</summary>
        public static int ProblemsOf(BinderItem book, Project project, Func<BinderItem, int> pageCounter)
        {
            var tab = new BookPublicationTab();
            tab.Load(book, project, pageCounter);
            tab.Refresh();
            return tab.Problems;
        }

        private void Row(bool ok, string text, string remedy, bool critical = false, string tag = null)
        {
            if (!ok) Problems++;
            if (_checklist.Children.Count > 0)
                _checklist.Children.Add(new Border
                {
                    Height = 1,
                    Background = Chrome.Border,
                    Margin = new Thickness(22, 3, 0, 3),
                    Tag = "checklist-divider"
                });
            var red = critical && !ok;
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), Tag = tag };
            var icon = ok ? Icons.Make("check-square-bold", 14, Chrome.Ok) as Control
                : Alerts.Make(14, red ? AlertLevel.Blocking : AlertLevel.Check); // l'icône d'alerte commune (26/12)
            if (icon != null)
            {
                icon.VerticalAlignment = VerticalAlignment.Top;
                icon.Margin = new Thickness(0, 3, 8, 0);
                DockPanel.SetDock(icon, Dock.Left);
                row.Children.Add(icon);
            }
            var lines = new StackPanel();
            lines.Children.Add(new TextBlock { Text = text, Foreground = red ? Chrome.Danger : Chrome.Ink, TextWrapping = TextWrapping.Wrap });
            if (remedy != null)
                lines.Children.Add(new TextBlock { Text = remedy, Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(lines);
            _checklist.Children.Add(row);
        }

        private void Info(string text)
        {
            _checklist.Children.Add(new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 11, Margin = new Thickness(22, 0, 0, 4) });
        }

        private static string Join(List<string> items, int max)
        {
            var shown = items.Count > max ? items.GetRange(0, max) : items;
            return string.Join(", ", shown.ToArray()) + (items.Count > max ? "… (+" + (items.Count - max) + ")" : "");
        }

        private static IEnumerable<BinderItem> Descendants(BinderItem item)
        {
            foreach (var child in item.Children)
            {
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
    }
}
