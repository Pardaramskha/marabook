using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LE GRAPHE RELATIONNEL (1.1.0, 28/10, Rémi) : la carte de tout
    /// ce qui se relie dans le projet — relations typées entre fiches, liens
    /// [[…]], présences des fiches dans les écrits, livres et leurs chapitres,
    /// plans et leurs écrits, tags partagés. INFORMATIF : on y regarde, on y
    /// navigue (clic = le Général, double-clic = ouvrir), on n'y modifie
    /// rien des fiches. Deux facettes (31/10, Rémi : l'Hygiène est retirée) :
    /// la Carte (force dirigée ; ses outils vivent dans le Général du rail,
    /// en colonne — ToolsPanel) et les Présences (la matrice fiches × écrits,
    /// les silences). Tout se calcule À L'OUVERTURE, sous un indicateur —
    /// rien ne tourne en fond quand la vue est fermée.</summary>
    public class GraphView : DockPanel
    {
        public event Action<BinderItem> NavigateRequested; // double-clic, « Ouvrir »
        public event Action<BinderItem> NewTabRequested;
        public event Action<BinderItem> NodeSelected;      // le Général montre le nœud
        public event Action LayoutChanged;                 // un nœud tiré : le projet retient sa place
        public event Action FacetChanged;                  // Carte ↔ Présences : le Général montre ou cache les outils de la carte

        private const double MinZoom = 0.2, MaxZoom = 3.0, LabelZoom = 0.55;
        private const int Seed = 1234;

        private Project _project;
        private RelationGraph _graph;
        private Dictionary<string, GraphPosition> _positions = new Dictionary<string, GraphPosition>();
        private readonly Dictionary<string, BinderItem> _items = new Dictionary<string, BinderItem>();
        private readonly Dictionary<string, int> _categoryIndex = new Dictionary<string, int>();
        private int _generation;
        private Task _loading;
        /// <summary>Le projet a changé depuis le dernier calcul (frappe, structure) :
        /// la prochaine ouverture recalcule ; sinon le graphe en place suffit.</summary>
        public bool Stale = true;
        // Ce que la carte montre (31/10, Rémi) : d'office la STRUCTURE
        // (relations, liens, tags) entre fiches seules ; l'ÉCRITURE (livres,
        // écrits, présences, plans) se coche. Les fiches se filtrent aussi
        // par catégorie et sous-catégorie (_hiddenCategories).
        private bool _showTexts = false;
        private readonly Dictionary<GraphEdgeKind, bool> _kinds = new Dictionary<GraphEdgeKind, bool>();
        private readonly Dictionary<GraphEdgeKind, ToggleButton> _kindToggles = new Dictionary<GraphEdgeKind, ToggleButton>();
        private readonly HashSet<string> _hiddenCategories = new HashSet<string>();
        private readonly StackPanel _typeFilterList = new StackPanel { Spacing = 2 };
        private readonly List<CheckBox> _typeFilterBoxes = new List<CheckBox>();
        private bool _buildingTypeFilters;

        // Le chrome
        private readonly Border _loader;
        private readonly TextBlock _loaderText;
        private readonly BusyIndicator _busy;
        private readonly StackPanel _facetButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        private readonly List<KeyValuePair<string, Button>> _facets = new List<KeyValuePair<string, Button>>();
        private static readonly Dictionary<string, string> FacetIcons = new Dictionary<string, string> { { "Carte", "gg" }, { "Présences", "flying-flag" } }; // le dessin du Gros Graph, le drapeau (31/10, Rémi)
        private readonly Grid _mapHost = new Grid();
        private readonly ScrollViewer _matrixHost;
        private readonly PresenceMatrix _matrix;
        // Les filtres de la matrice (28/10, Rémi) : l'amplitude (tout le récit,
        // le projet actif, un livre, un dossier, un écrit) et la nature des
        // fiches (une catégorie, ou toutes).
        private readonly WrapPanel _matrixTools = new WrapPanel { Orientation = Orientation.Horizontal, IsVisible = false };
        private readonly ComboBox _scopeBox = new ComboBox { Width = 260, Tag = "graph-scope", IsEditable = true }; // un autocomplète strict (31/10, Rémi) : taper un livre, un dossier, un écrit
        private readonly ComboBox _typeBox = new ComboBox { Width = 180, Tag = "graph-type" };
        // L'ordre des lignes de la matrice (29/10, Rémi) : par ordre
        // d'apparition dans les écrits retenus (défaut), ou par fréquence.
        private readonly ComboBox _orderBox = new ComboBox { Width = 160, Tag = "graph-order" };
        public bool OrderByFrequency
        {
            get { return _orderBox.SelectedIndex == 1; }
            set { _orderBox.SelectedIndex = value ? 1 : 0; }
        }
        private readonly List<Func<GraphNode, bool>> _scopeFilters = new List<Func<GraphNode, bool>>();
        private readonly List<Func<GraphNode, bool>> _typeFilters = new List<Func<GraphNode, bool>>();
        private bool _buildingFilters;
        // La MÉMOIRE des filtres (28/10, Rémi) : l'amplitude et la nature
        // choisies survivent au recalcul — les aller-retour reviennent aux
        // mêmes filtres. Par CLÉ (« all », « active », id d'élément ou de
        // catégorie), pas par index : la liste des choix peut bouger.
        private readonly List<string> _scopeKeys = new List<string>();
        private readonly List<string> _typeKeys = new List<string>();
        private string _scopeMemory, _typeMemory;
        /// <summary>La largeur des portraits des nœuds (fiches à image) :
        /// décodés sous le voile, gardés par ImageCache. Assez large pour la
        /// plus grosse pastille (44 px) au zoom maximal (×3) sur un écran à
        /// 200 % — à 96 px, les portraits pixellisaient dès qu'on zoomait
        /// (Rémi, 28/10) ; ~400 Ko par portrait en mémoire.</summary>
        internal const int PortraitWidth = 320;
        /// <summary>LES OUTILS DE LA CARTE (31/10, Rémi) : une colonne pour le
        /// Général du rail — disposer, tout voir, exporter en tête ; la
        /// recherche et le voisinage ; les natures de liens en deux groupes
        /// (Structure, Écriture) ; le filtre par type de fiche. La fenêtre
        /// l'y pose (ContentControl) quand la Carte est devant.</summary>
        public readonly StackPanel ToolsPanel = new StackPanel { Spacing = 6, Tag = "graph-tools" };
        private bool _fitPending;
        private readonly TextBox _search;
        private readonly ComboBox _depth;
        private readonly TextBlock _summary = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        private string _facet = "Carte";

        // La carte
        private readonly Border _viewport;
        private readonly Canvas _world = new Canvas { ClipToBounds = false };
        private readonly EdgeLayer _edges;
        private readonly ScaleTransform _scale = new ScaleTransform(1, 1);
        private readonly TranslateTransform _pan = new TranslateTransform(0, 0);
        private readonly Dictionary<string, NodeView> _nodes = new Dictionary<string, NodeView>();
        private string _selectedId;
        private HashSet<string> _focus;     // le voisinage affiché (null = tout)
        private HashSet<string> _hits;      // les nœuds qui répondent à la recherche (null = pas de recherche)
        private int _focusDepth;            // 0 = tout, 1, 2 sauts
        private Point _dragOrigin;
        private double _panStartX, _panStartY;
        private bool _panning;

        public GraphView()
        {
            Skin.Ground(this); // Chrome.WindowBg, ou transparent sur le fond d'un skin (21/11)
            foreach (GraphEdgeKind kind in Enum.GetValues(typeof(GraphEdgeKind)))
                _kinds[kind] = kind == GraphEdgeKind.Relation || kind == GraphEdgeKind.Wiki || kind == GraphEdgeKind.Tag || kind == GraphEdgeKind.Field;

            // L'en-tête : le titre à gauche, les facettes calées tout à droite
            // (31/10, Rémi), les filtres de la matrice dessous.
            _banner = new ViewBanner();
            _banner.Actions.Children.Add(_summary);
            _facetButtons.VerticalAlignment = VerticalAlignment.Center;
            _banner.Actions.Children.Add(_facetButtons);
            DockPanel.SetDock(_banner, Dock.Top);
            Children.Add(_banner);
            SetBanner(false);
            var header = new StackPanel { Margin = new Thickness(24, 10, 24, 4), Spacing = 8 };
            AddFacet("Carte", "La carte des liens : relations, liens, présences, structure");
            AddFacet("Présences", "Qui paraît dans quel écrit — et depuis quand on ne l'a plus vu");

            // Les outils de la carte, en colonne pour le Général du rail (31/10).
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var relayout = Buttons.Icon("arrow-counter-clockwise", "Disposer à nouveau (les nœuds épinglés ne bougent pas)", Buttons.Compact, Buttons.Look.Calm);
            relayout.Tag = "graph-relayout";
            relayout.Click += delegate { Relayout(); };
            actions.Children.Add(relayout);
            var fit = Buttons.Icon("grid", "Tout voir", Buttons.Compact, Buttons.Look.Calm);
            fit.Click += delegate { FitToView(); };
            actions.Children.Add(fit);
            var export = Buttons.Icon("file-arrow-down-bold", "Exporter la carte en PNG (ce qui est affiché) ou en SVG (tout le graphe)…", Buttons.Compact, Buttons.Look.Calm);
            export.Tag = "graph-export";
            export.Click += async delegate { await Export(); };
            actions.Children.Add(export);
            // LES FORCES (21/11) : trois curseurs dans un volet replié — la carte se redispose quand on lâche.
            var forces = Buttons.Icon("gear-six-bold", "Les forces de la disposition : écartement, répulsion, gravité", Buttons.Compact, Buttons.Look.Calm);
            forces.Tag = "graph-forces";
            actions.Children.Add(forces);
            ToolsPanel.Children.Add(actions);
            _forcesPanel = new StackPanel { IsVisible = false, Margin = new Thickness(0, 4, 0, 4), Tag = "graph-forces-panel" };
            _forceSpacing = ForceSlider("Écartement", Marabook.Settings.AppSettings.GraphSpacing, "La distance entre deux nœuds reliés : plus haut, la carte respire ; plus bas, elle se resserre");
            _forceRepulsion = ForceSlider("Répulsion", Marabook.Settings.AppSettings.GraphRepulsion, "Ce qui écarte les nœuds les uns des autres : plus haut, les grappes s'ouvrent");
            _forceGravity = ForceSlider("Gravité", Marabook.Settings.AppSettings.GraphGravity, "Ce qui ramène tout vers le centre : plus haut, les îlots isolés se rapprochent");
            var resetForces = Buttons.Text("Rétablir", "Revenir aux forces d'office", Buttons.Compact, Buttons.Look.Calm);
            resetForces.HorizontalAlignment = HorizontalAlignment.Left;
            resetForces.Tag = "graph-forces-reset";
            resetForces.Click += delegate { SetForces(1, 1, 1); };
            _forcesPanel.Children.Add(resetForces);
            ToolsPanel.Children.Add(_forcesPanel);
            forces.Click += delegate { _forcesPanel.IsVisible = !_forcesPanel.IsVisible; };
            _search = new TextBox { Watermark = "Chercher un nœud…", Tag = "graph-search", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 0) };
            ToolTip.SetTip(_search, "Les nœuds dont le titre contient ce texte restent en lumière, les autres s'estompent (Échap efface)");
            _search.TextChanged += delegate { ApplySearch(); };
            _search.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { _search.Text = ""; e.Handled = true; } };
            ToolsPanel.Children.Add(Ui.WithClear(_search, "Effacer la recherche"));
            _depth = new ComboBox { Tag = "graph-depth", HorizontalAlignment = HorizontalAlignment.Stretch };
            _depth.Items.Add("Tout");
            _depth.Items.Add("1 saut");
            _depth.Items.Add("2 sauts");
            _depth.SelectedIndex = 0;
            ToolTip.SetTip(_depth, "Le voisinage du nœud sélectionné : lui seul avec ses voisins directs, ou à deux sauts");
            _depth.SelectionChanged += delegate { _focusDepth = Math.Max(0, _depth.SelectedIndex); RefreshFocus(); };
            ToolsPanel.Children.Add(_depth);
            _depth.SizeChanged += delegate { if (_depth.Bounds.Height > 0) _search.MinHeight = _depth.Bounds.Height; }; // même hauteur que le sélecteur (31/10, Rémi)
            // Les natures de liens, en deux groupes (31/10, Rémi) : la
            // Structure (cochée d'office) et l'Écriture (décochée).
            ToolsPanel.Children.Add(ToolsLabel("Structure", 8));
            AddKindToggle(GraphEdgeKind.Relation, "Relations", "Les relations typées entre fiches (diagramme relationnel)");
            AddKindToggle(GraphEdgeKind.Field, "Champs", "Les champs « Fiche liée » : une fiche qui en désigne une autre dans l'un de ses champs");
            AddKindToggle(GraphEdgeKind.Wiki, "Liens", "Les liens [[…]] posés dans les fiches et les écrits");
            AddKindToggle(GraphEdgeKind.Tag, "Tags", "Deux fiches qui partagent un tag (pointillé)");
            ToolsPanel.Children.Add(ToolsLabel("Écriture", 8));
            AddKindToggle(GraphEdgeKind.Structure, "Livres", "Un livre et ses chapitres");
            var texts = new CheckBox { Content = "Écrits", IsChecked = _showTexts, Tag = "graph-texts", HorizontalAlignment = HorizontalAlignment.Left }; // à gauche : une case étirée sur la colonne centrait son infobulle (21/11)
            ToolTip.SetTip(texts, "Montrer les écrits, livres et plans — décoché : les fiches seules");
            texts.IsCheckedChanged += delegate { _showTexts = texts.IsChecked == true; RefreshVisibility(); };
            ToolsPanel.Children.Add(texts);
            AddKindToggle(GraphEdgeKind.Presence, "Présences", "Les fiches dont un nom apparaît dans un écrit (trait d'autant plus fort qu'elles y sont souvent)");
            AddKindToggle(GraphEdgeKind.Plan, "Plans", "Un plan et les écrits reliés à ses colonnes");
            // Le filtre par type de fiche (31/10, Rémi) : une case par
            // catégorie et sous-catégorie, remplies à chaque calcul.
            ToolsPanel.Children.Add(new TextBlock { Text = "Filtre par type de fiche", Foreground = Chrome.Ink, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 12, 0, 4) }); // plus gras : un autre genre de filtre (31/10, Rémi)
            ToolsPanel.Children.Add(_typeFilterList);
            ToolTip.SetTip(_scopeBox, "L'amplitude : tout le récit, le projet actif, un livre, un dossier ou un écrit");
            ToolTip.SetTip(_typeBox, "Quelles fiches : une catégorie, ou toutes");
            _scopeBox.SelectionChanged += delegate { if (_buildingFilters) return; _scopeMemory = KeyAt(_scopeKeys, _scopeBox.SelectedIndex); _matrix.Reload(); };
            // L'AMPLITUDE EN AUTOCOMPLÈTE (31/10, Rémi) : la frappe propose les
            // choix qui la contiennent (sans le retrait des sous-niveaux), un
            // choix sélectionne ; rien de libre — rouge si rien ne répond,
            // Entrée prend la première proposition, quitter le champ sans
            // choisir rend le libellé du choix en place.
            Suggestions.Attach(_scopeBox,
                delegate { var labels = new List<string>(); foreach (var item in _scopeBox.Items) { var label = item as string; if (label != null) labels.Add(label.Trim()); } return labels; },
                delegate(string chosen)
                {
                    for (var i = 0; i < _scopeBox.Items.Count; i++)
                        if (string.Equals((_scopeBox.Items[i] as string ?? "").Trim(), chosen, StringComparison.CurrentCultureIgnoreCase)) { _scopeBox.SelectedIndex = i; break; }
                    _scopeBox.Text = _scopeBox.SelectedItem as string ?? "";
                }, true);
            _scopeBox.LostFocus += delegate
            {
                Dispatcher.UIThread.Post(delegate
                {
                    if (_scopeBox.IsKeyboardFocusWithin) return;
                    var current = _scopeBox.SelectedItem as string ?? "";
                    if ((_scopeBox.Text ?? "") != current) _scopeBox.Text = current;
                }, DispatcherPriority.Background);
            };
            _typeBox.SelectionChanged += delegate { if (_buildingFilters) return; _typeMemory = KeyAt(_typeKeys, _typeBox.SelectedIndex); _matrix.Reload(); };
            var scopeLabel = new TextBlock { Text = "Amplitude", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) };
            var typeLabel = new TextBlock { Text = "Fiches", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 4) };
            _matrixTools.Children.Add(scopeLabel);
            _scopeBox.Margin = new Thickness(0, 0, 4, 4);
            _matrixTools.Children.Add(_scopeBox);
            _matrixTools.Children.Add(typeLabel);
            _typeBox.Margin = new Thickness(0, 0, 4, 4);
            _matrixTools.Children.Add(_typeBox);
            var orderLabel = new TextBlock { Text = "Ordre", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 4) };
            _matrixTools.Children.Add(orderLabel);
            _orderBox.Items.Add("Ordre d'apparition");
            _orderBox.Items.Add("Fréquence");
            _orderBox.SelectedIndex = 0;
            _orderBox.Margin = new Thickness(0, 0, 4, 4);
            ToolTip.SetTip(_orderBox, "L'ordre des fiches : leur première apparition dans les écrits retenus, ou leur nombre d'occurrences (les plus présentes d'abord)");
            _orderBox.SelectionChanged += delegate { if (_buildingFilters) return; _matrix.Reload(); };
            _matrixTools.Children.Add(_orderBox);
            header.Children.Add(_matrixTools);
            DockPanel.SetDock(header, Dock.Top);
            Children.Add(header);

            // Le corps : la carte, la matrice — une à la fois — et le voile de chargement.
            var body = new Grid();
            _edges = new EdgeLayer(this);
            _world.Children.Add(_edges);
            var group = new TransformGroup();
            group.Children.Add(_scale);
            group.Children.Add(_pan);
            _world.RenderTransform = group;
            _world.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
            var dots = new Grid();
            dots.Children.Add(new DotGrid());
            dots.Children.Add(_world);
            _viewport = new Border { ClipToBounds = true, Background = Brushes.Transparent, Child = dots, Focusable = true };
            _viewport.PointerPressed += OnBackgroundPressed;
            _viewport.PointerMoved += OnBackgroundMoved;
            _viewport.PointerReleased += OnBackgroundReleased;
            _viewport.PointerWheelChanged += OnWheel;
            // Le premier cadrage attend que la fenêtre ait une taille (la vue
            // vient d'être montrée : ses Bounds sont encore vides).
            _viewport.SizeChanged += delegate { if (_fitPending && _viewport.Bounds.Width > 50) FitToView(); };
            _viewport.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { Select(null); _depth.SelectedIndex = 0; e.Handled = true; }
            };
            _mapHost.Children.Add(_viewport);
            body.Children.Add(_mapHost);
            _matrix = new PresenceMatrix(this);
            _matrixHost = new ScrollViewer { Content = _matrix, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, IsVisible = false };
            // 2.0.0 (Rémi) : l'en-tête des écrits reste en haut quand le tableau défile.
            _matrixHost.ScrollChanged += delegate { _matrix.ScrollY = _matrixHost.Offset.Y; };
            body.Children.Add(_matrixHost);
            _busy = new BusyIndicator(26);
            _loaderText = new TextBlock { Foreground = Chrome.SoftText, FontSize = 13, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            var loaderStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            loaderStack.Children.Add(_busy);
            loaderStack.Children.Add(_loaderText);
            _loader = new Border { Background = Chrome.WindowBg, IsVisible = false, Child = loaderStack, Tag = "graph-loader" };
            body.Children.Add(_loader);
            Children.Add(body);
        }

        /// <summary>Un sous-titre de la colonne des outils.</summary>
        private static TextBlock ToolsLabel(string text, double top)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(0, top, 0, 2) };
        }

        /// <summary>Un bouton de facette : l'icône et le nom (31/10, Rémi).</summary>
        private Button FacetButton(string name, string tip)
        {
            string icon;
            FacetIcons.TryGetValue(name, out icon);
            var button = icon != null && Icons.Has(icon)
                ? Buttons.IconText(icon, name, tip, Buttons.Compact, name == _facet ? Buttons.Look.Primary : Buttons.Look.Calm)
                : Buttons.Text(name, tip, Buttons.Compact, name == _facet ? Buttons.Look.Primary : Buttons.Look.Calm);
            button.Tag = "graph-facet:" + name;
            var nameRef = name;
            button.Click += delegate { ShowFacet(nameRef); };
            return button;
        }

        private void AddFacet(string name, string tip)
        {
            var button = FacetButton(name, tip);
            _facets.Add(new KeyValuePair<string, Button>(name, button));
            _facetButtons.Children.Add(button);
        }

        private StackPanel _forcesPanel;
        private Slider _forceSpacing, _forceRepulsion, _forceGravity;
        private DispatcherTimer _forcesTimer;
        private bool _settingForces;

        /// <summary>Un curseur de force : son nom, sa valeur (× 1,0), de 0,3 à 3.</summary>
        private Slider ForceSlider(string label, double value, string tip)
        {
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            var caption = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
            var slider = new Slider { Minimum = GraphForces.Min, Maximum = GraphForces.Max, Value = GraphForces.Clamp(value), SmallChange = 0.1, LargeChange = 0.5, Tag = "graph-force:" + label };
            ToolTip.SetTip(slider, tip);
            Action name = delegate { caption.Text = label + "  × " + slider.Value.ToString("0.0", fr); };
            name();
            slider.PropertyChanged += delegate(object sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property != Slider.ValueProperty) return;
                name();
                if (!_settingForces) ForcesChanged();
            };
            _forcesPanel.Children.Add(caption);
            _forcesPanel.Children.Add(slider);
            return slider;
        }

        /// <summary>Un curseur a bougé : les forces sont retenues, et la carte
        /// se redispose une fois le geste fini (un tiers de seconde sans mouvement).</summary>
        private void ForcesChanged()
        {
            Marabook.Settings.AppSettings.GraphSpacing = _forceSpacing.Value;
            Marabook.Settings.AppSettings.GraphRepulsion = _forceRepulsion.Value;
            Marabook.Settings.AppSettings.GraphGravity = _forceGravity.Value;
            if (_forcesTimer == null)
            {
                _forcesTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                _forcesTimer.Tick += delegate { _forcesTimer.Stop(); Marabook.Settings.AppSettings.Save(); Relayout(); };
            }
            _forcesTimer.Stop();
            _forcesTimer.Start();
        }

        /// <summary>Pose les trois forces d'un coup et redispose sans attendre.</summary>
        internal void SetForces(double spacing, double repulsion, double gravity)
        {
            _settingForces = true;
            _forceSpacing.Value = GraphForces.Clamp(spacing);
            _forceRepulsion.Value = GraphForces.Clamp(repulsion);
            _forceGravity.Value = GraphForces.Clamp(gravity);
            _settingForces = false;
            Marabook.Settings.AppSettings.GraphSpacing = _forceSpacing.Value;
            Marabook.Settings.AppSettings.GraphRepulsion = _forceRepulsion.Value;
            Marabook.Settings.AppSettings.GraphGravity = _forceGravity.Value;
            if (_forcesTimer != null) _forcesTimer.Stop();
            Marabook.Settings.AppSettings.Save();
            Relayout();
        }

        internal bool ForcesShownForProbe { get { return _forcesPanel.IsVisible; } }
        internal void ToggleForcesForProbe() { _forcesPanel.IsVisible = !_forcesPanel.IsVisible; }
        internal bool KindOnForProbe(GraphEdgeKind kind) { return _kinds[kind]; }

        private void AddKindToggle(GraphEdgeKind kind, string label, string tip)
        {
            var toggle = new CheckBox { Content = label, IsChecked = _kinds[kind], Tag = "graph-kind:" + kind, HorizontalAlignment = HorizontalAlignment.Left };
            ToolTip.SetTip(toggle, tip);
            var kindRef = kind;
            toggle.IsCheckedChanged += delegate { _kinds[kindRef] = toggle.IsChecked == true; RefreshVisibility(); };
            _kindToggles[kind] = toggle;
            ToolsPanel.Children.Add(toggle);
        }

        /// <summary>Bascule de facette : les boutons se recolorent, un corps se
        /// montre, le Général apprend laquelle (ses outils ne valent que pour la Carte).</summary>
        private void ShowFacet(string name)
        {
            _facet = name;
            for (var i = 0; i < _facets.Count; i++)
            {
                var pair = _facets[i];
                var fresh = FacetButton(pair.Key, ToolTip.GetTip(pair.Value) as string);
                _facetButtons.Children[i] = fresh;
                _facets[i] = new KeyValuePair<string, Button>(pair.Key, fresh);
            }
            _mapHost.IsVisible = name == "Carte";
            _matrixTools.IsVisible = name == "Présences";
            _matrixHost.IsVisible = name == "Présences";
            if (name == "Présences") _matrix.InvalidateMeasure();
            var handler = FacetChanged;
            if (handler != null) handler();
        }

        // ================================================================ le Gros Graph et le Profiler

        /// <summary>LE GROS GRAPH SE SCINDE (26/11/2026, Rémi) : la Carte reste le « Gros Graph » ; le tableau des
        /// présences devient une page à part de la Pile, le « PROFILER ». La même vue sert les deux : chacune de ses
        /// deux pages montre UNE facette, et le sélecteur de facettes disparaît.</summary>
        private ViewBanner _banner;
        private void SetBanner(bool profiler)
        {
            _banner.SetItem(new BinderItem { Kind = ItemKind.Category, Icon = profiler ? "svg:flying-flag" : "svg:gg", Title = profiler ? "Profiler" : "Gros Graph" });
        }
        internal string TitleForProbe { get { return _banner.Title; } }
        private Control _lock;
        public bool ProfilerShown { get; private set; }
        /// <summary>Le lien « Fiches » du Profiler verrouillé.</summary>
        public event Action SheetsRequested;

        public void ShowAs(bool profiler)
        {
            ProfilerShown = profiler;
            SetBanner(profiler);
            _facetButtons.IsVisible = false;
            ShowFacet(profiler ? "Présences" : "Carte");
            RefreshLock();
        }

        /// <summary>Le Profiler a besoin d'au moins un personnage fiché et d'un écrit.</summary>
        public static bool ProfilerUnlocked(Project project)
        {
            if (project == null) return false;
            bool character = false, text = false;
            foreach (var item in project.AllItems())
            {
                if (item.IsCategory) continue;
                var root = item.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                if (item.IsStory && root != null && root.CategoryKey == Project.KeyWritings) text = true;
                else if (item.Kind == ItemKind.Sheet)
                {
                    var category = project.TopSheetCategoryOf(item);
                    if (category != null && Achievements.IsCharacterCategory(category.Name)) character = true;
                }
                if (character && text) return true;
            }
            return false;
        }

        internal bool LockedForProbe { get { return _lock != null && _lock.IsVisible; } }

        /// <summary>« Tableau verrouillé » : le cadenas, le message, et un lien vers les Fiches — à la place du tableau.</summary>
        private void RefreshLock()
        {
            var locked = ProfilerShown && !ProfilerUnlocked(_project);
            if (_lock == null && locked)
            {
                var column = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 6, Tag = "profiler-lock" };
                var padlock = Icons.Make("padlock", 54, Chrome.SoftText) as Control;
                if (padlock != null) { padlock.HorizontalAlignment = HorizontalAlignment.Center; padlock.Margin = new Thickness(0, 0, 0, 10); column.Children.Add(padlock); }
                column.Children.Add(new TextBlock { Text = "Tableau verrouillé", Foreground = Chrome.Ink, FontSize = 18, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
                column.Children.Add(new TextBlock { Text = "Créez au moins un personnage et un écrit pour utiliser le profiler", Foreground = Chrome.SoftText, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
                var link = Buttons.Text("Aller aux Fiches", "Ouvrir la bibliothèque des fiches", Buttons.Compact, Buttons.Look.Outline);
                link.HorizontalAlignment = HorizontalAlignment.Center;
                link.Margin = new Thickness(0, 10, 0, 0);
                link.Tag = "profiler-sheets";
                link.Click += delegate { var handler = SheetsRequested; if (handler != null) handler(); };
                column.Children.Add(link);
                _lock = column;
                var host = _matrixHost.Parent as Panel;
                if (host != null) host.Children.Add(_lock);
            }
            if (_lock != null) _lock.IsVisible = locked;
            if (ProfilerShown) { _matrixHost.IsVisible = !locked; _matrixTools.IsVisible = !locked; }
        }

        /// <summary>La Carte est-elle devant ? Ses outils ont alors leur place dans le Général.</summary>
        public bool MapShown { get { return _facet == "Carte"; } }

        // ================================================================ le filtre par type de fiche

        /// <summary>Une case par catégorie, ses sous-catégories en retrait
        /// dessous (31/10, Rémi). Décocher une catégorie décoche ses
        /// sous-catégories ; la cocher les recoche. La mémoire des cases
        /// cachées survit au recalcul (par id de catégorie).</summary>
        private void BuildTypeFilters()
        {
            _buildingTypeFilters = true;
            try
            {
                _typeFilterList.Children.Clear();
                _typeFilterBoxes.Clear();
                if (_project == null) return;
                var alive = new HashSet<string>();
                foreach (var category in _project.SheetCategories) alive.Add(category.Id);
                _hiddenCategories.RemoveWhere(delegate(string id) { return !alive.Contains(id); });
                foreach (var category in _project.SheetCategories)
                {
                    if (category.IsSub) continue;
                    AddTypeFilter(category, 0);
                    foreach (var sub in _project.SheetCategories)
                        if (sub.ParentId == category.Id) AddTypeFilter(sub, 1);
                }
                if (_typeFilterBoxes.Count == 0)
                    _typeFilterList.Children.Add(new TextBlock { Text = "Aucune catégorie de fiches.", Foreground = Chrome.FaintText, FontSize = 12, FontStyle = FontStyle.Italic });
            }
            finally { _buildingTypeFilters = false; }
        }

        private void AddTypeFilter(SheetCategory category, int depth)
        {
            var box = new CheckBox
            {
                Content = category.Name,
                IsChecked = !_hiddenCategories.Contains(category.Id),
                Margin = new Thickness(depth * 18, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Tag = "graph-type-filter:" + category.Id
            };
            ToolTip.SetTip(box, depth == 0 ? "Montrer ou cacher les fiches de cette catégorie (et de ses sous-catégories)" : "Montrer ou cacher les fiches de cette sous-catégorie");
            var categoryRef = category;
            box.IsCheckedChanged += delegate
            {
                if (_buildingTypeFilters) return;
                var shown = box.IsChecked == true;
                SetCategoryShown(categoryRef.Id, shown);
                if (!categoryRef.IsSub && _project != null)
                {
                    _buildingTypeFilters = true;
                    try
                    {
                        foreach (var other in _typeFilterBoxes)
                        {
                            var sub = other.Tag as string;
                            if (sub == null) continue;
                            var subId = sub.Substring("graph-type-filter:".Length);
                            var subCategory = _project.FindSheetCategory(subId);
                            if (subCategory == null || subCategory.ParentId != categoryRef.Id) continue;
                            other.IsChecked = shown;
                            SetCategoryShown(subId, shown);
                        }
                    }
                    finally { _buildingTypeFilters = false; }
                }
                RefreshVisibility();
            };
            _typeFilterBoxes.Add(box);
            _typeFilterList.Children.Add(box);
        }

        private void SetCategoryShown(string categoryId, bool shown)
        {
            if (shown) _hiddenCategories.Remove(categoryId); else _hiddenCategories.Add(categoryId);
        }

        /// <summary>Tutoriel (1/11) : la facette par son nom (« Carte », « Présences »).</summary>
        public void ShowFacetForTutorial(string name) { ShowFacet(name); }

        public void ShowCategoryForProbe(string categoryId, bool shown)
        {
            foreach (var box in _typeFilterBoxes)
                if (Equals(box.Tag, "graph-type-filter:" + categoryId)) { box.IsChecked = shown; return; }
        }
        public int TypeFilterCountForProbe { get { return _typeFilterBoxes.Count; } }

        // ================================================================ chargement

        /// <summary>Ouvre le graphe du projet : la photographie se prend ici
        /// (fil d'interface, rapide), le comptage des présences et la
        /// disposition tournent sur un fil de travail SOUS LE VOILE — l'app
        /// n'a rien d'autre à faire pendant ce temps, aucun hoquet ailleurs.</summary>
        public void Load(Project project)
        {
            if (!ReferenceEquals(project, _project)) { _scopeMemory = null; _typeMemory = null; } // un autre projet : filtres d'office
            _project = project;
            var generation = ++_generation;
            _items.Clear();
            _nodes.Clear();
            _world.Children.Clear();
            _world.Children.Add(_edges);
            _graph = null;
            _selectedId = null;
            _focus = null;
            _loader.IsVisible = true;
            _loaderText.Text = "Lecture des fiches et des écrits…";
            _busy.Begin();
            if (project == null) { _busy.End(); _loader.IsVisible = false; _summary.Text = ""; _loading = Task.CompletedTask; return; }
            var entries = GraphInput.Capture(project);
            foreach (var entry in entries)
            {
                var item = project.FindById(entry.Id);
                if (item != null) _items[entry.Id] = item;
            }
            _categoryIndex.Clear();
            for (var i = 0; i < project.SheetCategories.Count; i++) _categoryIndex[project.SheetCategories[i].Id] = i;
            // Les PORTRAITS (28/10, Rémi) : une fiche à image montre son image
            // dans sa pastille — décodée ici sous le voile, pas au premier
            // affichage (vingt portraits de 4 000 px sur le Serment).
            var portraits = new List<ProjectImage>();
            foreach (var item in _items.Values)
            {
                if (item.Kind != ItemKind.Sheet || item.ImageId == null) continue;
                var image = project.FindImage(item.ImageId);
                if (image != null) portraits.Add(image);
            }
            var known = new Dictionary<string, GraphPosition>();
            foreach (var pair in project.GraphLayout) known[pair.Key] = new GraphPosition { X = pair.Value.X, Y = pair.Value.Y, Pinned = pair.Value.Pinned };
            var options = new GraphOptions { Tags = true, Texts = true }; // tout : les filtres jouent à l'affichage
            var forcesNow = Marabook.Settings.AppSettings.GraphForcesNow;
            var completion = new TaskCompletionSource<bool>();
            _loading = completion.Task;
            Task.Run(delegate
            {
                RelationGraph graph = null;
                Dictionary<string, GraphPosition> positions = null;
                Exception failure = null;
                try
                {
                    graph = RelationGraph.Build(entries, options);
                    var warm = known.Count >= graph.Nodes.Count * 0.9 && known.Count > 0;
                    positions = GraphLayout.Arrange(graph, known, GraphLayout.IterationsFor(graph.Nodes.Count, warm), Seed, forcesNow);
                    foreach (var image in portraits) ImageCache.Thumbnail(image, PortraitWidth); // la table est verrouillée : sûr hors du fil d'interface
                }
                catch (Exception error) { failure = error; }
                Dispatcher.UIThread.Post(delegate
                {
                    try
                    {
                        if (generation != _generation) return;
                        if (failure != null)
                        {
                            _loaderText.Text = "Le graphe n'a pas pu être calculé : " + failure.Message;
                            _busy.End();
                            return;
                        }
                        Apply(graph, positions);
                    }
                    finally { completion.TrySetResult(true); }
                });
            });
        }

        private void Apply(RelationGraph graph, Dictionary<string, GraphPosition> positions)
        {
            _graph = graph;
            _positions = positions;
            Stale = false;
            // Le projet retient la disposition (sans salir : relire n'est pas
            // modifier — un nœud tiré, lui, salit).
            if (_project != null)
            {
                _project.GraphLayout.Clear();
                foreach (var pair in positions) _project.GraphLayout[pair.Key] = pair.Value;
            }
            BuildNodes();
            RefreshVisibility();
            _fitPending = true;
            FitToView();
            BuildTypeFilters();
            BuildMatrixFilters();
            _matrix.Reload();
            _busy.End();
            _loader.IsVisible = false;
            var sheets = 0; var texts = 0;
            foreach (var node in graph.Nodes) { if (node.IsSheet) sheets++; else if (node.IsText) texts++; }
            _summary.Text = graph.Nodes.Count + " nœuds (" + sheets + " fiches, " + texts + " écrits), " + graph.Edges.Count + " liens";
        }

        /// <summary>Ouvre le graphe : recalcule si le projet a changé depuis le
        /// dernier calcul (ou si c'est un autre projet), sinon montre tel quel.</summary>
        public void Open(Project project)
        {
            if (project != null && ReferenceEquals(project, _project) && _graph != null && !Stale) return;
            Load(project);
        }

        /// <summary>Recalcule tout (après un changement de structure).</summary>
        public void Refresh()
        {
            if (_project != null) Load(_project);
        }

        // ================================================================ la carte

        private void BuildNodes()
        {
            _world.Children.Clear();
            _world.Children.Add(_edges);
            _nodes.Clear();
            foreach (var node in _graph.Nodes)
            {
                GraphPosition at;
                if (!_positions.TryGetValue(node.Id, out at)) continue;
                BinderItem item;
                _items.TryGetValue(node.Id, out item);
                var view = new NodeView(this, node, item, NodeBrush(node));
                _nodes[node.Id] = view;
                _world.Children.Add(view.Caption);
                _world.Children.Add(view);
                view.Place(at.X, at.Y);
            }
            _edges.Invalidate();
        }

        /// <summary>La couleur d'un nœud : une teinte par catégorie de fiche
        /// (la couleur de carte de la fiche si elle en a une), gris pour un
        /// écrit, ambre pour un livre, vert pour un plan.</summary>
        private IBrush NodeBrush(GraphNode node)
        {
            if (node.Kind == ItemKind.Text) return Chrome.SoftText;
            if (node.Kind == ItemKind.Book) return Chrome.Warn;
            if (node.Kind == ItemKind.Plan) return Chrome.Ok;
            if (!string.IsNullOrEmpty(node.Color))
            {
                try { return new SolidColorBrush(Ink.Parse(node.Color).ToColor()); }
                catch (Exception) { }
            }
            int index;
            if (node.CategoryId == null || !_categoryIndex.TryGetValue(node.CategoryId, out index)) return Chrome.Accent;
            var hue = (Chrome.HueOf(Chrome.Accent.Color) + index * 47) % 360;
            return new SolidColorBrush(Chrome.Tint(hue, 0.55, Chrome.Dark ? 0.5 : 0.56));
        }

        internal static IBrush EdgeBrush(GraphEdgeKind kind)
        {
            switch (kind)
            {
                case GraphEdgeKind.Relation: return Chrome.Accent;
                case GraphEdgeKind.Wiki: return Chrome.SoftText;
                case GraphEdgeKind.Presence: return Chrome.AccentSoft;
                case GraphEdgeKind.Structure: return Chrome.Warn;
                case GraphEdgeKind.Plan: return Chrome.Ok;
                case GraphEdgeKind.Field: return Chrome.AccentStrong;
                default: return Chrome.FaintText;
            }
        }

        internal static string KindName(GraphEdgeKind kind)
        {
            switch (kind)
            {
                case GraphEdgeKind.Relation: return "relation";
                case GraphEdgeKind.Wiki: return "lien";
                case GraphEdgeKind.Presence: return "présence";
                case GraphEdgeKind.Structure: return "livre";
                case GraphEdgeKind.Plan: return "plan";
                case GraphEdgeKind.Field: return "champ";
                default: return "tag";
            }
        }

        /// <summary>Une arête compte-t-elle à l'affichage ? Sa nature est
        /// cochée, ses deux bouts sont des nœuds montrés.</summary>
        internal bool EdgeShown(GraphEdge edge)
        {
            if (!_kinds[edge.Kind]) return false;
            return NodeShown(edge.From) && NodeShown(edge.To);
        }

        internal bool NodeShown(string id)
        {
            var node = _graph == null ? null : _graph.Node(id);
            if (node == null) return false;
            if (!_showTexts && !node.IsSheet) return false;
            if (node.IsSheet && node.CategoryId != null && _hiddenCategories.Contains(node.CategoryId)) return false; // le filtre par type de fiche (31/10)
            if (_focus != null && !_focus.Contains(id)) return false;
            return true;
        }

        /// <summary>Un nœud montré est-il en lumière ? Sans recherche ni
        /// sélection, tous ; avec une sélection, elle et ses voisins par les
        /// arêtes affichées ; avec une recherche, ceux qui répondent.</summary>
        internal bool NodeLit(string id)
        {
            if (_hits != null) return _hits.Contains(id);
            if (_selectedId == null) return true;
            if (id == _selectedId) return true;
            foreach (var edge in _graph.EdgesOf(_selectedId))
                if (_kinds[edge.Kind] && edge.Other(_selectedId) == id) return true;
            return false;
        }

        internal bool EdgeLit(GraphEdge edge)
        {
            if (_hits != null) return _hits.Contains(edge.From) || _hits.Contains(edge.To);
            if (_selectedId == null) return true;
            return edge.From == _selectedId || edge.To == _selectedId;
        }

        private void RefreshVisibility()
        {
            if (_graph == null) return;
            var labels = _scale.ScaleX >= LabelZoom;
            foreach (var pair in _nodes)
            {
                var shown = NodeShown(pair.Key);
                pair.Value.IsVisible = shown;
                pair.Value.Caption.IsVisible = shown && labels;
                var lit = NodeLit(pair.Key);
                pair.Value.Opacity = lit ? 1 : 0.18;
                pair.Value.Caption.Opacity = lit ? 1 : 0.25;
                pair.Value.SetSelected(pair.Key == _selectedId);
            }
            _edges.Invalidate();
        }

        private void RefreshFocus()
        {
            if (_graph == null) return;
            if (_focusDepth == 0 || _selectedId == null) _focus = null;
            else
            {
                var self = this;
                _focus = _graph.Neighborhood(_selectedId, _focusDepth, delegate(GraphEdge e) { return self._kinds[e.Kind]; });
            }
            RefreshVisibility();
        }

        private void ApplySearch()
        {
            var query = (_search.Text ?? "").Trim();
            if (query.Length == 0 || _graph == null) _hits = null;
            else
            {
                _hits = new HashSet<string>();
                foreach (var node in _graph.Nodes)
                    if (node.Title.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0) _hits.Add(node.Id);
            }
            RefreshVisibility();
        }

        /// <summary>Sélectionne un nœud (null = rien) : lui et ses voisins en
        /// lumière, le Général le montre, le voisinage suit la profondeur choisie.</summary>
        internal void Select(string id)
        {
            _selectedId = id;
            RefreshFocus();
            BinderItem item = null;
            if (id != null) _items.TryGetValue(id, out item);
            // Un nœud choisi : le Général montre la fiche À LA PLACE des outils
            // de la carte ; rien de choisi (clic dans le vide, Échap) : les
            // outils reviennent (31/10, Rémi : « autrement on a une superposition »).
            var handler = NodeSelected;
            if (handler != null && (item != null || id == null)) handler(item);
        }

        internal void Open(string id, bool newTab)
        {
            BinderItem item;
            if (id == null || !_items.TryGetValue(id, out item)) return;
            var handler = newTab ? NewTabRequested : NavigateRequested;
            if (handler != null) handler(item);
        }

        internal void ShowMenu(NodeView view)
        {
            var menu = new ContextMenu();
            var open = new MenuItem { Header = "Ouvrir" };
            open.Click += delegate { Open(view.Node.Id, false); };
            menu.Items.Add(open);
            var tab = new MenuItem { Header = "Ouvrir dans un nouvel onglet" };
            tab.Click += delegate { Open(view.Node.Id, true); };
            menu.Items.Add(tab);
            menu.Items.Add(new Separator());
            var one = new MenuItem { Header = "Voisinage à un saut" };
            one.Click += delegate { Select(view.Node.Id); _depth.SelectedIndex = 1; };
            menu.Items.Add(one);
            var two = new MenuItem { Header = "Voisinage à deux sauts" };
            two.Click += delegate { Select(view.Node.Id); _depth.SelectedIndex = 2; };
            menu.Items.Add(two);
            var all = new MenuItem { Header = "Tout le graphe", IsEnabled = _focus != null };
            all.Click += delegate { _depth.SelectedIndex = 0; };
            menu.Items.Add(all);
            GraphPosition at;
            if (_positions.TryGetValue(view.Node.Id, out at) && at.Pinned)
            {
                menu.Items.Add(new Separator());
                var free = new MenuItem { Header = "Libérer la position" };
                free.Click += delegate { at.Pinned = false; RaiseLayoutChanged(); };
                menu.Items.Add(free);
            }
            Ui.ShowMenu(menu, view);
        }

        /// <summary>Un nœud tiré : sa place est à lui (épinglée), le projet est sale.</summary>
        internal void Moved(NodeView view, double x, double y, bool done)
        {
            GraphPosition at;
            if (!_positions.TryGetValue(view.Node.Id, out at)) return;
            at.X = Math.Round(x, 1);
            at.Y = Math.Round(y, 1);
            view.Place(at.X, at.Y);
            _edges.Invalidate();
            if (done) { at.Pinned = true; RaiseLayoutChanged(); }
        }

        private void RaiseLayoutChanged()
        {
            var handler = LayoutChanged;
            if (handler != null) handler();
        }

        internal GraphPosition PositionOf(string id)
        {
            GraphPosition at;
            return _positions.TryGetValue(id, out at) ? at : null;
        }

        internal RelationGraph Graph { get { return _graph; } }
        internal double Zoom { get { return _scale.ScaleX; } }
        internal string SelectedId { get { return _selectedId; } }

        /// <summary>Disposer à nouveau : les épinglés restent, le reste se replace.</summary>
        private void Relayout()
        {
            if (_graph == null) return;
            var pinned = new Dictionary<string, GraphPosition>();
            foreach (var pair in _positions) if (pair.Value.Pinned) pinned[pair.Key] = pair.Value;
            var graph = _graph;
            var generation = _generation;
            var forcesNow = Marabook.Settings.AppSettings.GraphForcesNow;
            _loader.IsVisible = true;
            _loaderText.Text = "Disposition…";
            _busy.Begin();
            Task.Run(delegate
            {
                var positions = GraphLayout.Arrange(graph, pinned, GraphLayout.IterationsFor(graph.Nodes.Count, false), Seed + 1, forcesNow);
                Dispatcher.UIThread.Post(delegate
                {
                    if (generation != _generation) return;
                    _positions = positions;
                    if (_project != null)
                    {
                        _project.GraphLayout.Clear();
                        foreach (var pair in positions) _project.GraphLayout[pair.Key] = pair.Value;
                    }
                    foreach (var pair in _nodes)
                    {
                        GraphPosition at;
                        if (positions.TryGetValue(pair.Key, out at)) pair.Value.Place(at.X, at.Y);
                    }
                    _edges.Invalidate();
                    FitToView();
                    _busy.End();
                    _loader.IsVisible = false;
                });
            });
        }

        /// <summary>Tout le graphe dans la fenêtre, avec une marge.</summary>
        internal void FitToView()
        {
            if (_graph == null || _positions.Count == 0) return;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var pair in _positions)
            {
                if (!NodeShown(pair.Key)) continue;
                minX = Math.Min(minX, pair.Value.X); maxX = Math.Max(maxX, pair.Value.X);
                minY = Math.Min(minY, pair.Value.Y); maxY = Math.Max(maxY, pair.Value.Y);
            }
            if (minX == double.MaxValue) return;
            if (_viewport.Bounds.Width < 50 || _viewport.Bounds.Height < 50) return; // pas encore posée : SizeChanged rappellera
            _fitPending = false;
            var width = _viewport.Bounds.Width;
            var height = _viewport.Bounds.Height;
            var spanX = Math.Max(120, maxX - minX + 160);
            var spanY = Math.Max(120, maxY - minY + 160);
            var zoom = Math.Max(MinZoom, Math.Min(1.2, Math.Min(width / spanX, height / spanY)));
            SetZoom(zoom);
            _pan.X = width / 2 - (minX + maxX) / 2 * zoom;
            _pan.Y = height / 2 - (minY + maxY) / 2 * zoom;
        }

        /// <summary>Centre la vue sur un nœud (hygiène, matrice).</summary>
        internal void CenterOn(string id)
        {
            GraphPosition at;
            if (!_positions.TryGetValue(id, out at)) return;
            var zoom = Math.Max(_scale.ScaleX, 0.9);
            SetZoom(zoom);
            _pan.X = _viewport.Bounds.Width / 2 - at.X * zoom;
            _pan.Y = _viewport.Bounds.Height / 2 - at.Y * zoom;
        }

        private void SetZoom(double zoom)
        {
            var before = _scale.ScaleX >= LabelZoom;
            _scale.ScaleX = zoom;
            _scale.ScaleY = zoom;
            if (before != zoom >= LabelZoom) RefreshVisibility();
        }

        private void OnWheel(object sender, PointerWheelEventArgs e)
        {
            if (_graph == null) return;
            var at = e.GetPosition(_viewport);
            var factor = e.Delta.Y > 0 ? 1.15 : 1 / 1.15;
            var zoom = Math.Max(MinZoom, Math.Min(MaxZoom, _scale.ScaleX * factor));
            // Le point sous la souris reste sous la souris.
            var worldX = (at.X - _pan.X) / _scale.ScaleX;
            var worldY = (at.Y - _pan.Y) / _scale.ScaleY;
            SetZoom(zoom);
            _pan.X = at.X - worldX * zoom;
            _pan.Y = at.Y - worldY * zoom;
            e.Handled = true;
        }

        private void OnBackgroundPressed(object sender, PointerPressedEventArgs e)
        {
            _viewport.Focus();
            var point = e.GetCurrentPoint(_viewport);
            if (!point.Properties.IsLeftButtonPressed) return;
            _panning = true;
            _dragOrigin = point.Position;
            _panStartX = _pan.X; _panStartY = _pan.Y;
            e.Pointer.Capture(_viewport);
            e.Handled = true;
        }

        private void OnBackgroundMoved(object sender, PointerEventArgs e)
        {
            if (!_panning || e.Pointer.Captured != _viewport) return;
            var now = e.GetPosition(_viewport);
            _pan.X = _panStartX + now.X - _dragOrigin.X;
            _pan.Y = _panStartY + now.Y - _dragOrigin.Y;
        }

        private void OnBackgroundReleased(object sender, PointerReleasedEventArgs e)
        {
            if (!_panning) return;
            _panning = false;
            var now = e.GetPosition(_viewport);
            var moved = Math.Abs(now.X - _dragOrigin.X) + Math.Abs(now.Y - _dragOrigin.Y);
            if (e.Pointer.Captured == _viewport) e.Pointer.Capture(null);
            if (moved < 3) Select(null); // un clic dans le vide désélectionne
            e.Handled = true;
        }

        /// <summary>Les coordonnées du monde d'un point de la fenêtre.</summary>
        internal Point ToWorld(Point viewportPoint)
        {
            return new Point((viewportPoint.X - _pan.X) / _scale.ScaleX, (viewportPoint.Y - _pan.Y) / _scale.ScaleY);
        }

        internal Border Viewport { get { return _viewport; } }

        // ================================================================ les filtres de la matrice

        /// <summary>Les choix d'amplitude (tout le récit, le projet actif s'il
        /// y en a un — choisi d'office —, puis livres, dossiers et écrits de la
        /// racine Écrits, dans l'ordre et en retrait) et de nature des fiches
        /// (les catégories de premier niveau, Personnages d'office, ou toutes).</summary>
        private void BuildMatrixFilters()
        {
            _buildingFilters = true;
            try
            {
                _scopeBox.Items.Clear(); _scopeFilters.Clear(); _scopeKeys.Clear();
                _typeBox.Items.Clear(); _typeFilters.Clear(); _typeKeys.Clear();
                if (_project == null || _graph == null) return;
                _scopeBox.Items.Add("Tout le récit");
                _scopeFilters.Add(delegate { return true; });
                _scopeKeys.Add("all");
                var active = _project.ActiveScope();
                var defaultScope = 0;
                if (active != null)
                {
                    _scopeBox.Items.Add("Projet actif — " + (string.IsNullOrEmpty(active.Title) ? "Sans titre" : active.Title));
                    var activeRef = active;
                    _scopeFilters.Add(delegate(GraphNode node) { return InScope(node, activeRef); });
                    _scopeKeys.Add("active");
                    defaultScope = 1;
                }
                var writings = _project.Category(Project.KeyWritings);
                if (writings != null) AddScopeChoices(writings, 0);
                _scopeBox.SelectedIndex = Remembered(_scopeKeys, _scopeMemory, defaultScope);

                _typeBox.Items.Add("Toutes les fiches");
                _typeFilters.Add(delegate { return true; });
                _typeKeys.Add("all");
                var character = _project.CharacterTemplate();
                var defaultType = 0;
                foreach (var category in _project.SheetCategories)
                {
                    if (!string.IsNullOrEmpty(category.ParentId)) continue; // les sous-catégories suivent leur mère
                    var categoryRef = category;
                    _typeBox.Items.Add(category.Name);
                    _typeFilters.Add(delegate(GraphNode node) { return RootCategoryIdOf(node.CategoryId) == categoryRef.Id; });
                    _typeKeys.Add(category.Id);
                    if (character != null && category.TemplateId == character.Id && defaultType == 0) defaultType = _typeFilters.Count - 1;
                }
                _typeBox.SelectedIndex = Remembered(_typeKeys, _typeMemory, defaultType);
            }
            finally { _buildingFilters = false; }
        }

        private static string KeyAt(List<string> keys, int index) { return index < 0 || index >= keys.Count ? null : keys[index]; }

        /// <summary>L'index du choix mémorisé s'il existe encore, sinon celui d'office.</summary>
        private static int Remembered(List<string> keys, string memory, int fallback)
        {
            var index = memory == null ? -1 : keys.IndexOf(memory);
            return index < 0 ? fallback : index;
        }

        /// <summary>Le portrait d'une fiche à image (vignette du cache), sinon null.</summary>
        private Bitmap PortraitOf(BinderItem item)
        {
            if (item == null || item.Kind != ItemKind.Sheet || item.ImageId == null || _project == null) return null;
            return ImageCache.Thumbnail(_project.FindImage(item.ImageId), PortraitWidth);
        }

        private void AddScopeChoices(BinderItem container, int depth)
        {
            foreach (var child in container.Children)
            {
                if (child.Kind == ItemKind.Book || child.Kind == ItemKind.Folder)
                {
                    var itemRef = child;
                    _scopeBox.Items.Add(new string('\u2003', depth) + (child.Kind == ItemKind.Book ? "Livre : " : "Dossier : ") + (string.IsNullOrEmpty(child.Title) ? "Sans titre" : child.Title));
                    _scopeFilters.Add(delegate(GraphNode node) { return InScope(node, itemRef); });
                    _scopeKeys.Add(child.Id);
                    AddScopeChoices(child, depth + 1);
                }
                else if (child.Kind == ItemKind.Text && _graph.Node(child.Id) != null)
                {
                    var itemRef = child;
                    _scopeBox.Items.Add(new string('\u2003', depth) + (string.IsNullOrEmpty(child.Title) ? "Sans titre" : child.Title));
                    _scopeFilters.Add(delegate(GraphNode node) { return node.Id == itemRef.Id; });
                    _scopeKeys.Add(child.Id);
                    if (child.Children.Count > 0) AddScopeChoices(child, depth + 1);
                }
            }
        }

        /// <summary>Un écrit (nœud) est-il l'élément ou l'un de ses descendants ?</summary>
        private bool InScope(GraphNode node, BinderItem scope)
        {
            BinderItem item;
            if (!_items.TryGetValue(node.Id, out item)) return false;
            return item == scope || item.IsDescendantOf(scope);
        }

        private string RootCategoryIdOf(string categoryId)
        {
            var guard = 0;
            var current = _project == null || categoryId == null ? null : _project.FindSheetCategory(categoryId);
            while (current != null && !string.IsNullOrEmpty(current.ParentId) && guard++ < 20)
            {
                var parent = _project.FindSheetCategory(current.ParentId);
                if (parent == null) break;
                current = parent;
            }
            return current == null ? null : current.Id;
        }

        internal bool TextInScope(GraphNode node)
        {
            var index = _scopeBox.SelectedIndex;
            return index < 0 || index >= _scopeFilters.Count || _scopeFilters[index](node);
        }

        internal bool SheetOfType(GraphNode node)
        {
            var index = _typeBox.SelectedIndex;
            return index < 0 || index >= _typeFilters.Count || _typeFilters[index](node);
        }

        public void ScopeForProbe(int index) { _scopeBox.SelectedIndex = index; }
        public ComboBox ScopeBoxForProbe { get { return _scopeBox; } }
        public void TypeForProbe(int index) { _typeBox.SelectedIndex = index; }
        public int ScopeChoicesForProbe { get { return _scopeBox.Items.Count; } }
        public string ScopeLabelForProbe { get { return _scopeBox.SelectedItem as string ?? ""; } }
        public string TypeLabelForProbe { get { return _typeBox.SelectedItem as string ?? ""; } }
        public bool NodeShowsPortraitForProbe(string id) { NodeView view; return _nodes.TryGetValue(id, out view) && view.HasPortrait; }
        public bool NodeCartelForProbe(string id) { NodeView view; return _nodes.TryGetValue(id, out view) && view.CartelForProbe; }

        /// <summary>Sonde/capture : la carte centrée, au zoom donné, sur la
        /// première fiche à portrait (ou le premier nœud à défaut).</summary>
        public void FocusPortraitForProbe(double zoom)
        {
            string target = null;
            foreach (var pair in _nodes) if (pair.Value.HasPortrait) { target = pair.Key; break; }
            if (target == null) foreach (var pair in _nodes) { target = pair.Key; break; }
            GraphPosition at;
            if (target == null || !_positions.TryGetValue(target, out at)) return;
            zoom = Math.Max(MinZoom, Math.Min(MaxZoom, zoom));
            SetZoom(zoom);
            _pan.X = _viewport.Bounds.Width / 2 - at.X * zoom;
            _pan.Y = _viewport.Bounds.Height / 2 - at.Y * zoom;
        }

        // ================================================================ export

        private async Task Export()
        {
            if (_graph == null) return;
            var path = await Ui.PickSaveFile(this, "Exporter le graphe", "Image PNG (*.png)|*.png|Image SVG (*.svg)|*.svg", "graphe.png");
            if (path == null) return;
            try
            {
                if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) System.IO.File.WriteAllText(path, Svg(), Encoding.UTF8);
                else ExportPng(path);
            }
            catch (Exception error)
            {
                await MessageDialog.Show(TopLevel.GetTopLevel(this) as Window, "L'export a échoué : " + error.Message, "Export du graphe", MessageButtons.OK, MessageIcon.Error);
            }
        }

        public void ExportPng(string path)
        {
            var size = new PixelSize(Math.Max(1, (int)_viewport.Bounds.Width), Math.Max(1, (int)_viewport.Bounds.Height));
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96, 96)))
            {
                bitmap.Render(_viewport);
                bitmap.Save(path);
            }
        }

        /// <summary>Tout le graphe affiché, en SVG : les arêtes puis les nœuds
        /// avec leur titre — une image vectorielle pour la bible du monde.</summary>
        public string Svg()
        {
            var sb = new StringBuilder();
            if (_graph == null) return "";
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var pair in _positions)
            {
                if (!NodeShown(pair.Key)) continue;
                minX = Math.Min(minX, pair.Value.X); maxX = Math.Max(maxX, pair.Value.X);
                minY = Math.Min(minY, pair.Value.Y); maxY = Math.Max(maxY, pair.Value.Y);
            }
            if (minX == double.MaxValue) { minX = minY = 0; maxX = maxY = 100; }
            var pad = 80.0;
            var width = maxX - minX + 2 * pad;
            var height = maxY - minY + 2 * pad;
            var ci = CultureInfo.InvariantCulture;
            sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(width.ToString("0", ci)).Append("\" height=\"").Append(height.ToString("0", ci))
              .Append("\" viewBox=\"").Append((minX - pad).ToString("0.#", ci)).Append(' ').Append((minY - pad).ToString("0.#", ci)).Append(' ').Append(width.ToString("0.#", ci)).Append(' ').Append(height.ToString("0.#", ci)).Append("\" font-family=\"sans-serif\">\n");
            sb.Append("<rect x=\"").Append((minX - pad).ToString("0.#", ci)).Append("\" y=\"").Append((minY - pad).ToString("0.#", ci)).Append("\" width=\"").Append(width.ToString("0.#", ci)).Append("\" height=\"").Append(height.ToString("0.#", ci)).Append("\" fill=\"").Append(Chrome.Hex(Chrome.WindowBg.Color)).Append("\"/>\n");
            foreach (var edge in _graph.Edges)
            {
                if (!EdgeShown(edge)) continue;
                var a = _positions[edge.From]; var b = _positions[edge.To];
                var brush = EdgeBrush(edge.Kind) as SolidColorBrush;
                var color = brush == null ? "#888888" : Chrome.Hex(brush.Color);
                var widthPx = edge.Kind == GraphEdgeKind.Presence ? Math.Min(4, 1 + Math.Log(edge.Weight)) : edge.Kind == GraphEdgeKind.Relation || edge.Kind == GraphEdgeKind.Tag ? 1.8 : 1.0;
                sb.Append("<line x1=\"").Append(a.X.ToString("0.#", ci)).Append("\" y1=\"").Append(a.Y.ToString("0.#", ci)).Append("\" x2=\"").Append(b.X.ToString("0.#", ci)).Append("\" y2=\"").Append(b.Y.ToString("0.#", ci))
                  .Append("\" stroke=\"").Append(color).Append("\" stroke-width=\"").Append(widthPx.ToString("0.#", ci)).Append("\" stroke-opacity=\"0.7\"")
                  .Append(edge.Kind == GraphEdgeKind.Wiki ? " stroke-dasharray=\"4 3\"" : edge.Kind == GraphEdgeKind.Tag ? " stroke-dasharray=\"0.1 3\" stroke-linecap=\"round\"" : "").Append("/>\n");
                if (edge.Kind == GraphEdgeKind.Relation && edge.Label.Length > 0)
                    sb.Append("<text x=\"").Append(((a.X + b.X) / 2).ToString("0.#", ci)).Append("\" y=\"").Append(((a.Y + b.Y) / 2 - 3).ToString("0.#", ci)).Append("\" font-size=\"9\" fill=\"").Append(color).Append("\" text-anchor=\"middle\">").Append(Escape(edge.Label)).Append("</text>\n");
            }
            foreach (var node in _graph.Nodes)
            {
                if (!NodeShown(node.Id)) continue;
                var at = _positions[node.Id];
                var brush = NodeBrush(node) as SolidColorBrush;
                var color = brush == null ? "#5B67D8" : Chrome.Hex(brush.Color);
                var r = NodeView.RadiusOf(node);
                sb.Append("<circle cx=\"").Append(at.X.ToString("0.#", ci)).Append("\" cy=\"").Append(at.Y.ToString("0.#", ci)).Append("\" r=\"").Append(r.ToString("0.#", ci)).Append("\" fill=\"").Append(color).Append("\" stroke=\"").Append(Chrome.Hex(Chrome.PaperBg.Color)).Append("\" stroke-width=\"2\"/>\n");
                sb.Append("<text x=\"").Append(at.X.ToString("0.#", ci)).Append("\" y=\"").Append((at.Y + r + 12).ToString("0.#", ci)).Append("\" font-size=\"11\" fill=\"").Append(Chrome.Hex(Chrome.Ink.Color)).Append("\" text-anchor=\"middle\">").Append(Escape(node.Title)).Append("</text>\n");
            }
            sb.Append("</svg>\n");
            return sb.ToString();
        }

        private static string Escape(string text)
        {
            return (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        // ================================================================ sonde

        public Task LoadingForProbe { get { return _loading ?? Task.CompletedTask; } }
        public RelationGraph GraphForProbe { get { return _graph; } }
        public string DebugForProbe
        {
            get
            {
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                foreach (var pair in _positions) { minX = Math.Min(minX, pair.Value.X); maxX = Math.Max(maxX, pair.Value.X); minY = Math.Min(minY, pair.Value.Y); maxY = Math.Max(maxY, pair.Value.Y); }
                return "zoom=" + _scale.ScaleX.ToString("0.00") + " pan=(" + _pan.X.ToString("0") + "," + _pan.Y.ToString("0") + ") viewport=" + _viewport.Bounds.Width.ToString("0") + "x" + _viewport.Bounds.Height.ToString("0")
                    + " world=" + _world.Bounds.Width.ToString("0") + "x" + _world.Bounds.Height.ToString("0") + " x[" + minX.ToString("0") + ".." + maxX.ToString("0") + "] y[" + minY.ToString("0") + ".." + maxY.ToString("0") + "] pending=" + _fitPending;
            }
        }
        public bool LoaderShownForProbe { get { return _loader.IsVisible; } }
        public int NodeCountForProbe { get { return _graph == null ? 0 : _graph.Nodes.Count; } }
        public int EdgeCountForProbe { get { return _graph == null ? 0 : _graph.Edges.Count; } }
        public int ShownNodeCountForProbe { get { var n = 0; foreach (var pair in _nodes) if (pair.Value.IsVisible) n++; return n; } }
        public int LitNodeCountForProbe { get { var n = 0; foreach (var pair in _nodes) if (pair.Value.IsVisible && pair.Value.Opacity > 0.5) n++; return n; } }
        public int ShownEdgeCountForProbe { get { var n = 0; if (_graph != null) foreach (var edge in _graph.Edges) if (EdgeShown(edge)) n++; return n; } }
        public string FacetForProbe { get { return _facet; } }
        public void ShowFacetForProbe(string name) { ShowFacet(name); }
        public void SelectForProbe(string id) { Select(id); }
        public void SearchForProbe(string text) { _search.Text = text; }
        public void DepthForProbe(int depth) { _depth.SelectedIndex = depth; }
        public void ToggleKindForProbe(GraphEdgeKind kind, bool on) { _kindToggles[kind].IsChecked = on; }
        public void ToggleTextsForProbe(bool on) { foreach (var child in ToolsPanel.Children) { var box = child as CheckBox; if (box != null && Equals(box.Tag, "graph-texts")) box.IsChecked = on; } }
        public bool NodeShownForProbe(string id) { NodeView view; return _nodes.TryGetValue(id, out view) && view.IsVisible; }
        public int FacetButtonCountForProbe { get { return _facets.Count; } }
        public void DragForProbe(string id, double x, double y) { NodeView view; if (_nodes.TryGetValue(id, out view)) Moved(view, x, y, true); }
        public string SelectedForProbe { get { return _selectedId; } }
        public PresenceMatrix MatrixForProbe { get { return _matrix; } }

        // ================================================================ un nœud

        /// <summary>Un nœud de la carte : une pastille colorée à l'icône de
        /// l'élément, un titre dessous ; se tire, se sélectionne, s'ouvre.</summary>
        internal sealed class NodeView : Border
        {
            public readonly GraphNode Node;
            public readonly TextBlock Label;
            /// <summary>Ce qui se pose sous la pastille : le titre nu, ou — sous un skin « Museum » (26/11/2026,
            /// Rémi) — son CARTEL, la plaquette au filet de la couleur du nœud, comme sous une pièce exposée.</summary>
            public readonly Control Caption;
            internal const double CartelWidth = 168;
            public bool CartelForProbe { get { return Caption != Label; } }
            internal double CartelContrastForProbe { get { var holder = Caption as Panel; var plate = holder == null || holder.Children.Count == 0 ? null : holder.Children[0] as Border; var fill = plate == null ? null : plate.Background as SolidColorBrush; return fill == null ? 0 : Chrome.ContrastRatio(Chrome.Ink.Color, Color.FromRgb(fill.Color.R, fill.Color.G, fill.Color.B)); } }
            public readonly bool HasPortrait; // la pastille est l'image de la fiche
            private readonly GraphView _owner;
            private readonly double _radius;
            private Point _pressAt;
            private double _startX, _startY;
            private bool _dragging, _moved;

            public static double RadiusOf(GraphNode node)
            {
                var r = node.IsSheet ? 11 + Math.Min(11, Math.Sqrt(node.Degree) * 2.2) : node.Kind == ItemKind.Book ? 14 : 8 + Math.Min(6, Math.Sqrt(node.Degree) * 1.5);
                return Math.Round(r, 1);
            }

            public NodeView(GraphView owner, GraphNode node, BinderItem item, IBrush fill)
            {
                _owner = owner;
                Node = node;
                _radius = RadiusOf(node);
                Width = Height = _radius * 2;
                CornerRadius = new CornerRadius(_radius);
                Background = fill;
                BorderBrush = Chrome.PaperBg;
                BorderThickness = new Thickness(2);
                Cursor = new Cursor(StandardCursorType.Hand);
                // La pastille (28/10, Rémi) : l'IMAGE de la fiche si elle en a
                // une (rognée au rond), sinon son SYMBOLE (item.Icon, rendu par
                // ItemIcons), sinon l'icône d'office de son genre.
                Bitmap portrait = null;
                try { portrait = owner.PortraitOf(item); } catch (Exception) { portrait = null; }
                if (portrait != null)
                {
                    HasPortrait = true;
                    // Un Image ROGNÉ AU ROND, pas un ImageBrush : Avalonia rend un
                    // pinceau d'image dans une surface intermédiaire à la taille
                    // LOGIQUE de la pastille (44 px) puis l'agrandit avec le zoom
                    // de la carte — flou garanti dès ×2 (vu sur le Serment, 28/10).
                    // L'Image, elle, se dessine avec la transformation entière et
                    // échantillonne la vignette de 320 px.
                    var inner = Math.Max(1, _radius * 2 - 4); // sous la bordure de 2 px
                    var picture = new Image
                    {
                        Source = portrait,
                        Stretch = Stretch.UniformToFill,
                        Width = inner,
                        Height = inner,
                        IsHitTestVisible = false,
                        Clip = new EllipseGeometry(new Rect(0, 0, inner, inner))
                    };
                    RenderOptions.SetBitmapInterpolationMode(picture, BitmapInterpolationMode.HighQuality);
                    Child = picture;
                }
                else
                {
                    // Une fiche sans symbole à elle montre l'icône de sa
                    // CATÉGORIE ou sous-catégorie (31/10, Rémi : « pour se
                    // repérer bien plus vite »), pas l'icône générique des fiches.
                    Control icon = null;
                    try
                    {
                        var categoryIcon = item != null && item.Kind == ItemKind.Sheet && string.IsNullOrEmpty(item.Icon) && owner._project != null
                            ? SheetLibraryView.CategoryIcon(owner._project.FindSheetCategory(node.CategoryId), owner._project) : null;
                        icon = categoryIcon != null ? Icons.Make(categoryIcon, Math.Max(8, _radius * 0.95), Chrome.PaperBg)
                             : item == null ? null : ItemIcons.Render(item, Math.Max(8, _radius * 0.95), Chrome.PaperBg);
                    }
                    catch (Exception) { icon = null; }
                    if (icon != null) { icon.Margin = new Thickness(0); icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center; icon.IsHitTestVisible = false; Child = icon; } // Render pose une marge droite (rangées de la Pile) : retirée, sinon l'icône penche (28/10)
                }
                Label = new TextBlock
                {
                    Text = node.Title.Length == 0 ? "Sans titre" : (node.Title.Length > 28 ? node.Title.Substring(0, 27) + "…" : node.Title),
                    Foreground = Chrome.Ink,
                    FontSize = 11,
                    TextAlignment = TextAlignment.Center,
                    Width = 140,
                    IsHitTestVisible = false
                };
                Caption = Label;
                if (Skin.Museum)
                {
                    Label.Width = double.NaN;
                    Label.MaxWidth = CartelWidth - 16;
                    Label.TextTrimming = TextTrimming.CharacterEllipsis;
                    var titleFont = Skin.TitleFont;
                    if (titleFont != null) Label.FontFamily = titleFont;
                    // Le fond des CARTES, pas celui du papier (26/11, Rémi) : au sombre avec « papier blanc », le papier
                    // reste blanc sous une encre claire — le cartel était illisible.
                    var paper = Chrome.CardBg.Color;
                    var plate = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(0xEC, paper.R, paper.G, paper.B)),
                        BorderBrush = fill,
                        BorderThickness = new Thickness(1, 2, 1, 1),
                        CornerRadius = new CornerRadius(2),
                        Padding = new Thickness(7, 1, 7, 2),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Child = Label
                    };
                    var holder = new Panel { Width = CartelWidth, IsHitTestVisible = false, Tag = "graph-cartel" };
                    holder.Children.Add(plate);
                    Caption = holder;
                }
                ToolTip.SetTip(this, node.Title + " — " + node.Degree + (node.Degree > 1 ? " liens" : " lien") + (node.IsSheet ? ", présente dans " + node.Presence + (node.Presence > 1 ? " écrits" : " écrit") : ""));
                PointerPressed += OnPressed;
                PointerMoved += OnMoved;
                PointerReleased += OnReleased;
            }

            public void Place(double x, double y)
            {
                Canvas.SetLeft(this, x - _radius);
                Canvas.SetTop(this, y - _radius);
                Canvas.SetLeft(Caption, x - (Caption == Label ? 70 : CartelWidth / 2));
                Canvas.SetTop(Caption, y + _radius + (Caption == Label ? 2 : 4));
            }

            public void SetSelected(bool selected)
            {
                BorderBrush = selected ? (IBrush)Chrome.Accent : Chrome.PaperBg;
                BorderThickness = new Thickness(selected ? 3 : 2);
                ZIndex = selected ? 2 : 1;
            }

            private void OnPressed(object sender, PointerPressedEventArgs e)
            {
                var point = e.GetCurrentPoint(this);
                if (point.Properties.IsRightButtonPressed) { e.Handled = true; _owner.ShowMenu(this); return; }
                if (!point.Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                if (e.ClickCount >= 2) { _owner.Open(Node.Id, false); return; }
                _pressAt = e.GetPosition(_owner.Viewport);
                var at = _owner.PositionOf(Node.Id);
                if (at == null) return;
                _startX = at.X; _startY = at.Y;
                _dragging = true; _moved = false;
                e.Pointer.Capture(this);
            }

            private void OnMoved(object sender, PointerEventArgs e)
            {
                if (!_dragging || e.Pointer.Captured != this) return;
                var now = e.GetPosition(_owner.Viewport);
                var dx = (now.X - _pressAt.X) / _owner.Zoom;
                var dy = (now.Y - _pressAt.Y) / _owner.Zoom;
                if (!_moved && Math.Abs(dx) + Math.Abs(dy) < 3) return;
                _moved = true;
                _owner.Moved(this, _startX + dx, _startY + dy, false);
            }

            private void OnReleased(object sender, PointerReleasedEventArgs e)
            {
                if (!_dragging) return;
                _dragging = false;
                if (e.Pointer.Captured == this) e.Pointer.Capture(null);
                e.Handled = true;
                if (_moved)
                {
                    var at = _owner.PositionOf(Node.Id);
                    if (at != null) _owner.Moved(this, at.X, at.Y, true);
                }
                else _owner.Select(Node.Id);
            }
        }

        // ================================================================ les arêtes

        /// <summary>Toutes les arêtes affichées, d'un seul trait de Render —
        /// pas un contrôle par arête. La nature donne la couleur et le tiret,
        /// le poids d'une présence son épaisseur ; les natures des relations
        /// s'écrivent autour du nœud sélectionné, quand on est assez près.</summary>
        internal sealed class EdgeLayer : Control
        {
            private readonly GraphView _owner;
            internal static readonly DashStyle WikiDashes = new DashStyle(new double[] { 4, 3 }, 0);
            internal static readonly DashStyle TagDashes = new DashStyle(new double[] { 0.1, 2.4 }, 0); // des points ronds (bout arrondi), espacés

            public EdgeLayer(GraphView owner)
            {
                _owner = owner;
                IsHitTestVisible = false;
                ZIndex = 0;
            }

            public void Invalidate() { InvalidateVisual(); }

            public override void Render(DrawingContext context)
            {
                var graph = _owner.Graph;
                if (graph == null) return;
                var pens = new Dictionary<string, Pen>();
                var selected = _owner.SelectedId;
                var labels = _owner.Zoom >= 0.8;
                var typeface = Typeface.Default;
                foreach (var edge in graph.Edges)
                {
                    if (!_owner.EdgeShown(edge)) continue;
                    var a = _owner.PositionOf(edge.From);
                    var b = _owner.PositionOf(edge.To);
                    if (a == null || b == null) continue;
                    var lit = _owner.EdgeLit(edge);
                    var thickness = edge.Kind == GraphEdgeKind.Presence ? Math.Min(4, 1 + Math.Log(edge.Weight)) : edge.Kind == GraphEdgeKind.Relation ? 1.8 : 1.0;
                    var key = edge.Kind + "|" + thickness.ToString("0.0") + "|" + lit;
                    Pen pen;
                    if (!pens.TryGetValue(key, out pen))
                    {
                        var brush = EdgeBrush(edge.Kind) as SolidColorBrush;
                        var color = brush == null ? Chrome.Border.Color : brush.Color;
                        var faded = new SolidColorBrush(Color.FromArgb((byte)(lit ? 0xB4 : 0x28), color.R, color.G, color.B));
                        // Un lien [[…]] en tirets, un tag en POINTILLÉ (31/10,
                        // Rémi : « une vraie différence visuelle des Liens »).
                        pen = edge.Kind == GraphEdgeKind.Tag
                            ? new Pen(faded, Math.Max(1.6, thickness), TagDashes, PenLineCap.Round)
                            : new Pen(faded, thickness, edge.Kind == GraphEdgeKind.Wiki ? WikiDashes : null);
                        pens[key] = pen;
                    }
                    context.DrawLine(pen, new Point(a.X, a.Y), new Point(b.X, b.Y));
                    if (labels && lit && selected != null && edge.Kind == GraphEdgeKind.Relation && edge.Label.Length > 0 && (edge.From == selected || edge.To == selected))
                    {
                        var text = new FormattedText(edge.Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 9, Chrome.AccentStrong);
                        context.DrawText(text, new Point((a.X + b.X) / 2 - text.Width / 2, (a.Y + b.Y) / 2 - text.Height - 1));
                    }
                }
            }
        }

        // ================================================================ la matrice

        /// <summary>La MATRICE DES PRÉSENCES : une ligne par fiche qui paraît
        /// (dans l'ordre de première apparition), une colonne par écrit du
        /// récit, une case d'autant plus pleine que la fiche y est souvent ;
        /// à droite de chaque ligne, le silence (« absente depuis N »). Un
        /// seul Render, la souris dit la case sous elle.</summary>
        public sealed class PresenceMatrix : Control
        {
            private const double Cell = 22, RowHead = 170, ColHead = 96, Top = 8, Left = 16;
            private const double TotalWidth = 56; // la colonne « Total » en bout de ligne (29/10, Rémi)
            private readonly GraphView _owner;
            private readonly List<GraphNode> _rows = new List<GraphNode>();
            private readonly List<GraphNode> _cols = new List<GraphNode>();
            private int _hoverRow = -1, _hoverCol = -1;
            private string _hint;      // la bulle maison : le texte…
            private Point _hintAt;     // …et le point sous la souris (les infobulles d'Avalonia visaient à côté, 28/10)

            private double _scrollY;

            /// <summary>Le défilement vertical de la page (2.0.0, Rémi) : l'en-tête des écrits s'y
            /// accroche — il reste en haut de ce qu'on voit, les lignes passent dessous.</summary>
            public double ScrollY
            {
                get { return _scrollY; }
                set
                {
                    var y = Math.Max(0, value);
                    if (Math.Abs(y - _scrollY) < 0.01) return;
                    _scrollY = y;
                    InvalidateVisual();
                }
            }

            /// <summary>Le point est-il sur l'en-tête (là où il est dessiné, défilement compris) ?</summary>
            private bool InHeader(double y) { return y - _scrollY < Top + ColHead; }

            public PresenceMatrix(GraphView owner)
            {
                _owner = owner;
                PointerMoved += delegate(object sender, PointerEventArgs e) { Hover(e.GetPosition(this)); };
                PointerExited += delegate { _hoverRow = _hoverCol = -1; _hint = null; InvalidateVisual(); };
                PointerPressed += delegate(object sender, PointerPressedEventArgs e)
                {
                    var at = e.GetPosition(this);
                    var row = RowAt(at.Y);
                    var col = ColAt(at.X);
                    string id = null;
                    var head = InHeader(at.Y);
                    if (!head && row >= 0 && row < _rows.Count && at.X < Left + RowHead) id = _rows[row].Id;
                    else if (head && col >= 0 && col < _cols.Count) id = _cols[col].Id;
                    else if (!head && row >= 0 && row < _rows.Count && col >= 0 && col < _cols.Count) id = _rows[row].Id;
                    if (id == null) return;
                    if (e.ClickCount >= 2) { _owner.Open(id, false); e.Handled = true; return; }
                    _owner.Select(id);
                    e.Handled = true;
                };
            }

            public int RowCountForProbe { get { return _rows.Count; } }
            public int ColumnCountForProbe { get { return _cols.Count; } }
            public bool HasRowForProbe(string sheetId) { foreach (var row in _rows) if (row.Id == sheetId) return true; return false; }
            public List<string> RowIdsForProbe() { var ids = new List<string>(); foreach (var row in _rows) ids.Add(row.Id); return ids; }
            public List<string> ColumnIdsForProbe() { var ids = new List<string>(); foreach (var col in _cols) ids.Add(col.Id); return ids; }

            /// <summary>Colonnes : les écrits du récit dans l'amplitude choisie ;
            /// lignes : les fiches de la nature choisie qui paraissent dans au
            /// moins une de ces colonnes, par ordre de première apparition.</summary>
            public void Reload()
            {
                _rows.Clear(); _cols.Clear();
                var graph = _owner.Graph;
                if (graph == null) { InvalidateMeasure(); InvalidateVisual(); return; }
                foreach (var text in graph.Writings) if (_owner.TextInScope(text)) _cols.Add(text);
                // La première apparition : la colonne, puis la POSITION dans
                // l'écrit (31/10, Rémi : Keira nommée ligne 2 passe avant Draike).
                var first = new Dictionary<string, int>();
                var firstAt = new Dictionary<string, int>();
                for (var c = 0; c < _cols.Count; c++)
                    foreach (var edge in graph.EdgesOf(_cols[c].Id))
                    {
                        if (edge.Kind != GraphEdgeKind.Presence) continue;
                        var sheet = edge.Other(_cols[c].Id);
                        if (!first.ContainsKey(sheet)) { first[sheet] = c; firstAt[sheet] = edge.First; }
                    }
                foreach (var node in graph.Nodes)
                    if (node.IsSheet && first.ContainsKey(node.Id) && _owner.SheetOfType(node)) _rows.Add(node);
                // Par fréquence (29/10, Rémi) : le total des occurrences dans
                // les colonnes retenues, les plus présentes d'abord ; sinon
                // l'ordre de première apparition.
                var byFrequency = _owner.OrderByFrequency;
                var totals = new Dictionary<string, int>();
                if (byFrequency)
                    foreach (var row in _rows)
                    {
                        var total = 0;
                        foreach (var col in _cols) total += graph.PresenceCount(col.Id, row.Id);
                        totals[row.Id] = total;
                    }
                _rows.Sort(delegate(GraphNode a, GraphNode b)
                {
                    if (byFrequency)
                    {
                        var byTotal = totals[b.Id].CompareTo(totals[a.Id]);
                        if (byTotal != 0) return byTotal;
                    }
                    var byFirst = first[a.Id].CompareTo(first[b.Id]);
                    if (byFirst != 0) return byFirst;
                    var byPosition = firstAt[a.Id].CompareTo(firstAt[b.Id]);
                    return byPosition != 0 ? byPosition : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
                });
                _hoverRow = _hoverCol = -1; _hint = null;
                InvalidateMeasure();
                InvalidateVisual();
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                return new Size(Left + RowHead + _cols.Count * Cell + TotalWidth + 48, Top + ColHead + _rows.Count * Cell + 48);
            }

            private int RowAt(double y) { return (int)Math.Floor((y - Top - ColHead) / Cell); }
            private int ColAt(double x) { return (int)Math.Floor((x - Left - RowHead) / Cell); }

            private void Hover(Point at)
            {
                var row = RowAt(at.Y);
                var col = ColAt(at.X);
                var head = InHeader(at.Y);
                if (row < 0 || row >= _rows.Count || head) row = -1;
                if (col < 0 || col >= _cols.Count || at.X < Left + RowHead) col = -1;
                var graph = _owner.Graph;
                string hint = null;
                if (row >= 0 && col >= 0 && graph != null)
                {
                    var count = graph.PresenceCount(_cols[col].Id, _rows[row].Id);
                    hint = _rows[row].Title + " — " + _cols[col].Title + " : " + (count == 0 ? "absente" : count + (count > 1 ? " occurrences" : " occurrence"));
                }
                else if (row >= 0) hint = _rows[row].Title;
                else if (col >= 0 && head) hint = _cols[col].Title;
                var changed = row != _hoverRow || col != _hoverCol || hint != _hint;
                _hoverRow = row; _hoverCol = col; _hint = hint; _hintAt = at;
                if (changed || hint != null) InvalidateVisual();
            }

            public override void Render(DrawingContext context)
            {
                base.Render(context);
                var graph = _owner.Graph;
                if (graph == null) return;
                var typeface = Typeface.Default;
                if (_rows.Count == 0 || _cols.Count == 0)
                {
                    var empty = new FormattedText(_cols.Count == 0 ? "Aucun écrit dans cette amplitude." : "Aucune fiche de cette nature ne paraît dans ces écrits (les noms cherchés : titre, prénom du titre, Nom, Prénom, Alias).", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 13, Chrome.SoftText);
                    context.DrawText(empty, new Point(Left + 8, Top + 8));
                    return;
                }
                var accent = Chrome.Accent.Color;
                var gridHeight = _rows.Count * Cell;
                // La colonne survolée, de l'en-tête au bas de la grille (28/10, Rémi : « pour gagner en précision »).
                if (_hoverCol >= 0)
                    context.FillRectangle(Chrome.AccentTint, new Rect(Left + RowHead + _hoverCol * Cell, Top, Cell, ColHead + gridHeight));
                if (_hoverRow >= 0)
                    context.FillRectangle(Chrome.AccentTint, new Rect(Left, Top + ColHead + _hoverRow * Cell, RowHead + _cols.Count * Cell + TotalWidth, Cell));
                var totalsX = Left + RowHead + _cols.Count * Cell + 8;
                for (var r = 0; r < _rows.Count; r++)
                {
                    var y = Top + ColHead + r * Cell;
                    var head = new FormattedText(Shorten(_rows[r].Title, 26), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 12, Chrome.Ink);
                    context.DrawText(head, new Point(Left, y + (Cell - head.Height) / 2));
                    var total = 0;
                    for (var c = 0; c < _cols.Count; c++)
                    {
                        var x = Left + RowHead + c * Cell;
                        var count = graph.PresenceCount(_cols[c].Id, _rows[r].Id);
                        total += count;
                        var cell = new Rect(x + 2, y + 2, Cell - 4, Cell - 4);
                        if (count == 0)
                            context.DrawRectangle(null, new Pen(Chrome.Border, 1), cell, 3, 3);
                        else
                        {
                            var alpha = (byte)Math.Min(255, 70 + Math.Min(185, Math.Log(count + 1) * 60));
                            context.DrawRectangle(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), null, cell, 3, 3);
                        }
                    }
                    // Le nombre d'occurrences total, en bout de ligne (29/10, Rémi).
                    var sum = new FormattedText(total.ToString("N0", CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 12, r == _hoverRow ? Chrome.Ink : Chrome.SoftText);
                    context.DrawText(sum, new Point(totalsX, y + (Cell - sum.Height) / 2));
                }
                // L'en-tête, PAR-DESSUS les lignes et accroché au défilement (2.0.0, Rémi) : on sait toujours
                // de quel écrit est la colonne. Un fond plein dès que des lignes passent dessous.
                using (context.PushTransform(Matrix.CreateTranslation(0, _scrollY)))
                {
                    if (_scrollY > 0)
                    {
                        context.FillRectangle(Chrome.WindowBg, new Rect(0, -1, Bounds.Width, Top + ColHead + 1));
                        context.FillRectangle(Chrome.Border, new Rect(0, Top + ColHead - 1, Bounds.Width, 1));
                        if (_hoverCol >= 0) context.FillRectangle(Chrome.AccentTint, new Rect(Left + RowHead + _hoverCol * Cell, Top, Cell, ColHead - 1));
                    }
                    // Les en-têtes de colonnes, inclinés.
                    for (var c = 0; c < _cols.Count; c++)
                    {
                        var x = Left + RowHead + c * Cell + Cell / 2;
                        var text = new FormattedText(Shorten(_cols[c].Title, 22), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, c == _hoverCol ? Chrome.Ink : Chrome.SoftText);
                        var m = Matrix.CreateRotation(-Math.PI / 3) * Matrix.CreateTranslation(x - 4, Top + ColHead - 6);
                        using (context.PushTransform(m))
                            context.DrawText(text, new Point(0, -text.Height / 2));
                    }
                    // L'en-tête de la colonne des totaux, à plat.
                                    var totalHead = new FormattedText("Total", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, Chrome.SoftText);
                    context.DrawText(totalHead, new Point(totalsX, Top + ColHead - totalHead.Height - 4));
                }
                // La bulle, posée près de la souris et retenue dans la zone.
                if (!string.IsNullOrEmpty(_hint))
                {
                    var text = new FormattedText(_hint, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 12, Chrome.Ink);
                    var w = text.Width + 16;
                    var h = text.Height + 10;
                    var x = Math.Min(_hintAt.X + 14, Math.Max(0, Bounds.Width - w - 4));
                    var y = _hintAt.Y + 18;
                    if (y + h > Bounds.Height) y = _hintAt.Y - h - 6;
                    var box = new Rect(x, y, w, h);
                    context.DrawRectangle(Chrome.RaisedBg, new Pen(Chrome.BorderStrong, 1), box, 6, 6);
                    context.DrawText(text, new Point(x + 8, y + 5));
                }
            }

            private static string Shorten(string text, int max)
            {
                if (string.IsNullOrEmpty(text)) return "Sans titre";
                return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
            }
        }
    }
}
