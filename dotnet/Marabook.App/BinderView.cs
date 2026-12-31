using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.IO;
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

using Marabook.History;
using Marabook.Model;
using AppSettings = Marabook.Settings.AppSettings;
using Profiles = Marabook.Settings.Profiles;
using UniverseLock = Marabook.Settings.UniverseLock;

namespace Marabook.App
{
    /// <summary>The Binder ("la Pile"): the left-hand tree of the project.
    /// Owns tree construction, context menus and drag &amp; drop; every mutation
    /// goes through the shared HistoryManager so it is undoable. The tree is
    /// rebuilt after each change, preserving expansion and selection by id.</summary>
    public class BinderView : Border
    {
        private readonly TreeView _tree;
        private Project _project;
        private HistoryManager _history;
        private bool _subscribed;
        private readonly Dictionary<string, TreeViewItem> _nodesById = new Dictionary<string, TreeViewItem>();
        private readonly HashSet<string> _expandedIds = new HashSet<string>();
        /// <summary>La clé (chemin du projet) sous laquelle l'état déplié se
        /// retient entre les sessions (31/10) ; null = rien à retenir (projet
        /// jamais enregistré, tutoriel).</summary>
        public string ExpansionKey;
        private string _selectedId;
        private bool _rebuilding;

        // Drag & drop state
        private BinderItem _dragCandidate;
        private Point _dragStart;
        private Canvas _dropOverlay;   // indicateur d'insertion pendant le drag
        private Border _dropLine, _dropBox;
        private string _expectedSelectId; // seule sélection légitime (anti-fantôme)
        private bool _keyboardNav;        // flèches/Home/End en cours

        // Inline rename state

        public event Action<BinderItem> SelectionChanged;
        public event Action<BinderItem, string> OccurrenceRequested; // double-clic sur un résultat de la recherche de la Pile (09/10)
        public event Action StructureChanged; // a user-initiated, undoable change happened
        // Des fichiers du système déposés sur la Pile (29/09) : (conteneur
        // visé, chemins). Branché, la coquille décide (documents dans Écrits,
        // médias ailleurs) ; sinon la Pile importe en médias comme avant.
        public event Action<BinderItem, string[]> FilesDropped;
        public event Action CollapseRequested; // le caret de repli sur la ligne Accueil (29/09)
        public event Action JournalRequested; // clic sur « Journal perso » (pied de Pile)
        public event Action PreferencesRequested; // clic sur l'engrenage, à droite de « Journal perso » (26/11)
        /// <summary>Le cinquième personnage vient d'ouvrir l'Univers (26/12) : la fenêtre l'enregistre et le dit.</summary>
        public event Action UniverseUnlocked;
        /// <summary>On demande une page de l'Univers que le profil ne montre pas (26/12) : la fenêtre pose l'écran verrouillé.</summary>
        public event Action UniverseBlocked;
        public event Action GraphRequested;   // clic sur « Graphe relationnel » (section Encyclopédie, 1.1.0)
        public event Action<BinderItem> ExportSheetRequested; // « Exporter la fiche… » (Encyclopédie, 31/10)
        public event Action ExportEncyclopediaRequested;      // « Exporter l'Encyclopédie… » sur la racine Fiches (31/10)
        /// <summary>La page du graphe (28/10) : un item synthétique de la
        /// coquille, montré comme une racine d'Encyclopédie — sélectionnable,
        /// jamais déplacé ni cible de dépôt, sans menu.</summary>
        public BinderItem GraphItem;
        /// <summary>Le Profiler (26/11) : le tableau des présences, une page à part sous le Gros Graph.</summary>
        public BinderItem ProfilerItem;
        /// <summary>L'Atelier (21/11) : la première page de la section Outils — pas un item du projet.</summary>
        public BinderItem AtelierItem;
        /// <summary>Les Relectures (02/12) : la deuxième page de la section Outils — pas un item du projet non plus.</summary>
        public BinderItem ReviewsItem;
        /// <summary>La Correction (2.2.0) : une page de la section Outils, après les Relectures.</summary>
        public BinderItem CorrectionItem;
        /// <summary>Le Centre d'aide (21/12) : la troisième page de la section Outils.</summary>
        public BinderItem HelpItem;
        // Épingler sur le côté (b47) : la coquille tient l'épingle ; la Pile
        // demande, et sait si l'item est déjà épinglé pour libeller le menu.
        public event Action<BinderItem> SidePinRequested;
        public event Action<BinderItem> SplitRequested;      // « Ouvrir en vue scindée » (21/11)
        public Func<BinderItem, bool> IsSplit;
        // Les onglets (1.1.0) : « Ouvrir dans un nouvel onglet » du menu de la
        // Pile — offert quand la coquille dit que la rangée a de la place.
        public event Action<BinderItem> NewTabRequested;
        public Func<bool> CanOpenTab;
        private Control _searchBar;
        /// <summary>La barre de recherche : la rangée d'onglets s'aligne sur sa hauteur.</summary>
        public Control SearchBarForTabs { get { return _searchBar; } }
        private Control _journalRow; // « Journal perso », en pied de Pile — le tutoriel le met en valeur (29/10)
        internal Control JournalRowForTutorial { get { return _journalRow; } }

        /// <summary>Tutoriel (1/11) : l'en-tête de la ligne sélectionnée, à mettre en valeur ; null sans sélection.</summary>
        internal Control SelectedRowForTutorial
        {
            get
            {
                TreeViewItem node;
                if (_selectedId == null || !_nodesById.TryGetValue(_selectedId, out node) || node == null) return null;
                return (node.Header as Control) ?? node;
            }
        }
        public Func<BinderItem, bool> IsSidePinned;

        // Fourni par MainWindow (cache de composition) : total de pages d'un
        // livre, pour le garde-fou « page finale impaire ». Null = pas d'icône.
        public Func<BinderItem, int> BookPageTotal;
        // L'enchaînement des pages (18/10, 1.0.6) : le folio impair de la
        // dernière page d'un chapitre (0 = rien à signaler, ou avertissement
        // débrayé sur le livre) — la pastille et l'entrée « Unifier ».
        public Func<BinderItem, int> ChapterOddEnd;
        public event Action<BinderItem> UnifyRequested;
        public event Action DictionaryEntryRequested; // « Nouvelle entrée… » de la racine Dictionnaire (b33)

        private TextBox _searchBox;
        private ComboBox _searchFilter;
        private ListBox _results;

        public BinderView()
        {
            RestoreSections(); // la Pile se souvient de ses sections (26/12)
            Skin.Side(this); // la Pile est du chrome (batch 40) — un voile sur le fond d'un skin (21/11), verre dépoli sous trois « Museum » (25/11)
            BorderBrush = Chrome.Border;
            BorderThickness = new Thickness(0, 0, 1, 0);

            // AutoScrollToSelectedItem (29/09) : l'arbre d'Avalonia amène LUI
            // AUSSI la sélection dans la fenêtre, à l'horizontale comprise —
            // la Pile filait vers la droite devant un titre long. La Pile s'en
            // charge, verticalement seulement (BringIntoViewVertically).
            _tree = new TreeView { [DragDrop.AllowDropProperty] = true, AutoScrollToSelectedItem = false };
            // Jamais de défilement horizontal (07/10) : mesuré à largeur
            // infinie, l'arbre laissait la ligne Accueil à sa largeur naturelle
            // et le caret de repli, docké à droite, passait SOUS le bord dès que
            // la Pile se resserrait. Contraint à la fenêtre, les titres longs
            // se tronquent (CharacterEllipsis) et le caret reste visible.
            ScrollViewer.SetHorizontalScrollBarVisibility(_tree, ScrollBarVisibility.Disabled);
            _tree.SelectionChanged += OnSelectedItemChanged;
            // En TUNNEL, comme le PreviewMouseDown de WPF : le TreeView
            // d'Avalonia sélectionne dans son gestionnaire de classe (phase
            // bulle), AVANT les gestionnaires d'instance — abonnés en bulle,
            // les nôtres posaient _expectedSelectId après la sélection, que
            // le filtre anti-fantôme révoquait : un clic dans la Pile ne
            // faisait plus rien (27/09).
            _tree.AddHandler(InputElement.PointerPressedEvent, OnPreviewMouseDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            // Le clic droit ne SÉLECTIONNE PLUS (29/09) : ouvrir l'élément
            // en plus de son menu, c'était le bug du portage — le menu seul
            // suffit. L'élément VISÉ se surligne le temps du menu (batch 28) —
            // sur l'interligne, on sait enfin à qui le menu s'applique.
            // Le clic MOLETTE sur une ligne (1/11, Rémi) : l'élément s'ouvre dans un nouvel onglet, sans bouger la sélection.
            _tree.AddHandler(InputElement.PointerPressedEvent, new EventHandler<PointerPressedEventArgs>(delegate(object sender, PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(_tree).Properties.IsMiddleButtonPressed) return;
                e.Handled = true;
                var node = NodeFromSource(e.Source);
                if (node == null) return;
                var item = node.Tag as BinderItem;
                if (item == null || (item.IsCategory && MainWindow.IsPageKey(item.CategoryKey))) return;
                if (CanOpenTab == null || !CanOpenTab()) return;
                var handler = NewTabRequested;
                if (handler != null) handler(item);
            }), Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _tree.AddHandler(InputElement.PointerPressedEvent, new EventHandler<PointerPressedEventArgs>(delegate(object sender, PointerPressedEventArgs e)
            {
                var node = NodeFromSource(e.Source);
                if (!IsRightClick(e)) _expectedSelectId = node == null ? null : ((BinderItem)node.Tag).Id;
                ClearMenuHighlight();
                // La teinte du menu : clic DROIT seul (30/09) — posée à tout
                // clic, elle restait après un clic gauche et doublait la
                // surbrillance de sélection d'un second rectangle.
                if (node == null || !IsRightClick(e)) return;
                MarkSpot(node, e);
                var header = node.Header as Panel;
                if (header == null) return;
                _menuTarget = header;
                header.Background = Chrome.AccentTint;
                var menu = node.ContextMenu;
                if (menu != null)
                {
                    EventHandler<RoutedEventArgs> closed = null;
                    closed = delegate
                    {
                        menu.Closed -= closed;
                        ClearMenuHighlight();
                    };
                    menu.Closed += closed;
                }
            }), Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _tree.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                // Suppr dans la Pile (30/09) : l'élément choisi part à la
                // corbeille — la fenêtre n'a plus de raccourci global.
                // Un lot, même d'UNE ligne, prime sur la ligne ouverte (21/11, Rémi :
                // un chapitre coché dans un livre ouvert, Suppr emportait le livre).
                var deleteKey = Ui.IsAction(e, "delete"); // le raccourci des Préférences, plus « Suppr » en dur (02/12)
                if (deleteKey && _multi.Count > 0)
                {
                    e.Handled = true;
                    DeleteMany(MultiItems()); // tout le lot (1.0.3)
                    return;
                }
                // Des cartes cochées dans la zone centrale priment aussi (le clavier
                // peut être resté dans la Pile, sur le livre qui les contient).
                if (deleteKey
                    && DeleteInterceptor != null && DeleteInterceptor())
                {
                    e.Handled = true;
                    return;
                }
                if (deleteKey
                    && SelectedItem != null && !SelectedItem.IsCategory)
                {
                    e.Handled = true;
                    Delete(null);
                    return;
                }
                if (e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Left
                    || e.Key == Key.Right || e.Key == Key.Home || e.Key == Key.End
                    || e.Key == Key.PageUp || e.Key == Key.PageDown)
                    _keyboardNav = true;
            };
            _tree.PointerMoved += OnPreviewMouseMove;
            _tree.AddHandler(DragDrop.DragOverEvent, OnDragOver);
            _tree.AddHandler(DragDrop.DropEvent, OnDrop);
            // Clicking the already-selected row fires no SelectedItemChanged;
            // re-announce it so the main window can bring its view back.
            _tree.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                // Clic ordinaire relâché sur une ligne du lot sans glisser
                // (1.0.3) : le lot tombe, la ligne devient la sélection.
                if (_multiPressed != null)
                {
                    var pressed = _multiPressed;
                    _multiPressed = null;
                    if (_dragCandidate == pressed)
                    {
                        _dragCandidate = null;
                        ClearMultiSelection();
                        SelectItem(pressed.Id, false);
                    }
                    return;
                }
                if (_rebuilding) return;
                if (e.InitialPressMouseButton != MouseButton.Left) return; // le droit = le menu, rien d'autre (29/09)
                var node = NodeFromSource(e.Source);
                if (node == null || !node.IsSelected) return;
                var item = node.Tag as BinderItem;
                if (item == null || _selectedId != item.Id) return;
                var handler = SelectionChanged;
                if (handler != null) handler(item);
            };

            var layout = new DockPanel();
            _searchBar = BuildSearchBar();
            layout.Children.Add(_searchBar);
            _journalRow = BuildJournalRow();
            layout.Children.Add(_journalRow);

            _results = new ListBox
            {
                IsVisible = false,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent
            };
            _results.SelectionChanged += OnResultChosen;
            // Re-clicking the already-selected result fires no SelectionChanged;
            // announce it on mouse-up so the item always opens.
            _results.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                var current = e.Source as Visual;
                while (current != null && !(current is ListBoxItem))
                    current = (current as Visual)?.GetVisualParent();
                var entry = current as ListBoxItem;
                if (entry == null || entry.Tag == null || !entry.IsSelected) return;
                _selectedId = (string)entry.Tag;
                var handler = SelectionChanged;
                if (handler != null) handler(SelectedItem);
            };

            // Double-clic sur un résultat (09/10) : l'OCCURRENCE elle-même
            // (le simple clic ouvre l'élément) — la première du texte cherché.
            _results.DoubleTapped += delegate(object sender, TappedEventArgs e)
            {
                var current = e.Source as Visual;
                while (current != null && !(current is ListBoxItem))
                    current = (current as Visual)?.GetVisualParent();
                var entry = current as ListBoxItem;
                if (entry == null || entry.Tag == null || _project == null) return;
                var item = _project.FindById((string)entry.Tag);
                var query = (_searchBox.Text ?? "").Trim();
                if (item == null || query.Length == 0) return;
                var handler = OccurrenceRequested;
                if (handler != null) handler(item, query);
            };

            var host = new Grid();
            host.Children.Add(_tree);
            host.Children.Add(_results);

            // Indicateur de dépôt : filet d'insertion entre deux lignes, ou
            // cadre autour d'un conteneur qui avalera l'élément.
            _dropLine = new Border
            {
                Height = 2.5,
                CornerRadius = new CornerRadius(1.25),
                Background = Chrome.Accent,
                IsVisible = false
            };
            _dropBox = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderBrush = Chrome.Accent,
                BorderThickness = new Thickness(1.5),
                IsVisible = false
            };
            _dropOverlay = new Canvas { IsHitTestVisible = false };
            _dropOverlay.Children.Add(_dropLine);
            _dropOverlay.Children.Add(_dropBox);
            host.Children.Add(_dropOverlay);
            _tree.AddHandler(DragDrop.DragLeaveEvent, delegate { StopDragScroll(); ClearDropIndicator(); });

            layout.Children.Add(host);
            Child = layout;
        }

        private void ClearDropIndicator()
        {
            _dropLine.IsVisible = false;
            _dropBox.IsVisible = false;
        }

        /// <summary>Montre où le dépôt agira : filet accent AU-DESSUS ou SOUS la
        /// ligne visée (insertion avant ou après elle) ou cadre autour d'un
        /// conteneur (imbrication).</summary>
        private void ShowDropIndicator(TreeViewItem node, PileDrop.Zone zone)
        {
            var asChild = zone == PileDrop.Zone.Inside;
            var header = FirstBorderOf(node);
            if (header == null) { ClearDropIndicator(); return; }
            Point origin;
            try { origin = header.TranslatePoint(new Point(0, 0), _dropOverlay) ?? new Point(); }
            catch { ClearDropIndicator(); return; }
            if (asChild)
            {
                _dropLine.IsVisible = false;
                _dropBox.Width = Math.Max(20, header.Bounds.Width);
                _dropBox.Height = Math.Max(8, header.Bounds.Height);
                Canvas.SetLeft(_dropBox, origin.X);
                Canvas.SetTop(_dropBox, origin.Y);
                _dropBox.IsVisible = true;
            }
            else
            {
                _dropBox.IsVisible = false;
                _dropLine.Width = Math.Max(20, header.Bounds.Width - 18);
                Canvas.SetLeft(_dropLine, origin.X + 18); // aligné sur le libellé
                // Avant la ligne : le filet passe AU-DESSUS d'elle (28/12) ; après : dessous.
                Canvas.SetTop(_dropLine, zone == PileDrop.Zone.Before ? origin.Y - 1 : origin.Y + header.Bounds.Height - 1);
                _dropLine.IsVisible = true;
            }
        }

        private static Border FirstBorderOf(Visual node)
        {
            foreach (var child in node.GetVisualChildren())
            {
                var border = child as Border;
                if (border != null) return border;
                var inner = FirstBorderOf(child);
                if (inner != null) return inner;
            }
            return null;
        }

        private Control BuildSearchBar()
        {
            var bar = new Border
            {
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 6, 6, 6)
            };
            DockPanel.SetDock(bar, Dock.Top);
            var row = new DockPanel();

            // La recherche de la Pile ne cherche que les NOMS (29/10, Rémi) :
            // titres des écrits, fiches, plans, médias — le contenu, c'est
            // Rechercher dans le projet (Ctrl+Maj+F).
            _searchFilter = new ComboBox { Width = 74, Margin = new Thickness(4, 0, 0, 0) };
            _searchFilter.Items.Add("Tout");
            _searchFilter.Items.Add("Écrits");
            _searchFilter.Items.Add("Fiches");
            _searchFilter.Items.Add("Plans");
            _searchFilter.Items.Add("Médias");
            _searchFilter.SelectedIndex = 0;
            _searchFilter.SelectionChanged += delegate { RunSearch(); };
            DockPanel.SetDock(_searchFilter, Dock.Right);
            row.Children.Add(_searchFilter);

            _searchBox = new TextBox { [ToolTip.TipProperty] = "Rechercher dans la Pile"};
            _searchBox.TextChanged += delegate { ScheduleSearch(); };
            _searchBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { _searchBox.Text = ""; e.Handled = true; }
            };
            // Le texte de fond (24/11, Rémi) : une loupe et « Rechercher dans la pile », tant que le champ est vide.
            var searchHost = Ui.WithClear(_searchBox, "Vider la recherche") as Panel;
            var hint = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Marabook.App.Theme.FieldPadding.Left + 2, 0, 0, 0), Opacity = 0.85, Tag = "binder-search-hint" };
            var glass = Icons.Make("magnifying-glass-bold", 13, Chrome.FaintText);
            glass.VerticalAlignment = VerticalAlignment.Center;
            glass.Margin = new Thickness(0, 0, 6, 0);
            hint.Children.Add(glass);
            hint.Children.Add(new TextBlock { Text = "Rechercher dans la pile", Foreground = Chrome.FaintText, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            _searchBox.TextChanged += delegate { hint.IsVisible = string.IsNullOrEmpty(_searchBox.Text); };
            searchHost.ClipToBounds = true;
            searchHost.Children.Add(hint);
            row.Children.Add(searchHost);
            bar.Child = row;
            return bar;
        }

        /// <summary>Pied de Pile : l'entrée fixe « Journal perso ». Hors de
        /// l'arbre (aucun BinderItem, aucune persistance d'arborescence) — un
        /// clic ouvre la vue journal au centre.</summary>
        private Control BuildJournalRow()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Icons.Make("journal-perso", 15, Chrome.SoftText) as Control;
            if (icon != null)
            {
                icon.VerticalAlignment = VerticalAlignment.Center;
                icon.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(icon);
            }
            row.Children.Add(new TextBlock
            {
                Text = "Journal perso",
                Foreground = Chrome.Ink,
                VerticalAlignment = VerticalAlignment.Center
            });
            // L'ENGRENAGE (26/11, Rémi) : calé sur le bord droit du bouton, un bouton à lui — survolé, c'est
            // lui qui s'allume (le bouton « Journal perso » s'éteint), et son clic ouvre les Préférences.
            var gearIcon = Icons.Make("gear-six-bold", 15, Chrome.SoftText) as Control;
            var gear = new Border
            {
                Width = 34,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = gearIcon,
                Tag = "binder-preferences",
                [ToolTip.TipProperty] = "Préférences"
            };
            if (gearIcon != null) { gearIcon.HorizontalAlignment = HorizontalAlignment.Center; gearIcon.VerticalAlignment = VerticalAlignment.Center; }
            row.Margin = new Thickness(12, 8, 12, 8);
            var layout = new DockPanel();
            DockPanel.SetDock(gear, Dock.Right);
            layout.Children.Add(gear);
            layout.Children.Add(row);
            var bar = new Border
            {
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = layout,
                Tag = "binder-journal"
            };
            var overGear = false;
            var overBar = false;
            Action paint = delegate
            {
                bar.Background = overBar && !overGear ? (IBrush)Chrome.BarBg : Brushes.Transparent;
                gear.Background = overGear ? (IBrush)Chrome.BarBg : Brushes.Transparent;
            };
            bar.PointerEntered += delegate { overBar = true; paint(); };
            bar.PointerExited += delegate { overBar = false; paint(); };
            gear.PointerEntered += delegate { overGear = true; paint(); };
            gear.PointerExited += delegate { overGear = false; paint(); };
            gear.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                e.Handled = true; // le clic ne descend pas au bouton « Journal perso »
                if (e.InitialPressMouseButton != MouseButton.Left) return;
                var handler = PreferencesRequested;
                if (handler != null) handler();
            };
            bar.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) {
                if (e.Handled) return;
                var handler = JournalRequested;
                if (handler != null) handler();
            };
            DockPanel.SetDock(bar, Dock.Bottom);
            return bar;
        }

        public void FocusSearch()
        {
            _searchBox.Focus();
            _searchBox.SelectAll();
        }

        public BinderItem SelectedItem
        {
            get { return _selectedId == null || _project == null ? null : _project.FindById(_selectedId); }
        }

        public void LoadProject(Project project, HistoryManager history)
        {
            _project = project;
            _history = history;
            if (!_subscribed)
            {
                _history.Changed += Rebuild;
                _subscribed = true;
            }
            _expandedIds.Clear();
            List<string> remembered;
            if (ExpansionKey != null && AppSettings.BinderExpanded.TryGetValue(ExpansionKey, out remembered))
                foreach (var id in remembered) _expandedIds.Add(id); // ce que la session d'avant avait déplié (31/10, Rémi)
            else
                foreach (var root in project.Roots) _expandedIds.Add(root.Id); // categories start open
            _selectedId = null;
            if (_searchBox != null) _searchBox.Text = ""; // also restores the tree
            Rebuild();
        }

        // ------------------------------------------------------- tree construction

        // Les SECTIONS de la Pile (1.1.0, Rémi) : les racines groupées sous
        // un nom en ligne avec un filet, repliables — Écriture (Écrits,
        // Recherche), Encyclopédie (Fiches, Dictionnaire), Structure (Plans,
        // et les Cartes mentales quand elles paraissent), Outils (en
        // construction : le chantier de la 1.1.0), puis la Corbeille derrière
        // un simple filet. L'ordre d'affichage est celui-ci, pas celui du
        // .plot (Project.Roots ne bouge pas). Le repli vaut pour la session.
        private sealed class PileSection
        {
            public string Name;      // null = un simple filet
            public string[] Keys;    // les CategoryKey des racines, dans l'ordre
        }

        private static readonly PileSection[] Sections =
        {
            new PileSection { Name = "Écriture", Keys = new[] { Project.KeyWritings, Project.KeyResearch } },
            new PileSection { Name = "Encyclopédie", Keys = new[] { Project.KeySheets, Project.KeyDictionary } },
            new PileSection { Name = "Structure", Keys = new[] { Project.KeyPlans, Project.KeyMindMaps } },
            new PileSection { Name = "Univers", Keys = new[] { Project.KeyAstrolabe, Project.KeyTimelines, Project.KeyMaps } }, // 16/11 : le ciel, le temps (lot 12 : la Chronologie, sous l'Astrolabe) et les cartes
            new PileSection { Name = "Outils", Keys = new string[0] },
            new PileSection { Name = null, Keys = new[] { Project.KeyTrash } }
        };

        /// <summary>22/11 (Rémi) : au lancement, avant tout geste, la section Outils est REPLIÉE —
        /// elle s'ouvre d'un clic sur son nom, ou dès qu'on ouvre un de ses éléments.
        /// 26/12 (Rémi) : la Pile se souvient — ensuite, l'application retrouve l'état laissé par l'utilisateur
        /// (AppSettings.PileCollapsed). Seul un clic sur le nom d'une section s'y range.</summary>
        internal static readonly HashSet<string> CollapsedSections = new HashSet<string> { "Outils" };

        /// <summary>L'état des sections au lancement, relu des réglages (une fois, à la naissance de la Pile).</summary>
        internal static void RestoreSections()
        {
            CollapsedSections.Clear();
            foreach (var name in AppSettings.PileCollapsedAtStart(SectionNames())) CollapsedSections.Add(name);
        }

        /// <summary>La section d'une racine, ou null (l'Accueil, une racine inconnue).</summary>
        private static PileSection SectionOf(BinderItem root)
        {
            if (root == null || !root.IsCategory) return null;
            foreach (var section in Sections)
                foreach (var key in section.Keys)
                    if (key == root.CategoryKey) return section;
            return null;
        }

        /// <summary>Le nom de la section de la Pile où vit cet élément (« Encyclopédie » pour une fiche), ou null.</summary>
        internal static string SectionNameOf(BinderItem item)
        {
            if (item == null) return null;
            if (item.IsCategory && (item.CategoryKey == MainWindow.GraphKey || item.CategoryKey == MainWindow.ProfilerKey)) return "Encyclopédie";
            if (item.IsCategory && (item.CategoryKey == MainWindow.AtelierKey || item.CategoryKey == MainWindow.ReviewsKey || item.CategoryKey == MainWindow.CorrectionKey || item.CategoryKey == MainWindow.HelpKey)) return "Outils";
            var section = SectionOf(item.RootCategory());
            return section == null ? null : section.Name;
        }

        /// <summary>Sonde (1.1.0) : les sections et leur état, dans l'ordre.</summary>
        internal static List<string> SectionNames()
        {
            var names = new List<string>();
            foreach (var section in Sections) if (section.Name != null) names.Add(section.Name);
            return names;
        }

        internal void ToggleSectionForProbe(string name)
        {
            if (!CollapsedSections.Remove(name)) CollapsedSections.Add(name);
            Rebuild();
        }

        /// <summary>Sonde : les titres des lignes de premier niveau, dans l'ordre
        /// affiché (sections comprises, « — » pour un filet).</summary>
        /// <summary>Sonde : la ligne « Graphe relationnel » est-elle dans la Pile ?</summary>
        internal bool GraphRowShownForProbe { get { return _nodesById.ContainsKey(MainWindow.GraphItemId); } }

        internal List<string> TopRowsForProbe()
        {
            var rows = new List<string>();
            foreach (var entry in _tree.Items)
            {
                var row = entry as TreeViewItem;
                if (row == null) continue;
                if (SectionLockLabelOf(row) != null) { rows.Add("verrou:" + SectionLockLabelOf(row)); continue; } // l'Univers verrouillé (26/12)
                var item = row.Tag as BinderItem;
                if (item != null) { rows.Add(item.Title); continue; }
                var label = row.Header as string;
                var block = row.Header as TextBlock;
                rows.Add(label ?? (block != null ? block.Text : row.Header is Border ? "—" : SectionLabelOf(row) ?? "?"));
            }
            return rows;
        }

        private static string SectionLabelOf(TreeViewItem row)
        {
            var panel = row.Header as Panel;
            if (panel == null) return null;
            foreach (var child in panel.Children)
            {
                var block = child as TextBlock;
                if (block == null) continue;
                // Le nom tel que la section le porte (son étiquette est en capitales sous « Ascension »).
                var tag = block.Tag as string;
                if (tag != null && tag.StartsWith("section:") && block.Text != null && block.Text.Length >= tag.Length - 8) return tag.Substring(8) + block.Text.Substring(tag.Length - 8);
                return block.Text;
            }
            return null;
        }

        /// <summary>Une racine se montre-t-elle ? La racine Cartes mentales
        /// n'apparaît qu'avec le module Mental-o (29/09) — ou si le projet
        /// en contient déjà (elles restent atteignables, avec leur tuile
        /// d'attente). Le projet la garde : rien ne change dans le .plot.</summary>
        private static bool RootShown(BinderItem root)
        {
            // Le profil (1.1.0) cache les Fiches ou les Plans : la racine reste
            // dans le projet, la Pile ne la montre plus.
            if (root.CategoryKey == Project.KeySheets && !Profiles.Enabled(Profiles.Sheets)) return false;
            if (root.CategoryKey == Project.KeyPlans && !Profiles.Enabled(Profiles.Plans)) return false;
            return !(root.CategoryKey == Project.KeyMindMaps
                && MindMapModules.Provider == null && root.Children.Count == 0);
        }

        private BinderItem RootByKey(string key)
        {
            foreach (var root in _project.Roots)
                if (root.CategoryKey == key) return root;
            return null;
        }

        public void Rebuild()
        {
            if (_project == null) return;
            _rebuilding = true;
            try
            {
                _tree.Items.Clear();
                _nodesById.Clear();
                // L'Univers (26/12) : le cinquième personnage l'ouvre pour de bon — vu ici, à chaque rebâti de la Pile.
                if (UniverseLock.TryUnlock(_project))
                {
                    var unlocked = UniverseUnlocked;
                    if (unlocked != null) Avalonia.Threading.Dispatcher.UIThread.Post(unlocked);
                }
                var universe = UniverseLock.StateFor(_project);
                var placed = new HashSet<BinderItem>();
                foreach (var root in _project.Roots)
                {
                    if (!root.IsHomeRoot) continue;
                    _tree.Items.Add(BuildNode(root));
                    placed.Add(root);
                    // Un filet sous l'Accueil (b41) : un point d'entrée, pas
                    // un dossier de travail comme les racines qui suivent.
                    _tree.Items.Add(DividerRow());
                }
                foreach (var section in Sections)
                {
                    var roots = new List<BinderItem>();
                    // L'UNIVERS FERMÉ (26/12) : verrouillé (Écrivain·e), une seule ligne — son nom et le cadenas, sans
                    // ses trois pages ; masqué (« Moi-même »), rien. Les racines restent dans le projet.
                    if (section.Name == "Univers" && universe != UniverseLock.State.Open)
                    {
                        foreach (var key in section.Keys) { var hiddenRoot = RootByKey(key); if (hiddenRoot != null) placed.Add(hiddenRoot); }
                        if (universe == UniverseLock.State.Locked) _tree.Items.Add(LockedUniverseRow(section));
                        continue;
                    }
                    foreach (var key in section.Keys)
                    {
                        var root = RootByKey(key);
                        if (root != null && RootShown(root)) roots.Add(root);
                    }
                    // Les entrées FIXES de la section, qui ne sont pas des racines du projet : l'Atelier (21/11),
                    // les Relectures (02/12) et le Centre d'aide (21/12) sous Outils ; le graphe relationnel
                    // (1.1.0, 28/10) et le Profiler sous l'Encyclopédie — des pages comme les autres :
                    // sélectionnables, dans l'historique et les onglets.
                    var pages = new List<BinderItem>();
                    if (section.Name == "Outils")
                    {
                        if (AtelierItem != null) pages.Add(AtelierItem);
                        if (ReviewsItem != null) pages.Add(ReviewsItem);
                        if (CorrectionItem != null) pages.Add(CorrectionItem);
                        if (HelpItem != null) pages.Add(HelpItem);
                    }
                    else if (section.Name == "Encyclopédie" && GraphItem != null && Profiles.Enabled(Profiles.Graph))
                    {
                        pages.Add(GraphItem);
                        if (ProfilerItem != null) pages.Add(ProfilerItem);
                    }
                    // UNE SECTION SANS RIEN À MONTRER NE PARAÎT PAS, titre compris (24/12, revue 2.0.0) : en
                    // profil Éditeur·ice, les Plans masqués laissaient « Structure » seule, avec « En construction ».
                    if (roots.Count == 0 && pages.Count == 0) continue;
                    if (section.Name == null) _tree.Items.Add(DividerRow());
                    else
                    {
                        var collapsed = CollapsedSections.Contains(section.Name);
                        _tree.Items.Add(SectionRow(section.Name, collapsed, roots.Count));
                        if (collapsed) { foreach (var root in roots) placed.Add(root); continue; }
                    }
                    foreach (var root in roots)
                    {
                        _tree.Items.Add(BuildNode(root));
                        placed.Add(root);
                    }
                    foreach (var page in pages) _tree.Items.Add(BuildNode(page));
                }
                // Une racine qu'aucune section ne nomme (un .plot plus récent) :
                // jamais perdue, posée à la suite.
                foreach (var root in _project.Roots)
                    if (!placed.Contains(root) && RootShown(root)) _tree.Items.Add(BuildNode(root));

                TreeViewItem selected;
                if (_selectedId != null && _nodesById.TryGetValue(_selectedId, out selected))
                {
                    DeselectUnder(_tree, selected); // une seule ligne (1.0.5-b)
                    selected.IsSelected = true;
                }
                else
                    _selectedId = null;
                // Le lot survit au rebâti (déplacement, couleur…) ; ce qui a
                // disparu en sort.
                if (_multi.Count > 0)
                {
                    _multi.RemoveWhere(delegate(string id) { return !_nodesById.ContainsKey(id); });
                    ApplyMultiVisuals();
                }
            }
            finally
            {
                _rebuilding = false;
            }
        }

        /// <summary>La ligne de l'Univers verrouillé (26/12) : le cadenas, le nom de la section, son filet.
        /// C'est une vraie ligne de l'arbre, qui porte la première racine de l'Univers et répond pour les trois :
        /// un clic, le clavier, la recherche rapide ou l'historique y mènent, et la fenêtre montre l'écran verrouillé.</summary>
        private TreeViewItem LockedUniverseRow(PileSection section)
        {
            var row = new DockPanel { Margin = new Thickness(0, 7, 8, 2), MinWidth = 120, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
            var padlock = Icons.Make("padlock", 11, Chrome.SoftText) as Control;
            if (padlock != null)
            {
                padlock.VerticalAlignment = VerticalAlignment.Center;
                padlock.Margin = new Thickness(0, 0, 5, 0);
                DockPanel.SetDock(padlock, Dock.Left);
                row.Children.Add(padlock);
            }
            var ascent = AscensionArt.On;
            var label = new TextBlock
            {
                Text = ascent ? section.Name.ToUpper(System.Globalization.CultureInfo.CurrentCulture) : section.Name,
                Foreground = ascent ? (IBrush)Chrome.Accent : Chrome.SoftText,
                LetterSpacing = ascent ? 1.6 : 0,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Tag = "section-lock:" + section.Name // sonde
            };
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(new RubricLine());
            ToolTip.SetTip(row, "Univers verrouillé : créez cinq fiches de personnages pour l'ouvrir (" + UniverseLock.CountText(_project) + ")");
            BinderItem first = null;
            foreach (var key in section.Keys) { var root = RootByKey(key); if (root != null && first == null) first = root; }
            var node = new TreeViewItem { Header = row, Tag = first };
            Avalonia.Automation.AutomationProperties.SetName(node, "Univers verrouillé");
            foreach (var key in section.Keys) { var root = RootByKey(key); if (root != null) _nodesById[root.Id] = node; }
            return node;
        }

        internal bool UniverseLockRowForProbe
        {
            get { foreach (var entry in _tree.Items) { var row = entry as TreeViewItem; if (row != null && SectionLockLabelOf(row) != null) return true; } return false; }
        }

        private static string SectionLockLabelOf(TreeViewItem row)
        {
            var panel = row.Header as DockPanel;
            if (panel == null) return null;
            foreach (var child in panel.Children)
            {
                var block = child as TextBlock;
                var tag = block == null ? null : block.Tag as string;
                if (tag != null && tag.StartsWith("section-lock:", StringComparison.Ordinal)) return block.Text;
            }
            return null;
        }

        /// <summary>Un filet seul, inerte (sous l'Accueil, avant la Corbeille).</summary>
        private static TreeViewItem DividerRow()
        {
            return new TreeViewItem
            {
                Header = new Border
                {
                    Height = 1,
                    Background = Chrome.Border,
                    Margin = new Thickness(0, 3, 8, 3),
                    MinWidth = 120
                },
                IsEnabled = false,
                Focusable = false
            };
        }

        /// <summary>La ligne d'une section (1.1.0) : le caret, le nom en
        /// petites capitales douces, un filet jusqu'au bord ; un clic la
        /// replie ou la déplie (le compte de ses racines quand repliée).
        /// Inerte pour la sélection et le dépôt, comme une ligne de catégorie.</summary>
        private TreeViewItem SectionRow(string name, bool collapsed, int roots)
        {
            var row = new DockPanel { Margin = new Thickness(0, 7, 8, 2), MinWidth = 120, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
            var caret = Icons.Make(collapsed ? "caret-right-bold" : "caret-down-bold", 9, Chrome.SoftText) as Control;
            if (caret != null)
            {
                caret.VerticalAlignment = VerticalAlignment.Center;
                caret.Margin = new Thickness(0, 0, 5, 0);
                DockPanel.SetDock(caret, Dock.Left);
                row.Children.Add(caret);
            }
            // « Ascension » (25/11) : la rubrique en capitales espacées, de métal ; son filet finit par un losange (RubricLine).
            var ascent = AscensionArt.On;
            var shown = name + (collapsed && roots > 0 ? "  (" + roots + ")" : "");
            var label = new TextBlock
            {
                Text = ascent ? shown.ToUpper(System.Globalization.CultureInfo.CurrentCulture) : shown,
                Foreground = ascent ? (IBrush)Chrome.Accent : Chrome.SoftText,
                LetterSpacing = ascent ? 1.6 : 0,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Tag = "section:" + name // sonde
            };
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(new RubricLine());
            ToolTip.SetTip(row, collapsed ? "Déplier « " + name + " »" : "Replier « " + name + " »");
            row.AddHandler(InputElement.PointerPressedEvent, delegate(object sender, PointerPressedEventArgs e) { e.Handled = true; }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            row.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                if (e.InitialPressMouseButton != MouseButton.Left) return;
                e.Handled = true;
                if (!CollapsedSections.Remove(name)) CollapsedSections.Add(name);
                // Le clic sur le nom se range dans les réglages (26/12) : cette section-là, dans l'état qu'on lui donne.
                AppSettings.RememberPileSection(name, CollapsedSections.Contains(name), SectionNames());
                AppSettings.Save();
                Rebuild();
            };
            return new TreeViewItem { Header = row, Focusable = false };
        }

        // L'en-tête surligné pendant un menu contextuel (batch 28).
        private Panel _menuTarget;

        // L'ENDROIT DU CLIC DROIT (01/12/2026, Rémi) : « Nouvel écrit » ou « Nouveau dossier » demandés
        // sur l'interligne d'un conteneur déplié — entre les chapitres 1 et 2 — naissent LÀ, pas en queue.
        // On retient le menu ouvert et l'enfant qui suit le clic ; le menu d'une tuile, lui, n'a pas d'endroit.
        private ContextMenu _spotMenu;
        private BinderItem _spotBefore;

        private void MarkSpot(TreeViewItem node, PointerEventArgs e)
        {
            _spotMenu = node.ContextMenu;
            _spotBefore = null;
            var header = node.Header as Control;
            if (header != null)
            {
                var inHeader = e.GetPosition(header).Y;
                if (inHeader >= 0 && inHeader <= header.Bounds.Height) return; // sur la ligne du conteneur lui-même : en queue, comme avant
            }
            _spotBefore = ChildBelow(node, e.GetPosition(_tree).Y);
        }

        /// <summary>Le premier enfant AFFICHÉ dont la ligne commence sous cette hauteur (repère de la Pile) ;
        /// null = plus rien dessous.</summary>
        private BinderItem ChildBelow(TreeViewItem node, double y)
        {
            foreach (var entry in node.Items)
            {
                var child = entry as TreeViewItem;
                var item = child == null ? null : child.Tag as BinderItem;
                if (item == null || !child.IsVisible) continue;
                var top = child.TranslatePoint(new Point(0, 0), _tree);
                if (top.HasValue && top.Value.Y >= y - 1) return item;
            }
            return null;
        }

        /// <summary>Où poser ce qui naît de ce menu : juste après <paramref name="after"/> (clic sur un écrit),
        /// à l'endroit du clic (interligne d'un conteneur), sinon -1 = en queue.</summary>
        private int SpotIn(MenuPlan plan, BinderItem parent, BinderItem after)
        {
            if (after != null)
            {
                var at = parent.Children.IndexOf(after);
                return at < 0 ? -1 : at + 1;
            }
            if (plan.Menu == null || plan.Menu != _spotMenu || _spotBefore == null) return -1;
            return parent.Children.IndexOf(_spotBefore);
        }

        /// <summary>Sonde : le clic droit tombé à cette hauteur de la Pile, sur l'interligne de ce conteneur.</summary>
        internal void MarkSpotForProbe(string containerId, double y)
        {
            TreeViewItem node;
            if (!_nodesById.TryGetValue(containerId, out node)) return;
            _spotMenu = node.ContextMenu;
            _spotBefore = ChildBelow(node, y);
        }

        /// <summary>Sonde : ce conteneur déplié.</summary>
        internal void ExpandForProbe(string id) { _expandedIds.Add(id); Rebuild(); }

        /// <summary>Sonde : un point de la Pile (son repère) dans celui de la fenêtre.</summary>
        internal Point? TreePointForProbe(double x, double y, Visual top) { return _tree.TranslatePoint(new Point(x, y), top); }

        /// <summary>Sonde : où naîtrait ce que le menu de ce conteneur crée (-1 = en queue).</summary>
        internal int SpotIndexForProbe(string containerId)
        {
            TreeViewItem node;
            var item = _project == null ? null : _project.FindById(containerId);
            if (item == null || !_nodesById.TryGetValue(containerId, out node)) return -2;
            return node.ContextMenu != null && node.ContextMenu == _spotMenu && _spotBefore != null ? item.Children.IndexOf(_spotBefore) : -1;
        }

        /// <summary>Sonde : le haut de la ligne de cet élément, dans le repère de la Pile.</summary>
        internal double RowTopForProbe(string id)
        {
            TreeViewItem node;
            if (!_nodesById.TryGetValue(id, out node)) return double.NaN;
            var top = node.TranslatePoint(new Point(0, 0), _tree);
            return top.HasValue ? top.Value.Y : double.NaN;
        }

        /// <summary>Sonde : le menu de la Pile de cet élément (celui de sa ligne).</summary>
        internal ContextMenu NodeMenuForProbe(string id)
        {
            TreeViewItem node;
            return _nodesById.TryGetValue(id, out node) ? node.ContextMenu : null;
        }

        private void ClearMenuHighlight()
        {
            if (_menuTarget == null) return;
            _menuTarget.ClearValue(Panel.BackgroundProperty);
            _menuTarget = null;
            if (_multi.Count > 0) ApplyMultiVisuals(); // la ligne du lot reprend sa teinte
        }

        private TreeViewItem BuildNode(BinderItem item)
        {
            var node = new TreeViewItem
            {
                Tag = item,
                Header = BuildHeader(item),
                IsExpanded = _expandedIds.Contains(item.Id)
            };
            node.Expanded += OnNodeExpandedChanged;
            node.Collapsed += OnNodeExpandedChanged;
            node.ContextMenu = BuildContextMenu(item);
            if (item.Kind == ItemKind.Book)
            {
                // Les gabarits d'abord, puis un filet, puis les documents.
                var gabarits = 0;
                foreach (var child in item.Children)
                    if (child.Kind == ItemKind.PageTemplate)
                    { node.Items.Add(BuildNode(child)); gabarits++; }
                if (gabarits > 0)
                    node.Items.Add(new TreeViewItem
                    {
                        Header = new Border
                        {
                            Height = 1,
                            Background = Chrome.Border,
                            Margin = new Thickness(0, 2, 8, 2),
                            MinWidth = 120
                        },
                        IsEnabled = false,
                        Focusable = false
                    });
                foreach (var child in item.Children)
                    if (child.Kind != ItemKind.PageTemplate)
                        node.Items.Add(BuildNode(child));
            }
            else if (IsSheetContainer(item))
                AddSheetChildren(node, item);
            else
                foreach (var child in item.Children)
                    node.Items.Add(BuildNode(child));
            _nodesById[item.Id] = node;
            return node;
        }

        /// <summary>Un conteneur de la racine Fiches (la racine, un dossier, un
        /// sous-dossier) qui contient au moins une fiche.</summary>
        private bool IsSheetContainer(BinderItem item)
        {
            if (_project == null || item.RootCategory().CategoryKey != Project.KeySheets) return false;
            foreach (var child in item.Children) if (child.Kind == ItemKind.Sheet) return true;
            return false;
        }

        /// <summary>Les enfants d'un conteneur de Fiches (29/09) : les dossiers
        /// et le reste dans leur ordre, puis les fiches PAR CATÉGORIE (l'ordre
        /// des catégories du projet, les sans-catégorie en dernier) et, dans
        /// chaque catégorie, par ordre alphabétique. Chaque catégorie s'annonce
        /// par une ligne — son nom et un filet — au même niveau que ses
        /// fiches : ni un dossier, ni un item, rien au tableau. Affichage
        /// seulement : l'ordre du modèle ne bouge pas.</summary>
        private void AddSheetChildren(TreeViewItem node, BinderItem item)
        {
            foreach (var child in item.Children)
                if (child.Kind != ItemKind.Sheet) node.Items.Add(BuildNode(child));
            // Catégories d'ensemble puis leurs sous-catégories (1.0.5), ces
            // dernières nommées par leur chemin (« Personnage › Héros »).
            var groups = new List<KeyValuePair<SheetCategory, List<BinderItem>>>();
            foreach (var category in _project.OrderedCategories())
                groups.Add(new KeyValuePair<SheetCategory, List<BinderItem>>(category, new List<BinderItem>()));
            var loose = new List<BinderItem>();
            foreach (var child in item.Children)
            {
                if (child.Kind != ItemKind.Sheet) continue;
                var category = _project.SheetCategoryOf(child);
                var placed = false;
                foreach (var group in groups)
                    if (group.Key == category) { group.Value.Add(child); placed = true; break; }
                if (!placed) loose.Add(child);
            }
            foreach (var group in groups)
            {
                if (group.Value.Count == 0) continue;
                // Repliable (1.0.5-a) : un clic sur la ligne cache ses fiches —
                // le même état que la boîte de la bibliothèque.
                var key = group.Key.Id;
                var collapsed = SheetLibraryView.CollapsedCategories.Contains(key);
                node.Items.Add(CategoryRow(_project.CategoryPath(group.Key) + (collapsed ? "  (" + group.Value.Count + ")" : ""), key, collapsed, group.Key.Color));
                if (collapsed) continue;
                foreach (var sheet in Alphabetical(group.Value)) node.Items.Add(BuildNode(sheet));
            }
            if (loose.Count > 0)
            {
                node.Items.Add(CategoryRow("Sans catégorie", null, false, null));
                foreach (var sheet in Alphabetical(loose)) node.Items.Add(BuildNode(sheet));
            }
        }

        private static List<BinderItem> Alphabetical(List<BinderItem> sheets)
        {
            var sorted = new List<BinderItem>(sheets);
            sorted.Sort(delegate(BinderItem a, BinderItem b)
            { return string.Compare(a.Title ?? "", b.Title ?? "", StringComparison.CurrentCultureIgnoreCase); });
            return sorted;
        }

        /// <summary>La ligne d'une catégorie : son nom en petit, un filet
        /// jusqu'au bord — inerte (ni sélection, ni menu, ni dépôt).</summary>
        private TreeViewItem CategoryRow(string name, string categoryId, bool collapsed, string color)
        {
            var row = new DockPanel { Margin = new Thickness(0, 5, 8, 2), MinWidth = 120 };
            var ink = color != null ? (IBrush)new SolidColorBrush(Ink.Parse(color).ToColor()) : Chrome.SoftText; // la couleur de la sous-catégorie (1.0.5-a)
            if (categoryId != null)
            {
                var caret = Icons.Make(collapsed ? "caret-right-bold" : "caret-down-bold", 9, ink) as Control;
                if (caret != null)
                {
                    caret.VerticalAlignment = VerticalAlignment.Center;
                    caret.Margin = new Thickness(0, 0, 4, 0);
                    DockPanel.SetDock(caret, Dock.Left);
                    row.Children.Add(caret);
                }
            }
            var label = new TextBlock
            {
                Text = name,
                Foreground = ink,
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(new Border { Height = 1, Background = Chrome.Border, VerticalAlignment = VerticalAlignment.Center });
            if (categoryId == null)
                return new TreeViewItem { Header = row, IsEnabled = false, Focusable = false }; // Tag nul, comme le filet sous l'Accueil
            // Repliable (1.0.5-a) : la ligne reste inerte pour la sélection et
            // le dépôt, mais le clic la replie ou la déplie.
            row.Background = Brushes.Transparent;
            row.Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(row, collapsed ? "Déplier" : "Replier");
            // TOUTE LA LIGNE replie (25/11, Rémi : « cliquer sur une sous-catégorie sans cliquer tout à
            // fait sur le texte ouvre une page "Sélectionnez un élément dans la pile" ») : le geste
            // n'était pris que par l'en-tête — un clic à côté (le retrait à gauche, la marge) tombait
            // sur la ligne de l'arbre, qui se SÉLECTIONNAIT sans rien porter, et le centre se vidait.
            // La ligne entière prend désormais le clic ; et si elle est choisie autrement (clavier),
            // la sélection est révoquée (OnSelectedItemChanged, CategoryRowMark).
            var line = new TreeViewItem { Header = row, Focusable = false, Tag = CategoryRowMark };
            line.AddHandler(InputElement.PointerPressedEvent, delegate(object sender, PointerPressedEventArgs e) { e.Handled = true; }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            line.AddHandler(InputElement.PointerReleasedEvent, delegate(object sender, PointerReleasedEventArgs e)
            {
                if (e.InitialPressMouseButton != MouseButton.Left) return;
                e.Handled = true;
                if (!SheetLibraryView.CollapsedCategories.Remove(categoryId)) SheetLibraryView.CollapsedCategories.Add(categoryId);
                Rebuild();
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            return line;
        }

        /// <summary>La marque d'une ligne de sous-catégorie de fiches : ni un élément, ni rien à ouvrir.</summary>
        internal const string CategoryRowMark = "category-row";

        /// <summary>Sonde (25/11) : la ligne de l'arbre d'une sous-catégorie de fiches.</summary>
        internal TreeViewItem CategoryRowForProbe(string categoryName)
        {
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(_tree))
            {
                var line = visual as TreeViewItem;
                if (line == null || !CategoryRowMark.Equals(line.Tag)) continue;
                foreach (var inner in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(line))
                {
                    var text = inner as TextBlock;
                    if (text != null && text.Text != null && (categoryName == null || text.Text.StartsWith(categoryName, StringComparison.Ordinal))) return line;
                }
            }
            return null;
        }

        /// <summary>Sonde (25/11) : la ligne d'une sous-catégorie choisie comme le ferait un clic à côté de son nom.</summary>
        internal void SelectRowForProbe(TreeViewItem line) { if (line != null) { _tree.SelectedItem = line; } }

        /// <summary>Sonde (1.0.5-a) : replier ou déplier une catégorie de la Pile.</summary>
        internal void ToggleCategoryRowForProbe(string categoryId)
        {
            if (!SheetLibraryView.CollapsedCategories.Remove(categoryId)) SheetLibraryView.CollapsedCategories.Add(categoryId);
            Rebuild();
        }

        /// <summary>Sonde : le nombre de lignes de fiches sous la racine Fiches.</summary>
        internal int SheetRowsForProbe()
        {
            var count = 0;
            foreach (var pair in _nodesById)
            {
                var item = pair.Value.Tag as BinderItem;
                if (item != null && item.Kind == ItemKind.Sheet) count++;
            }
            return count;
        }

        private Control BuildHeader(BinderItem item)
        {
            // Une rangée qui TRONQUE SON TITRE (26/11, Rémi : « Chapitre premier — Le ven », coupé sans points de
            // suspension) : dans une rangée horizontale ordinaire, le titre est mesuré sans borne et se fait
            // rogner par le bord de la Pile ; ici, c'est lui qui cède la place, avec ses points de suspension.
            var panel = new TrimRow();
            // Gabarits de pages : blueprint teinté de leur couleur.
            if (item.Kind == ItemKind.PageTemplate)
            {
                var brush = item.TemplateColor != null
                    ? (IBrush)new SolidColorBrush(Ink.Parse(item.TemplateColor).ToColor())
                    : Chrome.SoftText;
                var icon = Icons.Make("blueprint-bold", 12, brush) as Control;
                if (icon != null)
                {
                    icon.VerticalAlignment = VerticalAlignment.Center;
                    icon.Margin = new Thickness(0, 0, 6, 0);
                    panel.Children.Add(icon);
                }
            }
            else
                panel.Children.Add(ItemIcons.Render(item, 12,
                    item.IsCategory ? (IBrush)Chrome.Accent : Chrome.SoftText));
            // Le projet actif (1.0.5-a) : une pastille verte entre l'icône et le nom.
            if (_project != null && _project.ActiveScope() == item)
                panel.Children.Add(new Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Fill = Chrome.Ok,
                    Margin = new Thickness(5, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    [ToolTip.TipProperty] = "Projet actif",
                    Tag = "active-scope" // sonde
                });

            var title = new TextBlock
            {
                Text = item.Title,
                Foreground = Chrome.Ink,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            if (item.IsCategory)
            {
                title.FontWeight = FontWeight.SemiBold;
                title.Foreground = Chrome.SoftText;
            }
            panel.Children.Add(title);
            panel.Shrink = title;

            // Le bouton de repli de la Pile (29/09), collé à droite de la
            // ligne Accueil : un caret vers la gauche ; la coquille cache la
            // Pile et ne laisse qu'un caret vers la droite pour la rouvrir.
            // La pression est absorbée : elle ne sélectionne pas l'Accueil.
            if (item.IsHomeRoot)
            {
                var toggle = new Border
                {
                    Padding = new Thickness(6, 2, 4, 2),
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = Icons.Make("caret-left-bold", 11, Chrome.SoftText),
                    VerticalAlignment = VerticalAlignment.Center,
                    [ToolTip.TipProperty] = "Replier la Pile"
                };
                toggle.AddHandler(InputElement.PointerPressedEvent, delegate(object sender, PointerPressedEventArgs e) { e.Handled = true; }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                toggle.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
                {
                    if (e.InitialPressMouseButton != MouseButton.Left) return;
                    e.Handled = true;
                    var handler = CollapseRequested;
                    if (handler != null) handler();
                };
                var row = new DockPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
                DockPanel.SetDock(toggle, Dock.Right);
                row.Children.Add(toggle);
                // Le titre REMPLIT ce qui reste (07/10) : dans la StackPanel
                // horizontale il était mesuré sans borne et passait sous le
                // caret quand la Pile se resserrait ; dernier enfant du
                // DockPanel, il se tronque (CharacterEllipsis) avant le caret.
                panel.Children.Remove(title);
                DockPanel.SetDock(panel, Dock.Left);
                row.Children.Add(panel);
                row.Children.Add(title);
                return row;
            }

            // UN SEUL TRIANGLE PAR LIGNE, APRÈS LE TITRE (26/12, Rémi) : un livre pouvait en porter deux (un
            // rond orange et une pastille). Les raisons s'additionnent dans l'infobulle du triangle unique.
            var reasons = new List<string>();
            var flowReason = false;
            // — un chapitre qui finit sur une page impaire (18/10), même signe que l'entrée « Unifier » du menu
            var oddEnd = item.Kind == ItemKind.Text && ChapterOddEnd != null ? ChapterOddEnd(item) : 0;
            if (oddEnd > 0)
            {
                reasons.Add("Ce chapitre finit sur une page impaire (p. " + oddEnd
                    + ") : un verso blanc suivra. Clic droit › Unifier ajoute cette page blanche à sa fin.");
                flowReason = true;
            }
            // — un livre dont des documents s'écartent du gabarit
            if (item.Kind == ItemKind.Book && Profiles.Enabled(Profiles.BookFormat) && BookHasDivergentDocs(item))
                reasons.Add("Des documents de ce livre ne suivent pas son gabarit (clic droit › Appliquer le gabarit à tous les documents).");
            // — garde-fou d'imposition : le livre entier finit sur une page IMPAIRE (18/10 : un nombre de pages
            // impair est ce que l'imprimeur refuse). Débrayable par livre (Gabarits & Format › Contenu & Fichiers).
            if (item.Kind == ItemKind.Book && BookPageTotal != null && BookFlow.Enabled(item))
            {
                var total = BookPageTotal(item);
                if (total > 0 && total % 2 == 1)
                {
                    reasons.Add("La page finale de ce livre (" + total
                        + ") est impaire : il manque une page blanche pour une imposition correcte "
                        + "(clic droit sur le dernier chapitre › Unifier).");
                    flowReason = true;
                }
            }
            if (reasons.Count > 0)
            {
                var alert = Alerts.Make(12, AlertLevel.Check, reasons.ToArray());
                alert.Margin = new Thickness(5, 0, 0, 0);
                if (flowReason) alert.Tag = "flow-odd"; // sonde
                panel.Children.Add(alert);
            }

                        // Plus de renommage au double-clic (04/12, Rémi) : il ne tombait jamais juste. « Renommer… »
            // (clic droit, F2) ouvre une petite fenêtre — voir Rename.
            return panel;
        }

        private void OnNodeExpandedChanged(object sender, RoutedEventArgs e)
        {
            var node = e.Source as TreeViewItem;
            if (node == null) return;
            var item = node.Tag as BinderItem;
            if (item == null) return;
            if (node.IsExpanded) _expandedIds.Add(item.Id);
            else _expandedIds.Remove(item.Id);
            RememberExpansion();
            e.Handled = true;
        }

        /// <summary>Retient l'état déplié pour la prochaine session (réglages,
        /// par projet) — sans salir le projet.</summary>
        public void RememberExpansion()
        {
            if (ExpansionKey != null) AppSettings.RememberBinderExpanded(ExpansionKey, _expandedIds);
        }

        private TreeViewItem _selectedNode; // TreeView.SelectedItem d'Avalonia ignore les nœuds imbriqués : suivi ici

        // La sélection multiple de la Pile (1.0.3) : Ctrl+clic ajoute ou
        // retire une ligne (même grande catégorie — Écrits, Fiches… — sinon
        // tout tombe) ; surlignée en teinte d'accent ; sert surtout à
        // déplacer plusieurs éléments d'un coup, et à Suppr.
        private readonly HashSet<string> _multi = new HashSet<string>();
        private BinderItem _multiPressed; // clic ordinaire sur une ligne du lot : décidé au relâchement
        public event Action<List<BinderItem>> MultiSelectionChanged;
        public Func<List<BinderItem>, ContextMenu> BatchMenuProvider;
        /// <summary>Suppr dans la Pile : vrai si la coquille s'en est chargée
        /// (des cartes cochées dans la zone centrale).</summary>
        public Func<bool> DeleteInterceptor;

        /// <summary>Les éléments du lot, dans l'ordre de la Pile.</summary>
        public List<BinderItem> MultiItems()
        {
            var result = new List<BinderItem>();
            if (_project == null || _multi.Count == 0) return result;
            foreach (var item in PileOrder())
                if (_multi.Contains(item.Id)) result.Add(item);
            return result;
        }

        /// <summary>Tous les éléments dans l'ordre où la Pile les MONTRE, de haut
        /// en bas : chaque conteneur suivi de ce qu'il contient (21/11). Project.AllItems
        /// va « par niveaux » — tous les livres, puis tous leurs chapitres : une plage
        /// MAJ+clic partie d'un livre ramassait les chapitres du livre voisin, et un
        /// lot à cheval sur deux niveaux ne sortait pas dans l'ordre de l'écran.</summary>
        private List<BinderItem> PileOrder()
        {
            var order = new List<BinderItem>();
            if (_project != null)
                foreach (var root in _project.Roots) Walk(root, order);
            return order;
        }

        private static void Walk(BinderItem item, List<BinderItem> into)
        {
            into.Add(item);
            foreach (var child in item.Children) Walk(child, into);
        }

        public void ClearMultiSelection()
        {
            if (_multi.Count == 0) return;
            _multi.Clear();
            ApplyMultiVisuals();
            AnnounceMulti();
        }

        private void AnnounceMulti()
        {
            var handler = MultiSelectionChanged;
            if (handler != null) handler(MultiItems());
        }

        private void ApplyMultiVisuals()
        {
            foreach (var pair in _nodesById)
            {
                var header = pair.Value.Header as Panel;
                if (header == null || ReferenceEquals(header, _menuTarget)) continue;
                if (_multi.Contains(pair.Key)) header.Background = Chrome.AccentTint;
                else header.ClearValue(Panel.BackgroundProperty);
            }
        }

        /// <summary>Ctrl+clic sur une ligne : vrai si le clic est absorbé par
        /// la sélection multiple (l'arbre ne doit pas sélectionner).</summary>
        private bool ToggleMulti(BinderItem item)
        {
            if (item == null || item.IsCategory || item.RootCategory() == null) return false;
            var root = item.RootCategory().CategoryKey;
            if (_multi.Count == 0)
            {
                // La ligne déjà choisie entre dans le lot, si elle est de la même famille.
                var current = SelectedItem;
                // …sauf si elle CONTIENT la ligne cliquée (21/11, Rémi) : le livre
                // ouvert entrait dans le lot dès qu'on cochait un de ses chapitres,
                // et « Envoyer à la corbeille » emportait le livre entier.
                if (current != null && !current.IsCategory && current.Id != item.Id
                    && current.RootCategory() != null && current.RootCategory().CategoryKey == root
                    && !item.IsDescendantOf(current))
                    _multi.Add(current.Id);
            }
            else
            {
                var first = MultiItems()[0];
                if (first.RootCategory().CategoryKey != root)
                {
                    // Une autre grande catégorie : la sélection multiple tombe,
                    // le clic redevient un clic ordinaire.
                    ClearMultiSelection();
                    return false;
                }
            }
            if (!_multi.Remove(item.Id)) { _multi.Add(item.Id); _multiAnchor = item; }
            if (_multi.Count == 1 && _selectedId != null && _multi.Contains(_selectedId)) _multi.Clear(); // retombé sur la seule ligne sélectionnée
            ApplyMultiVisuals();
            AnnounceMulti();
            return true;
        }

        /// <summary>La sonde : le Ctrl+clic sur cette ligne.</summary>
        internal void ToggleMultiForProbe(string id) { ToggleMulti(_project.FindById(id)); }

        /// <summary>MAJ+clic (1.0.5) : tout ce qui se trouve entre l'ANCRE —
        /// la ligne sélectionnée, ou la dernière du lot — et la ligne cliquée,
        /// dans l'ordre de la Pile, parmi les lignes VISIBLES de la même
        /// grande catégorie (un dossier replié n'ouvre pas ses enfants).
        /// Faux si rien ne peut servir d'ancre.</summary>
        private bool RangeMulti(BinderItem item)
        {
            if (item == null || item.IsCategory || item.RootCategory() == null) return false;
            var anchor = _multi.Count > 0 ? _multiAnchor : SelectedItem;
            if (anchor == null || anchor.IsCategory || anchor == item) return false;
            var root = item.RootCategory().CategoryKey;
            if (anchor.RootCategory() == null || anchor.RootCategory().CategoryKey != root) return false;
            var order = new List<BinderItem>();
            foreach (var candidate in PileOrder())
                if (!candidate.IsCategory && _nodesById.ContainsKey(candidate.Id)
                    && candidate.RootCategory() != null && candidate.RootCategory().CategoryKey == root)
                    order.Add(candidate);
            var a = order.IndexOf(anchor);
            var b = order.IndexOf(item);
            if (a < 0 || b < 0) return false;
            // Un conteneur d'un des deux bouts n'entre pas dans la plage (21/11) :
            // du livre ouvert à son cinquième chapitre, ce sont cinq chapitres
            // qu'on vise, pas le livre — qui les emporterait tous à la corbeille.
            for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++)
            {
                var row = order[i];
                if (row != item && row != anchor && (item.IsDescendantOf(row) || anchor.IsDescendantOf(row))) continue;
                if (row == anchor && item.IsDescendantOf(anchor)) continue;
                if (row == item && anchor.IsDescendantOf(item)) continue;
                _multi.Add(row.Id);
            }
            if (_multi.Count > 0 && _multiAnchor == null) _multiAnchor = item;
            ApplyMultiVisuals();
            AnnounceMulti();
            return true;
        }
        private BinderItem _multiAnchor; // la dernière ligne entrée dans le lot par Ctrl+clic

        /// <summary>La sonde : le MAJ+clic sur cette ligne.</summary>
        internal bool RangeMultiForProbe(string id) { return RangeMulti(_project.FindById(id)); }
        internal int MultiCountForProbe { get { return _multi.Count; } }

        /// <summary>Le lot à la corbeille (1.0.3), une étape d'annulation.</summary>
        public void DeleteMany(List<BinderItem> items)
        {
            var action = new TrashManyAction(_project.Trash, items);
            if (action.Count == 0) return;
            _multi.Clear();
            AnnounceMulti();
            RunAndSelect(action, null, _project.Trash.Id);
        }

        private void OnSelectedItemChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_rebuilding) return;
            // Avalonia : SelectedItem n'est pas encore à jour quand l'événement
            // part d'un nœud imbriqué — le nœud ajouté fait foi.
            TreeViewItem node;
            if (e == null)
            {
                // Annonce directe depuis SelectItem : le nœud demandé.
                if (_selectedId == null || !_nodesById.TryGetValue(_selectedId, out node)) node = null;
            }
            else node = (e.AddedItems != null && e.AddedItems.Count > 0 ? e.AddedItems[0] : _selectedNode) as TreeViewItem;
            // Une ligne de sous-catégorie de fiches n'est pas un élément (25/11) : choisie quand même
            // (le clavier), elle rend la main à la ligne d'avant — le centre ne se vide plus.
            if (node != null && CategoryRowMark.Equals(node.Tag))
            {
                _keyboardNav = false;
                RestoreSelection(node);
                return;
            }
            _selectedNode = node;
            var id = node == null || !(node.Tag is BinderItem)
                ? null : ((BinderItem)node.Tag).Id;
            if (Environment.GetEnvironmentVariable("MARABOOK_TRACE") == "1") Console.WriteLine("  [trace] Pile : sélection " + (id ?? "null") + " attendu=" + _expectedSelectId + " rebuilding=" + _rebuilding);

            // WPF selects a TreeViewItem the moment it RECEIVES the keyboard
            // focus (TreeViewItem.OnGotFocus → Select) — and masquer une vue
            // qui portait le focus le fait retomber sur un nœud de l'arbre.
            // Toute sélection qui ne vient ni d'un clic sur CE nœud, ni du
            // clavier, ni de SelectItem, est un fantôme : révoquée.
            var allowed = id == null || _keyboardNav || id == _expectedSelectId;
            _keyboardNav = false;
            if (!allowed)
            {
                RestoreSelection(node);
                return;
            }

            _selectedId = id;
            if (node != null) DeselectOthers(node); // une seule ligne surlignée (1.0.5-b)
            var handler = SelectionChanged;
            if (handler != null) handler(node == null ? null : (BinderItem)node.Tag);
        }

        /// <summary>Revokes a phantom selection: the previously selected node
        /// takes the selection back (silently), the phantom is deselected.</summary>
        private void RestoreSelection(TreeViewItem phantom)
        {
            _rebuilding = true;
            try
            {
                TreeViewItem node;
                if (_selectedId != null && _nodesById.TryGetValue(_selectedId, out node))
                {
                    DeselectUnder(_tree, node); // le fantôme s'éteint, lui seul reste (1.0.5-b)
                    node.IsSelected = true;
                }
                else if (phantom != null)
                    phantom.IsSelected = false;
            }
            finally
            {
                _rebuilding = false;
            }
        }

        public void SelectItem(string id)
        {
            SelectItem(id, true);
        }

        /// <summary>bringIntoView false = re-sélection silencieuse (le rappel
        /// anti-fantôme) : NE PAS faire défiler l'arbre, sinon la ligne bouge
        /// sous la souris entre les deux clics d'un double-clic (renommage).</summary>
        public void SelectItem(string id, bool bringIntoView)
        {
            // L'Univers verrouillé (26/12) : ses trois racines partagent UNE ligne, qui porte la première — la
            // Chronologie ou les Cartes demandées par leur nom deviennent cette ligne-là, sinon la sélection
            // attendue et la ligne choisie ne s'accordent pas et la demande passe pour une sélection fantôme.
            TreeViewItem lockRow;
            if (id != null && _nodesById.TryGetValue(id, out lockRow) && SectionLockLabelOf(lockRow) != null && lockRow.Tag is BinderItem)
                id = ((BinderItem)lockRow.Tag).Id;
            _selectedId = id;
            _expectedSelectId = id; // sélection programmée = légitime
            TreeViewItem node;
            if (id != null && !_nodesById.TryGetValue(id, out node) && UnfoldFor(id))
                _nodesById.TryGetValue(id, out node); // la ligne existe maintenant (1.0.5-b)
            // Une page de l'Univers que le profil ne montre pas (26/12) : jamais une porte sans effet — l'écran verrouillé.
            if (id != null && !_nodesById.ContainsKey(id) && _project != null && !UniverseLock.IsOpen(_project) && UniverseLock.Covers(_project.FindById(id)))
            {
                var blocked = UniverseBlocked;
                if (blocked != null) blocked();
                return;
            }
            if (id != null && _nodesById.TryGetValue(id, out node))
            {
                // Open the path down to the item so the selection is visible.
                var parent = node.Parent as TreeViewItem;
                while (parent != null)
                {
                    parent.IsExpanded = true;
                    parent = parent.Parent as TreeViewItem;
                }
                // UNE seule ligne surlignée (1.0.5-b) : l'arbre d'Avalonia
                // laissait la précédente sélectionnée quand la nouvelle l'était
                // par programme (lien wiki, Retour, tuile) — deux, puis trois
                // fiches « sélectionnées » dans la Pile.
                DeselectOthers(node);
                var wasSelected = node.IsSelected && _selectedNode == node;
                node.IsSelected = true;
                if (bringIntoView) BringIntoViewVertically(node);
                // Avalonia ne lève pas toujours SelectionChanged pour un nœud
                // imbriqué (parent replié à l'instant, arbre rebâti) : la vue
                // annonce elle-même la sélection — OnBinderSelection ignore
                // un doublon sur l'élément déjà ouvert. Une sélection demandée
                // (bringIntoView) sur la ligne déjà choisie s'annonce aussi
                // (1.0.5-b) : la fenêtre décide si la vue est déjà là.
                if (_selectedNode != node || (wasSelected && bringIntoView)) OnSelectedItemChanged(_tree, null);
            }
        }

        /// <summary>Une fiche sans ligne dans la Pile (1.0.5-b) : sa catégorie
        /// y est repliée (1.0.5-a) — la tuile double-cliquée dans la bibliothèque
        /// ne s'ouvrait plus, SelectItem ne trouvant rien. La catégorie (et ses
        /// parentes) se déplient, l'arbre se rebâtit ; vrai si quelque chose
        /// a changé.</summary>
        private bool UnfoldFor(string id)
        {
            // L'Atelier n'est pas du projet (22/11) : sa section, Outils, est repliée au lancement — elle se déplie pour lui.
            if ((AtelierItem != null && id == AtelierItem.Id) || (ReviewsItem != null && id == ReviewsItem.Id) || (CorrectionItem != null && id == CorrectionItem.Id) || (HelpItem != null && id == HelpItem.Id))
            {
                if (!CollapsedSections.Remove("Outils")) return false;
                Rebuild();
                return true;
            }
            var item = _project == null ? null : _project.FindById(id);
            if (item == null) return false;
            var changed = false;
            // La section de sa racine repliée (1.1.0) : elle se déplie.
            var section = SectionOf(item.RootCategory());
            if (section != null && section.Name != null && CollapsedSections.Remove(section.Name)) changed = true;
            if (item.Kind == ItemKind.Sheet)
            {
                var category = _project.SheetCategoryOf(item);
                while (category != null)
                {
                    if (SheetLibraryView.CollapsedCategories.Remove(category.Id)) changed = true;
                    category = category.ParentId == null ? null : _project.FindSheetCategory(category.ParentId);
                }
            }
            if (!changed) return false;
            Rebuild();
            return true;
        }

        /// <summary>Toutes les lignes de l'arbre sauf celle-ci perdent leur
        /// sélection, sans annonce (1.0.5-b).</summary>
        private void DeselectOthers(TreeViewItem keep)
        {
            var guard = _rebuilding;
            _rebuilding = true;
            try { DeselectUnder(_tree, keep); }
            finally { _rebuilding = guard; }
        }

        private static void DeselectUnder(ItemsControl host, TreeViewItem keep)
        {
            foreach (var entry in host.Items)
            {
                var row = entry as TreeViewItem;
                if (row == null) continue;
                if (row != keep && row.IsSelected) row.IsSelected = false;
                DeselectUnder(row, keep);
            }
        }

        /// <summary>Sonde (1.0.5-b) : le nombre de lignes sélectionnées de l'arbre.</summary>
        internal int SelectedRowsForProbe()
        {
            var count = 0;
            CountSelected(_tree, ref count);
            return count;
        }

        private static void CountSelected(ItemsControl host, ref int count)
        {
            foreach (var entry in host.Items)
            {
                var row = entry as TreeViewItem;
                if (row == null) continue;
                if (row.IsSelected) count++;
                CountSelected(row, ref count);
            }
        }

        // ------------------------------------------------------- context menus

        /// <summary>Le menu contextuel d'un item — public depuis le 14/09 :
        /// les tuiles de la bibliothèque de fiches offrent le même.</summary>
        public ContextMenu BuildContextMenu(BinderItem item)
        {
            return BuildContextMenu(item, false, true);
        }

        /// <summary>Le même menu pour les TUILES des corkboards, de la
        /// bibliothèque et de l'Accueil (14/09) : « Supprimer » demande
        /// confirmation, et les créations « au même niveau » de la Pile
        /// (Nouvelle fiche, Nouvel import, Nouveau plan) n'y sont pas.</summary>
        public ContextMenu BuildContextMenu(BinderItem item, bool confirmDelete)
        {
            return BuildContextMenu(item, confirmDelete, false);
        }

        /// <summary>Les GROUPES du menu contextuel (2.0.0, 22/11/2026, Rémi) : partout les
        /// mêmes, dans le même ordre, séparés d'un filet — un groupe vide n'en laisse pas.
        ///   Open      Ouvrir dans un nouvel onglet
        ///   Create    Nouvel écrit, Nouveau dossier, Nouvelle partie, Nouveau livre, Nouvelle fiche…
        ///   Exchange  Exporter…, Exporter l'Encyclopédie…, importer
        ///   State     Projet actif, Épingler à l'accueil, Épingler au rail, Vue scindée (une coche = actif)
        ///   Gestures  Unifier, Appliquer le gabarit du livre, Classer, Gérer les fiches, Restaurer
        ///   Identity  Renommer…, Options du livre…, Tuile…, Icône…
        ///   End       Dupliquer, Envoyer à la corbeille, Vider la corbeille</summary>
        private sealed class MenuPlan
        {
            public const int Open = 0, Create = 1, Exchange = 2, State = 3, Gestures = 4, Identity = 5, End = 6;
            private readonly List<object>[] _groups = new List<object>[7];

            public MenuPlan() { for (var i = 0; i < _groups.Length; i++) _groups[i] = new List<object>(); }

            public void Add(int group, object entry) { _groups[group].Add(entry); }

            public MenuItem Add(int group, string label, EventHandler<RoutedEventArgs> onClick)
            {
                var entry = new MenuItem { Header = label };
                entry.Click += onClick;
                _groups[group].Add(entry);
                return entry;
            }

            /// <summary>Une bascule : le libellé ne change pas, une coche dit que c'est en cours.</summary>
            public MenuItem Toggle(int group, string label, bool active, EventHandler<RoutedEventArgs> onClick)
            {
                var entry = Add(group, label, onClick);
                if (active) entry.Icon = Icons.Check(12, Chrome.Ink);
                entry.Tag = active ? "on" : "off";
                return entry;
            }

            /// <summary>Le menu bâti — à qui reconnaître l'endroit du clic droit (SpotIn).</summary>
            public ContextMenu Menu;

            public ContextMenu Build()
            {
                var menu = new ContextMenu();
                Menu = menu;
                foreach (var group in _groups)
                {
                    if (group.Count == 0) continue;
                    if (menu.Items.Count > 0) menu.Items.Add(new Separator());
                    foreach (var entry in group) menu.Items.Add(entry);
                }
                return menu.Items.Count == 0 ? null : menu;
            }
        }

        /// <summary>« Exporter… » (22/11) : le gestionnaire d'export, cet élément coché.</summary>
        public event Action<BinderItem> ExportRequested;
        /// <summary>« Envoyer en relecture… » (02/12) : un fichier .beta de ce livre, de ce dossier ou de cet écrit.</summary>
        public event Action<List<BinderItem>> ReviewRequested;
        /// <summary>L'élément a-t-il quelque chose à exporter (lui-même, ou ce qu'il contient) ? Posé par la coquille.</summary>
        public Func<BinderItem, bool> CanExport;
        /// <summary>« Appliquer le gabarit du livre » (22/11, dans le menu commun) : la mise en page de l'écrit suit son livre.</summary>
        public event Action<BinderItem> ApplyBookLayoutRequested;
        /// <summary>« Chapitrage &amp; Pagination… » (02/12) sur un écrit d'un livre.</summary>
        public event Action<List<BinderItem>> ChapteringRequested;

        /// <summary>Vrai quand un écrit de livre ne suit pas la mise en page de son livre.</summary>
        private bool StraysFromBook(BinderItem item)
        {
            if (item == null || item.Kind != ItemKind.Text || _project == null || !Profiles.Enabled(Profiles.BookFormat)) return false;
            var book = item.EnclosingBook();
            if (book == null || book.Book == null || book.Book.Template == null) return false;
            var effective = item.Page ?? _project.Page;
            return effective != null && !effective.SameLayout(book.Book.Template);
        }

        private ContextMenu BuildContextMenu(BinderItem item, bool confirmDelete, bool fromPile)
        {
            if (item.IsCategory && MainWindow.IsPageKey(item.CategoryKey)) return null; // la page du graphe, l'Atelier : rien à créer, renommer ni supprimer (28/10)
            // L'Accueil (batch 41) : rien à créer, rien à renommer, rien à supprimer — pas de menu du tout.
            if (item.IsHomeRoot) return null;
            // L'Astrolabe (16/11) n'a pas d'enfants dans la Pile : systèmes et mondes vivent dans sa page.
            if (item.IsCategory && item.CategoryKey == Project.KeyAstrolabe) return null;

            var plan = new MenuPlan();
            var rootKey = item.RootCategory().CategoryKey;
            var inTrash = rootKey == Project.KeyTrash;
            // Les onglets (1.1.0) : tout élément de la Pile peut s'ouvrir dans
            // un onglet de plus — tant que la rangée a de la place.
            if (CanOpenTab != null && CanOpenTab())
                plan.Add(MenuPlan.Open, "Ouvrir dans un nouvel onglet", delegate
                {
                    var handler = NewTabRequested;
                    if (handler != null) handler(item);
                });

            if (inTrash)
            {
                if (!item.IsCategory) plan.Add(MenuPlan.Gestures, "Restaurer dans Écrits", delegate { Restore(item); });
                plan.Add(MenuPlan.End, "Vider la corbeille", delegate { EmptyTrash(); }).Foreground = HardDeleteInk;
                return plan.Build();
            }

            var exportable = CanExport != null && CanExport(item);
            EventHandler<RoutedEventArgs> export = delegate { var handler = ExportRequested; if (handler != null) handler(item); };

            // ------------------------------------------------ les racines
            if (item.IsCategory)
            {
                if (item.CategoryKey == Project.KeyDictionary) // ses entrées vivent dans son écran (batch 33)
                    plan.Add(MenuPlan.Create, "Nouvelle entrée…", delegate { var handler = DictionaryEntryRequested; if (handler != null) handler(); });
                else if (item.CategoryKey == Project.KeyPlans)
                    plan.Add(MenuPlan.Create, "Nouveau plan", delegate { NewPlan(item); });
                else if (item.CategoryKey == Project.KeyMaps) // une image importée chacune (16/11)
                    plan.Add(MenuPlan.Create, "Nouvelle carte…", delegate { NewMap(); });
                else if (item.CategoryKey == Project.KeyTimelines)
                    plan.Add(MenuPlan.Create, "Nouvelle frise…", delegate { NewTimeline(item); });
                else if (item.CategoryKey == Project.KeyMindMaps)
                {
                    plan.Add(MenuPlan.Create, "Nouvelle carte mentale", delegate { NewMindMap(item); });
                    plan.Add(MenuPlan.Exchange, "Importer une carte (.tea)…", delegate { ImportMindMapDialog(item); });
                }
                else AddCreations(plan, item, rootKey);
                if (exportable) plan.Add(MenuPlan.Exchange, "Exporter…", export);
                // L'Encyclopédie (31/10, Rémi) : la racine Fiches exporte tout.
                if (item.CategoryKey == Project.KeySheets)
                    plan.Add(MenuPlan.Exchange, "Exporter l'Encyclopédie…", delegate { var handler = ExportEncyclopediaRequested; if (handler != null) handler(); });
                return plan.Build();
            }

            // ------------------------------------------------ créer
            // UN ÉCRIT (01/12/2026, Rémi : « créer à la position où le clic a été fait ») : ce qu’on crée depuis
            // sa ligne ou sa tuile naît JUSTE APRÈS lui, au même niveau — jamais DANS lui : seuls les
            // dossiers et les livres contiennent des écrits (BinderItem.CanHaveChildren).
            if (item.Kind == ItemKind.Text && item.Parent != null) AddCreations(plan, item.Parent, rootKey, item);
            else if (item.CanHaveChildren) AddCreations(plan, item, rootKey);
            // Depuis la Pile seulement (14/09) : créer AU MÊME NIVEAU que
            // l'item cliqué — une fiche à côté d'une fiche, un import à côté
            // d'un document de Recherche, un plan à côté d'un plan.
            if (fromPile)
            {
                var parent = item.Parent;
                if (item.Kind == ItemKind.Sheet) plan.Add(MenuPlan.Create, "Nouvelle fiche", delegate { NewSheet(parent); });
                else if (item.Kind == ItemKind.Media) plan.Add(MenuPlan.Create, "Nouvel import…", delegate { ImportMediaDialog(parent); });
                else if (item.Kind == ItemKind.Plan) plan.Add(MenuPlan.Create, "Nouveau plan", delegate { NewPlan(null); });
                else if (item.Kind == ItemKind.Timeline) plan.Add(MenuPlan.Create, "Nouvelle frise…", delegate { NewTimeline(null); });
                else if (item.Kind == ItemKind.Map) plan.Add(MenuPlan.Create, "Nouvelle carte…", delegate { NewMap(); });
                else if (item.Kind == ItemKind.MindMap) plan.Add(MenuPlan.Create, "Nouvelle carte mentale", delegate { NewMindMap(null); });
            }

            // ------------------------------------------------ exporter
            if (exportable) plan.Add(MenuPlan.Exchange, "Exporter…", export);
            // « Envoyer en relecture… » (02/12, Rémi) : un livre, un dossier d'écrits ou un écrit — dans un fichier .beta.
            if (rootKey == Project.KeyWritings && (item.Kind == ItemKind.Text || item.Kind == ItemKind.Book || item.Kind == ItemKind.Folder))
            {
                var review = new MenuItem { Header = "Envoyer en relecture…", Tag = "send-review" };
                review.Click += delegate
                {
                    var handler = ReviewRequested;
                    if (handler != null) handler(new List<BinderItem> { item });
                };
                plan.Add(MenuPlan.Exchange, review);
            }
            if (item.Kind == ItemKind.Sheet) // l'Encyclopédie (31/10) : son dialogue, cette fiche cochée
                plan.Add(MenuPlan.Exchange, "Exporter l'Encyclopédie…", delegate { var handler = ExportSheetRequested; if (handler != null) handler(item); });
            if (fromPile && item.Kind == ItemKind.MindMap)
                plan.Add(MenuPlan.Exchange, "Exporter la carte (.tea)…", delegate { ExportMindMap(item); });

            // ------------------------------------------------ l'état
            // Le projet actif (1.0.5-a) : un écrit, un dossier ou un livre
            // d'Écrits — le spectre par défaut des relevés ; un seul à la fois.
            if ((item.Kind == ItemKind.Text || item.Kind == ItemKind.Folder || item.Kind == ItemKind.Book)
                && !item.OffStory && !item.IsToc && rootKey == Project.KeyWritings)
            {
                var active = _project.ActiveScope() == item;
                plan.Toggle(MenuPlan.State, "Projet actif", active, delegate { SetActiveScope(active ? null : item); });
            }
            // Exclure des relevés de correction (31/12/2026, Rémi) : un brouillon, un hors-livre gardé dans
            // le livre — la correction du livre ne le lit plus. Une bascule annulable, cochée quand il est exclu.
            if (item.Kind == ItemKind.Text && item.Document != null && rootKey != Project.KeyTrash)
            {
                var proofBook = item.EnclosingBook();
                if (proofBook != null && proofBook.Book != null)
                {
                    var excluded = ProofScope.IsExcluded(item);
                    plan.Toggle(MenuPlan.State, "Exclure des relevés de correction", excluded, delegate { SetProofExcluded(item, !excluded); });
                }
            }
            // Épingler sur l'Accueil (batch 41) : une bascule annulable.
            plan.Toggle(MenuPlan.State, "Épingler à l'accueil", item.Pinned, delegate { TogglePin(item); });
            if (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet)
            {
                var sidePinned = IsSidePinned != null && IsSidePinned(item);
                plan.Toggle(MenuPlan.State, "Épingler au rail", sidePinned, delegate
                {
                    var handler = SidePinRequested;
                    if (handler != null) handler(item);
                });
                // La vue scindée (21/11) : l'élément s'ouvre À DROITE de celui qu'on a déjà, et s'y édite.
                var split = IsSplit != null && IsSplit(item);
                plan.Toggle(MenuPlan.State, "Vue scindée", split, delegate
                {
                    var handler = SplitRequested;
                    if (handler != null) handler(item);
                });
            }

            // ------------------------------------------------ les gestes propres à l'élément
            // « Unifier » (18/10) : le chapitre finit sur une page impaire —
            // une page blanche à sa fin, la pastille du signalement en icône.
            if (item.Kind == ItemKind.Text && ChapterOddEnd != null && ChapterOddEnd(item) > 0)
            {
                var unify = new MenuItem { Header = "Unifier", Icon = FlowIcon(12), Tag = "unify" };
                ToolTip.SetTip(unify, "Ajoute une page blanche à la fin de ce chapitre, au gabarit du document — comme un saut de page après sa dernière ligne. Don't thank me.");
                unify.Click += delegate
                {
                    var handler = UnifyRequested;
                    if (handler != null) handler(item);
                };
                plan.Add(MenuPlan.Gestures, unify);
            }
            // « Chapitrage & Pagination… » (02/12, Rémi) : sur un écrit d'un livre — ce qu'il fait dans la
            // pagination, le chapitrage et les décomptes. Remplace « Marquer comme page extra ».
            if (item.Kind == ItemKind.Text && item.EnclosingBook() != null && !item.IsInsideOutOfBook()
                && Profiles.Enabled(Profiles.BookExtraPages))
            {
                var chaptering = new MenuItem { Header = "Chapitrage & Pagination…", Tag = "chaptering" };
                chaptering.Click += delegate
                {
                    var handler = ChapteringRequested;
                    if (handler != null) handler(new List<BinderItem> { item });
                };
                plan.Add(MenuPlan.Gestures, chaptering);
            }
            if (StraysFromBook(item))
                plan.Add(MenuPlan.Gestures, "Appliquer le gabarit du livre", delegate { var handler = ApplyBookLayoutRequested; if (handler != null) handler(item); });
            // Un dossier de Fiches, depuis la Pile (29/09) : classer ses
            // fiches par ordre alphabétique — annulable.
            if (fromPile && item.CanHaveChildren && item.Children.Count > 1 && rootKey == Project.KeySheets)
                plan.Add(MenuPlan.Gestures, "Classer par ordre alphabétique", delegate { SortChildren(item); });
            // Un dossier de Fiches (1.0.5) : « Gérer les fiches › Casser le
            // dossier » — ses fiches rejoignent la racine Fiches, le
            // dossier part à la corbeille. Depuis la Pile ou une tuile.
            if (item.Kind == ItemKind.Folder && rootKey == Project.KeySheets)
            {
                var manage = new MenuItem { Header = "Gérer les fiches" };
                var sheets = new List<BinderItem>();
                BreakFolderAction.CollectSheets(item, sheets);
                var breakFolder = new MenuItem
                {
                    Header = "Casser le dossier",
                    IsEnabled = sheets.Count > 0,
                    [ToolTip.TipProperty] = sheets.Count == 0 ? "Aucune fiche dans ce dossier"
                        : "Renvoyer " + (sheets.Count == 1 ? "sa fiche" : "ses " + sheets.Count + " fiches") + " dans la catégorie Fiches, puis mettre le dossier à la corbeille"
                };
                breakFolder.Click += delegate { BreakFolder(item); };
                manage.Items.Add(breakFolder);
                plan.Add(MenuPlan.Gestures, manage);
            }

            // Le dossier Hors-livre (29/09) : ni renommé, ni changé d'icône, ni supprimé.
            if (item.IsOutOfBook) return plan.Build();

            // ------------------------------------------------ l'identité
            plan.Add(MenuPlan.Identity, "Renommer…", delegate { Rename(item); });
            if (item.Kind == ItemKind.Book)
                plan.Add(MenuPlan.Identity, "Options du livre…", delegate { BookOptions(item); });
            // « Tuile… » (22/11) : la couleur et l'image de la tuile dans UNE fenêtre — toute
            // tuile colorable (écrit, fiche, livre, dossier) ; l'image, pour un écrit ou un livre.
            if (HasTile(item))
                plan.Add(MenuPlan.Identity, "Tuile…", delegate { EditTile(item); }).Tag = "tile";
            // « Icône… » (22/11) : l'icône ET sa couleur dans la même fenêtre.
            plan.Add(MenuPlan.Identity, "Icône…", delegate { ChangeIcon(item); }).Tag = "icon";

            // ------------------------------------------------ la fin
            // Dupliquer (30/09) : écrit, fiche ou gabarit — la copie juste
            // après l'original, annulable.
            if (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet || item.Kind == ItemKind.PageTemplate)
                plan.Add(MenuPlan.End, "Dupliquer", delegate { Duplicate(item); });
            // Suppression DOUCE (29/09) : vers la corbeille, en orange —
            // elle se restaure ; la sèche (vider la corbeille) est rouge.
            plan.Add(MenuPlan.End, "Envoyer à la corbeille", async delegate
            {
                if (confirmDelete && !await ConfirmTrash(item)) return;
                Delete(item);
            }).Foreground = SoftDeleteInk;
            return plan.Build();
        }

        /// <summary>Ce qu'un conteneur peut recevoir — chaque racine ne propose que son contenu
        /// natif (pack du 12/09/2026) : Fiches = fiches et dossiers, Recherche = import seulement,
        /// Écrits = écrits, dossiers (des PARTIES dans un livre), livres. Le dépôt par
        /// glisser-déposer reste libre.</summary>
        private void AddCreations(MenuPlan plan, BinderItem item, string rootKey) { AddCreations(plan, item, rootKey, null); }

        /// <summary><paramref name="after"/> : l'écrit cliqué, quand le menu est le sien — ce qui se crée le suit.
        /// Sans lui, l'endroit du clic droit sur l'interligne du conteneur (SpotIn).</summary>
        private void AddCreations(MenuPlan plan, BinderItem item, string rootKey, BinderItem after)
        {
            if (rootKey == Project.KeySheets)
            {
                plan.Add(MenuPlan.Create, "Nouvelle fiche", delegate { NewSheet(item); });
                plan.Add(MenuPlan.Create, "Nouveau dossier", delegate { NewFolder(item, SpotIn(plan, item, after)); });
            }
            else if (rootKey == Project.KeyResearch)
            {
                plan.Add(MenuPlan.Create, "Importer des fichiers…", delegate { ImportMediaDialog(item); });
            }
            else
            {
                plan.Add(MenuPlan.Create, "Nouvel écrit", delegate { NewText(item, SpotIn(plan, item, after)); });
                if (!item.IsInsideOutOfBook()) // pas de parties dans le Hors-livre (29/09)
                {
                    // Dans un livre, un dossier est une PARTIE : elle se nomme ainsi.
                    if (item.EnclosingBook() != null) plan.Add(MenuPlan.Create, "Nouvelle partie", delegate { NewPart(item, SpotIn(plan, item, after)); });
                    else plan.Add(MenuPlan.Create, "Nouveau dossier", delegate { NewFolder(item, SpotIn(plan, item, after)); });
                }
                // Un Livre se crée dans Écrits uniquement, jamais dans un autre livre.
                if (rootKey == Project.KeyWritings && item.EnclosingBook() == null)
                    plan.Add(MenuPlan.Create, "Nouveau livre", delegate { NewBook(item); });
            }
        }

        /// <summary>Une PARTIE (22/11) : le dossier d'un livre, purement indicatif — la compilation et les folios le traversent.</summary>
        public void NewPart(BinderItem parent) { NewPart(parent, -1); }

        /// <summary><paramref name="index"/> : la place parmi les enfants (-1 = en queue) — l'endroit du clic droit.</summary>
        public async void NewPart(BinderItem parent, int index)
        {
            if (parent == null) parent = TargetParent();
            var title = await InputDialog.Ask(Ui.OwnerOf(this), "Nouvelle partie", "Nom de la partie :", "Partie");
            if (title == null) return;
            var item = new BinderItem { Kind = ItemKind.Folder, Title = title };
            RunAndSelect(new AddItemAction(parent, item, index), item.Id, parent.Id);
        }

        internal static bool HasTile(BinderItem item)
        {
            return item != null && (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet || item.Kind == ItemKind.Book || item.Kind == ItemKind.Folder);
        }

        /// <summary>« Tuile… » (22/11) : la fenêtre qui personnalise la tuile — sa couleur, son
        /// image. Chaque geste s'applique aussitôt, et s'annule comme avant (Ctrl+Z).</summary>
        public async void EditTile(BinderItem item)
        {
            if (item == null || item.IsCategory || _project == null) return;
            await TileDialog.Show(Ui.OwnerOf(this), _project, item,
                delegate(string value) { ApplyColor(item, value); },
                async delegate { await ChangeCardImageAsync(item); },
                delegate { RemoveCardImage(item); });
        }

        /// <summary>« Classer par ordre alphabétique » (29/09) : les enfants
        /// d'un dossier de Fiches, par titre — annulable.</summary>
        private void SortChildren(BinderItem folder)
        {
            if (folder == null || folder.Children.Count < 2) return;
            var action = new SortChildrenAction(folder);
            if (action.IsNoOp) return;
            RunAndSelect(action, null, folder.Id);
        }

        private void ApplyColor(BinderItem item, string value)
        {
            if (item == null || item.CardColor == value) return;
            RunAndSelect(new ChangeColorAction(item, value), null, null);
        }

        /// <summary>« Supprimer » depuis une tuile (14/09) : on demande —
        /// l'item part à la corbeille, d'où on le restaure, mais une tuile
        /// se clique vite.</summary>
        public async Task<bool> ConfirmTrash(BinderItem item)
        {
            if (item == null) return false;
            var what = item.Kind == ItemKind.Book ? "le livre" : item.Kind == ItemKind.Folder ? "le dossier"
                : item.Kind == ItemKind.Sheet ? "la fiche" : item.Kind == ItemKind.Plan ? "le plan" : item.Kind == ItemKind.MindMap ? "la carte" : item.Kind == ItemKind.Map ? "la carte" : item.Kind == ItemKind.Timeline ? "la frise"
                : item.Kind == ItemKind.PageTemplate ? "le gabarit" : item.Kind == ItemKind.Media ? "le document" : "l'écrit";
            var answer = MessageDialog.Show(Ui.OwnerOf(this),
                "Envoyer " + what + " « " + item.Title + " » à la corbeille ?"
                + (item.Children.Count > 0 ? "\nSon contenu part avec." : ""),
                AppInfo.Name, MessageButtons.YesNo, MessageIcon.Question);
            return await answer == MessageResult.Yes;
        }

        public static readonly IBrush SoftDeleteInk = Chrome.Warn;   // vers la corbeille : se restaure
        public static readonly IBrush HardDeleteInk = Chrome.Danger; // définitif

        // ------------------------------------------------------- operations

        /// <summary>The parent that receives a new item, given the current
        /// selection. Texts can carry children, but new items land as their
        /// siblings — nesting under a text is an explicit act (Ctrl+drop).</summary>
        private BinderItem TargetParent()
        {
            var selected = SelectedItem;
            if (selected == null || IsSpecialRoot(selected))
                return _project.Category(Project.KeyWritings);
            return selected.IsContainer ? selected : selected.Parent;
        }

        /// <summary>Corbeille et Dictionnaire : des racines qui ne reçoivent
        /// rien par création, import ou dépôt.</summary>
        private static bool IsSpecialRoot(BinderItem item)
        {
            var key = item.RootCategory().CategoryKey;
            return key == Project.KeyTrash || key == Project.KeyDictionary || key == Project.KeyPlans || key == Project.KeyTimelines || key == Project.KeyAstrolabe || key == Project.KeyMaps
                || key == Project.KeyHome; // l'Accueil (b41) : un point d'entrée, pas un dossier
        }

        /// <summary>Un nouveau plan (batch 35), toujours dans la racine Plans.</summary>
        public async void NewPlan(BinderItem parent)
        {
            if (!Profiles.Enabled(Profiles.Plans)) return; // profil sans plans (1.1.0)
            var root = _project.Category(Project.KeyPlans);
            if (root == null) return;
            var title = await InputDialog.Ask(Ui.OwnerOf(this), "Nouveau plan", "Nom du plan :", "Nouveau plan");
            if (title == null) return;
            var item = new BinderItem { Kind = ItemKind.Plan, Title = title, Plan = new PlanInfo() };
            RunAndSelect(new AddItemAction(root, item, -1), item.Id, root.Id);
        }

        /// <summary>Une nouvelle frise (1.2.0), toujours dans la racine Frises :
        /// le système de notation du temps d'abord, le nom ensuite.</summary>
        public async void NewTimeline(BinderItem parent)
        {
            var root = _project.Category(Project.KeyTimelines);
            if (root == null) return;
            var choice = await NewTimelineDialog.Ask(Ui.OwnerOf(this), _project);
            if (choice == null) return;
            if (choice.SystemIsNew) _project.TimeSystems.Add(choice.System);
            var item = new BinderItem
            {
                Kind = ItemKind.Timeline, Title = choice.Title,
                Timeline = new TimelineInfo { SystemId = choice.System.Id, Types = TimelineInfo.DefaultTypes(), From = choice.From, To = choice.To }
            };
            RunAndSelect(new AddItemAction(root, item, -1), item.Id, root.Id);
        }

        /// <summary>Une nouvelle carte (2.0.0, 16/11), toujours dans la racine Cartes : la fenêtre
        /// demande son image, la découpe en tuiles, et la carte s'ouvre.</summary>
        public void NewMap()
        {
            var handler = NewMapRequested;
            if (handler != null) handler();
        }

        public event Action NewMapRequested;

        /// <summary>La carte fabriquée par la fenêtre d'import entre dans la Pile (Ctrl+Z la retire).</summary>
        public void AddMap(BinderItem item)
        {
            var root = _project.Category(Project.KeyMaps);
            if (root == null || item == null) return;
            RunAndSelect(new AddItemAction(root, item, -1), item.Id, root.Id);
        }

        // ============================================================ cartes mentales (22/09)

        /// <summary>Une carte neuve : le module Mental-o fabrique le .tea vierge.</summary>
        public async void NewMindMap(BinderItem parent)
        {
            var root = _project.Category(Project.KeyMindMaps);
            if (root == null) return;
            var provider = MindMapModules.Provider;
            if (provider == null)
            {
                MessageDialog.Show(Ui.OwnerOf(this),
                    "Les cartes mentales demandent le module Mental-o : Préférences › DLC.",
                    "Cartes mentales", MessageButtons.OK, MessageIcon.Information);
                return;
            }
            var title = await InputDialog.Ask(Ui.OwnerOf(this), "Nouvelle carte mentale", "Nom de la carte :", "Nouvelle carte");
            if (title == null) return;
            var item = new BinderItem { Kind = ItemKind.MindMap, Title = title, MapBytes = provider.NewMap(title) };
            RunAndSelect(new AddItemAction(root, item, -1), item.Id, root.Id);
        }

        /// <summary>Un .tea de Mental-o entre tel quel dans le projet.</summary>
        public async void ImportMindMapDialog(BinderItem parent)
        {
            var root = _project.Category(Project.KeyMindMaps);
            if (root == null) return;
            var dialogPaths = await Ui.PickOpenFiles(this, "", MindMaps.OpenFilter);
            if (dialogPaths == null || dialogPaths.Length == 0) return;
            var items = new List<BinderItem>();
            foreach (var path in dialogPaths)
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    if (!MindMaps.Inspect(bytes).Readable) throw new InvalidDataException("ce n'est pas une carte Mental-o");
                    items.Add(new BinderItem { Kind = ItemKind.MindMap, Title = System.IO.Path.GetFileNameWithoutExtension(path), MapBytes = bytes });
                }
                catch (Exception error)
                {
                    MessageDialog.Show(Ui.OwnerOf(this), "Import impossible de « " + System.IO.Path.GetFileName(path) + "» : " + error.Message,
                        "Cartes mentales", MessageButtons.OK, MessageIcon.Warning);
                }
            }
            if (items.Count == 0) return;
            RunAndSelect(new AddItemsAction(root, items), items[items.Count - 1].Id, root.Id);
        }

        /// <summary>La carte redevient un .tea ouvrable dans Mental-o.</summary>
        public async void ExportMindMap(BinderItem item)
        {
            if (item == null || item.Kind != ItemKind.MindMap || item.MapBytes == null) return;
            var dialogPath = await Ui.PickSaveFile(this, "", MindMaps.SaveFilter, SafeName(item.Title) + MindMaps.Extension);
            if (dialogPath == null) return;
            try { File.WriteAllBytes(dialogPath, item.MapBytes); }
            catch (Exception error)
            {
                MessageDialog.Show(Ui.OwnerOf(this), "Export impossible : " + error.Message, "Cartes mentales", MessageButtons.OK, MessageIcon.Warning);
            }
        }

        private static string SafeName(string name)
        {
            return Persistence.FileNames.Clean(name, "carte");
        }

        /// <summary>La copie d'un item juste après lui (30/09), annulable, choisie.</summary>
        public void Duplicate(BinderItem item)
        {
            if (item == null || item.Parent == null || item.IsCategory) return;
            var copy = item.Duplicate();
            var index = item.Parent.Children.IndexOf(item) + 1;
            RunAndSelect(new AddItemAction(item.Parent, copy, index), copy.Id, item.Parent.Id);
        }

        public void NewText(BinderItem parent) { NewText(parent, -1); }

        public async void NewText(BinderItem parent, int index)
        {
            if (parent == null) parent = TargetParent();
            var title = await InputDialog.Ask(Ui.OwnerOf(this), "Nouvel écrit", "Titre de l'écrit :", "Nouvel écrit");
            if (title == null) return;
            var item = new BinderItem { Kind = ItemKind.Text, Title = title };
            item.Document = TextDocument.FromPlainText(""); // jamais zéro paragraphe
            // Created inside a book: the document inherits the gabarit.
            var book = parent.EnclosingBook();
            if (book != null && book.Book != null)
                item.Page = book.Book.Template.Clone();
            RunAndSelect(new AddItemAction(parent, item, index), item.Id, parent.Id);
        }

        public void NewFolder(BinderItem parent) { NewFolder(parent, -1); }

        public async void NewFolder(BinderItem parent, int index)
        {
            if (parent == null) parent = TargetParent();
            var title = await InputDialog.Ask(Ui.OwnerOf(this), "Nouveau dossier", "Nom du dossier :", "Nouveau dossier");
            if (title == null) return;
            var item = new BinderItem { Kind = ItemKind.Folder, Title = title };
            RunAndSelect(new AddItemAction(parent, item, index), item.Id, parent.Id);
        }

        /// <summary>Books live in Écrits only (never nested in another book):
        /// out-of-scope parents fall back to the Écrits category.</summary>
        public async void NewBook(BinderItem parent)
        {
            if (parent == null) parent = TargetParent();
            if (parent.RootCategory().CategoryKey != Project.KeyWritings
                || parent.EnclosingBook() != null)
                parent = _project.Category(Project.KeyWritings);
            // Titre, format (A5) et marges miroir (29/10, Rémi) ; sans
            // « Gabarits et format » au profil, le titre seul et un livre A4
            // à marges uniformes.
            var asked = await NewBookDialog.Ask(Ui.OwnerOf(this), Profiles.Enabled(Profiles.BookFormat));
            if (asked == null) return;
            var item = new BinderItem { Kind = ItemKind.Book, Title = asked.Title, Book = new BookInfo { Template = asked.Template } };
            Defaults.Seed(item.Book); // éditeur et collection par défaut (Préférences › Auteur, 22/09)
            RunAndSelect(new AddItemAction(parent, item, -1), item.Id, parent.Id);
        }

        private string TemplateColorOf(string id)
        {
            var gabarit = _project.FindById(id);
            return gabarit == null ? null : gabarit.TemplateColor;
        }

        /// <summary>True when a text of the book does not follow its gabarit —
        /// the alert chip next to the book's name.</summary>
        public bool BookHasDivergentDocs(BinderItem book)
        {
            if (book.Book == null || _project == null) return false;
            return DivergesRecursive(book, book.Book.Template);
        }

        private bool DivergesRecursive(BinderItem item, Model.PageSetup template)
        {
            foreach (var child in item.Children)
            {
                if (child.IsOutOfBook) continue; // le Hors-livre ne suit pas le gabarit (29/09)
                if (child.Kind == ItemKind.Text)
                {
                    var effective = child.Page ?? _project.Page;
                    if (!effective.SameLayout(template)) return true;
                }
                if (DivergesRecursive(child, template)) return true;
            }
            return false;
        }

        /// <summary>Renames in place when the item's row is on screen (F2, menu,
        /// context menu); falls back to a dialog otherwise (search mode).</summary>
        /// <summary>Épingler / ne plus épingler (batch 41) — par l'historique,
        /// comme toute mutation de la Pile ; jamais une racine.</summary>
        public void TogglePin(BinderItem item)
        {
            if (item == null) item = SelectedItem;
            if (item == null || item.IsCategory) return;
            RunAndSelect(new PinItemAction(item), null, null);
        }

        /// <summary>RENOMMER (04/12/2026, Rémi) : une simple fenêtre, le nom dans un champ, « Renommer »
        /// ou « Annuler ». Le champ qui s'ouvrait dans la Pile (double-clic, F2, menu) a disparu : il se
        /// refermait ou validait à contretemps. La sélection ne bouge pas, l'élément n'est pas ouvert.</summary>
        public async void Rename(BinderItem item)
        {
            if (item == null) item = SelectedItem;
            if (item == null || item.IsCategory || item.IsOutOfBook) return;
            var answer = await InputDialog.Ask(Ui.OwnerOf(this), "Renommer", "Nouveau nom :", item.Title, "Renommer");
            if (answer == null || answer == item.Title) return;
            RunAndSelect(new RenameItemAction(item, answer, _project), null, null); // les [[liens]] suivent (1.0.5) ; la sélection ne bouge pas
        }

        /// <summary>Renommage par dialogue SANS déplacer la sélection — le
        /// « Renommer… » d'une carte de corkboard (b43) reste sur le tableau.</summary>
        public async void RenameQuiet(BinderItem item)
        {
            if (item == null || item.IsCategory) return;
            var answer = await InputDialog.Ask(Ui.OwnerOf(this), "Renommer", "Nouveau nom :", item.Title, "Renommer");
            if (answer == null || answer == item.Title) return;
            RunAndSelect(new RenameItemAction(item, answer, _project), null, null); // les [[liens]] suivent (1.0.5)
        }

        /// <summary>« Options du livre » (batch 32) : nom, icône, objectif de
        /// chapitres — un dialogue, une action annulable.</summary>
        public async void BookOptions(BinderItem item)
        {
            if (item == null) item = SelectedItem;
            if (item == null || item.Kind != ItemKind.Book) return;
            var result = await BookOptionsDialog.Ask(Ui.OwnerOf(this), item);
            if (result == null) return;
            var action = new BookOptionsAction(item, result.Title, result.Icon, result.ChapterGoal,
                result.Deadline, result.SizeGoal, result.SizeUnit);
            if (action.IsNoOp) return;
            RunAndSelect(action, item.Id, null);
        }

        /// <summary>L'image de la tuile d'un écrit ou d'un livre (pack du
        /// 12/09/2026) : au tableau, elle remplace l'extrait du texte ou les
        /// notes. La sélection ne bouge pas (on l'appelle depuis une carte).</summary>
        public async void ChangeCardImage(BinderItem item) { await ChangeCardImageAsync(item); }

        /// <summary>La même, attendue (22/11 — la fenêtre « Tuile » se redessine après).</summary>
        public async Task ChangeCardImageAsync(BinderItem item)
        {
            if (item == null || item.IsCategory || _project == null) return;
            var dialogPath = await Ui.PickOpenFile(this, "", "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff;*.heic;*.heif;*.avif;*.svg)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff;*.heic;*.heif;*.avif;*.svg");
            if (dialogPath == null) return;
            string imageId;
            try
            {
                var info = new System.IO.FileInfo(dialogPath);
                // L'image d'un LIVRE est sa couverture (EPUB, Kindle) : gardée à sa pleine
                // définition, comme les images de ses écrits (lot A des images, 05/12) ;
                // la tuile de tout autre élément reste optimisée.
                var faithful = item.Kind == ItemKind.Book;
                if (info.Length > (faithful ? Exchange.ImportedImages.MaxBytes : 20 * 1024 * 1024))
                    throw new InvalidOperationException(faithful ? "image de plus de 150 Mo — réduisez-la d'abord." : "image de plus de 20 Mo — réduisez-la d'abord.");
                var bytes = System.IO.File.ReadAllBytes(dialogPath);
                if (ImageImport.UnreadableAdvice(bytes) != null) throw new InvalidOperationException(ImageImport.UnreadableAdvice(bytes));
                var edited = await ImageEditDialog.Show(Ui.OwnerOf(this), bytes, System.IO.Path.GetExtension(dialogPath), faithful); // 1.0.6
                if (edited == null || _project == null) return;
                imageId = _project.AddImage(edited.Bytes, edited.Extension, edited.Original, edited.OriginalExtension);
            }
            catch (Exception error)
            {
                MessageDialog.Show(Ui.OwnerOf(this), "Image refusée : " + error.Message,
                    "Marabook", MessageButtons.OK, MessageIcon.Warning);
                return;
            }
            RunAndSelect(new ChangeImageAction(item, imageId), null, null);
        }

        public void RemoveCardImage(BinderItem item)
        {
            if (item == null || item.ImageId == null) return;
            RunAndSelect(new ChangeImageAction(item, null), null, null);
        }

        public async void ChangeIcon(BinderItem item)
        {
            if (item == null) item = SelectedItem;
            if (item == null || item.IsCategory) return;
            var chosen = await IconPickerDialog.Ask(Ui.OwnerOf(this), _project, item); // l'icône ET sa couleur (22/11)
            if (chosen == null) return; // cancelled
            var icon = chosen.Length == 0 ? null : chosen;
            if (icon == item.Icon) return;
            RunAndSelect(new ChangeIconAction(item, icon), item.Id, null);
        }

        public void Delete(BinderItem item)
        {
            if (item == null) item = SelectedItem;
            if (item == null || item.IsCategory) return;
            if (item.RootCategory().CategoryKey == Project.KeyTrash) return; // already in trash
            // « Ooh la boulette ! » (12/09) : un livre d'au moins cinq chapitres.
            var blunder = item.Kind == ItemKind.Book && Achievements.ChapterCount(item) >= 5;
            RunAndSelect(new DeleteToTrashAction(_project.Trash, item), null, _project.Trash.Id);
            if (blunder) RaiseAchievement(Achievements.Blunder);
        }

        /// <summary>Un succès à événement gagné depuis la Pile (12/09).</summary>
        public event Action<string> AchievementEvent;

        private void RaiseAchievement(string id)
        {
            var handler = AchievementEvent;
            if (handler != null) handler(id);
        }

        /// <summary>Le projet actif (1.0.5-a) : posé ou retiré, annulable.</summary>
        /// <summary>Exclut un écrit des relevés de correction de son livre, ou l'y remet — par l'historique.</summary>
        public void SetProofExcluded(BinderItem item, bool excluded)
        {
            if (item == null || ProofScope.IsExcluded(item) == excluded) return;
            RunAndSelect(new DelegateAction(delegate { ProofScope.SetExcluded(item, excluded); }, delegate { ProofScope.SetExcluded(item, !excluded); }), null, null);
        }

        public void SetActiveScope(BinderItem item)
        {
            if (_project == null) return;
            var project = _project;
            var previous = project.ActiveScopeId;
            var next = item == null ? null : item.Id;
            if (previous == next) return;
            RunAndSelect(new DelegateAction(delegate { project.ActiveScopeId = next; }, delegate { project.ActiveScopeId = previous; }), null, null);
        }

        /// <summary>La pastille d'enchaînement des pages (18/10) : l'icône d'alerte commune (26/12) — la même
        /// sur la ligne, la tuile et l'entrée « Unifier ».</summary>
        internal static Control FlowIcon(double size)
        {
            var icon = Alerts.Make(size, AlertLevel.Check);
            icon.Tag = "flow-odd"; // sonde
            return icon;
        }

        /// <summary>Sonde : les triangles d'alerte de cette ligne, et l'infobulle du premier.</summary>
        internal int AlertCountForProbe(string id, out string tip)
        {
            tip = null;
            TreeViewItem node;
            if (!_nodesById.TryGetValue(id, out node)) return 0;
            var header = node.Header as Control;
            if (header == null) return 0;
            var count = 0;
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetSelfAndVisualDescendants(header))
            {
                var control = visual as Control;
                var tag = control == null ? null : control.Tag as string;
                if (tag != Alerts.Tag && tag != "flow-odd") continue;
                if (count == 0) tip = ToolTip.GetTip(control) as string;
                count++;
            }
            return count;
        }

        /// <summary>Sonde : l'en-tête de la ligne de cet élément.</summary>
        internal Control HeaderForProbe(string id) { TreeViewItem node; return _nodesById.TryGetValue(id, out node) ? node.Header as Control : null; }

        /// <summary>Sonde : la pastille d'enchaînement est-elle posée sur cette ligne ?</summary>
        internal bool HasFlowDotForProbe(string id)
        {
            TreeViewItem node;
            if (!_nodesById.TryGetValue(id, out node)) return false;
            var header = node.Header as Control;
            if (header == null) return false;
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(header))
            {
                var control = visual as Control;
                if (control != null && (control.Tag as string) == "flow-odd") return true;
            }
            return false;
        }

        /// <summary>Sonde : le menu de cet item porte-t-il « Unifier » ?</summary>
        internal bool MenuHasUnifyForProbe(string id)
        {
            var item = _project == null ? null : _project.FindById(id);
            var menu = item == null ? null : BuildContextMenu(item);
            if (menu == null) return false;
            foreach (var entry in menu.Items)
            {
                var menuItem = entry as MenuItem;
                if (menuItem != null && (menuItem.Tag as string) == "unify") return true;
            }
            return false;
        }

        /// <summary>Sonde : la pastille verte est-elle posée sur cette ligne ?</summary>
        internal bool HasActiveDotForProbe(string id)
        {
            TreeViewItem node;
            if (!_nodesById.TryGetValue(id, out node)) return false;
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(node))
            {
                var ellipse = visual as Ellipse;
                if (ellipse != null && (ellipse.Tag as string) == "active-scope") return true;
            }
            return false;
        }

        /// <summary>« Casser le dossier » (1.0.5) : les fiches à la racine
        /// Fiches, le dossier à la corbeille — un cran d'annulation.</summary>
        public void BreakFolder(BinderItem folder)
        {
            if (folder == null || folder.Kind != ItemKind.Folder || _project == null) return;
            var root = folder.RootCategory();
            if (root == null || root.CategoryKey != Project.KeySheets) return;
            var action = new BreakFolderAction(folder, root, _project.Trash);
            RunAndSelect(action, root.Id, root.Id);
        }

        /// <summary>La sonde : casser ce dossier.</summary>
        internal void BreakFolderForProbe(string id) { BreakFolder(_project.FindById(id)); }

        public async void EmptyTrash()
        {
            if (_project.Trash.Children.Count == 0) return;
            var answer = MessageDialog.Show(Ui.OwnerOf(this),
                "Vider définitivement la corbeille ?", "Marabook",
                MessageButtons.YesNo, MessageIcon.Question);
            if (await answer != MessageResult.Yes) return;
            // « Terre brûlée » / « Masochiste » : les suppressions DÉFINITIVES,
            // descendants compris (12/09).
            Settings.AppSettings.PermanentlyDeleted += Achievements.CountAll(_project.Trash.Children);
            RunAndSelect(new EmptyTrashAction(_project.Trash, _project), null, null); // relations et fiches liées purgées avec (1.0.5)
        }

        private void Restore(BinderItem item)
        {
            var writings = _project.Category(Project.KeyWritings);
            RunAndSelect(new MoveItemAction(item, writings, -1), item.Id, writings.Id);
        }

        private void RunAndSelect(IUndoableAction action, string selectId, string expandId)
        {
            if (expandId != null) _expandedIds.Add(expandId);
            if (selectId != null) _selectedId = selectId;
            _history.Run(action); // Changed fires -> Rebuild restores expansion + selection
            var handler = StructureChanged;
            if (handler != null) handler();
            if (selectId != null)
            {
                var chosen = SelectionChanged;
                if (chosen != null) chosen(SelectedItem);
            }
        }

        // ------------------------------------------------------- drag & drop

        private bool IsRightClick(PointerPressedEventArgs e)
        {
            return e.GetCurrentPoint(_tree).Properties.IsRightButtonPressed;
        }

        private void OnPreviewMouseDown(object sender, PointerPressedEventArgs e)
        {
            var node = NodeFromSource(e.Source);
            var clicked = node == null ? null : node.Tag as BinderItem;
            // Le clic DROIT n'est jamais « attendu » (29/09) : le TreeView
            // d'Avalonia sélectionne aussi sur ce bouton, et la sélection
            // ouvrait l'élément au lieu de ne montrer que son menu. Le
            // filtre anti-fantôme révoque cette sélection-là.
            if (IsRightClick(e))
            {
                // Sur une ligne du lot : le menu du lot (1.0.3), à la place du
                // menu de la ligne (détaché le temps du menu).
                if (clicked != null && _multi.Count > 1 && _multi.Contains(clicked.Id) && BatchMenuProvider != null)
                {
                    var batch = BatchMenuProvider(MultiItems());
                    if (batch != null)
                    {
                        var saved = node.ContextMenu;
                        node.ContextMenu = null;
                        EventHandler<RoutedEventArgs> restore = null;
                        restore = delegate { batch.Closed -= restore; node.ContextMenu = saved; };
                        batch.Closed += restore;
                        batch.Placement = PlacementMode.Pointer;
                        Ui.ShowMenu(batch, node);
                        e.Handled = true;
                    }
                }
                return;
            }
            // La sélection multiple (1.0.3) : Ctrl+clic ajoute ou retire la
            // ligne ; un clic ordinaire sur une ligne du lot attend le
            // relâchement (un glisser emporte le lot) ; ailleurs, le lot tombe.
            // MAJ+clic (1.0.5) : la plage entre l'ancre et la ligne.
            if ((e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift && !Ui.HasCommand(e.KeyModifiers)
                && clicked != null && !clicked.IsCategory && e.ClickCount == 1)
            {
                if (RangeMulti(clicked))
                {
                    _dragCandidate = clicked;
                    _dragStart = e.GetPosition(_tree);
                    e.Handled = true;
                    return;
                }
            }
            if (Ui.HasCommand(e.KeyModifiers) && clicked != null && !clicked.IsCategory && e.ClickCount == 1)
            {
                if (ToggleMulti(clicked))
                {
                    _dragCandidate = _multi.Contains(clicked.Id) ? clicked : null;
                    _dragStart = e.GetPosition(_tree);
                    e.Handled = true;
                    return;
                }
            }
            else if (_multi.Count > 0)
            {
                if (clicked != null && _multi.Contains(clicked.Id) && e.ClickCount == 1)
                {
                    _dragCandidate = clicked;
                    _dragStart = e.GetPosition(_tree);
                    _multiPressed = clicked;
                    e.Handled = true;
                    return;
                }
                ClearMultiSelection();
            }
            _expectedSelectId = node == null ? null : ((BinderItem)node.Tag).Id;
            _dragCandidate = node == null ? null : node.Tag as BinderItem;
            if (_dragCandidate != null && _dragCandidate.IsCategory) _dragCandidate = null;
            _dragStart = e.GetPosition(_tree);
        }

        private void OnPreviewMouseMove(object sender, PointerEventArgs e)
        {
            if (_dragCandidate == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            var position = e.GetPosition(_tree);
            if (Math.Abs(position.X - _dragStart.X) < 4.0 &&
                Math.Abs(position.Y - _dragStart.Y) < 4.0) return;

            var dragged = _dragCandidate;
            _dragCandidate = null;
            _multiPressed = null;
            if (_multi.Count > 1 && _multi.Contains(dragged.Id))
            {
                // Le lot entier part (1.0.3) : les ids dans l'ordre de la Pile.
                var ids = new List<string>();
                foreach (var item in MultiItems()) ids.Add(item.Id);
                DragDrop.DoDragDrop(e, Ui.DataOf("MarabookItems", string.Join("\n", ids.ToArray())), DragDropEffects.Move);
                return;
            }
            DragDrop.DoDragDrop(e, Ui.DataOf("MarabookItem", dragged.Id), DragDropEffects.Move);
        }

        /// <summary>Les éléments glissés : un seul (MarabookItem) ou le lot
        /// (MarabookItems, 1.0.3).</summary>
        private List<BinderItem> DraggedItems(DragEventArgs e)
        {
            var result = new List<BinderItem>();
            if (_project == null) return result;
            if (e.Data.Contains("MarabookItems"))
            {
                var raw = e.Data.Get("MarabookItems") as string;
                if (raw != null)
                    foreach (var id in raw.Split('\n'))
                    {
                        var item = _project.FindById(id);
                        if (item != null) result.Add(item);
                    }
            }
            else if (e.Data.Contains("MarabookItem"))
            {
                var item = _project.FindById(e.Data.Get("MarabookItem") as string);
                if (item != null) result.Add(item);
            }
            return result;
        }

        // ---- le défilement pendant un glisser (30/09)
        private DispatcherTimer _dragScrollTimer;
        private double _dragScrollStep;
        private ScrollViewer _dragScroller;

        /// <summary>Près du bord haut ou bas de la Pile, l'arbre défile pendant
        /// un glisser — d'autant plus vite que le pointeur est près du bord.
        /// DragOver n'arrive qu'au mouvement : un minuteur poursuit tant que
        /// le pointeur reste dans la bande (la boucle du glisser pompe les
        /// messages). L'indicateur de dépôt, posé en coordonnées, s'efface à
        /// chaque pas et revient au prochain DragOver.</summary>
        private void AutoScrollWhileDragging(DragEventArgs e)
        {
            if (_dragScroller == null)
                foreach (var visual in _tree.GetVisualDescendants())
                {
                    var candidate = visual as ScrollViewer;
                    if (candidate != null) { _dragScroller = candidate; break; }
                }
            if (_dragScroller == null) return;
            const double band = 36, speed = 18;
            var y = e.GetPosition(_dragScroller).Y;
            var height = _dragScroller.Bounds.Height;
            double step = 0;
            if (y >= 0 && y < band) step = -(band - y) / band * speed;
            else if (y <= height && y > height - band) step = (y - (height - band)) / band * speed;
            _dragScrollStep = step;
            if (step == 0) { StopDragScroll(); return; }
            if (_dragScrollTimer == null)
            {
                _dragScrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
                _dragScrollTimer.Tick += delegate
                {
                    if (_dragScroller == null || _dragScrollStep == 0) { StopDragScroll(); return; }
                    var offset = _dragScroller.Offset;
                    _dragScroller.Offset = new Vector(offset.X, Math.Max(0, offset.Y + _dragScrollStep));
                    ClearDropIndicator();
                };
            }
            if (!_dragScrollTimer.IsEnabled) _dragScrollTimer.Start();
        }

        private void StopDragScroll()
        {
            if (_dragScrollTimer != null) _dragScrollTimer.Stop();
            _dragScrollStep = 0;
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            AutoScrollWhileDragging(e);
            if (e.Data.Contains(DataFormats.Files))
            {
                e.DragEffects = DragDropEffects.Copy; // Explorer files -> media import
                e.Handled = true;
                return;
            }
            PileDrop.Zone zone;
            var target = DropTarget(e, out zone);
            e.DragEffects = target == null ? DragDropEffects.None : DragDropEffects.Move;
            e.Handled = true;
            if (target == null) { ClearDropIndicator(); return; }
            var node = NodeFromSource(e.Source);
            if (node == null) { ClearDropIndicator(); return; }
            // Même règle que le dépôt (PileDrop) : le bord haut d'une ligne insère
            // avant elle, le bord bas après, le milieu d'un conteneur range dedans.
            ShowDropIndicator(node, zone);
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            StopDragScroll();
            ClearDropIndicator();
            if (e.Data.Contains(DataFormats.Files))
            {
                var files = Ui.DroppedPaths(e.Data);
                if (files != null && files.Length > 0)
                {
                    var node = NodeFromSource(e.Source);
                    var under = node == null ? null : node.Tag as BinderItem;
                    var parent = under == null ? null
                               : under.CanHaveChildren ? under : under.Parent;
                    var handler = FilesDropped;
                    if (handler != null && parent != null) handler(parent, files);
                    else ImportMediaFiles(parent, files);
                }
                e.Handled = true;
                return;
            }
            PileDrop.Zone zone;
            var target = DropTarget(e, out zone);
            if (target == null) return;
            var items = DraggedItems(e);
            if (items.Count == 0) return;

            // LA ZONE DU DÉPÔT (28/12, PileDrop) : le milieu d'un conteneur range
            // dedans ; le bord haut d'une ligne insère avant elle, le bord bas
            // après — de quoi poser un écrit ENTRE deux dossiers ou deux parties.
            var asChild = zone == PileDrop.Zone.Inside;

            if (items.Count == 1)
            {
                var dragged = items[0];
                var newParent = PileDrop.ParentFor(target, zone);
                RunAndSelect(new MoveItemAction(dragged, newParent, PileDrop.IndexFor(dragged, target, zone)), dragged.Id, newParent.Id);
                e.Handled = true;
                return;
            }
            // Un lot (1.0.3) : chacun à la suite du précédent, appliqué au fil
            // de l'eau (les index se calculent après chaque déplacement),
            // poussé en UNE étape d'annulation. Le lot reste choisi.
            var home = asChild ? target : target.Parent;
            var anchor = target;
            var anchorZone = zone;
            var actions = new List<IUndoableAction>();
            foreach (var dragged in items)
            {
                // Le premier prend la place visée, les suivants se rangent derrière lui.
                var move = new MoveItemAction(dragged, home, asChild ? -1 : PileDrop.IndexFor(dragged, anchor, anchorZone));
                move.Do();
                actions.Add(move);
                anchor = dragged;
                anchorZone = PileDrop.Zone.After;
            }
            _expandedIds.Add(home.Id);
            _selectedId = items[0].Id;
            _history.Push(new CompositeAction(actions)); // Changed → Rebuild (expansion, sélection, teintes du lot)
            var structure = StructureChanged;
            if (structure != null) structure();
            var chosen = SelectionChanged;
            if (chosen != null) chosen(SelectedItem);
            e.Handled = true;
        }

        /// <summary>The valid drop target under the cursor, or null — et la
        /// ZONE du dépôt (28/12) : avant la ligne, dedans, ou après elle, selon
        /// la hauteur du pointeur dans la ligne (PileDrop.ZoneOf). Une zone que
        /// les règles refusent se replie sur l'autre lecture du geste : à côté
        /// d'un conteneur plutôt que dedans, ou l'inverse.</summary>
        private BinderItem DropTarget(DragEventArgs e, out PileDrop.Zone zone)
        {
            zone = PileDrop.Zone.Inside;
            var items = DraggedItems(e);
            var node = NodeFromSource(e.Source);
            var target = node == null ? null : node.Tag as BinderItem;
            if (items.Count == 0 || target == null) return null;
            double y = 0, height = 0;
            var header = FirstBorderOf(node);
            if (header != null)
            {
                try { y = e.GetPosition(header).Y; height = header.Bounds.Height; }
                catch { height = 0; }
            }
            var open = target.Children.Count > 0 && node.IsExpanded;
            var wanted = PileDrop.ZoneOf(y, height, target.IsContainer, target.IsCategory || target.Parent == null, open,
                target.CanHaveChildren && Ui.HasCommand(e.KeyModifiers));
            // Les lectures du geste, de la plus fidèle à la plus lointaine.
            var tries = wanted == PileDrop.Zone.Inside
                ? new[] { PileDrop.Zone.Inside, y < height / 2 ? PileDrop.Zone.Before : PileDrop.Zone.After }
                : target.IsContainer ? new[] { wanted, PileDrop.Zone.Inside } : new[] { wanted };
            foreach (var candidate in tries)
            {
                // Un lot : la cible doit convenir à chacun (1.0.3).
                var fits = true;
                foreach (var item in items)
                    if (!DropAllowed(item, target, candidate)) { fits = false; break; }
                if (fits) { zone = candidate; return target; }
            }
            return null;
        }

        /// <summary>Sonde : la règle de dépôt, sans souris.</summary>
        internal static bool DropAllowedForProbe(BinderItem dragged, BinderItem target, PileDrop.Zone zone) { return DropAllowed(dragged, target, zone); }

        /// <summary>Sonde : le dépôt lui-même, tel que le lâcher le joue pour un élément.</summary>
        internal void DropForProbe(BinderItem dragged, BinderItem target, PileDrop.Zone zone)
        {
            if (!DropAllowed(dragged, target, zone)) return;
            var parent = PileDrop.ParentFor(target, zone);
            RunAndSelect(new MoveItemAction(dragged, parent, PileDrop.IndexFor(dragged, target, zone)), dragged.Id, parent.Id);
        }

        private static bool DropAllowed(BinderItem dragged, BinderItem row, PileDrop.Zone zone)
        {
            if (dragged == null || row == null || dragged == row) return false;
            // À côté d'une ligne (28/12) : c'est son PARENT qui reçoit — les règles
            // ci-dessous jugent celui qui reçoit, pas la ligne survolée.
            var sibling = zone != PileDrop.Zone.Inside;
            var target = sibling ? row.Parent : row;
            if (target == null || target == dragged) return false;
            if (sibling && row.IsDescendantOf(dragged)) return false;
            if (!sibling && !row.CanHaveChildren) return false;
            if (sibling && row.IsOutOfBook && zone == PileDrop.Zone.After) return false; // rien ne se range derrière le Hors-livre, qui ferme le livre
            if (sibling)
            {
                // Déjà à cette place : rien à faire.
                var at = target.Children.IndexOf(row);
                var from = dragged.Parent == target ? target.Children.IndexOf(dragged) : -1;
                if (from >= 0 && (zone == PileDrop.Zone.Before ? from == at - 1 : from == at + 1)) return false;
            }
            if (target.IsCategory && MainWindow.IsPageKey(target.CategoryKey)) return false; // la page du graphe, l'Atelier ne sont pas des conteneurs (28/10)
            if (dragged.IsOutOfBook) return false; // le dossier Hors-livre ne bouge pas (29/09)
            if (!sibling && target == dragged.Parent && target.CanHaveChildren) return false; // no-op move
            if (target.IsDescendantOf(dragged)) return false;
            if (target.RootCategory().CategoryKey == Project.KeyTrash) return false; // deletion has its own path
            if (target.RootCategory().CategoryKey == Project.KeyDictionary) return false; // pas un conteneur (b33)
            if (target.RootCategory().CategoryKey == Project.KeyHome) return false; // l'Accueil non plus (b41)
            // La racine Plans n'accepte que des plans, et un plan ne sort pas de sa racine (b35).
            if ((target.RootCategory().CategoryKey == Project.KeyPlans) != (dragged.Kind == ItemKind.Plan)) return false;
            if (dragged.Kind == ItemKind.Plan && !target.IsCategory) return false;
            // Même règle pour les frises (1.2.0).
            if ((target.RootCategory().CategoryKey == Project.KeyTimelines) != (dragged.Kind == ItemKind.Timeline)) return false;
            if (dragged.Kind == ItemKind.Timeline && !target.IsCategory) return false;
            // Même règle pour les cartes (16/11) ; et rien n'entre dans l'Astrolabe.
            if ((target.RootCategory().CategoryKey == Project.KeyMaps) != (dragged.Kind == ItemKind.Map)) return false;
            if (dragged.Kind == ItemKind.Map && !target.IsCategory) return false;
            if (target.RootCategory().CategoryKey == Project.KeyAstrolabe) return false;
            // Même règle pour les cartes mentales (22/09).
            if ((target.RootCategory().CategoryKey == Project.KeyMindMaps) != (dragged.Kind == ItemKind.MindMap)) return false;
            if (dragged.Kind == ItemKind.MindMap && !target.IsCategory) return false;
            if (!target.CanHaveChildren && target.Parent == null) return false;
            return true;
        }

        // ------------------------------------------------------- project search

        /// <summary>Accent- and case-insensitive contains, for French comfort.</summary>
        internal static bool ContainsLoose(string haystack, string needle)
        {
            if (string.IsNullOrEmpty(needle)) return false;
            return System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(
                haystack, needle,
                System.Globalization.CompareOptions.IgnoreCase
                | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
        }

        // Recherche de la Pile (batch 37) : anti-rebond de 200 ms sur la
        // frappe, moteur ProjectSearch (champs en cache, sans casse ni
        // accents) sur un FIL DE FOND annulable — une nouvelle frappe annule
        // la précédente, un résultat périmé (génération) est jeté (motif du
        // pipeline différé b29).
        private DispatcherTimer _searchDebounce;
        private System.Threading.CancellationTokenSource _searchCancel;

        private void ScheduleSearch()
        {
            if (_searchDebounce == null)
            {
                _searchDebounce = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(200)
                };
                _searchDebounce.Tick += delegate { _searchDebounce.Stop(); RunSearch(); };
            }
            _searchDebounce.Stop();
            _searchDebounce.Start();
        }

        private static SearchKind KindOfFilter(int index)
        {
            switch (index)
            {
                case 1: return SearchKind.Texts;
                case 2: return SearchKind.Sheets;
                case 3: return SearchKind.Plans;
                case 4: return SearchKind.Media;
                default: return SearchKind.All;
            }
        }

        /// <summary>La recherche PAR NOM (29/10, Rémi) : les éléments de la
        /// Pile dont le titre contient la frappe, dans l'ordre de la Pile —
        /// synchrone, les titres ne coûtent rien. Le moteur de contenu
        /// (ProjectSearch) reste au panneau Rechercher dans le projet.</summary>
        private void RunSearch()
        {
            if (_project == null || _results == null) return;
            if (_searchCancel != null) { _searchCancel.Cancel(); _searchCancel = null; }
            var query = (_searchBox.Text ?? "").Trim();
            if (query.Length == 0)
            {
                _results.IsVisible = false;
                _tree.IsVisible = true;
                return;
            }
            _tree.IsVisible = false;
            _results.IsVisible = true;
            ShowNameMatches(NameMatches(_project, query, KindOfFilter(_searchFilter.SelectedIndex), 200));
        }

        /// <summary>Les éléments dont le nom contient la frappe (sans casse
        /// ni accents), dans l'ordre de la Pile, corbeille et catégories
        /// exclues — partagé avec la palette « Ouvrir par le nom ».</summary>
        public static List<BinderItem> NameMatches(Project project, string query, SearchKind kind, int cap)
        {
            return NameMatches(project, query, kind, cap, false);
        }

        /// <summary>withSections (1/11, Rémi : la palette Ctrl+,) : les SECTIONS
        /// de la Pile (Écrits, Fiches, Plans… — les racines, pas les
        /// sous-catégories) répondent aussi par leur nom ; les livres y sont
        /// déjà (tout élément hors catégorie).</summary>
        public static List<BinderItem> NameMatches(Project project, string query, SearchKind kind, int cap, bool withSections)
        {
            var matches = new List<BinderItem>();
            if (project == null || string.IsNullOrEmpty(query)) return matches;
            foreach (var item in ProjectSearch.PileOrder(project))
            {
                if (item.IsCategory)
                {
                    if (!withSections || item.Parent != null || item.CategoryKey == Project.KeyTrash || MainWindow.IsPageKey(item.CategoryKey)) continue;
                    if (!ContainsLoose(item.Title ?? "", query)) continue;
                    matches.Add(item);
                    if (matches.Count >= cap) break;
                    continue;
                }
                if (!ProjectSearch.Matches(kind, item)) continue;
                if (item.RootCategory().CategoryKey == Project.KeyTrash) continue;
                if (!ContainsLoose(item.Title ?? "", query)) continue;
                matches.Add(item);
                if (matches.Count >= cap) break;
            }
            return matches;
        }

        private void ShowNameMatches(List<BinderItem> matches)
        {
            _results.Items.Clear();
            foreach (var item in matches) _results.Items.Add(BuildResultRow(item));
            var summary = matches.Count == 0 ? "Aucun nom ne correspond"
                : matches.Count == 1 ? "1 élément" : matches.Count + " éléments";
            _results.Items.Add(new ListBoxItem
            {
                Content = new TextBlock { Text = summary, Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap },
                IsEnabled = false
            });
        }

        /// <summary>Le chemin d'un élément dans la Pile : « Écrits › Livre › Partie ».</summary>
        public static string PathOf(BinderItem item)
        {
            var path = "";
            var parent = item == null ? null : item.Parent;
            while (parent != null)
            {
                path = parent.Title + (path.Length > 0 ? " › " + path : "");
                parent = parent.Parent;
            }
            return path;
        }

        private ListBoxItem BuildResultRow(BinderItem item)
        {
            var panel = new StackPanel();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(ItemIcons.Render(item, 11, Chrome.SoftText));
            titleRow.Children.Add(new TextBlock
            {
                Text = item.Title,
                Foreground = Chrome.Ink,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            panel.Children.Add(titleRow);
            var path = PathOf(item);
            if (path.Length > 0)
                panel.Children.Add(new TextBlock
                {
                    Text = path,
                    Foreground = Chrome.SoftText,
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            return new ListBoxItem { Content = panel, Tag = item.Id };
        }

        private void OnResultChosen(object sender, SelectionChangedEventArgs e)
        {
            var entry = _results.SelectedItem as ListBoxItem;
            if (entry == null || entry.Tag == null) return;
            _selectedId = (string)entry.Tag;
            var handler = SelectionChanged;
            if (handler != null) handler(SelectedItem);
        }

        // ------------------------------------------------------- item creation & import

        /// <summary>The container new/imported items should land in, given the
        /// current selection (never the trash).</summary>
        public BinderItem CurrentContainer()
        {
            var selected = SelectedItem;
            if (selected == null || IsSpecialRoot(selected))
                return _project.Category(Project.KeyWritings);
            return selected.IsContainer ? selected : selected.Parent;
        }

        public async void NewSheet(BinderItem parent)
        {
            if (!Profiles.Enabled(Profiles.Sheets)) return; // profil sans fiches (1.1.0) : le raccourci se tait
            if (parent == null)
            {
                var selected = SelectedItem;
                parent = selected != null && selected.IsContainer
                    && !IsSpecialRoot(selected)
                    ? selected : _project.Category(Project.KeySheets);
            }
            var choice = await NewSheetDialog.Ask(Ui.OwnerOf(this), _project);
            if (choice == null) return;
            var title = choice.Title;
            var categoryId = choice.CategoryId;
            // La fiche naît dans sa catégorie, avec le modèle de base de
            // celle-ci (batch 31) — sans catégorie : champs libres seuls.
            var category = _project.FindSheetCategory(categoryId);
            var item = new BinderItem
            {
                Kind = ItemKind.Sheet,
                Title = title,
                CategoryId = category != null ? category.Id : null,
                TemplateId = category != null ? category.TemplateId : null
            };
            RunAndSelect(new AddItemAction(parent, item, -1), item.Id, parent.Id);
        }

        public async void ImportMediaDialog(BinderItem parent)
        {
            var dialogPaths = await Ui.PickOpenFiles(this, "", "Tous les fichiers (*.*)|*.*");
            if (dialogPaths == null || dialogPaths.Length == 0) return;
            ImportMediaFiles(parent, dialogPaths);
        }

        /// <summary>Imports files as media cards. Default destination: the
        /// Recherche category.</summary>
        public void ImportMediaFiles(BinderItem parent, string[] paths)
        {
            if (parent == null || !parent.CanHaveChildren || IsSpecialRoot(parent))
                parent = _project.Category(Project.KeyResearch);

            var items = new List<BinderItem>();
            var errors = new List<string>();
            foreach (var path in paths)
            {
                try
                {
                    var info = new System.IO.FileInfo(path);
                    if (info.Length > 200 * 1024 * 1024)
                    {
                        errors.Add(info.Name + " (plus de 200 Mo)");
                        continue;
                    }
                    items.Add(new BinderItem
                    {
                        Kind = ItemKind.Media,
                        Title = System.IO.Path.GetFileNameWithoutExtension(path),
                        MediaExtension = System.IO.Path.GetExtension(path),
                        MediaBytes = System.IO.File.ReadAllBytes(path)
                    });
                }
                catch (Exception error)
                {
                    errors.Add(System.IO.Path.GetFileName(path) + " (" + error.Message + ")");
                }
            }
            if (items.Count > 0)
                RunAndSelect(new AddItemsAction(parent, items),
                    items[items.Count - 1].Id, parent.Id);
            if (errors.Count > 0)
                MessageDialog.Show(Ui.OwnerOf(this),
                    "Fichiers non importés :\n" + string.Join("\n", errors.ToArray()),
                    "Import", MessageButtons.OK, MessageIcon.Warning);
        }

        /// <summary>Amène la ligne dans la fenêtre VERTICALEMENT seulement
        /// (29/09) : BringIntoView faisait aussi défiler l'arbre vers la
        /// droite devant un titre long, et la Pile « s'élargissait » — les
        /// icônes et chevrons sortaient du champ. La position horizontale
        /// reste celle de l'utilisateur (il défile à la main s'il veut lire).</summary>
        private void BringIntoViewVertically(TreeViewItem node)
        {
            Ui.Post(DispatcherPriority.Background, delegate
            {
                var scroller = node.FindAncestorOfType<ScrollViewer>();
                var header = node.Header as Control;
                if (scroller == null || header == null) { node.BringIntoView(); return; }
                var top = header.TranslatePoint(new Point(0, 0), scroller);
                if (top == null) return;
                var offset = scroller.Offset;
                var y = top.Value.Y + offset.Y; // dans le contenu
                var height = Math.Max(1, header.Bounds.Height);
                if (y < offset.Y)
                    scroller.Offset = new Vector(offset.X, Math.Max(0, y - 8));
                else if (y + height > offset.Y + scroller.Viewport.Height)
                    scroller.Offset = new Vector(offset.X, Math.Max(0, y + height - scroller.Viewport.Height + 8));
            });
        }

        /// <summary>Le nœud d'ITEM sous la source, ou null : une ligne de
        /// catégorie de fiches (1.0.5-a : repliable, donc active) est un
        /// TreeViewItem sans BinderItem — pour la sélection, le glisser et
        /// le menu, elle vaut « nulle part » (sinon : « Object reference not
        /// set… » au clic, 12/10).</summary>
        private static TreeViewItem NodeFromSource(object source)
        {
            var current = source as Visual;
            while (current != null && !(current is TreeViewItem))
                current = (current as Visual)?.GetVisualParent();
            var node = current as TreeViewItem;
            return node != null && node.Tag is BinderItem ? node : null;
        }
    }

    /// <summary>UNE RANGÉE HORIZONTALE DONT UN ENFANT CÈDE (26/11/2026) : tous sont mesurés à leur aise, sauf
    /// <see cref="Shrink"/> — le titre d'une ligne de la Pile — qui ne reçoit que ce qui reste et se tronque
    /// donc de lui-même (points de suspension), au lieu d'être rogné par le bord.</summary>
    internal sealed class TrimRow : StackPanel // une StackPanel pour qui la cherche (renommer en place, sondes) — sa mise en page est la sienne
    {
        public Control Shrink;
        public TrimRow() { Orientation = Orientation.Horizontal; }

        protected override Size MeasureOverride(Size availableSize)
        {
            double used = 0, height = 0;
            foreach (var child in Children)
            {
                if (ReferenceEquals(child, Shrink)) continue;
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                used += child.DesiredSize.Width;
                height = Math.Max(height, child.DesiredSize.Height);
            }
            if (Shrink != null && Children.Contains(Shrink))
            {
                var room = double.IsInfinity(availableSize.Width) ? double.PositiveInfinity : Math.Max(0, availableSize.Width - used);
                Shrink.Measure(new Size(room, availableSize.Height));
                used += Shrink.DesiredSize.Width;
                height = Math.Max(height, Shrink.DesiredSize.Height);
            }
            return new Size(used, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double fixedWidth = 0;
            foreach (var child in Children) if (!ReferenceEquals(child, Shrink)) fixedWidth += child.DesiredSize.Width;
            double x = 0;
            foreach (var child in Children)
            {
                var width = ReferenceEquals(child, Shrink) ? Math.Max(0, Math.Min(child.DesiredSize.Width, finalSize.Width - fixedWidth)) : child.DesiredSize.Width;
                child.Arrange(new Rect(x, 0, width, finalSize.Height));
                x += width;
            }
            return finalSize;
        }
    }
}