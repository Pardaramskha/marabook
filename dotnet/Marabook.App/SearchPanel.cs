using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;

namespace Marabook.App
{
    /// <summary>Le panneau de RECHERCHE du projet (batch 37, lot B) — le
    /// troisième panneau de la colonne de droite, de la même famille que
    /// Correction et Annotations : en tête la requête et ses options (casse,
    /// mot entier, accents, regex), la portée (document · livre ou dossier ·
    /// projet), le filtre par nature, la corbeille ; puis les occurrences
    /// GROUPÉES PAR ITEM (compte par item, total honnête « 200 premières
    /// sur 1 340 »), chaque ligne = l'extrait avec le terme en évidence et
    /// l'emplacement (paragraphe ou champ). Clic = navigation à
    /// l'occurrence ; F3 / Maj+F3 = suivante / précédente à travers tout le
    /// projet. La recherche tourne hors du fil UI (annulable, anti-rebond,
    /// résultat périmé jeté) ; RunNow la fait de façon synchrone (F3 sans
    /// résultat, sondes).</summary>
    public class SearchPanel : DockPanel
    {
        private readonly TextBox _queryBox;
        private readonly ToggleButton _caseButton, _wordButton, _accentButton, _regexButton;
        private readonly ComboBox _scopeCombo, _kindCombo, _targetCombo;
        private bool _fillingTargets;
        private readonly CheckBox _trashCheck;
        private readonly TextBlock _summary, _error, _notice;
        private readonly TextBox _replaceBox;
        private readonly Button _replaceOne, _replaceAll;
        private readonly Border _errorFrame;
        private readonly StackPanel _list;
        private readonly ScrollViewer _scroll;

        private Project _project;
        private BinderItem _current;
        private SearchResult _result;
        private readonly List<Border> _rows = new List<Border>();
        private int _currentIndex = -1;

        private DispatcherTimer _debounce;
        private CancellationTokenSource _cancel;
        private int _generation;

        public event Action<SearchHit> NavigateRequested;
        public event Action CloseRequested;
        public event Action ResultsChanged;
        public event Action<SearchHit, string> ReplaceRequested;   // l'occurrence courante (lot C)
        public event Action<string> ReplaceAllRequested;           // toutes, après prévisualisation

        public string ReplaceText
        {
            get { return _replaceBox.Text; }
            set { _replaceBox.Text = value ?? ""; }
        }

        /// <summary>Une ligne d'information sous le récapitulatif (« 12
        /// occurrences remplacées dans 4 items », conflits…) — effacée à la
        /// recherche suivante.</summary>
        public void SetNotice(string text)
        {
            _notice.Text = text ?? "";
            _notice.IsVisible = string.IsNullOrEmpty(text) ? false : true;
        }

        public SearchPanel()
        {
            Skin.SidePanel(this); // un panneau du rail : Chrome.BarBgLight, ou le verre dépoli d'un skin (25/11)
            var frame = new Border
            {
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(12, 10, 12, 10)
            };
            var panel = new DockPanel();

            // ---------------------------------------------------- en-tête
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(head, Dock.Top);
            var titleRow = new DockPanel();
            var close = Buttons.Close("Fermer le panneau de recherche"); // le même « Fermer » sur tout le rail (27/10, Rémi)
            close.Click += delegate { OnCloseRequested(); };
            DockPanel.SetDock(close, Dock.Right);
            titleRow.Children.Add(close);
            titleRow.Children.Add(new TextBlock
            {
                Text = "Recherche",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            head.Children.Add(titleRow);

            // L'ORDRE DU PANNEAU (04/12, Rémi) : l'amplitude tout en haut, puis — sous un filet — ce qu'on cherche,
            // puis — sous un autre — le remplacement.
            var scopeRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            _scopeCombo = new ComboBox { FontSize = 11, MinWidth = 120, Margin = new Thickness(0, 0, 4, 3), [ToolTip.TipProperty] = "La portée de la recherche" };
            _scopeCombo.Items.Add("Document courant");
            _scopeCombo.Items.Add("Livre ou dossier courant");
            _scopeCombo.Items.Add("Projet entier");
            _scopeCombo.Items.Add("Un livre ou un écrit…"); // 02/12 : un élément DÉSIGNÉ, pas forcément celui qui est ouvert
            _scopeCombo.SelectedIndex = 2;
            _scopeCombo.SelectionChanged += delegate { SyncTargetPicker(); Schedule(); };
            scopeRow.Children.Add(_scopeCombo);
            _kindCombo = new ComboBox { FontSize = 11, MinWidth = 96, Margin = new Thickness(0, 0, 4, 3), [ToolTip.TipProperty] = "La nature des éléments fouillés"};
            foreach (var label in new[] { "Tout", "Écrits", "Fiches", "Plans", "Dictionnaire", "Médias" }) _kindCombo.Items.Add(label);
            _kindCombo.SelectedIndex = 0;
            _kindCombo.SelectionChanged += delegate { Schedule(); };
            scopeRow.Children.Add(_kindCombo);
            _trashCheck = new CheckBox { Content = "Corbeille", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 3), [ToolTip.TipProperty] = "Chercher aussi dans la corbeille"};
            _trashCheck.Checked += delegate { Schedule(); };
            _trashCheck.Unchecked += delegate { Schedule(); };
            scopeRow.Children.Add(_trashCheck);
            head.Children.Add(scopeRow);
            // Le livre, le dossier ou l'écrit désigné (02/12, Rémi) : sous la portée, seulement quand elle le demande.
            _targetCombo = new ComboBox
            {
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MaxDropDownHeight = 320,
                Margin = new Thickness(0, 2, 0, 0),
                IsVisible = false,
                IsEditable = true,
                Tag = "search-target",
                [ToolTip.TipProperty] = "Le livre, le dossier ou l'écrit à fouiller, ouvert ou non — tapez quelques lettres de son titre, ou déroulez la liste"
            };
            _targetCombo.SelectionChanged += delegate { if (!_fillingTargets) Schedule(); };
            _targetCombo.DropDownOpened += delegate { FillTargets(); };
            // EN AUTOCOMPLÈTE (04/12, Rémi), comme l'amplitude des Présences : la frappe propose les titres qui la
            // contiennent, un choix désigne ; rien de libre — rouge si rien ne répond, Entrée prend la première
            // proposition, quitter le champ sans choisir rend le titre de l'élément désigné.
            Suggestions.Attach(_targetCombo,
                delegate { var labels = new List<string>(); foreach (var raw in _targetCombo.Items) { var label = raw as string; if (label != null) labels.Add(label.Trim()); } return labels; },
                delegate(string chosen)
                {
                    for (var i = 0; i < _targetCombo.Items.Count; i++)
                        if (string.Equals((_targetCombo.Items[i] as string ?? "").Trim(), chosen, StringComparison.CurrentCultureIgnoreCase)) { _targetCombo.SelectedIndex = i; break; }
                    _targetCombo.Text = _targetCombo.SelectedItem as string ?? ""; // le libellé même de la ligne, retrait compris : autre chose déferait la sélection
                }, true);
            _targetCombo.LostFocus += delegate
            {
                Dispatcher.UIThread.Post(delegate
                {
                    if (_targetCombo.IsKeyboardFocusWithin) return;
                    var current = _targetCombo.SelectedItem as string ?? "";
                    if ((_targetCombo.Text ?? "") != current) _targetCombo.Text = current;
                }, DispatcherPriority.Background);
            };
            head.Children.Add(_targetCombo);

            head.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 9, 0, 3), Tag = "search-rule-query" });
            // Le champ a la taille exacte de « Remplacer par » (31/10, Rémi) : le
            // cadre d'erreur ne l'entoure plus d'un pixel, c'est le bord du champ
            // qui rougit (SetNotice).
            _errorFrame = new Border { BorderThickness = new Thickness(0), BorderBrush = Brushes.Transparent, Margin = new Thickness(0, 6, 0, 0) };
            _queryBox = new TextBox { [ToolTip.TipProperty] = "Le texte (ou l'expression régulière) à chercher — Entrée relance, Échap efface" };
            _queryBox.TextChanged += delegate { SetNotice(null); Schedule(); };
            _queryBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { RunNow(); if (_result != null && _result.Hits.Count > 0 && _currentIndex < 0) Next(); e.Handled = true; }
                else if (e.Key == Key.Escape) { _queryBox.Text = ""; e.Handled = true; }
            };
            _errorFrame.Child = Ui.WithClear(_queryBox, "Vider la recherche");
            head.Children.Add(_errorFrame);
            _error = new TextBlock { Foreground = Chrome.Accent, FontSize = 11, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 3, 0, 0) };
            head.Children.Add(_error);

            var options = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            _caseButton = Option("Aa", "Respecter la casse");
            _wordButton = Option("Mot", "Mot entier (sans objet en expression régulière)");
            _accentButton = Option("é=e", "Insensible aux accents (« eleve » trouve « élève »)");
            _accentButton.IsChecked = true;
            _regexButton = Option(".*", "Expression régulière (.NET) — casse et accents s'appliquent aussi. Bon courage.");
            _regexButton.Checked += delegate { _wordButton.IsEnabled = false; };
            _regexButton.Unchecked += delegate { _wordButton.IsEnabled = true; };
            options.Children.Add(_caseButton);
            options.Children.Add(_wordButton);
            options.Children.Add(_accentButton);
            options.Children.Add(_regexButton);
            head.Children.Add(options);

            head.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 9, 0, 3), Tag = "search-rule-replace" });
            // — Remplacer (lot C) : le texte, l'occurrence courante, tout (prévisualisé).
            var replaceRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var replaceLabel = new TextBlock { Text = "Remplacer par", Foreground = Chrome.SoftText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(replaceLabel, Dock.Left);
            replaceRow.Children.Add(replaceLabel);
            _replaceBox = new TextBox { [ToolTip.TipProperty] = "Le texte de remplacement"};
            replaceRow.Children.Add(_replaceBox);
            head.Children.Add(replaceRow);
            var replaceButtons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            _replaceOne = new Button
            {
                Content = new TextBlock { Text = "Remplacer", FontSize = 11 },
                Padding = new Thickness(8, 1, 8, 1),
                Margin = new Thickness(0, 0, 4, 3),
                [ToolTip.TipProperty] = "Remplacer l'occurrence courante (F3 pour avancer)",
                Focusable = false
            };
            _replaceOne.Click += delegate
            {
                if (CurrentHit == null && !Next()) return;
                var handler = ReplaceRequested;
                if (handler != null) handler(CurrentHit, _replaceBox.Text);
            };
            replaceButtons.Children.Add(_replaceOne);
            _replaceAll = new Button
            {
                Content = new TextBlock { Text = "Tout remplacer…", FontSize = 11 },
                Padding = new Thickness(8, 1, 8, 1),
                Margin = new Thickness(0, 0, 4, 3),
                [ToolTip.TipProperty] = "Prévisualiser puis remplacer toutes les occurrences de la portée",
                Focusable = false
            };
            _replaceAll.Click += delegate
            {
                var handler = ReplaceAllRequested;
                if (handler != null) handler(_replaceBox.Text);
            };
            replaceButtons.Children.Add(_replaceAll);
            head.Children.Add(replaceButtons);

            _summary = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            head.Children.Add(_summary);
            _notice = new TextBlock { Foreground = Chrome.Ink, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), IsVisible = false };
            head.Children.Add(_notice);
            panel.Children.Add(head);

            // ---------------------------------------------------- la liste
            _list = new StackPanel();
            _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list };
            panel.Children.Add(_scroll);
            frame.Child = panel;
            Children.Add(frame);
        }

        private void OnCloseRequested()
        {
            var handler = CloseRequested;
            if (handler != null) handler();
        }

        private ToggleButton Option(string label, string tooltip)
        {
            var button = new ToggleButton
            {
                Classes = { Marabook.App.Theme.Owned },
                Content = new TextBlock { Text = label, FontSize = 11 },
                Padding = new Thickness(7, 1, 7, 1),
                Margin = new Thickness(0, 0, 4, 3),
                [ToolTip.TipProperty] = tooltip,
                Focusable = false
            };
            button.Checked += delegate { Schedule(); };
            button.Unchecked += delegate { Schedule(); };
            return button;
        }

        // ================================================== API de la coquille

        public void SetProject(Project project)
        {
            _project = project;
            _current = null;
            _fillingTargets = true;
            try { _targetCombo.Items.Clear(); _targetItems.Clear(); }
            finally { _fillingTargets = false; }
            SyncTargetPicker();
            ClearResults();
        }

        /// <summary>Le sélecteur de l'élément désigné ne paraît que pour sa portée ; il se remplit alors.</summary>
        private void SyncTargetPicker()
        {
            var wanted = _scopeCombo.SelectedIndex == (int)SearchScope.Chosen;
            _targetCombo.IsVisible = wanted;
            if (wanted) FillTargets();
        }

        /// <summary>Les livres, dossiers et écrits du projet, dans l'ordre de la Pile, en retrait selon
        /// leur profondeur (les conteneurs en demi-gras) ; jamais ceux de la corbeille. Le choix d'avant
        /// est gardé ; à défaut l'écrit ouvert, sinon son livre, sinon le premier.</summary>
        private void FillTargets()
        {
            var keep = ChosenItem;
            _fillingTargets = true;
            try
            {
                _targetCombo.Items.Clear();
                _targetItems.Clear();
                if (_project == null) return;
                int selected = -1, fallback = -1;
                var preferred = keep ?? _current;
                var taken = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
                foreach (var item in ProjectSearch.PileOrder(_project))
                {
                    if (item.IsCategory) continue;
                    var container = item.Kind == ItemKind.Book || item.Kind == ItemKind.Folder;
                    if (!container && item.Kind != ItemKind.Text) continue;
                    if (item.RootCategory().CategoryKey == Project.KeyTrash) continue;
                    var depth = 0;
                    for (var parent = item.Parent; parent != null && !parent.IsCategory; parent = parent.Parent) depth++;
                    // Un titre par ligne, et un seul : c'est par lui que la frappe désigne. Deux éléments du même
                    // titre se distinguent par leur parent, puis par un rang.
                    var title = string.IsNullOrEmpty(item.Title) ? "(sans titre)" : item.Title.Trim();
                    var label = title;
                    if (taken.Contains(label) && item.Parent != null && !item.Parent.IsCategory) label = title + " — " + item.Parent.Title;
                    for (var rank = 2; taken.Contains(label); rank++) label = title + " (" + rank + ")";
                    taken.Add(label);
                    _targetCombo.Items.Add(new string((char)0x2002, depth * 2) + label);
                    _targetItems.Add(item);
                    if (ReferenceEquals(item, preferred)) selected = _targetItems.Count - 1;
                    if (fallback < 0 && preferred != null && preferred.IsDescendantOf(item)) fallback = _targetItems.Count - 1; // le livre de l'élément ouvert
                }
                if (selected < 0) selected = fallback;
                if (selected < 0 && _targetItems.Count > 0) selected = 0;
                _targetCombo.SelectedIndex = selected;
                _targetCombo.Text = selected < 0 ? "" : _targetCombo.Items[selected] as string ?? "";
            }
            finally { _fillingTargets = false; }
            if (!ReferenceEquals(keep, ChosenItem) && (_queryBox.Text ?? "").Length > 0) Schedule();
        }

        private readonly List<BinderItem> _targetItems = new List<BinderItem>(); // l'élément de chaque ligne du sélecteur

        /// <summary>L'élément désigné de la portée « Un livre ou un écrit… » (null hors de cette portée,
        /// ou s'il a quitté le projet).</summary>
        public BinderItem ChosenItem
        {
            get
            {
                var index = _targetCombo.SelectedIndex;
                var item = index >= 0 && index < _targetItems.Count ? _targetItems[index] : null;
                return item != null && _project != null && _project.FindById(item.Id) == item ? item : null;
            }
            set
            {
                FillTargets();
                var index = _targetItems.IndexOf(value);
                if (index < 0) return;
                _targetCombo.SelectedIndex = index;
                _targetCombo.Text = _targetCombo.Items[index] as string ?? "";
            }
        }

        /// <summary>Les cibles de la portée posée — la coquille (Tout remplacer) passe par ici, pour
        /// que l'élément désigné vaille aussi pour elle.</summary>
        public List<SearchTarget> CollectTargets()
        {
            var scope = Scope;
            return ProjectSearch.Collect(_project, scope, scope == SearchScope.Chosen ? ChosenItem : _current, Kind, IncludeTrash);
        }

        /// <summary>L'item courant (portées « document » et « conteneur »).</summary>
        public void SetCurrent(BinderItem current)
        {
            var changed = !ReferenceEquals(_current, current);
            _current = current;
            if (changed && _scopeCombo.SelectedIndex < 2 && (_queryBox.Text ?? "").Length > 0) Schedule();
        }

        public void FocusQuery()
        {
            _queryBox.Focus();
            _queryBox.SelectAll();
        }

        public string QueryText
        {
            get { return _queryBox.Text; }
            set { _queryBox.Text = value ?? ""; }
        }

        public SearchResult Result { get { return _result; } }
        public int CurrentIndex { get { return _currentIndex; } }
        public SearchHit CurrentHit
        {
            get { return _result != null && _currentIndex >= 0 && _currentIndex < _result.Hits.Count ? _result.Hits[_currentIndex] : null; }
        }

        public SearchScope Scope
        {
            get { return (SearchScope)Math.Max(0, _scopeCombo.SelectedIndex); }
            set { _scopeCombo.SelectedIndex = (int)value; }
        }

        public SearchKind Kind
        {
            get { return (SearchKind)Math.Max(0, _kindCombo.SelectedIndex); }
            set { _kindCombo.SelectedIndex = (int)value; }
        }

        public bool IncludeTrash
        {
            get { return _trashCheck.IsChecked == true; }
            set { _trashCheck.IsChecked = value; }
        }

        public bool MatchCase { get { return _caseButton.IsChecked == true; } set { _caseButton.IsChecked = value; } }
        public bool WholeWord { get { return _wordButton.IsChecked == true; } set { _wordButton.IsChecked = value; } }
        public bool IgnoreAccents { get { return _accentButton.IsChecked == true; } set { _accentButton.IsChecked = value; } }
        public bool UseRegex { get { return _regexButton.IsChecked == true; } set { _regexButton.IsChecked = value; } }

        /// <summary>La requête compilée telle que le panneau la pose.</summary>
        public SearchQuery Query()
        {
            return SearchQuery.Create(_queryBox.Text, MatchCase, WholeWord, IgnoreAccents, UseRegex);
        }

        /// <summary>Occurrence suivante (F3) : à travers tout le projet ; sans
        /// résultat encore, cherche d'abord. Rend faux s'il n'y a rien.</summary>
        public bool Next()
        {
            if (_result == null && (_queryBox.Text ?? "").Length > 0) RunNow();
            if (_result == null || _result.Hits.Count == 0) return false;
            Select((_currentIndex + 1) % _result.Hits.Count, true);
            return true;
        }

        public bool Previous()
        {
            if (_result == null && (_queryBox.Text ?? "").Length > 0) RunNow();
            if (_result == null || _result.Hits.Count == 0) return false;
            Select(_currentIndex <= 0 ? _result.Hits.Count - 1 : _currentIndex - 1, true);
            return true;
        }

        /// <summary>Relance la recherche (après un remplacement, une annulation).</summary>
        public void Refresh()
        {
            if ((_queryBox.Text ?? "").Length > 0) Schedule();
        }

        // ================================================== la recherche

        private void Schedule()
        {
            if (_debounce == null)
            {
                _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                _debounce.Tick += delegate { _debounce.Stop(); Run(false); };
            }
            _debounce.Stop();
            _debounce.Start();
        }

        /// <summary>Recherche synchrone, résultat affiché avant de rendre.</summary>
        public void RunNow()
        {
            if (_debounce != null) _debounce.Stop();
            Run(true);
        }

        private void Run(bool synchronous)
        {
            if (_cancel != null) { _cancel.Cancel(); _cancel = null; }
            var generation = ++_generation;
            var query = Query();
            ShowError(query.IsValid || query.IsEmpty ? null : query.Error);
            if (_project == null || !query.IsValid)
            {
                ClearResults();
                return;
            }
            var targets = CollectTargets();
            if (synchronous)
            {
                Show(ProjectSearch.Run(targets, query, ProjectSearch.DefaultCap, ProjectSearch.DefaultBudget, CancellationToken.None));
                return;
            }
            var cancel = new CancellationTokenSource();
            _cancel = cancel;
            var dispatcher = Dispatcher.UIThread;
            Task.Factory.StartNew<SearchResult>(delegate
            {
                return ProjectSearch.Run(targets, query, ProjectSearch.DefaultCap, ProjectSearch.DefaultBudget, cancel.Token);
            }, cancel.Token).ContinueWith(delegate(Task<SearchResult> done)
            {
                var ignored = done.Exception; // observée : une recherche en faute se tait
                if (done.Status != TaskStatus.RanToCompletion || done.Result.Cancelled) return;
                dispatcher.Post(new Action(delegate
                {
                    if (generation != _generation) return; // périmé
                    Show(done.Result);
                }));
            });
        }

        private void ShowError(string message)
        {
            if (message == null) _queryBox.ClearValue(TemplatedControl.BorderBrushProperty); else _queryBox.BorderBrush = Chrome.Accent;
            _error.Text = message ?? "";
            _error.IsVisible = message == null ? false : true;
        }

        private void ClearResults()
        {
            _result = null;
            _currentIndex = -1;
            _rows.Clear();
            _list.Children.Clear();
            _summary.Text = "";
            var handler = ResultsChanged;
            if (handler != null) handler();
        }

        private void Show(SearchResult result)
        {
            _result = result;
            _currentIndex = -1;
            _rows.Clear();
            _list.Children.Clear();
            var summary = result.Summary();
            if (result.NoProofCount > 0) summary += " · " + result.NoProofCount + " dans des passages « ne pas corriger »";
            if (result.InexactCount > 0) summary += " · " + result.InexactCount + " sur une ligature (non remplaçables)";
            if (!string.IsNullOrEmpty(result.Message)) summary += "\n" + result.Message;
            _summary.Text = summary;

            BinderItem group = null;
            var counts = new Dictionary<BinderItem, int>();
            foreach (var hit in result.Hits)
            {
                int n;
                counts.TryGetValue(hit.Item, out n);
                counts[hit.Item] = n + 1;
            }
            for (var i = 0; i < result.Hits.Count; i++)
            {
                var hit = result.Hits[i];
                if (hit.Item != group)
                {
                    group = hit.Item;
                    _list.Children.Add(GroupHeader(hit.Item, counts[hit.Item]));
                }
                var row = HitRow(hit, i);
                _rows.Add(row);
                _list.Children.Add(row);
            }
            var handler = ResultsChanged;
            if (handler != null) handler();
        }

        // ================================================== rendu

        private Control GroupHeader(BinderItem item, int count)
        {
            var header = new DockPanel { Margin = new Thickness(0, 8, 0, 3) };
            header.Children.Add(ItemIcons.Render(item, 11, Chrome.SoftText));
            var badge = new TextBlock
            {
                Text = count.ToString(),
                Foreground = Chrome.SoftText,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                [ToolTip.TipProperty] = count == 1 ? "1 occurrence" : count + " occurrences"
            };
            DockPanel.SetDock(badge, Dock.Right);
            header.Children.Add(badge);
            var title = new TextBlock
            {
                Text = item.IsCategory ? "Dictionnaire" : item.Title,
                Foreground = Chrome.Ink,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                [ToolTip.TipProperty] = "Aller à la première occurrence de cet élément"};
            var itemRef = item;
            title.PointerPressed += delegate(object sender, PointerPressedEventArgs e) {
                for (var i = 0; i < _result.Hits.Count; i++)
                    if (_result.Hits[i].Item == itemRef) { Select(i, true); break; }
            };
            header.Children.Add(title);
            return header;
        }

        private Border HitRow(SearchHit hit, int index)
        {
            var stack = new StackPanel();
            var excerpt = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Chrome.Ink };
            var text = hit.Excerpt ?? "";
            var start = Math.Max(0, Math.Min(hit.ExcerptStart, text.Length));
            var length = Math.Max(0, Math.Min(hit.ExcerptLength, text.Length - start));
            if (start > 0) excerpt.Inlines.Add(new Run(text.Substring(0, start)));
            excerpt.Inlines.Add(new Run(text.Substring(start, length)) { FontWeight = FontWeight.Bold, Foreground = Chrome.Accent });
            if (start + length < text.Length) excerpt.Inlines.Add(new Run(text.Substring(start + length)));
            stack.Children.Add(excerpt);
            var where = hit.Field.Label;
            if (hit.NoProof) where += " · ne pas corriger";
            if (!hit.Exact) where += " · ligature";
            stack.Children.Add(new TextBlock
            {
                Text = where,
                Foreground = Chrome.SoftText,
                FontSize = 10,
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var row = new Border
            {
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 0, 2),
                CornerRadius = new CornerRadius(4),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = stack,
                Tag = index,
                [ToolTip.TipProperty] = "Aller à cette occurrence"
            };
            row.PointerPressed += delegate(object sender, PointerPressedEventArgs e) { Select(index, true); };
            return row;
        }

        /// <summary>Met une occurrence en évidence et, si demandé, y navigue.</summary>
        public void Select(int index, bool navigate)
        {
            if (_result == null || index < 0 || index >= _result.Hits.Count) return;
            if (_currentIndex >= 0 && _currentIndex < _rows.Count) _rows[_currentIndex].Background = Brushes.Transparent;
            _currentIndex = index;
            if (index < _rows.Count)
            {
                _rows[index].Background = Chrome.AccentTint; // ligne sélectionnée : accent-tint (b40)
                _rows[index].BringIntoView();
            }
            if (!navigate) return;
            var handler = NavigateRequested;
            if (handler != null) handler(_result.Hits[index]);
        }
    }
}
