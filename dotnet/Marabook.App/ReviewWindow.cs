using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>LA FENÊTRE DE RELECTURE (2.0.0, 02/12/2026, Rémi) — « un Marabook dépouillé » : le texte,
    /// la marge des remarques, la fiche, la progression. Ni Pile, ni rubans, ni fiches d'univers.
    ///
    /// DEUX EMPLOIS, un seul dessin :
    ///
    ///  — LE MODE RELECTURE (OpenReader) : un relecteur ouvre un fichier .beta. Le texte est FIGÉ (la
    ///    surface composée en lecture seule) ; il sélectionne un passage et l'annote, d'une nature ou
    ///    non ; il remplit la fiche jointe ; il coche les écrits lus ; la fenêtre retient où il s'est
    ///    arrêté. Tout s'enregistre dans le .beta lui-même, tout seul. « Rendre ma relecture » marque
    ///    le fichier comme rendu et propose de l'enregistrer sous un nom parlant.
    ///    Lancé par un double-clic sur un .beta, Marabook n'ouvre QUE cette fenêtre.
    ///
    ///  — LES RETOURS D'UN ENVOI (OpenSending) : l'auteur relit le texte TEL QU'IL EST PARTI, les
    ///    remarques de ses relecteurs posées dessus (ReviewFlow.Overlay), filtrables par relecteur, et
    ///    la fiche remplie de chacun. Rien ne s'y modifie ; « Reporter sur le texte courant… » les
    ///    pose sur l'écrit d'aujourd'hui.
    ///
    /// La sûreté du texte est STRUCTURELLE, comme pour la comparaison de versions : côté relecteur, le
    /// document n'appartient à aucun projet d'auteur ; côté auteur, il est une copie synthétique.</summary>
    public class ReviewWindow : Window
    {
        // ---- le mode relecture
        private BetaPackage _package;
        private string _path;
        private bool _dirty;
        private DispatcherTimer _saveTimer;
        // ---- les retours d'un envoi
        private Project _authorProject;
        private ReviewSending _sending;
        private List<ReviewReturn> _returns = new List<ReviewReturn>();
        private ReviewReturn _filter; // null = tous les relecteurs
        private ComboBox _readerFilter;

        private Project _project;                 // le projet de travail (relecture) ou celui de l'auteur
        private readonly List<BinderItem> _items = new List<BinderItem>();
        private BinderItem _current;
        private bool _loading;
        private string _activeNote;

        private readonly ComposedView _composed;
        private readonly ListBox _list;
        private readonly StackPanel _notes;
        private readonly WrapPanel _kindBar;
        private readonly List<Control> _annotateButtons = new List<Control>(); // « Annoter » et ses natures : cachés à l'auteur
        private readonly ReviewSheetForm _form;
        private readonly ScrollViewer _notesScroll, _formScroll;
        private readonly ToggleButton _notesTab, _formTab;
        private readonly TextBlock _title, _subtitle, _status, _progress, _noSheet, _notesHead;
        private readonly Button _readerButton, _messageButton, _renderButton, _saveButton, _reportButton;
        private readonly CheckBox _readBox;
        private readonly Border _banner, _searchBar;
        private readonly Button _viewButton, _bookmarkGo;
        private readonly ToggleButton _bookmarkButton;
        private readonly TextBox _searchBox;
        private readonly TextBlock _searchCount;
        private readonly StackPanel _toastHost;
        private readonly ColumnDefinition _leftColumn, _rightColumn;
        private readonly List<PivotSearch.Match> _matches = new List<PivotSearch.Match>();
        private int _matchIndex = -1;

        public bool AuthorMode { get { return _sending != null; } }
        public BetaPackage Package { get { return _package; } }
        public ReviewSending Sending { get { return _sending; } }
        /// <summary>Le fichier .beta ouvert (mode relecture), pour que la coquille ne l'ouvre pas deux fois.</summary>
        public string PathForShell { get { return _path; } }

        /// <summary>L'auteur demande le report des remarques affichées sur le texte courant :
        /// l'envoi, les retours retenus par le filtre, et l'écrit affiché.</summary>
        public event Action<ReviewSending, List<ReviewReturn>, string> ReportRequested;

        // ---- sonde
        internal static Func<string, string> PickSaveForProbe;   // nom proposé → chemin (null = annulé)
        internal static Func<string, int> ChoiceForProbe;        // texte de la question → index du bouton
        internal ComposedView SurfaceForProbe { get { return _composed; } }
        internal ListBox ListForProbe { get { return _list; } }
        internal ReviewSheetForm FormForProbe { get { return _form; } }
        internal StackPanel NotesForProbe { get { return _notes; } }
        internal string StatusForProbe { get { return _status.Text; } }
        internal string ProgressForProbe { get { return _progress.Text; } }
        internal string TitleForProbe { get { return _title.Text; } }
        internal string SubtitleForProbe { get { return _subtitle.Text; } }
        internal BinderItem CurrentForProbe { get { return _current; } }
        internal void AnnotateForProbe(string kind) { Annotate(kind); }
        internal void SelectForProbe(int index) { _list.SelectedIndex = index; }
        internal void ShowFormForProbe(bool form) { ShowTab(form); }
        internal Task RenderForProbe() { return Render(); }
        internal void SaveForProbe() { Save(true); }
        internal void FilterForProbe(int index) { if (_readerFilter != null) _readerFilter.SelectedIndex = index; }
        internal CheckBox ReadBoxForProbe { get { return _readBox; } }

        private ReviewWindow()
        {
            Tag = "review-window";
            Width = 1240;
            Height = 800;
            MinWidth = 820;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            // Une VRAIE fenêtre (02/12, Rémi), pas un dialogue : cadre du système, plein écran, agrandissement —
            // ModalChrome ne l'habille pas (ni verre flou, ni coins de panneau). Son fond est celui du skin.
            Skin.BackdropOn(this);

            var root = new DockPanel();

            // ================================================== le bandeau
            _banner = new Border
            {
                [!Border.BackgroundProperty] = Skin.BarBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 10, 16, 10)
            };
            DockPanel.SetDock(_banner, Dock.Top);
            var bannerRow = new DockPanel();
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);
            _messageButton = Buttons.IconText("info-bold", "Le mot de l'auteur", "Relire ce que l'auteur attend de cette relecture", Buttons.Bar, Buttons.Look.Calm);
            _messageButton.Tag = "review-message";
            _messageButton.Click += delegate { ShowMessage(); };
            actions.Children.Add(_messageButton);
            _readerButton = Buttons.Text("", "Le nom sous lequel vous rendez cette relecture — cliquez pour le changer", Buttons.Bar, Buttons.Look.Calm);
            _readerButton.Tag = "review-reader";
            _readerButton.Margin = new Thickness(6, 0, 0, 0);
            _readerButton.Click += async delegate { await AskReader(true); };
            actions.Children.Add(_readerButton);
            _readerFilter = new ComboBox { Tag = "review-filter", MinWidth = 190, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
            ToolTip.SetTip(_readerFilter, "Les remarques de tous les relecteurs, ou d'un seul — et sa fiche");
            _readerFilter.SelectionChanged += delegate { if (!_loading) FilterChanged(); };
            actions.Children.Add(_readerFilter);
            _viewButton = Buttons.IconText("palette", "Affichage ▾", "Thème clair ou sombre, pages blanches, plein écran", Buttons.Bar, Buttons.Look.Calm);
            _viewButton.Tag = "review-view";
            _viewButton.Margin = new Thickness(6, 0, 0, 0);
            _viewButton.Click += delegate { ShowViewMenu(); };
            actions.Children.Add(_viewButton);
            _saveButton = Buttons.Text("Enregistrer", "Enregistrer la relecture dans son fichier (" + Ui.Keys("Ctrl+S") + ") — elle s'enregistre aussi toute seule", Buttons.Bar, Buttons.Look.Outline);
            _saveButton.Tag = "review-save";
            _saveButton.Margin = new Thickness(10, 0, 0, 0);
            _saveButton.Click += delegate { Save(true); };
            actions.Children.Add(_saveButton);
            _renderButton = Buttons.Text("Rendre ma relecture", "Marquer la relecture comme terminée et préparer le fichier à renvoyer à l'auteur", Buttons.Bar, Buttons.Look.Primary);
            _renderButton.Tag = "review-render";
            _renderButton.Margin = new Thickness(6, 0, 0, 0);
            _renderButton.Click += async delegate { await Render(); };
            actions.Children.Add(_renderButton);
            _reportButton = Buttons.Text("Reporter sur le texte courant…", "Poser ces remarques sur l'écrit tel qu'il est aujourd'hui dans le projet : chacune y cherche son passage (annulable)", Buttons.Bar, Buttons.Look.Primary);
            _reportButton.Tag = "review-report";
            _reportButton.Margin = new Thickness(10, 0, 0, 0);
            _reportButton.IsVisible = false;
            _reportButton.Click += delegate
            {
                var handler = ReportRequested;
                if (handler == null || _sending == null) return;
                handler(_sending, _filter == null ? new List<ReviewReturn>(_returns) : new List<ReviewReturn> { _filter }, _current == null ? null : _current.Id);
            };
            actions.Children.Add(_reportButton);
            bannerRow.Children.Add(actions);
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _title = new TextBlock { Foreground = Chrome.Ink, FontSize = 17, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _subtitle = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            titles.Children.Add(_title);
            titles.Children.Add(_subtitle);
            bannerRow.Children.Add(titles);
            _banner.Child = bannerRow;
            root.Children.Add(_banner);

            // ================================================== le pied
            var foot = new Border
            {
                [!Border.BackgroundProperty] = Skin.BarBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(14, 5, 14, 5)
            };
            DockPanel.SetDock(foot, Dock.Bottom);
            var footRow = new DockPanel();
            var zoom = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(zoom, Dock.Right);
            var zoomOut = Buttons.Text("−", "Réduire le texte", Buttons.Compact, Buttons.Look.Calm);
            zoomOut.Click += delegate { StepZoom(-10); };
            var zoomIn = Buttons.Text("+", "Agrandir le texte", Buttons.Compact, Buttons.Look.Calm);
            zoomIn.Click += delegate { StepZoom(10); };
            zoom.Children.Add(zoomOut);
            zoom.Children.Add(zoomIn);
            footRow.Children.Add(zoom);
            _progress = new TextBlock { Tag = "review-progress", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
            DockPanel.SetDock(_progress, Dock.Left);
            footRow.Children.Add(_progress);
            _status = new TextBlock { Tag = "review-status", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            footRow.Children.Add(_status);
            foot.Child = footRow;
            root.Children.Add(foot);

            // ================================================== le corps : trois volets, deux poignées
            // La liste des écrits et le volet des remarques se redimensionnent (02/12, Rémi : « sinon
            // ceux avec des petits écrans vont souffrir ») ; leurs largeurs sont retenues.
            var body = new Grid { Margin = new Thickness(12) };
            _leftColumn = new ColumnDefinition { Width = new GridLength(Math.Max(150, Math.Min(520, AppSettings.ReviewLeftWidth))), MinWidth = 150, MaxWidth = 520 };
            _rightColumn = new ColumnDefinition { Width = new GridLength(Math.Max(250, Math.Min(760, AppSettings.ReviewRightWidth))), MinWidth = 250, MaxWidth = 760 };
            body.ColumnDefinitions.Add(_leftColumn);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            body.ColumnDefinitions.Add(_rightColumn);
            foreach (var column in new[] { 1, 3 })
            {
                var splitter = new GridSplitter
                {
                    Tag = column == 1 ? "review-splitter-left" : "review-splitter-right",
                    Background = Brushes.Transparent,
                    ResizeDirection = GridResizeDirection.Columns,
                    Cursor = new Cursor(StandardCursorType.SizeWestEast),
                    Focusable = false
                };
                ToolTip.SetTip(splitter, "Glisser pour élargir ou resserrer ce volet");
                Grid.SetColumn(splitter, column);
                body.Children.Add(splitter);
            }

            // ---- à gauche : les écrits
            var left = new DockPanel();
            var leftHead = new TextBlock { Text = "Les écrits", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, Margin = new Thickness(2, 0, 0, 6) };
            DockPanel.SetDock(leftHead, Dock.Top);
            left.Children.Add(leftHead);
            _readBox = new CheckBox { Tag = "review-read", Content = "J'ai lu cet écrit", Margin = new Thickness(2, 8, 0, 0) };
            ToolTip.SetTip(_readBox, "Coché, l'écrit compte comme lu dans votre progression — l'auteur saura jusqu'où vous êtes allé.");
            DockPanel.SetDock(_readBox, Dock.Bottom);
            _readBox.IsCheckedChanged += delegate { if (!_loading) ToggleRead(); };
            left.Children.Add(_readBox);
            _list = new ListBox
            {
                Tag = "review-list",
                Background = Chrome.FieldBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Padding = new Thickness(0)
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
            _list.SelectionChanged += delegate
            {
                if (_loading) return;
                var index = _list.SelectedIndex;
                if (index >= 0 && index < _items.Count) Show(_items[index], -1);
            };
            left.Children.Add(_list);
            body.Children.Add(left);

            // ---- à droite : remarques, fiche
            var right = new DockPanel();
            Grid.SetColumn(right, 4);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(tabs, Dock.Top);
            _notesTab = Buttons.TextToggle("Remarques", "Les remarques posées sur cet écrit", Buttons.Bar, Buttons.Look.Outline);
            _notesTab.Tag = "review-tab-notes";
            _notesTab.Click += delegate { ShowTab(false); };
            _formTab = Buttons.TextToggle("Fiche de relecture", "La fiche jointe par l'auteur (" + Ui.Keys("Ctrl+Maj+F") + " pour y passer et en revenir)", Buttons.Bar, Buttons.Look.Outline);
            _formTab.Tag = "review-tab-form";
            _formTab.Margin = new Thickness(6, 0, 0, 0);
            _formTab.Click += delegate { ShowTab(true); };
            tabs.Children.Add(_notesTab);
            tabs.Children.Add(_formTab);
            right.Children.Add(tabs);
            var rightBody = new Panel();
            var notesHost = new StackPanel();
            _notesHead = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 8) };
            notesHost.Children.Add(_notesHead);
            _notes = new StackPanel { Tag = "review-notes" };
            notesHost.Children.Add(_notes);
            _notesScroll = new ScrollViewer { Content = notesHost, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            rightBody.Children.Add(_notesScroll);
            var formHost = new StackPanel { Margin = new Thickness(2, 0, 10, 0) };
            _noSheet = new TextBlock { Tag = "review-no-sheet", Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
            formHost.Children.Add(_noSheet);
            _form = new ReviewSheetForm();
            _form.Changed += delegate { MarkDirty(); };
            formHost.Children.Add(_form);
            _formScroll = new ScrollViewer { Content = formHost, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
            rightBody.Children.Add(_formScroll);
            right.Children.Add(rightBody);
            body.Children.Add(right);

            // ---- au centre : le texte
            var center = new DockPanel();
            Grid.SetColumn(center, 2);
            // Les natures passent à la ligne quand la fenêtre est étroite : aucune n'est jamais cachée.
            _kindBar = new WrapPanel { Tag = "review-kinds", Margin = new Thickness(0, 0, 0, 4) };
            DockPanel.SetDock(_kindBar, Dock.Top);
            var annotate = Buttons.IconText("add-annotation", "Annoter", Ui.WithKeys("Poser une remarque sur le passage sélectionné", "add-annotation"), Buttons.Bar, Buttons.Look.Primary);
            annotate.Tag = "review-annotate";
            annotate.Margin = new Thickness(0, 0, 4, 4);
            annotate.Click += delegate { Annotate(""); };
            _kindBar.Children.Add(annotate);
            foreach (var kind in ReviewKinds.All)
            {
                var k = kind;
                var button = new Button
                {
                    Tag = "review-kind",
                    Content = KindChip(k, false),
                    Padding = new Thickness(8, 0, 9, 0),
                    Height = Buttons.Bar,
                    Margin = new Thickness(0, 0, 4, 4),
                    Focusable = false
                };
                ToolTip.SetTip(button, "Annoter le passage sélectionné : " + ReviewKinds.Label(k).ToLower(CultureInfo.CurrentCulture));
                button.Click += delegate { Annotate(k); };
                _kindBar.Children.Add(button);
            }
            center.Children.Add(_kindBar);
            // Les outils de lecture, à la suite dans la même rangée : le marque-page (relecteur), la recherche (les deux emplois).
            var readTools = _kindBar;
            foreach (var child in _kindBar.Children) _annotateButtons.Add(child);
            _bookmarkButton = Buttons.IconTextToggle("push-pin-bold", "Marque-page", "Poser votre marque-page ici — ou le retirer s'il y est déjà. Un seul : à la prochaine ouverture, la relecture reprend là.", Buttons.Bar, Buttons.Look.Outline);
            _bookmarkButton.Tag = "review-bookmark-button";
            _bookmarkButton.Margin = new Thickness(0, 0, 4, 4);
            _bookmarkButton.Click += delegate { ToggleBookmark(); };
            readTools.Children.Add(_bookmarkButton);
            _bookmarkGo = Buttons.Text("Aller au marque-page", "Revenir à l'endroit où vous l'avez posé", Buttons.Bar, Buttons.Look.Calm);
            _bookmarkGo.Tag = "review-bookmark-go";
            _bookmarkGo.Margin = new Thickness(0, 0, 4, 4);
            _bookmarkGo.Click += delegate { GoToBookmark(); };
            readTools.Children.Add(_bookmarkGo);
            var find = Buttons.IconText("magnifying-glass-bold", "Rechercher", "Chercher un mot dans cet écrit (" + Ui.Keys("Ctrl+F") + ")", Buttons.Bar, Buttons.Look.Calm);
            find.Tag = "review-find";
            find.Margin = new Thickness(0, 0, 4, 4);
            find.Click += delegate { ShowSearch(); };
            readTools.Children.Add(find);
            // La recherche (Ctrl+F) : une barre qui ne paraît qu'à la demande.
            _searchBox = new TextBox { Tag = "review-search-box", Watermark = "Rechercher dans cet écrit", MinWidth = 200 };
            _searchBox.TextChanged += delegate { RunSearch(true); };
            _searchBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { StepSearch(e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift) ? -1 : 1); e.Handled = true; }
                else if (e.Key == Key.Escape) { HideSearch(); e.Handled = true; }
            };
            _searchCount = new TextBlock { Tag = "review-search-count", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            var searchPrevious = Buttons.Text("Précédent", "Occurrence précédente (" + Ui.Keys("Maj+Entrée") + ")", Buttons.Compact, Buttons.Look.Outline);
            searchPrevious.Click += delegate { StepSearch(-1); };
            var searchNext = Buttons.Text("Suivant", "Occurrence suivante (Entrée)", Buttons.Compact, Buttons.Look.Outline);
            searchNext.Margin = new Thickness(4, 0, 0, 0);
            searchNext.Click += delegate { StepSearch(1); };
            var searchClose = Buttons.Close("Fermer la recherche (Échap)");
            searchClose.Tag = "review-search-close";
            searchClose.Margin = new Thickness(8, 0, 0, 0);
            searchClose.Click += delegate { HideSearch(); };
            var searchRow = new DockPanel();
            var searchButtons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(searchButtons, Dock.Right);
            searchButtons.Children.Add(_searchCount);
            searchButtons.Children.Add(searchPrevious);
            searchButtons.Children.Add(searchNext);
            searchButtons.Children.Add(searchClose);
            searchRow.Children.Add(searchButtons);
            searchRow.Children.Add(_searchBox);
            _searchBar = new Border
            {
                Tag = "review-search",
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 8),
                IsVisible = false,
                Child = searchRow
            };
            DockPanel.SetDock(_searchBar, Dock.Top);
            center.Children.Add(_searchBar);
            _composed = new ComposedView { ReadOnly = true };
            _composed.ReadOnlyMenu = ExtendMenu;
            _composed.SelectionStateChanged += delegate { CaretMoved(); };
            Ui.OnSizeChanged(_composed, delegate { Ui.Post(DispatcherPriority.Loaded, new Action(PlaceBookmark)); });
            var paper = new Border { Child = _composed };
            Skin.Ground(paper);
            center.Children.Add(paper);
            body.Children.Add(center);
            root.Children.Add(body);

            // Les notifications (02/12, Rémi) : comme dans Marabook, « enregistré » glisse depuis la droite et s'efface.
            _toastHost = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 18, 46), Tag = "review-toasts" };
            var layers = new Panel();
            layers.Children.Add(root);
            layers.Children.Add(_toastHost);
            Content = layers;

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Handled) return;
                if (e.Key == Key.S && Ui.HasCommand(e.KeyModifiers) && !AuthorMode) { Save(true); e.Handled = true; return; }
                if (e.Key == Key.F && Ui.HasCommand(e.KeyModifiers) && e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift)) { ShowTab(!_formScroll.IsVisible); e.Handled = true; return; }
                if (e.Key == Key.F && Ui.HasCommand(e.KeyModifiers)) { ShowSearch(); e.Handled = true; return; }
                if (e.Key == Key.F11) { ToggleFullScreen(); e.Handled = true; return; }
                if (e.Key == Key.Escape && WindowState == WindowState.FullScreen) { ToggleFullScreen(); e.Handled = true; return; }
                if (Ui.IsAction(e, "add-annotation") && !AuthorMode) { Annotate(""); e.Handled = true; }
            };
            Closing += delegate
            {
                RememberPlace();
                if (!AuthorMode && _dirty) Save(false);
                // Le zoom choisi, la largeur des volets.
                AppSettings.ReviewLeftWidth = _leftColumn.ActualWidth > 0 ? _leftColumn.ActualWidth : AppSettings.ReviewLeftWidth;
                AppSettings.ReviewRightWidth = _rightColumn.ActualWidth > 0 ? _rightColumn.ActualWidth : AppSettings.ReviewRightWidth;
                AppSettings.Save();
                if (_saveTimer != null) _saveTimer.Stop();
            };
        }

        // ============================================================ ouvrir

        /// <summary>Le mode relecture sur un fichier .beta. Lève si le fichier ne se lit pas.</summary>
        public static ReviewWindow OpenReader(string path)
        {
            var package = BetaFile.Load(path);
            var window = new ReviewWindow();
            window.LoadReader(package, path);
            return window;
        }

        private void LoadReader(BetaPackage package, string path)
        {
            _package = package;
            _path = path;
            // On veut voir ce qu'on annote : le réglage de l'auteur (« masquer les annotations ») ne vaut pas ici.
            AppSettings.ShowAnnotations = true;
            List<BinderItem> items;
            _project = BetaFile.ToProject(package, out items);
            _items.Clear();
            _items.AddRange(items);
            var reading = package.Reading;
            if (string.IsNullOrWhiteSpace(reading.Reader))
                reading.Reader = !string.IsNullOrWhiteSpace(package.Reader) ? package.Reader : (AppSettings.ReviewerName ?? "");
            var fresh = string.IsNullOrEmpty(reading.StartedAt);
            if (fresh) reading.StartedAt = ReviewFlow.Now();
            package.PrefillHeader();

            Title = (string.IsNullOrEmpty(package.Title) ? "Relecture" : package.Title) + " — relecture";
            _title.Text = string.IsNullOrEmpty(package.Title) ? "Relecture" : package.Title;
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(package.Author)) parts.Add("de " + package.Author);
            parts.Add(package.Texts.Count == 1 ? "1 écrit" : package.Texts.Count + " écrits");
            parts.Add(package.Words.ToString("N0", CultureInfo.GetCultureInfo("fr-FR")) + " mots");
            if (!string.IsNullOrEmpty(package.Deadline)) parts.Add("à rendre avant le " + FormatDay(package.Deadline));
            _subtitle.Text = string.Join("  ·  ", parts.ToArray());
            _messageButton.IsVisible = !string.IsNullOrWhiteSpace(package.Message);
            _reportButton.IsVisible = false;
            _readerFilter.IsVisible = false;
            _saveButton.IsVisible = !package.NewerFormat;
            _renderButton.IsVisible = !package.NewerFormat;
            UpdateReaderButton();

            // La fiche : toujours un onglet, même quand l'auteur n'en a pas joint — on le dit, plutôt que de le cacher.
            _form.Load(package.Sheet, reading.Answers, package.NewerFormat, true);
            _formTab.Content = new TextBlock { Text = package.Sheet == null ? "Fiche de relecture" : package.Sheet.Name };
            _noSheet.IsVisible = package.Sheet == null;
            _noSheet.Text = "L'auteur n'a pas joint de fiche de relecture à cet envoi : vos remarques sur le texte suffisent.";
            _bookmarkButton.IsVisible = !package.NewerFormat;
            RebuildList();

            // La reprise : au marque-page s'il y en a un, sinon là où la lecture s'est arrêtée.
            var resumeItem = reading.HasBookmark ? reading.BookmarkItemId : reading.LastItemId;
            var resumeParagraph = reading.HasBookmark ? reading.BookmarkParagraph : reading.LastParagraph;
            var start = 0;
            for (var i = 0; i < _items.Count; i++) if (_items[i].Id == resumeItem) start = i;
            Opened += async delegate
            {
                if (_items.Count > 0)
                {
                    _loading = true;
                    _list.SelectedIndex = start;
                    _loading = false;
                    Show(_items[start], _items[start].Id == resumeItem ? resumeParagraph : -1);
                }
                ShowTab(false);
                UpdateProgress();
                if (package.NewerFormat)
                    Status("Ce fichier vient d'un Marabook plus récent : il s'ouvre en lecture seule. Mettez Marabook à jour pour annoter.");
                else if (reading.Rendered) Status("Relecture rendue le " + FormatDay(reading.ReturnedAt) + " — vous pouvez encore la compléter, puis la rendre de nouveau.");
                if (Program.Args != null && Launch.Parse(Program.Args).Unattended) return; // une sonde : pas de fenêtres d'accueil
                if (fresh && !package.NewerFormat)
                {
                    if (string.IsNullOrWhiteSpace(reading.Reader)) await AskReader(false);
                    if (!string.IsNullOrWhiteSpace(package.Message)) ShowMessage();
                }
            };
        }

        /// <summary>Les retours d'un envoi, sur le texte tel qu'il est parti.</summary>
        public static ReviewWindow OpenSending(Project project, ReviewSending sending, ReviewReturn filter)
        {
            var window = new ReviewWindow();
            window.LoadSending(project, sending, filter);
            return window;
        }

        private void LoadSending(Project project, ReviewSending sending, ReviewReturn filter)
        {
            _authorProject = project;
            _project = project;
            _sending = sending;
            _returns = ReviewFlow.ReturnsOf(project, sending.Id);
            _filter = filter != null && _returns.Contains(filter) ? filter : null;
            Title = "Retours de relecture — " + sending.Title;
            _title.Text = sending.Title;
            _subtitle.Text = "Le texte tel qu'il est parti le " + FormatDay(sending.Date) + "  ·  "
                + (_returns.Count == 0 ? "aucun retour" : _returns.Count == 1 ? "1 retour" : _returns.Count + " retours") + "  ·  lecture seule";
            _messageButton.IsVisible = false;
            _readerButton.IsVisible = false;
            _saveButton.IsVisible = false;
            _renderButton.IsVisible = false;
            _reportButton.IsVisible = _returns.Count > 0;
            foreach (var button in _annotateButtons) button.IsVisible = false;
            _readBox.IsVisible = false;
            _bookmarkButton.IsVisible = false;
            _bookmarkGo.IsVisible = false;
            _loading = true;
            _readerFilter.Items.Clear();
            _readerFilter.Items.Add(_returns.Count > 1 ? "Tous les relecteurs" : "Tous les retours");
            foreach (var r in _returns) _readerFilter.Items.Add(r.DisplayReader + " — " + ReviewFlow.Describe(r));
            _readerFilter.SelectedIndex = _filter == null ? 0 : _returns.IndexOf(_filter) + 1;
            _readerFilter.IsVisible = _returns.Count > 0;
            _loading = false;
            _formTab.Content = new TextBlock { Text = sending.Sheet == null ? "Fiche de relecture" : sending.Sheet.Name };
            BuildOverlays();
            RebuildList();
            LoadAuthorForm();
            Opened += delegate
            {
                if (_items.Count > 0)
                {
                    _loading = true;
                    _list.SelectedIndex = 0;
                    _loading = false;
                    Show(_items[0], -1);
                }
                ShowTab(false);
                UpdateProgress();
            };
        }

        /// <summary>Un porteur SYNTHÉTIQUE par écrit envoyé : le document de la version d'envoi, les
        /// remarques des retours retenus posées dessus. Jamais dans le projet, jamais commité.</summary>
        private void BuildOverlays()
        {
            var chosen = _filter == null ? _returns : new List<ReviewReturn> { _filter };
            var currentId = _current == null ? null : _current.Id;
            _items.Clear();
            _current = null;
            foreach (var sent in _sending.Texts)
            {
                var snapshot = ReviewFlow.SnapshotOf(_authorProject, sent);
                if (snapshot == null) continue;
                _items.Add(new BinderItem
                {
                    Id = sent.ItemId,
                    Kind = ItemKind.Text,
                    Title = sent.Title,
                    Document = ReviewFlow.Overlay(snapshot.Document, sent.ItemId, chosen, _sending.Id)
                });
            }
            if (currentId != null)
                foreach (var item in _items) if (item.Id == currentId) _current = item;
        }

        private void FilterChanged()
        {
            var index = _readerFilter.SelectedIndex;
            _filter = index > 0 && index - 1 < _returns.Count ? _returns[index - 1] : null;
            var keep = _current == null ? 0 : Math.Max(0, _items.FindIndex(delegate(BinderItem i) { return i.Id == _current.Id; }));
            BuildOverlays();
            RebuildList();
            LoadAuthorForm();
            if (_items.Count == 0) return;
            keep = Math.Min(keep, _items.Count - 1);
            _loading = true;
            _list.SelectedIndex = keep;
            _loading = false;
            _current = null;
            Show(_items[keep], -1);
            UpdateProgress();
        }

        private void LoadAuthorForm()
        {
            if (_sending.Sheet == null)
            {
                _form.Load(null, null, true);
                _noSheet.Text = "Cet envoi est parti sans fiche de relecture.";
                _noSheet.IsVisible = true;
                return;
            }
            var chosen = _filter ?? (_returns.Count == 1 ? _returns[0] : null);
            if (chosen == null || chosen.Answers == null)
            {
                _form.Load(null, null, true);
                _noSheet.Text = chosen == null
                    ? "Choisissez un relecteur en haut de la fenêtre pour lire sa fiche."
                    : chosen.DisplayReader + " n'a pas rempli de fiche.";
                _noSheet.IsVisible = true;
                return;
            }
            _noSheet.IsVisible = false;
            _form.Load(_sending.Sheet, chosen.Answers.Clone(), true);
        }

        // ============================================================ la liste des écrits

        private void RebuildList()
        {
            _loading = true;
            var selected = _list.SelectedIndex;
            _list.Items.Clear();
            foreach (var item in _items) _list.Items.Add(BuildRow(item));
            if (selected >= 0 && selected < _items.Count) _list.SelectedIndex = selected;
            _loading = false;
        }

        private ListBoxItem BuildRow(BinderItem item)
        {
            var row = new DockPanel { Margin = new Thickness(2, 3, 2, 3) };
            var count = item.Document.AnnotationOrder(false).Count;
            var badge = new Border
            {
                Background = count > 0 ? Chrome.AccentTint : Brushes.Transparent,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 0, 7, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = count > 0 ? count.ToString() : "", FontSize = 11, Foreground = Chrome.AccentStrong }
            };
            ToolTip.SetTip(badge, count == 0 ? null : count == 1 ? "1 remarque" : count + " remarques");
            DockPanel.SetDock(badge, Dock.Right);
            row.Children.Add(badge);
            if (!AuthorMode && _package.Reading.HasBookmark && _package.Reading.BookmarkItemId == item.Id)
            {
                var pin = Icons.Make("push-pin-bold", 12, Chrome.Accent);
                pin.Margin = new Thickness(0, 0, 6, 0);
                pin.VerticalAlignment = VerticalAlignment.Center;
                pin.Tag = "review-row-bookmark";
                ToolTip.SetTip(pin, "Votre marque-page est dans cet écrit");
                DockPanel.SetDock(pin, Dock.Right);
                row.Children.Add(pin);
            }
            var read = !AuthorMode && _package.Reading.ReadItems.Contains(item.Id);
            var readByAll = AuthorMode && ReadBy(item.Id) > 0;
            var mark = new TextBlock
            {
                Text = read || readByAll ? "✓" : "",
                Width = 16,
                Foreground = Chrome.Ok,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (AuthorMode && readByAll) ToolTip.SetTip(mark, ReadBy(item.Id) + " relecteur" + (ReadBy(item.Id) > 1 ? "s disent" : " dit") + " l'avoir lu");
            DockPanel.SetDock(mark, Dock.Left);
            row.Children.Add(mark);
            row.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(item.Title) ? "(sans titre)" : item.Title,
                Foreground = Chrome.Ink,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
            return new ListBoxItem { Content = row, Tag = item.Id, Padding = new Thickness(6, 3, 6, 3) };
        }

        private int ReadBy(string itemId)
        {
            var count = 0;
            foreach (var r in _filter == null ? _returns : new List<ReviewReturn> { _filter })
                if (r.ReadItems.Contains(itemId)) count++;
            return count;
        }

        private void RefreshRow(BinderItem item)
        {
            var index = _items.IndexOf(item);
            if (index < 0 || index >= _list.Items.Count) return;
            _loading = true;
            var selected = _list.SelectedIndex;
            _list.Items[index] = BuildRow(item);
            _list.SelectedIndex = selected;
            _loading = false;
        }

        // ============================================================ le texte

        private void Show(BinderItem item, int paragraph)
        {
            if (item == null) return;
            if (_current != null && _current != item) RememberPlace();
            _current = item;
            _activeNote = null;
            _composed.Detach();
            _composed.SetZoom(AppSettings.Zoom / 100.0);
            StyleSheet styles;
            PageSetup page;
            if (AuthorMode)
            {
                var real = _authorProject.FindById(item.Id);
                styles = real != null ? _authorProject.Styles.EffectiveFor(real) : _authorProject.Styles;
                page = real != null ? BookInfo.CountingPageFor(real, _authorProject) : _authorProject.Page;
            }
            else
            {
                styles = _project.Styles;
                page = _project.Page;
            }
            _composed.Attach(item, styles, page, _project);
            if (paragraph >= 0 && paragraph < item.Document.Paragraphs.Count) _composed.SelectRange(paragraph, 0, 0);
            else _composed.ScrollToTop(false);
            _loading = true;
            _readBox.IsChecked = !AuthorMode && _package.Reading.ReadItems.Contains(item.Id);
            _loading = false;
            RebuildNotes();
            _matches.Clear();
            _matchIndex = -1;
            if (_searchBar.IsVisible) RunSearch(false);
            SyncBookmark();
            Ui.Post(DispatcherPriority.Loaded, new Action(PlaceBookmark));
        }

        /// <summary>Le paragraphe où l'on EST : celui du caret s'il est à l'écran, sinon le premier
        /// visible — qui lit sans cliquer n'a pas de caret là où il lit.</summary>
        private int ReadingParagraph()
        {
            var visible = _composed.FirstVisibleParagraph();
            var caret = _composed.CaretParagraphIndex;
            if (visible < 0) return Math.Max(0, caret);
            return caret >= visible && caret <= visible + 40 ? caret : visible;
        }

        private void RememberPlace()
        {
            if (AuthorMode || _package == null || _current == null || _package.NewerFormat) return;
            var reading = _package.Reading;
            var paragraph = ReadingParagraph();
            if (reading.LastItemId == _current.Id && reading.LastParagraph == paragraph) return;
            reading.LastItemId = _current.Id;
            reading.LastParagraph = paragraph;
            _dirty = true; // enregistré à la prochaine occasion, sans relancer la minuterie pour un simple déplacement
        }

        private void StepZoom(int step)
        {
            AppSettings.Zoom = Math.Max(50, Math.Min(300, AppSettings.Zoom + step));
            _composed.SetZoom(AppSettings.Zoom / 100.0);
            Ui.Post(DispatcherPriority.Loaded, new Action(PlaceBookmark));
        }

        // ============================================================ le marque-page

        /// <summary>LE MARQUE-PAGE (02/12, Rémi) : UN marqueur, posé ou retiré d'un bouton. Posé ailleurs,
        /// il se déplace ici ; posé ici, il s'en va. La relecture rouvre dessus.</summary>
        private void ToggleBookmark()
        {
            if (AuthorMode || _package == null || _package.NewerFormat || _current == null) { SyncBookmark(); return; }
            var reading = _package.Reading;
            var paragraph = ReadingParagraph();
            if (reading.HasBookmark && reading.BookmarkItemId == _current.Id && reading.BookmarkParagraph == paragraph)
            {
                reading.BookmarkItemId = "";
                reading.BookmarkParagraph = -1;
                Status("Marque-page retiré.");
            }
            else
            {
                var moved = reading.HasBookmark;
                reading.BookmarkItemId = _current.Id;
                reading.BookmarkParagraph = paragraph;
                Status(moved ? "Marque-page déplacé ici." : "Marque-page posé : la relecture reprendra ici.");
            }
            SyncBookmark();
            PlaceBookmark();
            RebuildList();
            MarkDirty();
        }

        private void GoToBookmark()
        {
            if (AuthorMode || _package == null || !_package.Reading.HasBookmark) return;
            var reading = _package.Reading;
            var index = _items.FindIndex(delegate(BinderItem i) { return i.Id == reading.BookmarkItemId; });
            if (index < 0) return;
            if (_current != _items[index])
            {
                _loading = true;
                _list.SelectedIndex = index;
                _loading = false;
                Show(_items[index], reading.BookmarkParagraph);
            }
            else if (reading.BookmarkParagraph < _current.Document.Paragraphs.Count) _composed.SelectRange(reading.BookmarkParagraph, 0, 0);
        }

        /// <summary>Le bouton dit si le marque-page est dans l'écrit ouvert ; « Aller au marque-page » ne paraît que s'il y en a un.</summary>
        private void SyncBookmark()
        {
            var has = !AuthorMode && _package != null && _package.Reading.HasBookmark;
            _bookmarkButton.IsChecked = has && _current != null && _package.Reading.BookmarkItemId == _current.Id;
            _bookmarkGo.IsVisible = has;
        }

        /// <summary>Le ruban du marque-page, dans la marge gauche de la page, à la hauteur de son paragraphe.</summary>
        private void PlaceBookmark()
        {
            var layer = _composed.AnnotationBubbleLayer;
            if (layer == null) return;
            for (var i = layer.Children.Count - 1; i >= 0; i--)
                if ("review-bookmark".Equals(layer.Children[i].Tag)) layer.Children.RemoveAt(i);
            if (AuthorMode || _package == null || _current == null) return;
            var reading = _package.Reading;
            if (!reading.HasBookmark || reading.BookmarkItemId != _current.Id) return;
            var y = _composed.ParagraphAnchorY(reading.BookmarkParagraph);
            if (y < 0) return;
            var ribbon = new Avalonia.Controls.Shapes.Path
            {
                Tag = "review-bookmark",
                Data = Geometry.Parse("M0,0 L14,0 L14,22 L7,16 L0,22 Z"),
                Fill = Chrome.Accent,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(ribbon, 10);
            Canvas.SetTop(ribbon, y - 2);
            layer.Children.Add(ribbon);
        }

        internal bool BookmarkShownForProbe
        {
            get
            {
                foreach (var child in _composed.AnnotationBubbleLayer.Children) if ("review-bookmark".Equals(child.Tag)) return true;
                return false;
            }
        }
        internal void ToggleBookmarkForProbe() { ToggleBookmark(); }
        internal ToggleButton BookmarkButtonForProbe { get { return _bookmarkButton; } }

        // ============================================================ la recherche (Ctrl+F)

        private void ShowSearch()
        {
            _searchBar.IsVisible = true;
            _searchBox.Focus();
            _searchBox.SelectAll();
            RunSearch(false);
        }

        private void HideSearch()
        {
            _searchBar.IsVisible = false;
            _composed.FocusSurface();
        }

        /// <summary>Cherche le texte tapé dans l'écrit ouvert — sans égard à la casse — et va à la première
        /// occurrence à partir d'où on lit (jump), ou garde la place.</summary>
        private void RunSearch(bool jump)
        {
            _matches.Clear();
            _matchIndex = -1;
            var query = _searchBox.Text ?? "";
            if (_current != null && query.Length > 0)
                _matches.AddRange(PivotSearch.FindAll(_current.Document, query, false, false));
            if (_matches.Count > 0 && jump)
            {
                var from = ReadingParagraph();
                _matchIndex = _matches.FindIndex(delegate(PivotSearch.Match m) { return m.ParagraphIndex >= from; });
                if (_matchIndex < 0) _matchIndex = 0;
                RevealMatch();
            }
            UpdateSearchCount();
        }

        private void StepSearch(int step)
        {
            if (_matches.Count == 0) { RunSearch(true); return; }
            _matchIndex = _matchIndex < 0 ? (step > 0 ? 0 : _matches.Count - 1) : (_matchIndex + step + _matches.Count) % _matches.Count;
            RevealMatch();
            UpdateSearchCount();
        }

        private void RevealMatch()
        {
            if (_matchIndex < 0 || _matchIndex >= _matches.Count) return;
            var match = _matches[_matchIndex];
            _loading = true; // la sélection de l'occurrence n'ouvre pas la remarque qu'elle traverse
            _composed.SelectRange(match.ParagraphIndex, match.Start, match.Start + match.Length);
            _loading = false;
        }

        private void UpdateSearchCount()
        {
            var query = _searchBox.Text ?? "";
            _searchCount.Text = query.Length == 0 ? "" : _matches.Count == 0 ? "Introuvable dans cet écrit"
                : (_matchIndex >= 0 ? (_matchIndex + 1) + " sur " : "") + _matches.Count + (_matches.Count > 1 ? " occurrences" : " occurrence");
        }

        internal void SearchForProbe(string text) { ShowSearch(); _searchBox.Text = text; }
        internal void StepSearchForProbe(int step) { StepSearch(step); }
        internal string SearchCountForProbe { get { return _searchCount.Text; } }
        internal bool SearchShownForProbe { get { return _searchBar.IsVisible; } }

        // ============================================================ l'affichage

        private void ToggleFullScreen()
        {
            WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
        }

        /// <summary>« Affichage ▾ » : le thème clair ou sombre de Marabook, les pages blanches sous le thème
        /// sombre, le plein écran — les réglages d'apparence de base, sans quitter la relecture.</summary>
        private void ShowViewMenu()
        {
            var menu = new ContextMenu { PlacementTarget = _viewButton, Placement = PlacementMode.Bottom };
            var light = new MenuItem { Header = "Thème clair", ToggleType = MenuItemToggleType.Radio, IsChecked = !AppSettings.DarkTheme, Tag = "review-view-light" };
            light.Click += delegate { SetLook(false, AppSettings.WhitePaperInDark); };
            var dark = new MenuItem { Header = "Thème sombre", ToggleType = MenuItemToggleType.Radio, IsChecked = AppSettings.DarkTheme, Tag = "review-view-dark" };
            dark.Click += delegate { SetLook(true, AppSettings.WhitePaperInDark); };
            var paper = new MenuItem { Header = "Pages blanches sous le thème sombre", ToggleType = MenuItemToggleType.CheckBox, IsChecked = AppSettings.WhitePaperInDark, IsEnabled = AppSettings.DarkTheme };
            paper.Click += delegate { SetLook(AppSettings.DarkTheme, !AppSettings.WhitePaperInDark); };
            var full = new MenuItem { Header = WindowState == WindowState.FullScreen ? "Quitter le plein écran" : "Plein écran", InputGesture = new KeyGesture(Key.F11) };
            full.Click += delegate { ToggleFullScreen(); };
            menu.Items.Add(light);
            menu.Items.Add(dark);
            menu.Items.Add(paper);
            menu.Items.Add(new Separator());
            menu.Items.Add(full);
            Ui.ShowMenu(menu, _viewButton);
        }

        internal void SetLookForProbe(bool dark, bool whitePaper) { SetLook(dark, whitePaper); }

        private void SetLook(bool dark, bool whitePaper)
        {
            AppSettings.DarkTheme = dark;
            AppSettings.WhitePaperInDark = whitePaper;
            // À côté de la fenêtre principale, c'est elle qui applique (ses vues ont leurs propres retouches) ; seule, on applique ici.
            var main = App.MainWindowOrNull as MainWindow;
            if (main != null) main.ApplyAppearanceFromOutside();
            else
            {
                Chrome.Toggle(dark);
                App.ApplyTheme(dark);
            }
            AppSettings.Save();
            // Ce qui fige ses teintes à la fabrication se refait.
            RebuildList();
            RebuildNotes();
            _composed.RedrawPages();
            _composed.RefreshCaretNow();
            PlaceBookmark();
        }

        // ============================================================ les notifications

        /// <summary>La carte qui glisse depuis la droite et s'efface seule, comme dans Marabook.</summary>
        private void Toast(string kicker, string title, string detail)
        {
            var text = new StackPanel { MaxWidth = 320 };
            text.Children.Add(new TextBlock { Text = kicker, Foreground = Chrome.SoftText, FontSize = 10, FontWeight = FontWeight.SemiBold });
            text.Children.Add(new TextBlock { Text = title, Foreground = Chrome.Ink, FontSize = 14, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(detail)) text.Children.Add(new TextBlock { Text = detail, Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap });
            var toast = new Border
            {
                Tag = "review-toast",
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 16, 10),
                Margin = new Thickness(0, 8, 0, 0),
                BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 2, Blur = 14, Color = Color.FromArgb(0x4D, 0, 0, 0) }),
                Opacity = 0,
                IsHitTestVisible = false,
                Child = text
            };
            _toastHost.Children.Add(toast);
            LastToastForProbe = kicker + " | " + title;
            Ui.SlideIn(toast, 60, 0, 320);
            Ui.FadeOutLater(toast, 3, 600, delegate { _toastHost.Children.Remove(toast); });
        }

        internal string LastToastForProbe;

        private void ToggleRead()
        {
            if (AuthorMode || _current == null) return;
            var read = _package.Reading.ReadItems;
            if (_readBox.IsChecked == true) { if (!read.Contains(_current.Id)) read.Add(_current.Id); }
            else read.Remove(_current.Id);
            RefreshRow(_current);
            UpdateProgress();
            MarkDirty();
        }

        // ============================================================ les remarques

        private static Control KindChip(string kind, bool small)
        {
            var known = ReviewKinds.Known(kind);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Ellipse
            {
                Width = small ? 8 : 9,
                Height = small ? 8 : 9,
                Fill = new SolidColorBrush(Color.Parse(ReviewKinds.Color(known ? kind : ""))),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 5, 0)
            });
            row.Children.Add(new TextBlock { Text = known ? ReviewKinds.Label(kind) : "Remarque", FontSize = small ? 11 : 12, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private void ExtendMenu(ContextMenu menu)
        {
            if (AuthorMode || _package == null || _package.NewerFormat || _current == null) return;
            var has = _composed.HasSelectionToRead;
            menu.Items.Add(new Separator());
            var plain = new MenuItem { Header = "Annoter", IsEnabled = has, Tag = "review-menu-annotate" };
            plain.Click += delegate { Annotate(""); };
            menu.Items.Add(plain);
            var kinds = new MenuItem { Header = "Annoter comme", IsEnabled = has };
            foreach (var kind in ReviewKinds.All)
            {
                var k = kind;
                var entry = new MenuItem { Header = ReviewKinds.Label(k) };
                entry.Click += delegate { Annotate(k); };
                kinds.Items.Add(entry);
            }
            menu.Items.Add(kinds);
        }

        /// <summary>Pose une remarque sur la sélection, de cette nature ("" = sans nature).</summary>
        private void Annotate(string kind)
        {
            if (AuthorMode || _current == null || _package == null || _package.NewerFormat) return;
            if (!_composed.HasSelectionToRead)
            {
                Status("Sélectionnez d'abord le passage à annoter.");
                return;
            }
            var annotation = new Annotation { Created = ReviewFlow.Now(), Kind = kind ?? "" };
            if (!_composed.AnnotateSelection(annotation.Id)) return;
            _current.Document.Annotations.Add(annotation);
            _composed.RefreshAnnotation(annotation.Id);
            _activeNote = annotation.Id;
            ShowTab(false);
            RebuildNotes();
            RefreshRow(_current);
            UpdateProgress();
            MarkDirty();
            Status("Remarque posée — écrivez votre commentaire à droite.");
        }

        private void DeleteNote(Annotation annotation)
        {
            if (AuthorMode || _current == null) return;
            _composed.ClearAnnotation(annotation.Id);
            _current.Document.Annotations.Remove(annotation);
            if (_activeNote == annotation.Id) _activeNote = null;
            RebuildNotes();
            RefreshRow(_current);
            UpdateProgress();
            MarkDirty();
        }

        /// <summary>Le caret est entré dans un passage annoté : sa remarque s'ouvre.</summary>
        private void CaretMoved()
        {
            if (_current == null || _loading) return;
            var id = _composed.AnnotationAtCaret();
            if (id == null || id == _activeNote || _current.Document.FindAnnotation(id) == null) return;
            _activeNote = id;
            RebuildNotes();
        }

        private void RebuildNotes()
        {
            _notes.Children.Clear();
            TextBox focus = null;
            Control active = null;
            if (_current == null) { _notesHead.Text = ""; return; }
            var order = _current.Document.AnnotationOrder(false);
            _notesHead.Text = order.Count == 0
                ? (AuthorMode ? "Aucune remarque sur cet écrit." : "Aucune remarque sur cet écrit. Sélectionnez un passage, puis « Annoter » — ou clic droit.")
                : order.Count == 1 ? "1 remarque sur cet écrit." : order.Count + " remarques sur cet écrit.";
            foreach (var id in order)
            {
                var annotation = _current.Document.FindAnnotation(id);
                if (annotation == null) continue;
                // Côté auteur : une annotation de l'auteur lui-même, restée dans la version d'envoi, n'est pas un retour.
                if (AuthorMode && string.IsNullOrEmpty(annotation.Source)) continue;
                TextBox editor;
                var card = BuildNote(annotation, out editor);
                _notes.Children.Add(card);
                if (annotation.Id == _activeNote) { active = card; focus = editor; }
            }
            if (active != null)
            {
                var card = active;
                var box = focus;
                Ui.Post(DispatcherPriority.Loaded, delegate
                {
                    card.BringIntoView();
                    if (box != null && string.IsNullOrEmpty(box.Text)) box.Focus();
                });
            }
        }

        private Control BuildNote(Annotation annotation, out TextBox editor)
        {
            editor = null;
            var active = annotation.Id == _activeNote;
            var panel = new StackPanel();
            var head = new DockPanel();
            if (AuthorMode && !string.IsNullOrEmpty(annotation.Author))
            {
                var who = new TextBlock { Text = annotation.Author, FontSize = 11, Foreground = Chrome.SoftText, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(who, Dock.Right);
                head.Children.Add(who);
            }
            head.Children.Add(KindChip(annotation.Kind, true));
            panel.Children.Add(head);
            var excerpt = (_current.Document.AnnotatedText(annotation.Id) ?? "").Replace('\n', ' ').Trim();
            if (excerpt.Length > 90) excerpt = excerpt.Substring(0, 90) + "…";
            panel.Children.Add(new TextBlock
            {
                Text = "« " + excerpt + " »",
                Foreground = Chrome.SoftText,
                FontStyle = FontStyle.Italic,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 34,
                Margin = new Thickness(0, 3, 0, 0)
            });
            if (active && !AuthorMode && !_package.NewerFormat)
            {
                var box = new TextBox
                {
                    Tag = "review-note-text",
                    Text = annotation.Text,
                    TextWrapping = TextWrapping.Wrap,
                    AcceptsReturn = true,
                    MinHeight = 56,
                    Watermark = "Votre remarque",
                    Margin = new Thickness(0, 6, 0, 0)
                };
                box.TextChanged += delegate
                {
                    if (annotation.Text == (box.Text ?? "")) return;
                    annotation.Text = box.Text ?? "";
                    MarkDirty();
                };
                panel.Children.Add(box);
                editor = box;
                var kinds = new ComboBox { Tag = "review-note-kind", Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
                kinds.Items.Add("Sans nature");
                foreach (var kind in ReviewKinds.All) kinds.Items.Add(ReviewKinds.Label(kind));
                kinds.SelectedIndex = Array.IndexOf(ReviewKinds.All, annotation.Kind) + 1;
                kinds.SelectionChanged += delegate
                {
                    var index = kinds.SelectedIndex;
                    var kind = index <= 0 ? "" : ReviewKinds.All[index - 1];
                    if (annotation.Kind == kind) return;
                    annotation.Kind = kind;
                    MarkDirty();
                    RebuildNotes();
                };
                var row = new DockPanel();
                var remove = Buttons.Text("Supprimer", "Retirer cette remarque", Buttons.Compact, Buttons.Look.Calm);
                remove.Tag = "review-note-delete";
                remove.Margin = new Thickness(6, 6, 0, 0);
                remove.Focusable = true; // le clavier reste dans la carte : le clic ne tombe pas dans le vide
                remove.Click += delegate { DeleteNote(annotation); };
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                row.Children.Add(kinds);
                panel.Children.Add(row);
            }
            else
                panel.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(annotation.Text) ? "(sans commentaire)" : annotation.Text.Trim(),
                    Foreground = string.IsNullOrWhiteSpace(annotation.Text) ? Chrome.FaintText : Chrome.Ink,
                    FontStyle = string.IsNullOrWhiteSpace(annotation.Text) ? FontStyle.Italic : FontStyle.Normal,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });

            var color = new SolidColorBrush(Color.Parse(ReviewKinds.Color(ReviewKinds.Known(annotation.Kind) ? annotation.Kind : "")));
            var card = new Border
            {
                Tag = "review-note",
                Background = active ? Chrome.FieldBg : Chrome.CardBg,
                BorderBrush = active ? color : Chrome.Border,
                BorderThickness = new Thickness(3, 1, 1, 1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(9, 6, 9, 8),
                Margin = new Thickness(0, 0, 10, 8),
                Cursor = active ? null : new Cursor(StandardCursorType.Hand),
                Child = panel
            };
            if (!active) card.BorderBrush = new SolidColorBrush(color.Color, 0.55);
            card.PointerPressed += delegate
            {
                if (_activeNote == annotation.Id) return;
                _activeNote = annotation.Id;
                _loading = true; // GoToAnnotation déplace le caret : pas de reconstruction en cascade
                _composed.GoToAnnotation(annotation.Id);
                _loading = false;
                RebuildNotes();
            };
            return card;
        }

        // ============================================================ onglets, états

        private void ShowTab(bool form)
        {
            _notesTab.IsChecked = !form;
            _formTab.IsChecked = form;
            _notesScroll.IsVisible = !form;
            _formScroll.IsVisible = form;
        }

        private void Status(string text)
        {
            _status.Text = text ?? "";
        }

        private void UpdateProgress()
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (AuthorMode)
            {
                var total = 0;
                foreach (var item in _items)
                    foreach (var id in item.Document.AnnotationOrder(false))
                    {
                        var annotation = item.Document.FindAnnotation(id);
                        if (annotation != null && !string.IsNullOrEmpty(annotation.Source)) total++;
                    }
                _progress.Text = total == 0 ? "Aucune remarque" : total == 1 ? "1 remarque" : total.ToString("N0", fr) + " remarques";
                return;
            }
            var read = 0;
            foreach (var item in _items) if (_package.Reading.ReadItems.Contains(item.Id)) read++;
            var notes = _package.NoteCount;
            _progress.Text = (read == 0 ? "Aucun écrit lu" : read == 1 ? "1 écrit lu" : read + " écrits lus") + " sur " + _items.Count
                + "  ·  " + (notes == 0 ? "aucune remarque" : notes == 1 ? "1 remarque" : notes.ToString("N0", fr) + " remarques");
        }

        private void UpdateReaderButton()
        {
            var name = _package == null ? "" : (_package.Reading.Reader ?? "").Trim();
            _readerButton.Content = new TextBlock { Text = name.Length == 0 ? "Relecteur : (dites-nous qui vous êtes)" : "Relecteur : " + name };
        }

        private static string FormatDay(string date)
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                return parsed.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));
            return date ?? "";
        }

        private async Task AskReader(bool always)
        {
            if (_package == null || _package.NewerFormat) return;
            var current = (_package.Reading.Reader ?? "").Trim();
            if (!always && current.Length > 0) return;
            var name = await InputDialog.Ask(this, "Qui relit ?", "Votre nom, tel que l'auteur le lira à côté de vos remarques :", current);
            if (name == null) return;
            _package.Reading.Reader = name;
            AppSettings.ReviewerName = name;
            AppSettings.Save();
            UpdateReaderButton();
            MarkDirty();
        }

        private void ShowMessage()
        {
            if (_package == null || string.IsNullOrWhiteSpace(_package.Message)) return;
            var who = string.IsNullOrEmpty(_package.Author) ? "L'auteur vous écrit :" : _package.Author + " vous écrit :";
            MessageDialog.Show(this, who + "\n\n" + _package.Message.Trim(), "Le mot de l'auteur", MessageButtons.OK, MessageIcon.Information);
        }

        // ============================================================ enregistrer, rendre

        private void MarkDirty()
        {
            if (AuthorMode || _package == null || _package.NewerFormat) return;
            _dirty = true;
            if (_saveTimer == null)
            {
                _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _saveTimer.Tick += delegate { _saveTimer.Stop(); if (_dirty) Save(false); };
            }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        /// <summary>Écrit la relecture dans son fichier. Vrai si c'est fait.</summary>
        private bool Save(bool announce)
        {
            if (AuthorMode || _package == null || _package.NewerFormat || string.IsNullOrEmpty(_path)) return false;
            RememberPlace();
            try
            {
                _package.Reading.SavedAt = ReviewFlow.Now();
                BetaFile.Save(_package, _path);
                _dirty = false;
                Status("Enregistré à " + DateTime.Now.ToString("HH:mm") + " dans « " + System.IO.Path.GetFileName(_path) + " ».");
                // La notification, pour un enregistrement DEMANDÉ — jamais pour l'automatique, comme dans Marabook.
                if (announce) Toast("Relecture enregistrée", string.IsNullOrEmpty(_package.Title) ? "Relecture" : _package.Title, System.IO.Path.GetFileName(_path) + " · " + DateTime.Now.ToString("HH:mm"));
                return true;
            }
            catch (Exception error)
            {
                Status("Enregistrement impossible : " + error.Message);
                if (announce)
                    MessageDialog.Show(this, "La relecture n'a pas pu être enregistrée dans « " + _path + " » :\n" + error.Message
                        + "\n\nVos remarques sont toujours à l'écran : essayez d'enregistrer de nouveau, ou « Rendre ma relecture » pour l'écrire ailleurs.",
                        "Relecture", MessageButtons.OK, MessageIcon.Error);
                return false;
            }
        }

        private async Task<int> Choose(string text, string[] labels, int primary, MessageIcon icon)
        {
            if (ChoiceForProbe != null) return ChoiceForProbe(text);
            return await MessageDialog.ShowChoices(this, text, "Rendre ma relecture", icon, labels, primary);
        }

        /// <summary>« Rendre ma relecture » : ce qui manque à la fiche est dit — jamais bloquant —, la
        /// relecture est marquée rendue et enregistrée, puis proposée sous un nom parlant à renvoyer.</summary>
        private async Task Render()
        {
            if (AuthorMode || _package == null || _package.NewerFormat) return;
            var reading = _package.Reading;
            if (string.IsNullOrWhiteSpace(reading.Reader) && ChoiceForProbe == null) await AskReader(false);
            var notes = _package.NoteCount;
            var summary = "Votre relecture : " + (notes == 0 ? "aucune remarque" : notes == 1 ? "1 remarque" : notes + " remarques");
            var unread = 0;
            foreach (var item in _items) if (!reading.ReadItems.Contains(item.Id)) unread++;
            if (unread > 0) summary += ", " + (unread == 1 ? "1 écrit pas encore coché « lu »" : unread + " écrits pas encore cochés « lus »");
            summary += ".";
            var missing = ReviewMath.Missing(_package.Sheet, reading.Answers);
            int choice;
            if (missing.Count > 0)
            {
                var names = new List<string>();
                for (var i = 0; i < missing.Count && i < 6; i++) names.Add("— " + missing[i].Title);
                if (missing.Count > 6) names.Add("— … et " + (missing.Count - 6) + " autre" + (missing.Count - 6 > 1 ? "s" : ""));
                choice = await Choose(summary + "\n\nLa fiche n'est pas complète :\n" + string.Join("\n", names.ToArray())
                    + "\n\nVous pouvez la rendre telle quelle.", new[] { "Rendre quand même", "Compléter la fiche" }, 1, MessageIcon.Question);
                if (choice != 0)
                {
                    if (choice == 1) ShowTab(true);
                    return;
                }
            }
            else
            {
                choice = await Choose(summary + "\n\nUne fois rendue, elle reste ouverte : vous pourrez la compléter et la rendre de nouveau.",
                    new[] { "Rendre", "Pas encore" }, 0, MessageIcon.Question);
                if (choice != 0) return;
            }
            reading.Rendered = true;
            reading.ReturnedAt = ReviewFlow.Now();
            if (!Save(false)) { Save(true); return; }

            var suggested = BetaFile.SuggestedName(_package.Title, reading.Reader, true);
            var target = PickSaveForProbe != null ? PickSaveForProbe(suggested)
                : await Ui.PickSaveFile(this, "Enregistrer la relecture à renvoyer à l'auteur", BetaFile.OpenFilter, suggested);
            var sent = _path;
            if (!string.IsNullOrEmpty(target) && !string.Equals(System.IO.Path.GetFullPath(target), System.IO.Path.GetFullPath(_path), StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    BetaFile.Save(_package, target);
                    sent = target;
                }
                catch (Exception error)
                {
                    if (ChoiceForProbe == null)
                        await MessageDialog.Show(this, "La copie n'a pas pu être écrite :\n" + error.Message + "\n\nVotre relecture rendue est dans « " + _path + " ».",
                            "Rendre ma relecture", MessageButtons.OK, MessageIcon.Warning);
                }
            }
            Status("Relecture rendue — le fichier à renvoyer : « " + System.IO.Path.GetFileName(sent) + " ».");
            Toast("Relecture rendue", string.IsNullOrEmpty(_package.Title) ? "Relecture" : _package.Title, System.IO.Path.GetFileName(sent));
            if (ChoiceForProbe == null)
                await MessageDialog.Show(this, "C'est fait. Renvoyez ce fichier à l'auteur :\n\n" + sent
                    + "\n\nIl le rapatriera dans son projet, où vos remarques retrouveront leur place dans le texte.",
                    "Rendre ma relecture", MessageButtons.OK, MessageIcon.Information);
        }
    }
}
