using System;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Correction;
using Marabook.History;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;
using KeyModifiers = Avalonia.Input.KeyModifiers;

namespace Marabook.App
{
    /// <summary>The shell window: Binder (left) | rich editor (center) |
    /// inspector (right), menu bar on top, status bar below.</summary>
    public partial class MainWindow : Window
    {
        public const string AppName = "Marabook";
        public const string AppVersion = Model.AppInfo.Version; // la version vit dans le cœur (P1)

        private Project _project;
        /// <summary>Le .plot passé en argument, ouvert au Loaded (revue 22/09).</summary>
        public string PendingOpen;
        private string _path;
        private bool _dirty;
        private readonly HistoryManager _history = new HistoryManager();

        private BinderView _binder;
        private ColumnDefinition _binderCol, _inspectorCol;
        private GridSplitter _binderSplit, _inspectorSplit;
        private Border _binderStrip; // la Pile repliée : le caret de réouverture (29/09)
        private const double BinderStripWidth = 26;

        private EditorView _editor;
        private SheetView _sheetView;
        private SheetLibraryView _sheetLibrary; // catégorie « Fiches » (b31)
        private CorkboardView _corkboard;
        private BookView _bookView;
        private DictionaryView _dictionaryView; // racine « Dictionnaire » (b33)
        private HomeView _homeView;             // racine « Accueil » (b41)
        private bool _restoringSelection;            // sélection initiale à l'ouverture : pas de récent réécrit (A2)
        private PlanView _planView;             // un plan (b35)
        private Grid _mindMapHost;                   // une carte mentale : l'éditeur du module Mental-o (22/09)
        private IMindMapEditor _mindMapEditor;
        private ContentControl _moduleSection; // l'inspecteur d'une carte mentale dans le Général (26/10 soir)
        private ContentControl _graphSection;  // les outils de la Carte du Gros Graph dans le Général (31/10)
        private BinderItem _mindMapItem;             // la carte chargée dans l'éditeur
        private TextBlock _inspPlanLink;             // « Plan : … » d'un livre/dossier (b35)
        private StackPanel _planSection;             // options d'un plan (b35)
        private TextBox _planColumnWord;
        private TemplateView _templateView;
        private bool _navigating; // garde anti-sélection-fantôme (voir OnBinderSelection)
        private MediaView _mediaView;
        private JournalView _journalView;
        // Les entrées et boutons que le profil (1.1.0) peut cacher.
        private MenuItem _sprintMenu, _namesMenu, _newSheetMenu, _templatesMenu, _insertLinkMenu, _sheetsMenu;
        private Button _homeStartSheet, _homeStartPlan;
        // La FENÊTRE du journal (25/11) : ouverte par-dessus l'application, comme les Préférences ;
        // null tant qu'elle est fermée. (Du 03/10 au 24/11 : une feuille glissée sur le centre.)
        private JournalDialog _journalDialog;
        private Grid _centerHost; // hôte du toast de célébration
        private StackPanel _toastHost;          // succès : toasts en bas à droite de la fenêtre (12/09)
        private BusyIndicator _busy;            // l'anneau d'activité de la ligne des menus (0.50.0)
        private DispatcherTimer _achievementTimer; // vérification coalescée
        private DispatcherTimer _minuteTimer;   // les succès de durée (ouverture, sauvegarde, page blanche)
        private long _lastSavedBytes;           // taille du dernier .plot écrit
        private readonly DateTime _appStart = DateTime.Now;
        private DateTime? _dirtySince;          // premier MarkDirty depuis la dernière sauvegarde manuelle
        private readonly HashSet<string> _deepCleanCandidates = new HashSet<string>(); // écrits vus à > 100 fautes
        private Control _menuBar, _statusBar;
        private Border _calmExit;  // bouton flottant de sortie du mode calme
        private bool _calmMode;
        private TextBlock _placeholder;
        private BinderItem _current;
        private BinderItem _inspected; // la tuile cliquée au tableau (29/09), null = l'élément ouvert
        private BinderItem InspectedItem { get { return _inspected ?? _current; } }

        private Border _inspector;
        private Border _correctionHost; // le panneau de correction (batch 28)
        private Border _searchHost;     // le panneau de recherche du projet (batch 37)
        private SearchPanel _searchPanel;
        private Border _versionsHost;   // le panneau Versions (batch 38)
        private Border _pinnedHost;     // l'épinglé sur le côté (batch 47)
        private PinnedPanel _pinnedPanel;
        private BinderItem _sidePin;    // l'item épinglé (Project.SidePinId résolu), null = rien
        private DispatcherTimer _pinTimer; // le miroir suit la frappe, un peu après elle
        private StackPanel _presenceSection; // « Personnages présents » d'un écrit (b47)
        private StackPanel _presencePanel;
        // Le rail (batch 39) : quatre onglets à bascule, un par panneau de
        // droite, à droite de tout. Connus à la compilation — pas de registre.
        private const double RailWidth = 40;
        private Border _rail;
        private ColumnDefinition _railCol;
        private StackPanel _railStack;
        private RightPanel[] _railOffered; // les onglets bâtis (RightPanels.Offered)
        private readonly Dictionary<RightPanel, Border> _railTabs = new Dictionary<RightPanel, Border>();
        private Border _railBadge;      // pastille du nombre de signalements (Correction)
        private Border _railLock;       // le verrou du rail (hotfix 1.0.3-a), collé au bas de la fenêtre
        private TextBlock _railBadgeText;
        private VersionsPanel _versionsPanel;
        private CompareWindow _compareWindow; // le paper flottant de comparaison (batch 38)
        private TextBlock _inspTitle, _inspKind, _inspStats, _inspDates;
        // L'objectif et la limite d'un écrit, les tags d'une fiche (1.1.0).
        private StackPanel _goalSection, _tagsSection;
        private TextBox _goalBox, _limitBox;
        private ComboBox _tagInput; // éditable : les tags du projet en suggestions (27/10, Rémi)
        private ComboBox _goalUnit, _limitUnit;
        private ColumnDefinition _goalFillCol, _goalRestCol;
        private TextBlock _goalLabel, _limitLabel;
        private WrapPanel _tagChips;
        // Livre (batch 32) : objectif de chapitres au-dessus des statistiques,
        // panneaux Métadonnées / Publication dépliés sous les dates.
        private StackPanel _progressSection;
        private BookProgressBar _bookBar; // la barre (b32), partagée avec l'Accueil (b41)
        private TextBlock _progressLabel;
        private ColumnDefinition _progPresent, _progRest, _progDone, _progUndone;
        private StackPanel _statsSection;
        private Avalonia.Controls.Shapes.Path _statsChevron;
        private StackPanel _statusSection;   // état du texte + couleur de carte
        private ComboBox _statusCombo;
        private Button _colorButton;   // pastille + menu déroulant (b43)
        private Border _colorDot;
        private TextBlock _statusLabel, _colorLabel;
        private TextBlock _synopsisLabel, _notesLabel;
        private TextBox _synopsisBox, _notesBox;
        private StackPanel _linksPanel;
        private TextBlock _linksLabel;
        private StackPanel _homeStartSection; // raccourcis « Commencer » de l'Accueil (b43)
        private bool _loadingInspector;

        private TextBlock _statusRight, _statusPages, _statusBook, _statusGoal, _zoomLabel, _fontAlertText;
        private Border _fontAlert;       // la pastille des polices manquantes (07/10)
        private Border _fontAlertDot;
        private StackPanel _zoomPanel;   // visible dans l'éditeur seulement (07/10)
        private List<string> _missingFonts = new List<string>();
        private Slider _zoomSlider;   // 50–300 %, pas de 10 (batch 34)
        private bool _syncingZoom;
        private TextBlock _statusWarmup; // préchauffage de l'ouverture (b30)
        private DispatcherTimer _statsTimer, _autosaveTimer, _binderRebuildTimer;

        /// <summary>Un seul Rebuild de la Pile, 300 ms après la dernière
        /// demande (marges à la molette, 01/10 ; enregistrement et
        /// navigation, 29/10 : les pastilles d'enchaînement des chapitres
        /// suivent les comptes de pages).</summary>
        private void ScheduleBinderRebuild()
        {
            if (_binder == null || _project == null) return;
            if (_binderRebuildTimer == null)
            {
                _binderRebuildTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _binderRebuildTimer.Tick += delegate { _binderRebuildTimer.Stop(); if (_project != null) _binder.Rebuild(); };
            }
            _binderRebuildTimer.Stop();
            _binderRebuildTimer.Start();
        }

        /// <summary>Sonde (lot S, 30/12/2026) : la reconstruction de la Pile en attente se fait tout de suite.
        /// Sans cela, un clic de la sonde sur une ligne de la Pile peut tomber sur une ligne que la minuterie
        /// remplace l'instant d'après. Vrai si une reconstruction attendait.</summary>
        internal bool FlushBinderRebuildForProbe()
        {
            if (_binderRebuildTimer == null || !_binderRebuildTimer.IsEnabled) return false;
            _binderRebuildTimer.Stop();
            if (_project != null && _binder != null) _binder.Rebuild();
            return true;
        }

        private MenuItem _editMenu;
        private MenuItem _undoMenu, _redoMenu, _darkMenu, _binderMenu, _inspectorMenu, _recentMenu, _rulersMenu;
        // La feuille de styles telle qu'elle était AVANT le changement en
        // cours (28/09) : les panneaux de styles éditent la feuille en place
        // et ne préviennent qu'après — ce clone est le point d'annulation.
        private StyleSheet _stylesBefore;
        private bool _restoringStyles;
        private MenuItem _searchMenu, _versionsMenu; // cases à cocher du panneau actif (b39)

        // Bandeau « lecture seule » : projet écrit par un format plus récent
        // que celui que cette version sait réécrire sans perte (A2, batch 24).
        private Border _readOnlyBanner;

        // Session goal: words written since the goal was set, project-wide.
        // The same cache feeds the writing journal: each recount of the OPEN
        // document yields a net delta, credited to today — imports, purges and
        // moves never touch the journal (see UpdateStats).
        private readonly Dictionary<string, int> _wordCache = new Dictionary<string, int>();
        private int _sessionGoal, _sessionBaseWords; // l'objectif du sprint en cours (b48 : le sprint a remplacé l'objectif de session)
        // Le SPRINT (b48) : lancé pour une durée (0 = libre) et un objectif de
        // mots, suivi par une pastille discrète en haut de la zone centrale.
        private DateTime _sprintStart;
        private int _sprintMinutes;
        private bool _sprintActive, _sprintFinished;
        private DispatcherTimer _sprintTimer;
        private Border _sprintPill;
        private TextBlock _sprintText;
        private TextBlock _paceLabel;               // le rythme du livre (Général, b48)

        public MainWindow()
        {
            Title = AppName;
            Width = 1200;
            Height = 760;
            MinWidth = 800;
            MinHeight = 500;
            WindowState = WindowState.Maximized; // plein écran au lancement
            Skin.BackdropOn(this); // Chrome.WindowBg, ou le fond du skin (21/11)
            Foreground = Chrome.Ink;

            var root = new DockPanel();
            _menuBar = BuildMenuBar();
            _statusBar = BuildStatusBar();
            root.Children.Add(_menuBar);
            root.Children.Add(BuildReadOnlyBanner());
            root.Children.Add(_statusBar);
            root.Children.Add(BuildContent());
            // Le profil d'utilisation (1.1.0) : appliqué maintenant, et à chaque changement (Préférences › Profil).
            Profiles.Changed += ApplyProfile;
            ApplyProfile();
            // Les toasts de succès (12/09) : par-dessus tout, en bas à droite.
            // L'hôte reste cliquable (18/09 : les toasts à boutons du secours
            // y vivent aussi) ; un toast de succès se déclare inerte lui-même.
            _toastHost = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 24, 44)
            };
            var shell = new Grid();
            _shellGrid = shell; // la palette « Ouvrir par le nom » y pose son voile (29/10)
            // La texture de vitrail d'« Ascension » (25/11) : ancrée à la fenêtre, au-dessus du fond peint, sous tout le reste.
            _vitrail = new Border { IsHitTestVisible = false, Tag = "vitrail", [!Border.BackgroundProperty] = Skin.VitrailBinding };
            shell.Children.Add(_vitrail);
            // Le kintsugi d'« Assermenté » (26/11) : ses fêlures d'or aux angles de la zone centrale, sur le fond, sous les vues.
            _kintsugi = new KintsugiLayer(KintsugiLayer.Zone.Corners);
            shell.Children.Add(_kintsugi);
            shell.Children.Add(root);
            shell.Children.Add(_toastHost);
            // Le voile de l'accueil (13/09) : à l'ouverture SANS projet, la
            // fenêtre reste vide — blanc cassé, pas d'interface — sous la
            // fenêtre d'accueil ; l'interface est aussi désactivée dessous.
            _shellRoot = root;
            _welcomeVeil = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xF9, 0xF6)),
                IsVisible = false
            };
            shell.Children.Add(_welcomeVeil);
            if (_shellGrid != null) _shellGrid.Children.Add(ScreenReader.Region()); // la zone d'annonces du lecteur d'écran (22/11)
            Content = shell;
            // SmoothScroll (WPF) retiré : le ScrollViewer d'Avalonia défile déjà en douceur.
            // Les travaux de fond qui font tourner l'anneau (0.50.0) : le
            // correcteur (Grammalecte qui s'initialise ou analyse, synonymes,
            // suggestions d'orthographe) et le préchauffage des textes après
            // l'ouverture. Les travaux du fil d'interface (chargements,
            // sauvegarde) passent par _busy.Run.
            _busy.Watch(delegate { return _editor != null && _editor.IsProofingBusy; });
            _busy.Watch(delegate { return _statusWarmup != null && _statusWarmup.IsVisible; });
            Loaded += delegate
            {
                // Le .plot reçu en argument s'ouvre ICI, la fenêtre affichée :
                // ses dialogues (réserves, secours) veulent un propriétaire
                // visible — avant Run, ils faisaient tomber l'application
                // (revue 22/09).
                if (PendingOpen != null)
                {
                    var pending = PendingOpen;
                    PendingOpen = null;
                    OpenFile(pending);
                    if (_path != null && _welcome == null) HideVeil(); // le voile posé d'avance (1.1.0) n'a plus lieu d'être
                }
                // Lancée sans .plot (ni argument, ni fichier ouvert) : l'accueil, et rien d'autre.
                // …sauf si le système a remis un .beta d'entrée (macOS, 03/12) : la relecture seule.
                if (_path == null && !(_launch.Demo || _launch.Probe) && !OpenPendingReviewAlone()) ShowWelcome();
                if (AppSettings.LoadNotice.Length > 0)
                {
                    var notice = AppSettings.LoadNotice;
                    AppSettings.LoadNotice = "";
                    Ui.Post(DispatcherPriority.Background, new Action(delegate
                    {
                        MessageDialog.Show(this, notice, AppName, MessageButtons.OK, MessageIcon.Warning);
                    }));
                }
                OfferRecoveries(); // un arrêt brutal la dernière fois ? (18/09)
                AppSettings.NoteUsage(DateTime.Now);
                ScheduleAchievementCheck();
                _minuteTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
                _minuteTimer.Tick += delegate { ScheduleAchievementCheck(); };
                _minuteTimer.Start();
            };
            // Un module (DLC) installé ou retiré pendant la session (22/09) :
            // la fiche ouverte gagne ou perd son bouton et son onglet, la
            // bibliothèque ses puces, les succès se recomptent.
            Modules.Changed += delegate
            {
                if (_current != null && _current.Kind == ItemKind.Sheet && _sheetView.IsVisible)
                    _sheetView.LoadItem(_current, _project.TemplateOf(_current));
                if (_project != null) _sheetLibrary.Refresh();
                if (_journalView.IsVisible) _journalView.RefreshAchievements();
                // Une carte mentale ouverte suit l'arrivée ou le départ du module (22/09).
                if (_current != null && _current.Kind == ItemKind.MindMap) { CommitMindMap(); _mindMapEditor = null; ShowMindMap(_current); }
                RefreshOpenCorkboards();
                if (_project != null) _binder.Rebuild(); // la racine « Cartes mentales » paraît ou se retire (26/10)
                ScheduleAchievementCheck();
            };
            CodeModuleHost.Instance.Attach(this); // les modules à code voient la fenêtre (dialogues, 26/10)
            _editor.CalmRequested += ToggleCalmMode;
            // Les menus se grisent selon la vue affichée (13/09).
            Ui.OnVisibilityChanged(_editor, delegate { RefreshMenuAvailability(); });
            Ui.OnVisibilityChanged(_sheetView, delegate { RefreshMenuAvailability(); });
            _binder.SelectionChanged += delegate { Ui.Post(DispatcherPriority.Background, new Action(RefreshMenuAvailability)); };
            // F1 / F2 d'une fiche à l'écran (29/10, Rémi) : le clavier reste
            // souvent dans la Pile après le clic qui a ouvert la fiche — la
            // frappe ne traversait jamais la vue de la fiche (F1 muet, F2
            // happé par « Renommer »). En tunnel depuis la fenêtre, avant
            // tout raccourci.
            AddHandler(KeyDownEvent, new EventHandler<KeyEventArgs>(delegate(object sender, KeyEventArgs e)
            {
                if ((e.Key == Key.F4 || e.Key == Key.F2) && _sheetView != null && _sheetView.IsVisible) _sheetView.HandleFunctionKey(e);
            }), RoutingStrategies.Tunnel);
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                // Échap quitte le mode calme — en bulle, pour laisser la barre
                // de recherche de l'éditeur consommer son propre Échap.
                if (_calmMode && e.Key == Key.Escape) { SetCalmMode(false); e.Handled = true; }
            };
            ApplyZoom(AppSettings.Zoom);
            _editor.SetFormattingMarks(AppSettings.ShowFormattingMarks);
            _sheetView.SetFormattingMarks(AppSettings.ShowFormattingMarks);

            _history.Changed += OnHistoryChanged;
            _history.Applied += OnHistoryApplied;

            _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _statsTimer.Tick += delegate
            {
                _statsTimer.Stop();
                UpdateStats();
            };
            _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            _autosaveTimer.Tick += delegate { Autosave(); };
            _autosaveTimer.Start();
            StartRecoveryTimer(); // le secours, toutes les 30 s s'il y a du neuf (18/09)

            // Boutons latéraux de la souris = panneau précédent/suivant
            // (batch 28). Pas de repli clavier : le rebind arrive bientôt.
            AddHandler(InputElement.PointerPressedEvent, delegate(object sender, PointerPressedEventArgs e)
            {
                if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed)
                {
                    // La vue Calendrier d'une frise défait d'abord ses propres pas (mois ↔ année, 16/11).
                    if (!(_timelineView != null && _timelineView.IsVisible && _timelineView.TryStepBack())) NavigateHistory(true);
                    e.Handled = true;
                }
                else if (e.GetCurrentPoint(this).Properties.IsXButton2Pressed)
                { NavigateHistory(false); e.Handled = true; }
            }, RoutingStrategies.Tunnel);

            Closing += OnClosingWindow;
            ScreenSteps.Recorder = RecordScreenStep;

            LoadProject(Project.CreateNew(), null);
        }

        // ============================================================= layout

        private Control BuildReadOnlyBanner()
        {
            _readOnlyBanner = new Border
            {
                Background = Chrome.Warn, // couleur de sens « warn » (batch 40)
                Padding = new Thickness(12, 6, 12, 6),
                IsVisible = false,
                Child = new TextBlock
                {
                    Foreground = Brushes.White,
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    Text = "Ce projet a été enregistré avec une version plus récente de Marabook. "
                         + "Il est ouvert en lecture seule pour ne rien détruire : "
                         + "l'enregistrement et la sauvegarde automatique sont désactivés."
                }
            };
            DockPanel.SetDock(_readOnlyBanner, Dock.Top);
            return _readOnlyBanner;
        }

        private Control BuildMenuBar()
        {
            // Un filet sous les menus (24/11, Rémi) : il les sépare du haut de l'application (recherche, onglets).
            var bar = new Border { [!Border.BackgroundProperty] = Skin.BarBinding, BorderBrush = Chrome.TabGround, BorderThickness = new Thickness(0, 0, 0, 1), Tag = "menu-bar" };
            DockPanel.SetDock(bar, Dock.Top);
            var menu = new Menu { Background = Brushes.Transparent };

            // --- Fichier ---
            var file = new MenuItem { Header = "_Fichier" };
            file.Items.Add(Entry("new", "Nouveau projet", DoNew));
            file.Items.Add(Entry("open", "Ouvrir…", DoOpen));
            file.Items.Add(Entry(null, "Ouvrir une relecture (.beta)…", OpenReviewFile)); // le mode relecture (02/12)
            _recentMenu = new MenuItem { Header = "Projets récents" };
            file.Items.Add(_recentMenu);
            file.Items.Add(new Separator());
            file.Items.Add(Entry("save", "Enregistrer", DoSave));
            file.Items.Add(Entry("save-as", "Enregistrer sous…", DoSaveAs));
            file.Items.Add(Entry(null, "Ouvrir le dossier des sauvegardes", OpenBackupFolder, delegate { return HasProjectPath; })); // les copies horodatées (1.1.0, 30/10)
            file.Items.Add(new Separator());
            file.Items.Add(Entry("preferences", "Préférences…", OpenPreferences));
            file.Items.Add(Entry(null, "Images du projet…", delegate { OpenImageLibrary(false); }, delegate { return _project != null; })); // la médiathèque et le contrôle (lot E, 07/12)
            file.Items.Add(new Separator());
            // « Aperçu des pages » a quitté le menu (22/09) : il vit dans le
            // ruban (onglet Composition) ; son raccourci reste à la fenêtre.
            AddGesture("print-preview", delegate { if (TextOrSheetActive()) ShowPrintPreview(); });
            file.Items.Add(Entry("print", "Imprimer…", PrintCurrent, TextOrSheetActive));
            file.Items.Add(new Separator());
            var importMenu = new MenuItem { Header = "Importer" };
            importMenu.Items.Add(Entry("import-docs", "Des documents…", ImportDocuments));
            importMenu.Items.Add(Entry("import-scrivener", "Un projet Scrivener…", ImportScrivener));
            importMenu.Items.Add(Entry(null, "Importer depuis un .plot…", ImportFromPlotDialog, delegate { return _project != null; })); // 04/12 : d'un autre projet vers celui-ci
            importMenu.Items.Add(new Separator());
            importMenu.Items.Add(Entry(null, "Les commentaires d'un document relu (.docx)…", ImportReviewedComments, TextActive)); // b49
            importMenu.Items.Add(Entry(null, "Des relectures rendues (.beta)…", async delegate { await ImportReviews(); }, delegate { return _project != null; })); // 02/12
            file.Items.Add(importMenu);
            var exportMenu = new MenuItem { Header = "Exporter" };
            // La refonte de l'export (18/11, Rémi) : le gestionnaire en tête, puis
            // les catégories, séparées d'un filet — « Compiler les écrits » a
            // disparu (le gestionnaire le fait, et bien plus).
            exportMenu.Items.Add(Entry("export-manager", "Gestionnaire d'export…", OpenExportManager, delegate { return _project != null; }));
            exportMenu.Items.Add(new Separator());
            exportMenu.Items.Add(Entry("export-quick-docx", "Export rapide DOCX", QuickExportDocx, TextOrSheetActive));
            exportMenu.Items.Add(Entry("export-item", "L'écrit sélectionné…", ExportCurrentItem, TextOrSheetActive));
            exportMenu.Items.Add(new Separator());
            exportMenu.Items.Add(Entry("export-pdf", "Export rapide PDF", QuickExportPdf, TextOrSheetActive));
            exportMenu.Items.Add(Entry("export-epub", "Export rapide EPUB", QuickExportEpub, TextOrBookActive)); // 22/09
            exportMenu.Items.Add(new Separator());
            exportMenu.Items.Add(Entry(null, "Encyclopédie des fiches…", ExportEncyclopediaAll, delegate { return _project != null; })); // l'Encyclopédie HTML (31/10)
            exportMenu.Items.Add(new Separator());
            exportMenu.Items.Add(Entry(null, "Envoyer en relecture (.beta)…", SendCurrentToReview, delegate { return _project != null; })); // 02/12
            file.Items.Add(exportMenu);
            file.Items.Add(new Separator());
            file.Items.Add(Entry(null, "Quitter", Close));
            menu.Items.Add(file);

            // --- Édition ---
            var edit = new MenuItem { Header = "É_dition" };
            _undoMenu = Entry("undo", "Annuler", DoUndo);
            _redoMenu = Entry("redo", "Rétablir", DoRedo);
            edit.Items.Add(_undoMenu);
            edit.Items.Add(_redoMenu);
            _editMenu = edit;
            // « Annuler » et « Rétablir » se recalculent à l'ouverture du menu : l'éditeur et la fiche ont
            // leur propre pile d'annulation, qui ne prévient pas la fenêtre à chaque frappe (24/12).
            edit.SubmenuOpened += delegate(object sender, RoutedEventArgs e) { if (ReferenceEquals(e.Source, edit)) RefreshHistoryMenu(); };
            edit.Items.Add(new Separator());
            edit.Items.Add(Entry("find", "Rechercher dans l'écrit…", ShowSearchInActive, TextOrSheetActive));
            _searchMenu = Entry("project-search", "Rechercher dans le projet…", OpenSearchPanel);
            _searchMenu.ToggleType = MenuItemToggleType.CheckBox;
            edit.Items.Add(_searchMenu);
            edit.Items.Add(Entry("quick-open", "Ouvrir par le nom…", ShowQuickOpen)); // la palette Ctrl+, (29/10)
            // Occurrence suivante / précédente ont quitté le menu (22/09) :
            // F3 / Maj+F3 restent des gestes de la fenêtre, au service du
            // panneau de recherche.
            AddGesture("search-next", delegate
            {
                if (AppSettings.RightPanel != RightPanel.Search) { OpenSearchPanel(); return; }
                _searchPanel.Next();
            });
            AddGesture("search-previous", delegate
            {
                if (AppSettings.RightPanel != RightPanel.Search) { OpenSearchPanel(); return; }
                _searchPanel.Previous();
            });
            _versionsMenu = Entry("versions-panel", "Versions de l'écrit…", OpenVersionsPanel, TextActive);
            _conjugatorMenu = Entry("conjugator", "Conjugueur…", delegate { OpenConjugator(null); }); // 20/11
            _versionsMenu.ToggleType = MenuItemToggleType.CheckBox;
            edit.Items.Add(_versionsMenu);
            edit.Items.Add(_conjugatorMenu);
            _readAloudMenu = Entry("read-aloud", "Lire à voix haute", ToggleReadAloud, TextActive); // 21/11
            ToolTip.SetTip(_readAloudMenu, "La voix de votre système lit la sélection — ou, sans sélection, la suite de l'écrit depuis le curseur. Relancer la commande l'arrête.");
            edit.Items.Add(_readAloudMenu);
            ReadAloud.Changed += delegate { Ui.Post(DispatcherPriority.Background, new Action(UpdateReadAloudMenu)); };
            _sprintMenu = Entry("session-goal", "Lancer un sprint…", StartSprint);
            edit.Items.Add(_sprintMenu);
            edit.Items.Add(new Separator()); // un filet avant Fiches (1/11, Rémi)
            // Édition › Fiches (1.1.0, l'éditeur de relations) : le diagramme
            // relationnel en tête, puis ce qui touche aux fiches.
            _sheetsMenu = new MenuItem { Header = "Fiches" };
            _sheetsMenu.Items.Add(Entry(null, "Diagramme relationnel…", OpenRelationsEditor));
            _graphMenu = Entry(null, "Graphe relationnel", ShowGraph); // la carte des liens du projet (1.1.0, 28/10)
            _graphMenu.IsVisible = Profiles.Enabled(Profiles.Graph);
            _sheetsMenu.Items.Add(_graphMenu);
            _sheetsMenu.Items.Add(new Separator());
            _newSheetMenu = Entry("new-sheet", "Nouvelle fiche", delegate { _binder.NewSheet(null); });
            _sheetsMenu.Items.Add(_newSheetMenu);
            _templatesMenu = Entry("templates", "Modèles de fiches…", OpenTemplatesDialog);
            _sheetsMenu.Items.Add(_templatesMenu);
            _namesMenu = Entry(null, "Indexeur de noms propres…",
                delegate { ExtractCharacters(_current); }, TextActive); // b49, renommé le 22/09
            _sheetsMenu.Items.Add(_namesMenu);
            edit.Items.Add(_sheetsMenu);
            edit.Items.Add(new Separator());
            edit.Items.Add(Entry("new-text", "Nouvel écrit", delegate { _binder.NewText(null); }));
            edit.Items.Add(Entry("new-folder", "Nouveau dossier", delegate { _binder.NewFolder(null); }));
            edit.Items.Add(Entry("new-book", "Nouveau livre", delegate { _binder.NewBook(null); }));
            edit.Items.Add(Entry("import-media", "Importer dans Recherche…", delegate { _binder.ImportMediaDialog(null); }));
            edit.Items.Add(new Separator()); // un filet avant Renommer (1/11, Rémi)
            edit.Items.Add(Entry("rename", "Renommer…", delegate { _binder.Rename(null); }, ItemSelected));
            edit.Items.Add(Entry("delete", "Envoyer à la corbeille", delegate { _binder.Delete(null); }, ItemSelected)); // suppression douce (29/09)
            edit.Items.Add(new Separator());
            edit.Items.Add(Entry("empty-trash", "Vider la corbeille", delegate { _binder.EmptyTrash(); }));
            menu.Items.Add(edit);

            // --- Format ---
            // Rangement du 1/11 (Rémi) : Format ne garde que « Lien vers une fiche » et « Gérer les styles » ;
            // note, image, ligne et séparateur vivent dans le ruban, leurs raccourcis restent à la fenêtre.
            var format = new MenuItem { Header = "F_ormat" };
            _insertLinkMenu = Entry("insert-link", "Lien vers une fiche…", InsertLinkInActive, TextOrSheetActive);
            format.Items.Add(_insertLinkMenu);
            format.Items.Add(Entry("insert-time-link", "Lien vers la temporalité…", InsertTimeLinkInActive, TextOrSheetActive)); // 1.2.0
            format.Items.Add(Entry("styles", "Gérer les styles…", OpenStylesDialog));
            menu.Items.Add(format);
            AddGesture("insert-footnote", delegate { if (TextOrSheetActive()) InsertFootnoteInActive(); });
            // « Annoter la sélection » (02/12, Rémi) : sans raccourci d'office, et seulement dans un écrit ouvert
            // dans l'éditeur — le seul texte qui reçoit des annotations (ni fiche, ni note, ni moitié scindée).
            AddGesture("add-annotation", delegate { if (TextActive() && !_calmMode && !(SplitOpen && _split.HasKeyboard)) _editor.CreateAnnotation(); });
            AddGesture("insert-image", delegate { if (TextOrSheetActive()) InsertImageInActive(); });
            AddGesture("insert-rule", delegate { if (TextOrSheetActive()) RouteToActiveEditor("rule"); });
            AddGesture("insert-separator", delegate { if (TextOrSheetActive()) RouteToActiveEditor("separator"); });

            // « Mise en page » lives as a ribbon tab in the editor now; only
            // its shortcut survives at the window level.
            AddGesture("page-break", delegate { if (TextActive()) InsertPageBreakInActive(); });

            // --- Affichage ---
            var view = new MenuItem { Header = "_Affichage" };
            _binderMenu = Entry("toggle-binder", "Pile", ToggleBinder);
            _binderMenu.ToggleType = MenuItemToggleType.CheckBox;
            _inspectorMenu = Entry("toggle-inspector", "Général", ToggleInspector);
            _inspectorMenu.ToggleType = MenuItemToggleType.CheckBox;
            _darkMenu = Entry("dark-theme", "Thème sombre", ToggleDarkTheme);
            _darkMenu.ToggleType = MenuItemToggleType.CheckBox;
            _darkMenu.IsChecked = AppSettings.DarkTheme;
            _rulersMenu = Entry("toggle-rulers", "Règles", ToggleRulers, TextOrSheetActive);
            _rulersMenu.ToggleType = MenuItemToggleType.CheckBox;
            _rulersMenu.IsChecked = AppSettings.ShowRulers;
            view.Items.Add(_binderMenu);
            view.Items.Add(_inspectorMenu);
            view.Items.Add(_rulersMenu);
            _splitMenu = Entry("split-view", "Vue scindée…", ToggleSplit, delegate { return _project != null; }); // 21/11
            ToolTip.SetTip(_splitMenu, "Coupe la zone centrale en deux : un écrit ou une fiche s'ouvre à droite, éditable, à côté de l'élément ouvert. La croix au bas du volet le referme.");
            view.Items.Add(_splitMenu);
            view.Items.Add(new Separator());
            // Les onglets (1.1.0) : grisés quand le réglage les éteint.
            view.Items.Add(Entry("new-tab", "Nouvel onglet", OpenNewTab, TabsOn));
            view.Items.Add(Entry("close-tab", "Fermer l'onglet", CloseActiveTab, TabsOn));
            view.Items.Add(Entry("next-tab", "Onglet suivant", NextTab, TabsOn));
            view.Items.Add(Entry("previous-tab", "Onglet précédent", PreviousTab, TabsOn));
            view.Items.Add(new Separator());
            view.Items.Add(_darkMenu);
            menu.Items.Add(view);

            // --- Aide ---
            var help = new MenuItem { Header = "Aid_e" };
            _updatesMenu = Entry(null, "Vérifier les mises à jour…", CheckUpdates); // porte un ● quand une mise à jour est prête (01/10)
            help.Items.Add(Entry("help", "Aide de cette page", OpenPageHelp, delegate { return _project != null; })); // F1 (21/12, Rémi)
            help.Items.Add(Entry(null, "Centre d'aide", ShowHelpCenter, delegate { return _project != null; }));
            help.Items.Add(Entry(null, "Tutoriel général…", delegate { StartTutorial(); }));
            help.Items.Add(new Separator());
            help.Items.Add(_updatesMenu);
            help.Items.Add(Entry(null, "Nouveautés…", ShowCurrentNotes)); // les patch notes de la version installée (07/10)
            help.Items.Add(Entry(null, "Rapports de plantage…", ShowCrashReports));
            help.Items.Add(Entry(null, "Analyseur de .plot…", ShowPlotAnalyzer)); // ce que pèse chaque section du fichier (16/11, Rémi)
            help.Items.Add(Entry(null, "Ouvrir le dossier d'installation", OpenInstallFolder));
            help.Items.Add(Entry(null, "Catalogue de DLC…", delegate { _preferencesTab = "DLC"; OpenPreferences(); })); // les modules disponibles, installés ou non (1/11, Rémi)
            help.Items.Add(new Separator());
            help.Items.Add(Entry(null, "Réinitialiser les succès…", ResetAchievements));
            help.Items.Add(new Separator());
            help.Items.Add(Entry(null, "À propos de Marabook…", ShowAbout));
            menu.Items.Add(help);

            // L'anneau d'activité (0.50.0) tient le bout droit de la ligne des
            // menus. Un seul exemplaire pour la vie de la fenêtre : la barre
            // est rebâtie après une personnalisation des raccourcis, l'anneau
            // change juste de parent.
            if (_busy == null) _busy = new BusyIndicator();
            var previousParent = _busy.Parent as Panel;
            if (previousParent != null) previousParent.Children.Remove(_busy);
            _busy.Margin = new Thickness(8, 0, 12, 0);
            DockPanel.SetDock(_busy, Dock.Right);
            var row = new DockPanel();
            row.Children.Add(_busy);
            row.Children.Add(menu);
            bar.Child = row;
            return bar;
        }

        /// <summary>Les polices à chaud (0.50.0) : Windows diffuse WM_FONTCHANGE
        /// quand une police est installée ou retirée — le catalogue se
        /// recharge et les sélecteurs suivent, sans relancer Marabook.</summary>
        
        private const int WmFontChange = 0x001D;

        private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WmFontChange) FontCatalog.RequestRefresh();
            return IntPtr.Zero;
        }

        /// <summary>Reconstruit la barre de menus ET les KeyBindings de la
        /// fenêtre après une personnalisation des raccourcis (Préférences →
        /// Raccourcis, b43) — Entry/AddGesture posent tout à la construction,
        /// on repart donc de zéro.</summary>
        private void RefreshShortcuts()
        {
            // Content est la grille « shell » depuis les toasts (12/09) : la
            // barre vit dans _shellRoot — avec « Content as DockPanel » on
            // sortait ici sans rien rebâtir (0.50.0).
            var root = _shellRoot as DockPanel;
            if (root == null || _menuBar == null) return;
            KeyBindings.Clear();
            var index = root.Children.IndexOf(_menuBar);
            root.Children.RemoveAt(index);
            _menuBar = BuildMenuBar();
            root.Children.Insert(index, _menuBar);
            UpdateRecentMenu();
            ApplyPanelVisibility();  // recoche Affichage (les MenuItem sont neufs)
            _railOffered = null;     // infobulles du rail : geste affiché à refaire
            UpdateRail();
        }

        /// <summary>Registers a window-wide key binding for an action that has
        /// no menu entry (ribbon-only commands).</summary>
        private void AddGesture(string actionId, Action handler)
        {
            Key key;
            KeyModifiers modifiers;
            if (TryGesture(AppSettings.Gesture(actionId), out key, out modifiers))
                KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, modifiers), Command = new DelegateCommand(handler) });
        }

        /// <summary>Un geste des réglages (« Ctrl+Maj+G ») vers la touche et les
        /// modificateurs WPF ; false si le nom de touche n'en est pas une.</summary>
        private static bool TryGesture(string gesture, out Key key, out KeyModifiers modifiers)
        {
            key = Key.None;
            modifiers = KeyModifiers.None;
            string name;
            Settings.KeyModifiers coreModifiers;
            if (!AppSettings.ParseGesture(gesture, out name, out coreModifiers)) return false;
            if (!Geo.TryKey(name, out key)) return false;
            modifiers = Geo.ToAvalonia(coreModifiers);
            return true;
        }

        /// <summary>Builds a menu entry wired to an action id: display shortcut
        /// from settings, click handler, and a window-wide key binding.</summary>
        private MenuItem Entry(string actionId, string header, Action handler)
        {
            return Entry(actionId, header, handler, null);
        }

        /// <summary>Une entrée de menu avec sa CONDITION (13/09) : grisée
        /// quand elle n'a pas de sens là où l'on est (une note de bas de page
        /// sur l'écran d'un livre) ; son raccourci se tait de même.</summary>
        private MenuItem Entry(string actionId, string header, Action handler, Func<bool> when)
        {
            var item = new MenuItem { Header = header };
            var guarded = when == null ? handler : delegate { if (when()) handler(); };
            item.Click += delegate { guarded(); };
            if (actionId != null)
            {
                var gesture = AppSettings.Gesture(actionId);
                Key key;
                KeyModifiers modifiers;
                if (TryGesture(gesture, out key, out modifiers))
                {
                    item.InputGesture = new KeyGesture(key, modifiers);
                    // Suppr (30/09) : PAS de raccourci de fenêtre — il partait
                    // avant l'éditeur et envoyait l'écrit ouvert à la corbeille
                    // au lieu d'effacer après le caret. La Pile et le tableau
                    // traitent la touche eux-mêmes, quand ils ont le clavier.
                    if (actionId != "delete")
                        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, modifiers), Command = new DelegateCommand(guarded) });
                }
            }
            if (when != null) _menuRules.Add(new KeyValuePair<MenuItem, Func<bool>>(item, when));
            return item;
        }

        // Les entrées conditionnelles et leur règle ; réévaluées à chaque
        // changement de vue (l'éditeur ou la fiche qui apparaît/disparaît).
        private readonly List<KeyValuePair<MenuItem, Func<bool>>> _menuRules
            = new List<KeyValuePair<MenuItem, Func<bool>>>();

        /// <summary>Un écrit ou une fiche est ouvert dans sa vue.</summary>
        private bool TextOrSheetActive()
        {
            return _editor.IsVisible || _sheetView.IsVisible;
        }

        private bool TextActive()
        {
            return _editor.IsVisible;
        }

        private bool ItemSelected()
        {
            return _current != null && !_current.IsCategory;
        }

        private void RefreshMenuAvailability()
        {
            foreach (var rule in _menuRules)
            {
                bool enabled;
                try { enabled = rule.Value(); }
                catch { enabled = true; }
                rule.Key.IsEnabled = enabled;
            }
        }

        private Control BuildContent()
        {
            var grid = new Grid();
            _binderCol = new ColumnDefinition { Width = new GridLength(AppSettings.BinderWidth), MinWidth = 0 };
            var binderSplitCol = new ColumnDefinition { Width = GridLength.Auto };
            var centerCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 };
            var inspectorSplitCol = new ColumnDefinition { Width = GridLength.Auto };
            _inspectorCol = new ColumnDefinition { Width = new GridLength(AppSettings.InspectorWidth), MinWidth = 0 };
            // Le rail (batch 39) : à droite de tout, séparateur compris —
            // redimensionner le panneau ne le déplace pas.
            _railCol = new ColumnDefinition { Width = new GridLength(RailWidth) };
            grid.ColumnDefinitions.Add(_binderCol);
            grid.ColumnDefinitions.Add(binderSplitCol);
            grid.ColumnDefinitions.Add(centerCol);
            grid.ColumnDefinitions.Add(inspectorSplitCol);
            grid.ColumnDefinitions.Add(_inspectorCol);
            grid.ColumnDefinitions.Add(_railCol);

            _binder = new BinderView();
            _binder.DictionaryEntryRequested += delegate
            {
                // Depuis la Pile : on ouvre l'écran, puis le dialogue.
                var root = _project.Category(Project.KeyDictionary);
                if (root != null) _binder.SelectItem(root.Id);
                _dictionaryView.NewEntry(true);
            };
            _binder.SelectionChanged += OnBinderSelection;
            _binder.OccurrenceRequested += OpenOccurrence;
            _binder.MultiSelectionChanged += InspectGroup; // Ctrl+clic dans la Pile (1.0.3)
            _binder.BatchMenuProvider = BuildBatchMenu;
            // Suppr, le clavier dans la Pile, mais des cartes cochées au centre : ce
            // sont ELLES qui partent — pas la ligne de la Pile, souvent le livre
            // ou le dossier qui les contient (21/11, Rémi).
            _binder.DeleteInterceptor = delegate
            {
                List<BinderItem> lot = null;
                if (_bookView.IsVisible) lot = _bookView.SelectedItems();
                else if (_corkboard.IsVisible) lot = _corkboard.SelectedItems();
                else if (_sheetLibrary.IsVisible) lot = _sheetLibrary.SelectedItems();
                if (lot == null) return false;
                lot.RemoveAll(delegate(BinderItem i) { return i == null || i.IsCategory; });
                if (lot.Count == 0) return false;
                TrashMany(lot);
                return true;
            };
            _binder.JournalRequested += ShowJournal;
            _binder.PreferencesRequested += OpenPreferences; // l'engrenage du pied de Pile (26/11)
            _binder.GraphRequested += ShowGraph; // le graphe relationnel (1.1.0)
            _binder.UniverseUnlocked += OnUniverseUnlocked; // le cinquième personnage (26/12)
            _binder.UniverseBlocked += OnUniverseBlocked;
            _binder.ExportSheetRequested += delegate(BinderItem item) { ExportEncyclopedia(Exchange.EncyclopediaSelection.Sheet(item.Id)); }; // l'Encyclopédie (31/10)
            _binder.ExportEncyclopediaRequested += ExportEncyclopediaAll;
            _binder.NewTabRequested += OpenInNewTab; // « Ouvrir dans un nouvel onglet » (1.1.0)
            _binder.ExportRequested += ExportItem; // « Exporter… » du clic droit : le gestionnaire, l'élément coché (22/11)
            _binder.CanExport = delegate(BinderItem item) { return ScopeOf(item).Count > 0; };
            _binder.ApplyBookLayoutRequested += delegate(BinderItem item) { BatchApplyBookLayout(new List<BinderItem> { item }); RefreshOpenCorkboards(); };
            _binder.CanOpenTab = delegate { return TabsOn() && _tabs.CanOpen; };
            _binder.FilesDropped += ImportDroppedFiles; // fichiers du système sur la Pile (29/09)
            _binder.AchievementEvent += UnlockAchievement; // « Ooh la boulette ! » (12/09)
            _binder.StructureChanged += delegate
            {
                MarkDirty();
                _pageCountCache.Clear(); // moves change book folio offsets
                ValidateSidePin(); // un épinglé jeté ou supprimé lâche l'épingle ; un renommé se met à jour (b47)
                // Les tuiles suivent la Pile (14/09) : un item supprimé ou
                // renommé depuis le menu d'une tuile passe par la Pile.
                RefreshOpenCorkboards();
                if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
                // Le bandeau de la fiche, le plan et le Général suivent aussi
                // (29/09) : le renommage est asynchrone (dialogue), les
                // rafraîchissements posés juste après l'appel partaient trop tôt.
                if (_sheetView.IsVisible) _sheetView.RefreshTitle();
                if (_planView.IsVisible) _planView.Refresh();
                UpdateInspector();
                TabsPrune(); // les onglets d'éléments disparus tombent, les titres suivent (1.1.0)
                if (_graphView != null) { _graphView.Stale = true; if (_graphView.IsVisible) _graphView.Refresh(); } // le graphe ouvert se recalcule (sous son voile) après un changement de structure
                CodeModuleHost.Instance.NotifyProjectChanged(); // les liens et tuiles des cartes mentales suivent (26/10 soir)
                // Chauffe le cache de mots : un document importé entre au cache
                // à sa taille réelle, sans jamais créditer le journal.
                ProjectWords();
                // L'Accueil suit la Pile (épingle, corbeille, livre…) s'il est affiché (b41).
                if (_homeView.IsVisible) _homeView.Refresh();
                ScheduleAchievementCheck();
            };
            _binder.BookPageTotal = BookPageTotal;
            _binder.ChapterOddEnd = ChapterOddEnd; // l'enchaînement des pages (18/10)
            _binder.UnifyRequested += UnifyChapter;
            _binder.ChapteringRequested += OpenChaptering;
            _binder.ReviewRequested += async delegate(List<BinderItem> seeds) { await SendToReview(seeds); }; // « Envoyer en relecture… » (02/12)
            Grid.SetColumn(_binder, 0);
            grid.Children.Add(_binder);
            // La Pile repliée (29/09) : une bande étroite avec le caret de
            // réouverture, à la place de la Pile.
            _binder.CollapseRequested += ToggleBinder;
            var reopen = new Border
            {
                Padding = new Thickness(6, 8, 6, 8),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Child = Icons.Make("caret-right-bold", 12, Chrome.SoftText),
                [ToolTip.TipProperty] = "Déplier la Pile"
            };
            reopen.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                if (e.InitialPressMouseButton == MouseButton.Left) ToggleBinder();
            };
            _binderStrip = new Border
            {
                [!Border.BackgroundProperty] = Skin.SideBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 0, 1, 0),
                IsVisible = false,
                Child = reopen
            };
            Grid.SetColumn(_binderStrip, 0);
            grid.Children.Add(_binderStrip);

            _binderSplit = new GridSplitter
            {
                Width = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            Grid.SetColumn(_binderSplit, 1);
            grid.Children.Add(_binderSplit);
            // La largeur de la Pile appartient à l'utilisateur (30/09) : un
            // glisser du séparateur la retient — avant, le clic suivant la
            // remettait à l'ancienne valeur enregistrée.
            _binderSplit.DragCompleted += delegate
            {
                if (_binder.IsVisible && _binderCol.Width.Value > BinderStripWidth) AppSettings.BinderWidth = _binderCol.Width.Value;
            };

            var center = new Grid();
            _placeholder = new TextBlock
            {
                Text = "Sélectionnez un écrit dans la Pile,\nou créez-en un (" + Ui.Keys(AppSettings.Gesture("new-text") ?? "") + ").",
                Foreground = Chrome.SoftText,
                FontSize = 15,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            center.Children.Add(_placeholder);

            _editor = new EditorView { IsVisible = false };
            _editor.Edited += OnEditorEdited;
            _editor.ImageSelectionChanged += UpdateInspectorForImage; // l'onglet « Image » du rail (05/12 ; avant, le Général)
            _editor.ImageActivated += OpenImagePanel;                 // double-clic sur l'image, « Réglages de l'image… »
            _editor.ImageLibraryRequested += OpenImageLibrary;        // « Images du projet », « Contrôle des images » (lot E, 07/12)
            // Un fichier lié retouché ailleurs : au retour dans Marabook, on propose de le reprendre.
            Activated += delegate { Ui.Post(DispatcherPriority.Background, new Action(CheckImageLinks)); };
            _editor.ImageChanged += RefreshInspectorImageSize;        // …et suit sa taille en direct
            _editor.ImageSaveRequested += delegate                    // menu contextuel de l'image
            {
                var info = _editor.SelectedImageInfo();
                if (info != null) SaveImageToDisk(info);
            };
            _editor.LinkClicked += NavigateToTitle;
            _editor.LinkEditRequested += InsertLinkInActive; // « Modifier le lien… » (07/10)
            _editor.LinksChanged += UpdateLinksPanel;        // le rail Général suit les liens posés (07/10)
            // Le zoom n'a de sens que dans l'éditeur (07/10) : le curseur suit
            // sa visibilité.
            Ui.OnVisibilityChanged(_editor, delegate { SyncZoomForView(); });
            SyncZoomForView();
            FontCatalog.Changed += delegate { Ui.Post(DispatcherPriority.Background, new Action(RefreshFontAlert)); };
            _editor.DefinitionRequested += ShowDefinition; // clic droit › « Afficher la définition » (18/09)
            _editor.ConjugateRequested += OpenConjugator;  // clic droit › « Conjuguer… » (20/11)
            _editor.HistoryStepped += NotifyHistoryStep;   // un Ctrl+Z qui rend autre chose que du texte (30/11)
            _editor.ReadAloudRequested += ToggleReadAloud; // clic droit › « Lire à voix haute » (21/11)
            _editor.ZoomStepRequested += delegate(int step) { ApplyZoom(AppSettings.Zoom + step); };
            _editor.DocumentSettingChanged += MarkDirty; // l'interligne du document (22/09)
            _editor.PageSetupChanged += delegate
            {
                _sheetView.ApplyPageSetup(_project.Page);
                MarkDirty();
                // Les pastilles d'alerte des livres suivent les marges — mais la
                // Pile entière ne se rebâtit pas à chaque cran de la molette
                // (01/10, performance) : un seul Rebuild, 300 ms après le dernier.
                ScheduleBinderRebuild();
            };
            _editor.PageInfoChanged += delegate(int page, int pages)
            {
                // Avalonia compose dès LoadItem, avant que l'éditeur soit montré :
                // le compteur s'écrit toujours (ShowItemCore l'efface hors écrit).
                // Les PAGES de l'écrit (07/10), pas la page du caret — la
                // pagination totale du livre suit. PIÈGE (07/10 soir) : la
                // surface annonce « pages » FOLIO COMPRIS (celles du livre
                // avant l'écrit + les siennes) ; remises dans le cache des
                // comptes, elles gonflaient le décalage du suivant, qui
                // gonflait le total, et ainsi de suite — montants
                // astronomiques. Le compte propre vient de la composition.
                var own = _editor.PrintPageCount ?? Math.Max(1, pages - _editor.FolioOffset);
                _docPages = own;
                _statusPages.Text = own + (own > 1 ? " pages" : " page");
                UpdateBookPagination();
            };
            _editor.MarksToggled += OnMarksToggled;
            _editor.StyleReportReady += ShowStyleReport; // le Bilan de style au rail (09/10)
            _editor.StylesRequested += OpenStylesDialog;
            _editor.PreviewRequested += ShowPrintPreview;
            _editor.PrintRequested += PrintCurrent;
            _editor.ExportRequested += ExportCurrentItem;
            _editor.PdfRequested += ExportPdf;
            center.Children.Add(_editor);

            // Batch 31 : la fiche n'a plus de corps à ruban — seuls restent
            // l'édition, la navigation [[wiki]] et le zoom.
            _sheetView = new SheetView { IsVisible = false };
            _sheetView.Edited += OnEditorEdited;
            _sheetView.History = _history; // Ctrl+Z sur les champs des fiches (1.0.4)
            _editor.SnapshotsChanged += OnSnapshotsChanged;
            _sheetView.LinkClicked += NavigateToTitle;
            _sheetView.LinkEditRequested += InsertLinkInActive; // bouton de la barre, menu du clic droit (07/10)
            _sheetView.LinksChanged += UpdateLinksPanel;
            _sheetView.RelationsEditorRequested += OpenRelationsEditor; // le diagramme relationnel (1.1.0)
            // Batch 34 : « ← Retour » remonte au tableau du parent (la
            // bibliothèque si la fiche vit à la racine), une relation ouvre
            // la fiche liée.
            _sheetView.BackRequested += delegate
            {
                if (_current == null || _current.Parent == null) return;
                _binder.SelectItem(_current.Parent.Id);
            };
            _sheetView.NavigateRequested += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _sheetView.BacklinkRequested += OpenBacklink;
            _sheetView.RenameRequested += delegate
            {
                if (_current == null) return;
                _binder.RenameQuiet(_current);
                _sheetView.RefreshTitle();
                UpdateInspector();
            };
            _sheetView.ZoomStepRequested += delegate(int step) { ApplyZoom(AppSettings.Zoom + step); };
            center.Children.Add(_sheetView);

            _corkboard = new CorkboardView { IsVisible = false };
            _corkboard.PageCounter = PageCountOf; // le tri « Pages » des filtres
            _corkboard.ChapterOddEnd = ChapterOddEnd;
            _corkboard.LimitExceeded = LimitExceeded; // le liseré rouge d'une limite dépassée (1.1.0)
            _corkboard.Navigate += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _corkboard.SceneEditRequested += delegate(BinderItem item, int scene) { var ignored = EditScene(item, scene); };
            _corkboard.SceneOpenRequested += OpenAtParagraph;
            _corkboard.NewTabRequested += OpenInNewTab; // clic molette sur une carte (1/11)
            _corkboard.Changed += delegate { MarkDirty(); UpdateInspector(); _binder.Rebuild(); };
            _corkboard.ExportRequested += ExportItem;
            _corkboard.FilesDropped += ImportDroppedFiles; // fichiers du système (29/09)
            _corkboard.CardSelected += InspectCard; // clic simple sur une tuile : le Général la montre (29/09)
            _corkboard.SelectionChanged += InspectGroup; // la sélection multiple (1.0.3) : le Général en mode lot
            _corkboard.BatchMenuProvider = BuildBatchMenu;
            _corkboard.DeleteManyRequested += TrashMany;
            _corkboard.RenameRequested += delegate(BinderItem item)
            { _binder.RenameQuiet(item); RefreshOpenCorkboards(); UpdateInspector(); };
            _corkboard.CardImageRequested += CardImageRequested;
            // Supprimer depuis le tableau : la Pile suit par l'historique, le
            // tableau lui-même doit être redessiné (batch 33 — la carte restait).
            _corkboard.DeleteRequested += async delegate(BinderItem item)
            {
                if (!await ConfirmTrash(item)) return; // confirmation depuis un corkboard (14/09)
                _binder.Delete(item); RefreshOpenCorkboards(); UpdateInspector(); UpdateStats();
            };
            _corkboard.ApplyTemplateRequested += ApplyPageTemplateTo;
            _corkboard.ChapteringRequested += OpenChaptering;
            _corkboard.NewDocumentRequested += NewBookDocument; // « + Nouveau plan » de la racine Plans (b35)
            center.Children.Add(_corkboard);

            // La bibliothèque de fiches (batch 31) : la vue de la catégorie
            // « Fiches » — rangées par catégorie, cartes, recherche.
            _sheetLibrary = new SheetLibraryView { IsVisible = false };
            _sheetLibrary.Navigate += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _sheetLibrary.NewTabRequested += OpenInNewTab; // clic molette sur une tuile (1/11)
            _sheetLibrary.CardSelected += InspectCard; // clic simple sur une tuile de fiche : le Général la montre (29/09)
            _sheetLibrary.ExportCategoryRequested += delegate(SheetCategory category) { ExportEncyclopedia(Exchange.EncyclopediaSelection.Category(category.Id)); }; // l'Encyclopédie (31/10)
            _sheetLibrary.ExportSheetRequested += delegate(BinderItem item) { ExportEncyclopedia(Exchange.EncyclopediaSelection.Sheet(item.Id)); };
            _sheetLibrary.SelectionChanged += InspectGroup; // la sélection multiple (1.0.3)
            _sheetLibrary.CategorySelected += InspectCategory; // une sous-catégorie cliquée : le Général la montre (25/11)
            _sheetLibrary.BatchMenuProvider = BuildBatchMenu;
            _sheetLibrary.DeleteManyRequested += TrashMany;
            _sheetLibrary.EpochRequested += ToggleEpoch; // le bouton « Époque » (1.2.0)
            _sheetLibrary.AchievementEvent += UnlockAchievement; // « Crétin des alpes » (12/09)
            _sheetLibrary.Changed += delegate { MarkDirty(); UpdateInspector(); _binder.Rebuild(); };
            _sheetLibrary.MenuProvider = delegate(BinderItem item) { return _binder.BuildContextMenu(item, true); }; // les tuiles offrent le menu de la Pile (14/09)
            _corkboard.MenuProvider = delegate(BinderItem item) { return _binder.BuildContextMenu(item, true); };
            center.Children.Add(_sheetLibrary);

            _editor.LinkRequested += InsertLinkInActive; // onglet Insertion (b33)
            _editor.PlanLocator = delegate(BinderItem text) { return _project == null ? null : _project.PlanForText(text.Id); };
            _editor.PlanRequested += delegate(BinderItem plan) { _binder.SelectItem(plan.Id); };

            // Le dictionnaire personnel (batch 33) : la vue de la racine
            // « Dictionnaire » de la Pile ; toute modification prévient le
            // correcteur (clés pliées à reconstruire) et, pour le projet, le .plot.
            // L'Accueil (batch 41) : la vue de la racine « Accueil ». Ses
            // commandes sont celles des menus ; ouvrir = sélectionner dans la Pile.
            _homeView = new HomeView { IsVisible = false };
            _homeView.OpenRequested += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _homeView.MenuProvider = delegate(BinderItem item) { return _binder.BuildContextMenu(item, true); };
            _homeView.RenameRequested += RenameProject;
            _homeView.Sprint = SprintStatusNow;
            _homeView.SprintRequested += StartSprint;   // « Lancer un sprint » de l'Accueil (24/11)
            _homeView.GoalRequested += ShowDailyGoal;   // « Régler l'objectif » : sa fenêtre à lui (04/12)
            _homeView.SprintsEnabled = delegate { return Profiles.Enabled(Profiles.Sprints); };
            _homeView.WordsOf = WordsOfItem;
            _homeView.CharsOf = CharsOfItem;
            center.Children.Add(_homeView);

            _dictionaryView = new DictionaryView { IsVisible = false };
            _dictionaryView.Changed += delegate(bool projectScope)
            {
                if (projectScope) MarkDirty(); else AppSettings.Save();
                _editor.RefreshProofing();
                ScheduleAchievementCheck();
                if (_lexiconPanel != null) _lexiconPanel.Refresh();
            };
            _dictionaryView.LexiconPinToggled += SetLexiconPinned; // menu options (18/09)
            _editor.LexiconChanged += delegate
            {
                if (_dictionaryView.IsVisible) _dictionaryView.Refresh();
            };
            // Le nom d'une fiche ajouté au dictionnaire du projet (12/09).
            _sheetView.LexiconChanged += delegate
            {
                MarkDirty();
                _editor.RefreshProofing();
                if (_dictionaryView.IsVisible) _dictionaryView.Refresh();
                ScheduleAchievementCheck();
            };
            center.Children.Add(_dictionaryView);

            // Les plans (batch 35) : l'écran d'un plan ; ses liens vers les
            // écrits, livres et dossiers passent par la Pile.
            _planView = new PlanView { IsVisible = false };
            _planView.Edited += delegate
            {
                MarkDirty();
                _editor.RefreshPlanButton();
                // Plus de reconstruction de toute la Pile à chaque brique
                // (hotfix 1.0.3-a) : elle ne montre rien du contenu d'un plan,
                // et c'était la seconde perdue à chaque nouvelle colonne.
            };
            _planView.NavigateRequested += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _planView.RenameRequested += delegate // le crayon du plan (14/09)
            {
                if (_current == null || _current.Kind != ItemKind.Plan) return;
                _binder.RenameQuiet(_current);
                _planView.Refresh();
                UpdateInspector();
            };
            _planView.BackRequested += delegate
            {
                var root = _project == null ? null : _project.Category(Project.KeyPlans);
                if (root != null) _binder.SelectItem(root.Id);
            };
            center.Children.Add(_planView);
            BuildTimelineViews(center); // les frises (1.2.0)
            BuildMapViews(center);      // l'Astrolabe sans les frises, les cartes (16/11)
            _mindMapHost = new Grid { IsVisible = false, [!Panel.BackgroundProperty] = Skin.GroundBinding };
            // La carte mentale (26/10) a le même curseur de zoom que les pages.
            Ui.OnVisibilityChanged(_mindMapHost, delegate { SyncZoomForView(); });
            center.Children.Add(_mindMapHost);

            _bookView = new BookView { IsVisible = false };
            _bookView.PageCounter = PageCountOf; // filtres du corkboard du livre
            // Le contrôle avant impression (2.2.0, lot 9) : la même mise en pages que le compte des pages.
            _bookView.ComposeText = delegate(BinderItem text)
            {
                return Print.Composer.Compose(Links.Strip(text.Document), _project.Styles.EffectiveFor(text),
                    BookInfo.CountingPageFor(text, _project), _project, new AvaloniaFontEngine());
            };
            _bookView.OpenParagraphRequested += OpenAtParagraph;
            _bookView.ChapterOddEnd = ChapterOddEnd; // la pastille d'enchaînement des tuiles (18/10)
            _bookView.LimitExceeded = LimitExceeded; // le liseré rouge d'une limite dépassée (1.1.0)
            _bookView.Navigate += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _bookView.SceneEditRequested += delegate(BinderItem item, int scene) { var ignored = EditScene(item, scene); };
            _bookView.SceneOpenRequested += OpenAtParagraph;
            _bookView.Changed += delegate
            {
                MarkDirty(); UpdateInspector(); _binder.Rebuild();
            };
            // Une frappe dans l'onglet Édition (2.1.0, 28/12, Rémi : « taper dans
            // n'importe quel champ ralentit LOURDEMENT toute l'app ») : chaque
            // lettre refaisait toute la Pile et le rail. Le projet est marqué
            // modifié tout de suite ; la Pile et le rail suivent à la pause.
            _bookView.EditionTyped += delegate
            {
                MarkDirty();
                if (_editionTimer == null)
                {
                    _editionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
                    _editionTimer.Tick += delegate { FlushEditionTyping(); };
                }
                _editionTimer.Stop();
                _editionTimer.Start();
            };
            // La page livre (22/09) : Publier et l'onglet Styles.
            _bookView.PublishRequested += PublishBook;
            _bookView.EpubRequested += ExportEpub;
            _bookView.StylesChanged += delegate { ApplyStyleSheet(); MarkDirty(); };
            // Ctrl+Z sur un changement de style (28/09) : la feuille d'avant
            // revient sur le projet, tout se recharge, sans nouveau point.
            _editor.StylesRestored += delegate(StyleSheet sheet)
            {
                if (_project == null || sheet == null) return;
                _restoringStyles = true;
                try
                {
                    _project.Styles = sheet;
                    ApplyStyleSheet();
                    if (_bookView.IsVisible) _bookView.RefreshStyles();
                    MarkDirty();
                }
                finally { _restoringStyles = false; }
            };
            _bookView.ExportRequested += ExportItem;
            _bookView.RenameRequested += delegate(BinderItem item)
            { _binder.RenameQuiet(item); RefreshOpenCorkboards(); UpdateInspector(); };
            _bookView.CardImageRequested += CardImageRequested;
            _bookView.DeleteRequested += delegate(BinderItem item)
            { _binder.Delete(item); RefreshOpenCorkboards(); UpdateInspector(); UpdateStats(); };
            _bookView.ApplyTemplateRequested += ApplyPageTemplateTo;
            _bookView.ChapteringRequested += OpenChaptering;
            _bookView.NewTemplateRequested += NewPageTemplate;
            _bookView.ExportTemplateRequested += ExportPageTemplate;
            _bookView.ImportTemplateRequested += ImportPageTemplate;
            _bookView.CopyTemplateRequested += CopyPageTemplate;
            _bookView.DuplicateTemplateRequested += delegate(BinderItem gabarit) { _binder.Duplicate(gabarit); };
            _bookView.NewDocumentRequested += NewBookDocument;
            _bookView.FilesDropped += ImportDroppedFiles; // fichiers du système sur le tableau du livre (29/09)
            _bookView.CardSelected += InspectCard; // clic simple sur une tuile du livre (29/09)
            _bookView.SelectionChanged += InspectGroup; // la sélection multiple (1.0.3)
            _bookView.BatchMenuProvider = BuildBatchMenu;
            _bookView.DeleteManyRequested += TrashMany;
            _bookView.MenuProvider = delegate(BinderItem item) { return _binder.BuildContextMenu(item, true); }; // le corkboard du livre aussi (14/09)
            center.Children.Add(_bookView);

            _templateView = new TemplateView { IsVisible = false };
            _templateView.Changed += delegate
            {
                MarkDirty();
                // Différé : le Changed peut arriver au beau milieu d'un clic
                // dans la Pile (perte de focus d'une zone → commit) — rebâtir
                // l'arbre à cet instant détruit le nœud cliqué sous la souris.
                Ui.Post(DispatcherPriority.Background, new Action(delegate { _binder.Rebuild(); }));
            };
            // Ctrl+Z dans les gabarits (2.1.0, 28/12, Rémi : « on ne peut pas annuler ») :
            // chaque modification part dans l'historique du projet.
            _templateView.Edited += delegate(BinderItem gabarit, string before, string after)
            {
                _history.Push(new History.GabaritEditAction(gabarit, before, after));
            };
            _templateView.HistoryRequested += delegate(bool undo) { if (undo) DoUndo(); else DoRedo(); };
            center.Children.Add(_templateView);
            AttachTemplateZoom();

            _mediaView = new MediaView { IsVisible = false };
            center.Children.Add(_mediaView);
            center.Children.Add(BuildGraphView()); // le graphe relationnel (1.1.0)
            center.Children.Add(BuildAtelierView()); // l'Atelier, section Outils (2.0.0, 21/11)
            center.Children.Add(BuildReviewsView()); // les Relectures, section Outils (2.0.0, 02/12)
            center.Children.Add(BuildCorrectionView()); // la Correction, section Outils (2.2.0)
            center.Children.Add(BuildHelpView()); // le Centre d'aide, section Outils (2.0.0, 21/12)

            // Le Journal perso : sa vue n'est plus dans la grille du centre (25/11) — la fenêtre du
            // journal (JournalDialog) l'héberge le temps qu'elle est ouverte.
            _journalView = new JournalView { IsVisible = false, Background = Brushes.Transparent }; // le fond est celui de la fenêtre
            _journalView.Changed += delegate { MarkDirty(); CheckDailyGoal(); };
            _journalView.SecretAchievementClicked += OnSecretAchievementClicked; // les succès secrets (31/10)

            // Sortie du mode calme : une pastille discrète en haut à droite des
            // pages — s'affirme au survol.
            var calmLabel = new StackPanel { Orientation = Orientation.Horizontal };
            calmLabel.Children.Add(new TextBlock
            {
                Text = "✕",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            calmLabel.Children.Add(new TextBlock
            {
                Text = "Mode calme",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });
            _calmExit = new Border
            {
                Background = Chrome.BarBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 10, 24, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
                Opacity = 0.45,
                IsVisible = false,
                [ToolTip.TipProperty] = "Quitter le mode calme (Échap)",
                Child = calmLabel
            };
            _calmExit.PointerEntered += delegate { _calmExit.Opacity = 1.0; };
            _calmExit.PointerExited += delegate { _calmExit.Opacity = 0.45; };
            _calmExit.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) { SetCalmMode(false); };
            center.Children.Add(_calmExit);

            // La pastille du sprint (b48) : en haut de la zone centrale,
            // centrée, discrète — le temps qui reste, les mots écrits, une
            // croix pour arrêter ou refermer.
            var sprintRow = new StackPanel { Orientation = Orientation.Horizontal };
            _sprintText = new TextBlock { FontSize = 12, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center };
            sprintRow.Children.Add(_sprintText);
            var sprintStop = Buttons.Text("✕", "Arrêter le sprint (ou refermer la pastille)", Buttons.Compact, Buttons.Look.Calm);
            sprintStop.Margin = new Thickness(8, 0, 0, 0);
            sprintStop.Click += delegate { CloseSprint(); };
            sprintRow.Children.Add(sprintStop);
            _sprintPill = new Border
            {
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 3, 6, 3),
                // À droite, sous l'axe d'affichage du ruban (Pages/Brouillon/
                // Calme) : jamais sur les onglets, jamais sur la sortie du calme.
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 40, 24, 0),
                IsVisible = false,
                Child = sprintRow
            };
            center.Children.Add(_sprintPill);
            // La pastille se DÉPLACE à la souris (14/09) : elle gênait parfois
            // l'accès à un bouton. Saisie sur le texte (la croix garde son clic),
            // bornée à la zone centrale ; la position tient la session.
            _sprintPill.Cursor = new Cursor(StandardCursorType.SizeAll);
            Point dragOrigin = new Point();
            Thickness dragStart = new Thickness();
            _sprintPill.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                dragOrigin = e.GetPosition(center);
                if (_sprintPill.HorizontalAlignment != HorizontalAlignment.Left)
                {
                    // Première saisie : on passe en coordonnées absolues (haut-gauche).
                    var at = _sprintPill.TranslatePoint(new Point(0, 0), center) ?? new Point();
                    _sprintPill.HorizontalAlignment = HorizontalAlignment.Left;
                    _sprintPill.VerticalAlignment = VerticalAlignment.Top;
                    _sprintPill.Margin = new Thickness(at.X, at.Y, 0, 0);
                }
                dragStart = _sprintPill.Margin;
                e.Pointer.Capture(_sprintPill);
                e.Handled = true;
            };
            _sprintPill.PointerMoved += delegate(object sender, PointerEventArgs e)
            {
                if (e.Pointer.Captured != _sprintPill) return;
                var now = e.GetPosition(center);
                var x = dragStart.Left + now.X - dragOrigin.X;
                var y = dragStart.Top + now.Y - dragOrigin.Y;
                x = Math.Max(0, Math.Min(x, Math.Max(0, center.Bounds.Width - _sprintPill.Bounds.Width)));
                y = Math.Max(0, Math.Min(y, Math.Max(0, center.Bounds.Height - _sprintPill.Bounds.Height)));
                _sprintPill.Margin = new Thickness(x, y, 0, 0);
            };
            _sprintPill.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                if (e.Pointer.Captured == _sprintPill) { e.Pointer.Capture(null); e.Handled = true; }
            };
            _sprintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _sprintTimer.Tick += delegate { TickSprint(); };

            _centerHost = center;
            // Les ONGLETS (1.1.0) coiffent la zone centrale : la rangée en
            // haut, à la hauteur de la barre de recherche de la Pile, les
            // vues dessous.
            var centerColumn = new DockPanel();
            var tabStrip = BuildTabStrip();
            DockPanel.SetDock(tabStrip, Dock.Top);
            centerColumn.Children.Add(tabStrip);
            // La vue scindée (21/11) : sous les onglets, la zone centrale peut se couper en deux.
            centerColumn.Children.Add(BuildSplitHost(center));
            AlignTabStripWith(_binder.SearchBarForTabs);
            Grid.SetColumn(centerColumn, 2);
            grid.Children.Add(centerColumn);

            _inspectorSplit = new GridSplitter
            {
                Width = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            Grid.SetColumn(_inspectorSplit, 3);
            grid.Children.Add(_inspectorSplit);
            _inspectorSplit.DragCompleted += delegate { RememberRightWidth(); }; // idem à droite (30/09)

            _inspector = BuildInspector();
            Grid.SetColumn(_inspector, 4);
            grid.Children.Add(_inspector);
            // Métadonnées, Publication et Édition d'un livre ont quitté la
            // colonne de droite le 22/09 : ce sont les onglets de la page livre.

            // Le panneau de CORRECTION (batch 28) partage la colonne de
            // droite : ouvert, il REMPLACE l'inspecteur (bascule « Détails
            // de correction » du ruban Révision).
            _correctionHost = new Border { Child = _editor.CorrectionPanel };
            Grid.SetColumn(_correctionHost, 4);
            grid.Children.Add(_correctionHost);
            _editor.CorrectionPanelToggled += delegate(bool wanted)
            {
                SetRightPanel(wanted ? RightPanel.Correction : RightPanel.Inspector);
            };

            // Le panneau de RECHERCHE du projet (batch 37) : même colonne,
            // même famille ; ouvert, il passe devant Correction et l'inspecteur.
            _searchPanel = new SearchPanel();
            _searchPanel.NavigateRequested += GoToHit;
            _searchPanel.ReplaceRequested += ReplaceOne;
            _searchPanel.ReplaceAllRequested += ReplaceAll;
            // La croix d'un outil rend l'inspecteur (l'état de repos).
            _searchPanel.CloseRequested += delegate { SetRightPanel(RightPanel.Inspector); };
            _searchHost = new Border { Child = _searchPanel };
            Grid.SetColumn(_searchHost, 4);
            grid.Children.Add(_searchHost);

            // Le panneau VERSIONS (batch 38) : quatrième de la famille, même
            // colonne ; ouvert, il passe devant Recherche, Correction et l'inspecteur.
            _versionsPanel = new VersionsPanel();
            _versionsPanel.CompareRequested += CompareSnapshots;
            _versionsPanel.RestoreRequested += delegate(Snapshot snapshot) { RestoreSnapshot(snapshot, true); };
            _versionsPanel.SnapshotsChanged += delegate { MarkDirty(); };
            _versionsPanel.CloseRequested += delegate { SetRightPanel(RightPanel.Inspector); };
            _versionsHost = new Border { Child = _versionsPanel };
            Grid.SetColumn(_versionsHost, 4);
            grid.Children.Add(_versionsHost);

            // L'ÉPINGLÉ SUR LE CÔTÉ (batch 47) : un écrit ou une fiche lu en
            // miroir, même colonne ; un seul à la fois, posé par le menu
            // contextuel de la Pile, tenu par le projet (.plot v21).
            _pinnedPanel = new PinnedPanel();
            _pinnedPanel.OpenRequested += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _pinnedPanel.NavigateRequested += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _pinnedPanel.LinkClicked += NavigateToTitle;
            _pinnedPanel.UnpinRequested += UnpinSide;
            _pinnedHost = new Border { Child = _pinnedPanel };
            Grid.SetColumn(_pinnedHost, 4);
            grid.Children.Add(_pinnedHost);
            // Le LEXIQUE (18/09) : la définition d'un mot du dictionnaire
            // personnel, même colonne (MainWindow.Lexicon.cs).
            BuildLexiconPanel(grid);
            BuildNotebookPanel(grid); // le Carnet (14/11) : toujours au rail, sous le Lexique
            BuildCalculatorPanel(grid); // le Calculateur de dates (14/11) : à la demande, épinglable
            BuildMapPanels(grid);       // les deux onglets d'une carte ouverte (lot 12)
            BuildStyleReportPanel(grid); // le Bilan de style au rail (09/10)
            BuildImagePanelHost(grid);   // l'image sélectionnée dans l'écrit (05/12)
            BuildTocPanelHost(grid);     // la table des matières ouverte (2.1.0, 28/12)
            _pinTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _pinTimer.Tick += delegate { _pinTimer.Stop(); RefreshSidePin(); };
            _binder.IsSidePinned = delegate(BinderItem item) { return item != null && item == _sidePin; };
            _binder.SidePinRequested += delegate(BinderItem item)
            {
                if (item == _sidePin) UnpinSide(); else PinToSide(item);
            };
            _binder.IsSplit = delegate(BinderItem item) { return item != null && SplitOpen && item == SplitItem; };
            _binder.SplitRequested += delegate(BinderItem item)
            {
                if (SplitOpen && item == SplitItem) CloseSplit(); else OpenSplit(item);
            };

            _rail = BuildRail();
            Grid.SetColumn(_rail, 5);
            grid.Children.Add(_rail);
            // « Ascension » (25/11, Rémi) : une lueur de magie au pied de la Pile et du rail (transparente ailleurs),
            // par-dessus leurs fonds, sans prendre la souris.
            var glowLeft = new Border { IsHitTestVisible = false, Tag = "side-glow", [!Border.BackgroundProperty] = Skin.SideGlowBinding };
            Grid.SetColumn(glowLeft, 0);
            grid.Children.Add(glowLeft);
            var glowRight = new Border { IsHitTestVisible = false, Tag = "side-glow", [!Border.BackgroundProperty] = Skin.SideGlowBinding };
            Grid.SetColumn(glowRight, 4);
            Grid.SetColumnSpan(glowRight, 2);
            grid.Children.Add(glowRight);
            // « Assermenté » (26/11) : une fêlure d'or au pied de la Pile et du rail, en voile.
            var crackLeft = new KintsugiLayer(KintsugiLayer.Zone.Pile);
            Grid.SetColumn(crackLeft, 0);
            grid.Children.Add(crackLeft);
            var crackRight = new KintsugiLayer(KintsugiLayer.Zone.Rail);
            Grid.SetColumn(crackRight, 4);
            Grid.SetColumnSpan(crackRight, 2);
            grid.Children.Add(crackRight);
            _sideGrid = grid;
            grid.LayoutUpdated += delegate { ClipVitrail(); };
            _editor.FindingsChanged += UpdateRail;
            _editor.FindingsChanged += TrackDeepClean; // « Nettoyage en profondeur » (12/09)

            ApplyPanelVisibility();
            return grid;
        }

        /// <summary>« Supprimer » depuis un corkboard (14/09) : on demande —
        /// l'item part à la corbeille, d'où on le restaure, mais une tuile
        /// se clique vite.</summary>
        private async Task<bool> ConfirmTrash(BinderItem item)
        {
            return await _binder.ConfirmTrash(item); // la même question que le menu des tuiles
        }

        /// <summary>Ouvre (ou ramène) le panneau de recherche du projet, la
        /// requête prête à taper — Ctrl+Maj+F, menu Édition.</summary>
        private void OpenSearchPanel()
        {
            SetRightPanel(RightPanel.Search);
            _searchPanel.FocusQuery();
        }

        // ------------------------------------------------ versions (b38, lots D et E)

        /// <summary>Ouvre (ou ramène) le panneau Versions — Ctrl+Maj+H, menu Édition.</summary>
        private void OpenVersionsPanel()
        {
            SetRightPanel(RightPanel.Versions);
            _versionsPanel.SetCurrent(_current);
        }

        /// <summary>La comparaison dans son paper flottant — un seul, rechargé.</summary>
        private void CompareSnapshots(Snapshot from, Snapshot to)
        {
            if (_project == null || from == null) return;
            var item = _project.FindById(from.ItemId);
            if (item == null) return;
            CommitActive();
            if (_compareWindow == null)
            {
                _compareWindow = new CompareWindow(this);
                _compareWindow.RestoreParagraphRequested += RestoreParagraph;
                _compareWindow.Closed += delegate { _compareWindow = null; };
            }
            _compareWindow.Load(_project, item, from, to);
            if (!_compareWindow.IsVisible) _compareWindow.Show();
            else _compareWindow.Activate();
        }

        /// <summary>Ce que le dialogue de restauration dit : l'état actuel est
        /// d'abord figé, le remplacement s'annule en un Ctrl+Z, et — si le
        /// document est ouvert — son historique d'annulation est réinitialisé.</summary>
        private string RestoreWarning(BinderItem item, Snapshot snapshot)
        {
            var text = "Remettre « " + item.Title + " » dans l'état de la version « " + snapshot.DisplayLabel + " » ("
                + VersionsPanel.FormatDate(snapshot.Date) + ") ?\n\nL'état actuel est d'abord figé dans un instantané « avant restauration » ; "
                + "la restauration s'annule ensuite en un seul " + Ui.ActionKeys("undo") + ".";
            if (item == _current && (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet))
                text += "\n\nLe document est ouvert : son historique d'annulation sera réinitialisé.";
            return text;
        }

        /// <summary>Restaure un instantané : instantané automatique de l'état
        /// courant d'abord, puis UNE action d'historique (RestoreSnapshotAction) ;
        /// la vue du document ouvert est rechargée par OnHistoryApplied.</summary>
        private async void RestoreSnapshot(Snapshot snapshot, bool confirm)
        {
            if (_project == null || snapshot == null) return;
            var item = _project.FindById(snapshot.ItemId);
            if (item == null) { _versionsPanel.SetNotice("Cet écrit n'existe plus."); return; }
            if (confirm && await MessageDialog.Show(this, RestoreWarning(item, snapshot), "Restaurer une version",
                MessageButtons.OKCancel, MessageIcon.Question) != MessageResult.OK) return;
            CommitActive();
            SnapshotStore.GuardBeforeRestore(_project, item, snapshot.DisplayLabel, AppSettings.SnapshotCap);
            _history.Run(new History.RestoreSnapshotAction(item, snapshot.Document, snapshot.DisplayLabel));
        }

        /// <summary>Restaure UN paragraphe depuis la comparaison (annulable).</summary>
        private void RestoreParagraph(BinderItem item, ParagraphDelta delta)
        {
            if (_project == null || item == null || delta == null || !History.RestoreParagraphAction.CanRestore(delta)) return;
            CommitActive();
            _history.Run(new History.RestoreParagraphAction(item, delta));
        }

        /// <summary>Navigation à une occurrence (batch 37) : ouvrir l'item s'il
        /// ne l'est pas, puis — une fois la vue en place — sélectionner
        /// l'empan exact dans la surface composée, le champ de la fiche, la
        /// colonne ou la brique du plan, l'entrée du dictionnaire.</summary>
        private void GoToHit(SearchHit hit)
        {
            if (hit == null || _project == null || hit.Item == null) return;
            if (_project.FindById(hit.Item.Id) == null) return; // item disparu depuis la recherche
            if (_current != hit.Item || !IsItemViewVisible(hit.Item)) _binder.SelectItem(hit.Item.Id);
            var target = hit;
            Ui.Post(DispatcherPriority.Background, new Action(delegate
            {
                if (_current == target.Item) PositionOnHit(target);
            }));
        }

        // ------------------------------------------------ remplacement (b37, lot C)

        /// <summary>Remplace UNE occurrence : dans le document ouvert (surface
        /// composée), un cran d'annulation local — comme une frappe ; ailleurs,
        /// une action d'historique d'une seule édition.</summary>
        private void ReplaceOne(SearchHit hit, string replacement)
        {
            if (hit == null || _project == null || hit.Field == null) return;
            if (!hit.Replaceable)
            {
                _searchPanel.SetNotice(hit.NoProof
                    ? "Cette occurrence est dans un passage « ne pas corriger » : non remplacée."
                    : "Cette occurrence coupe une ligature : non remplaçable.");
                return;
            }
            if (_project.FindById(hit.Item.Id) == null) return;
            CommitActive();
            var query = _searchPanel.Query();
            var matched = hit.Start + hit.Length <= (hit.Field.Text ?? "").Length ? (hit.Field.Text ?? "").Substring(hit.Start, hit.Length) : "";
            if (hit.Item == _current && hit.Item.Kind == ItemKind.Text && hit.Field.IsParagraph && _editor.ComposedActive)
            {
                if (_editor.ReplaceRange(hit.Field.ParagraphIndex, hit.Start, hit.Length, query.ReplacementFor(matched, replacement)))
                {
                    MarkDirty();
                    _searchPanel.Refresh();
                    return;
                }
            }
            RunReplace(ReplacePlan.Build(_project, new List<SearchHit> { hit }, query, replacement), query.Pattern);
        }

        /// <summary>« Tout remplacer… » : la recherche complète de la portée
        /// (sans plafond), la PRÉVISUALISATION obligatoire, puis l'action.</summary>
        private async void ReplaceAll(string replacement)
        {
            if (_project == null) return;
            var query = _searchPanel.Query();
            if (!query.IsValid) { _searchPanel.SetNotice(query.Error ?? "Rien à chercher."); return; }
            CommitActive();
            var targets = _searchPanel.CollectTargets(); // la portée du panneau, élément désigné compris (02/12)
            var result = ProjectSearch.Run(targets, query, int.MaxValue, TimeSpan.FromSeconds(30), System.Threading.CancellationToken.None);
            if (result.Interrupted) { _searchPanel.SetNotice(result.Message); return; }
            if (result.Total == 0) { _searchPanel.SetNotice("Aucune occurrence à remplacer."); return; }
            var chosen = ReplacePreviewDialog.Ask(this, result, query, replacement, _current);
            if (chosen == null) return;
            RunReplace(ReplacePlan.Build(_project, await chosen, query, replacement), query.Pattern);
        }

        private void RunReplace(ReplacePlan plan, string pattern)
        {
            if (plan.Edits.Count == 0)
            {
                _searchPanel.SetNotice("Rien à remplacer" + (plan.SkippedNoProof + plan.SkippedInexact > 0 ? " (occurrences écartées)." : "."));
                return;
            }
            // La ceinture (b38, lot C) : un instantané automatique de chaque
            // écrit et fiche touchés, AVANT l'action — l'annulation est de
            // session, l'instantané survit à la fermeture.
            if (SnapshotStore.GuardBeforeReplace(_project, plan.Items, pattern, AppSettings.SnapshotCap) > 0) OnSnapshotsChanged();
            _history.Run(new History.ReplaceInProjectAction(_project, plan));
            if (plan.Edits.Count > 100) UnlockAchievement(Achievements.Yolo); // (12/09)
        }

        /// <summary>Des instantanés viennent d'être pris ou retirés : le
        /// projet a changé, le panneau Versions (lot D) suit.</summary>
        private void OnSnapshotsChanged()
        {
            MarkDirty();
            _versionsPanel.Refresh();
        }

        /// <summary>Une action d'historique vient d'être posée, défaite ou
        /// refaite : un remplacement projet touchant le document ouvert
        /// RECHARGE sa vue (pile locale vidée — jamais un Ctrl+Z local qui
        /// contredirait le reste), rebâtit la Pile (titres), relance la
        /// recherche et dit ce qui s'est passé.</summary>
        private void OnHistoryApplied(History.IUndoableAction action, bool undone)
        {
            // Un import depuis un .plot (04/12) : posé, défait ou refait, tout le projet a pu bouger.
            var imported = action as History.PlotImportAction;
            if (imported != null) { AfterPlotImport(imported.Outcome); return; }
            // Une image remplacée partout, ou un fichier lié repris (lot E des images, 07/12).
            var imageSwap = action as History.ImageSwapAction;
            if (imageSwap != null) { OnImageSwapApplied(imageSwap, undone); return; }
            // Une épingle (b41) défaite ou refaite : l'Accueil suit s'il est affiché.
            if (action is History.PinItemAction)
            {
                if (_homeView.IsVisible) _homeView.Refresh();
                return;
            }
            // L'édition d'une fiche (1.0.4) défaite ou refaite : la fiche
            // ouverte se recharge, la bibliothèque et la Pile suivent (la
            // catégorie peut avoir changé), le rail aussi.
            if (action is History.SceneEditAction) // une fiche de scène défaite ou refaite (21/11)
            {
                MarkDirty();
                ScenesChanged();
                return;
            }
            var sheetEdit = action as History.SheetEditAction;
            if (sheetEdit != null)
            {
                MarkDirty();
                if (_current == sheetEdit.Item && _sheetView.IsVisible) _sheetView.ReloadAfterHistory();
                if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
                // Une date de naissance ou de décès changée depuis la frise, puis défaite : la frise ouverte en tire ses briques (16/11).
                if (_timelineView != null && _timelineView.IsVisible) _timelineView.Refresh();
                _binder.Rebuild();
                UpdateInspector();
                return;
            }
            // La structure des fiches (1.0.4) : modèles validés, catégorie
            // créée, renommée, rebasée ou supprimée — la fiche ouverte se
            // recharge (son modèle a pu changer), la bibliothèque et la Pile suivent.
            if (action is History.SheetStructureAction)
            {
                MarkDirty();
                if (_sheetView.IsVisible) _sheetView.ReloadAfterHistory();
                if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
                _binder.Rebuild();
                UpdateInspector();
                return;
            }
            // Un renommage (1.0.5) : les [[liens]] qui visaient l'ancien titre
            // ont suivi — la vue ouverte recharge si elle en portait, et
            // l'auteur est prévenu de ce qui a bougé.
            // Les cartes (16/11) : une zone, un repère, l'échelle, l'image défaits ou refaits.
            if (action is History.MapEditAction)
            {
                MarkDirty();
                RefreshMapViews();
                return;
            }
            // Un gabarit de pages (28/12) : sa vue se refait d'après le modèle, la Pile suit (sa pastille).
            var gabaritEdit = action as History.GabaritEditAction;
            if (gabaritEdit != null)
            {
                MarkDirty();
                if (_templateView.IsVisible && _templateView.ShowsItem(gabaritEdit.Item)) _templateView.ReloadAfterHistory();
                _binder.Rebuild();
                return;
            }
            // Les frises (1.2.0, lot 2) : une brique ou un système défait ou refait.
            if (action is History.TimelineEditAction || action is History.TimeSystemEditAction || action is History.WorldsEditAction)
            {
                MarkDirty();
                var systemEdit = action as History.TimeSystemEditAction;
                if (systemEdit != null && systemEdit.Change.Links.Edits.Count > 0 && _current != null && systemEdit.Change.Links.Touches(_current)) ReloadCurrentView();
                RefreshTimelineViews();
                return;
            }
            var rename = action as History.RenameItemAction;
            if (rename != null)
            {
                // Une frise renommée : son écran et la page des frises suivent tout de suite (lot 2).
                if (_timelineView.IsVisible) _timelineView.Refresh();
                if (_timelineHub.IsVisible) _timelineHub.Refresh();
                RefreshMapViews(); // une carte renommée aussi
                MarkDirty();
                if (rename.Plan == null) return;
                if (_current != null && rename.Touches(_current)) ReloadCurrentView();
                var where = rename.Plan.Items.Count == 1 ? "1 élément" : rename.Plan.Items.Count + " éléments";
                var what = rename.Plan.Occurrences == 1 ? "1 lien" : rename.Plan.Occurrences + " liens";
                ShowToast(null, undone ? "Liens rendus" : "Liens mis à jour",
                    what + " dans " + where + (undone ? " visent de nouveau « " + rename.Item.Title + " »." : " visent maintenant « " + rename.Item.Title + " »."),
                    undone ? null : Ui.ActionKeys("undo") + " annule le renommage et les liens", 4);
                return;
            }
            // Les restaurations (b38) : même règle du document ouvert.
            var restore = action as History.RestoreSnapshotAction;
            var restoreParagraph = action as History.RestoreParagraphAction;
            if (restore != null || restoreParagraph != null)
            {
                var touched = restore != null ? restore.Item : restoreParagraph.Item;
                var conflict = restore != null ? restore.Conflict : restoreParagraph.Conflict;
                if (_current == touched) ReloadCurrentView();
                MarkDirty();
                _versionsPanel.Refresh();
                if (_compareWindow != null && _compareWindow.Shows(touched)) _compareWindow.Refresh();
                _versionsPanel.SetNotice(conflict
                    ? "Rien n'a été écrit : le texte avait changé entre-temps."
                    : restore != null
                        ? (undone ? "Restauration annulée." : "Version « " + restore.SnapshotLabel + " » restaurée — " + Ui.ActionKeys("undo") + " pour annuler.")
                        : (undone ? "Restauration du paragraphe annulée." : "Paragraphe restauré — " + Ui.ActionKeys("undo") + " pour annuler."));
                return;
            }
            // Un document remplacé d'un bloc (b49 : commentaires relus) :
            // la vue ouverte recharge depuis le pivot.
            var replaced = action as History.ReplaceDocumentAction;
            if (replaced != null)
            {
                if (_current == replaced.Item) ReloadCurrentView();
                MarkDirty();
                return;
            }
            var replace = action as History.ReplaceInProjectAction;
            if (replace == null) return;
            if (_current != null && replace.Touches(_current)) ReloadCurrentView();
            _binder.Rebuild();
            MarkDirty();
            var items = replace.Items.Count == 1 ? "1 item" : replace.Items.Count + " items";
            var occurrences = replace.Occurrences == 1 ? "1 occurrence" : replace.Occurrences + " occurrences";
            var notice = (undone ? "Remplacement annulé : " : "Remplacement : ") + occurrences + " dans " + items + ".";
            if (replace.Conflicts > 0)
                notice += " " + replace.Conflicts + (replace.Conflicts == 1 ? " édition sautée" : " éditions sautées")
                    + " (le texte avait changé entre-temps).";
            _searchPanel.Refresh();
            _searchPanel.SetNotice(notice);
        }

        /// <summary>Recharge la vue de l'item courant depuis le pivot, sans
        /// commit (le modèle vient d'être écrit par une action).</summary>
        private void ReloadCurrentView()
        {
            if (_current == null) return;
            _navigating = true;
            try { ShowItem(_current); }
            finally { _navigating = false; }
            UpdateInspector();
            UpdateStats();
        }

        /// <summary>Double-clic sur un résultat de la Pile (09/10) : la
        /// première occurrence du texte cherché dans cet élément, comme un
        /// résultat du panneau Recherche — sans casse ni accents, comme la Pile.</summary>
        private void OpenOccurrence(BinderItem item, string query)
        {
            if (_project == null || item == null || string.IsNullOrEmpty(query)) return;
            var targets = ProjectSearch.Collect(_project, SearchScope.Document, item, SearchKind.All, true);
            var compiled = SearchQuery.Create(query, false, false, true, false);
            SearchResult result;
            try { result = ProjectSearch.Run(targets, compiled, 1, TimeSpan.FromSeconds(2), System.Threading.CancellationToken.None); }
            catch { return; }
            if (result == null || result.Hits.Count == 0) { _binder.SelectItem(item.Id); return; }
            GoToHit(result.Hits[0]);
        }

        /// <summary>Sonde (09/10).</summary>
        public void OpenOccurrenceForProbe(BinderItem item, string query) { OpenOccurrence(item, query); }

        private void PositionOnHit(SearchHit hit)
        {
            var item = hit.Item;
            var field = hit.Field;
            if (field == null) return;
            if (item.IsCategory)
            {
                int index;
                if (item.CategoryKey == Project.KeyDictionary && field.RefId != null && int.TryParse(field.RefId, out index))
                    _dictionaryView.GoTo(index);
                return;
            }
            if (item.Kind == ItemKind.Text)
            {
                if (field.IsParagraph) _editor.GoToRange(field.ParagraphIndex, hit.Start, hit.Start + hit.Length);
                else if (field.Kind == SearchField.KindAnnotation && field.RefId != null) _editor.GoToAnnotation(field.RefId);
            }
            else if (item.Kind == ItemKind.Sheet) _sheetView.GoTo(field, hit.Start, hit.Length);
            else if (item.Kind == ItemKind.Plan) _planView.GoTo(field, hit.Start, hit.Length);
            else if (item.Kind == ItemKind.Timeline && field.RefId != null) _timelineView.SelectEvent(field.RefId); // la brique trouvée, choisie et centrée (1.2.0)
        }

        private Border BuildInspector()
        {
            var panel = new StackPanel { Margin = new Thickness(14) };

            // À l'Accueil, le Général ne montre QUE les raccourcis
            // « Commencer » (batch 43 — sortis de la carte du même nom).
            _homeStartSection = new StackPanel { IsVisible = false };
            _homeStartSection.Children.Add(new TextBlock
            {
                Text = "Commencer",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 6)
            });
            _homeStartSection.Children.Add(HomeStartButton("Nouvel écrit", Buttons.Look.Primary, delegate { _binder.NewText(null); }));
            _homeStartSheet = HomeStartButton("Nouvelle fiche", Buttons.Look.Outline, delegate { _binder.NewSheet(null); });
            _homeStartSection.Children.Add(_homeStartSheet);
            _homeStartPlan = HomeStartButton("Nouveau plan", Buttons.Look.Outline, delegate { _binder.NewPlan(null); });
            _homeStartSection.Children.Add(_homeStartPlan);
            panel.Children.Add(_homeStartSection);

            _inspTitle = new TextBlock
            {
                Foreground = Chrome.Ink,
                FontSize = 15,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            panel.Children.Add(_inspTitle);

            _inspKind = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 12)
            };
            panel.Children.Add(_inspKind);
            // Le Gros Graph (31/10, Rémi) : les outils de la Carte — disposer,
            // chercher, natures de liens, filtre par type de fiche — vivent ici,
            // en colonne, tant que la carte est devant (un nœud cliqué s'affiche
            // dessous, comme toute fiche).
            _graphSection = new ContentControl { IsVisible = false, Margin = new Thickness(0, 0, 0, 14) };
            panel.Children.Add(_graphSection);
            panel.Children.Add(BuildBatchSection()); // le Général en mode lot (1.0.3)
            panel.Children.Add(BuildGroupSection()); // une sous-catégorie de fiches, une partie de livre cliquée au tableau (25/11)
            // Une carte mentale (26/10 soir) : l'inspecteur du module — les réglages
            // de la boîte, du texte, du lien ou du groupe sélectionné — à la place
            // du synopsis.
            _moduleSection = new ContentControl { IsVisible = false, Margin = new Thickness(0, 0, 0, 10) };
            panel.Children.Add(_moduleSection);
            // Une carte (lot 12, 16/11) : son image, son monde, son échelle et ses superficies.
            _mapSection = new ContentControl { IsVisible = false, Margin = new Thickness(0, 0, 0, 10) };
            panel.Children.Add(_mapSection);
            // Une frise (1.2.0) : ses événements, la durée de la temporalité, celle de l'ère.
            _timelineSection = new ContentControl { IsVisible = false, Margin = new Thickness(0, 0, 0, 10) };
            panel.Children.Add(_timelineSection);
            // Livre ou dossier relié à un plan (batch 35) : le lien, cliquable.
            _inspPlanLink = new TextBlock
            {
                Foreground = Chrome.Accent,
                FontSize = 12,
                Margin = new Thickness(0, -8, 0, 12),
                Cursor = new Cursor(StandardCursorType.Hand),
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsVisible = false
            };
            _inspPlanLink.PointerPressed += delegate(object sender, PointerPressedEventArgs e) {
                var plan = _inspPlanLink.Tag as BinderItem;
                if (plan != null) _binder.SelectItem(plan.Id);
            };
            panel.Children.Add(_inspPlanLink);

            // État d'avancement + couleur de carte, au-dessus du Synopsis.
            _statusSection = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            _statusLabel = new TextBlock
            {
                Text = "État du texte",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _statusSection.Children.Add(_statusLabel);
            _statusCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            _statusCombo.Items.Add("—");
            foreach (var key in TextStatus.Keys)
                _statusCombo.Items.Add(TextStatus.Label(key));
            _statusCombo.SelectionChanged += delegate
            {
                if (_loadingInspector || InspectedItem == null) return;
                var index = _statusCombo.SelectedIndex;
                InspectedItem.Status = index <= 0 ? null : TextStatus.Keys[index - 1];
                MarkDirty();
                RefreshOpenCorkboards();
            };
            _statusSection.Children.Add(_statusCombo);
            _colorLabel = new TextBlock
            {
                Text = "Couleur",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 8, 0, 4),
                [ToolTip.TipProperty] = "Teinte de la barre de titre de la carte au tableau"};
            _statusSection.Children.Add(_colorLabel);
            // La pastille dans un bouton ; le clic ouvre le menu des couleurs
            // (nuancier + couleurs personnalisées du projet) — batch 43.
            _colorDot = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            var colorRow = new StackPanel { Orientation = Orientation.Horizontal };
            colorRow.Children.Add(_colorDot);
            colorRow.Children.Add(new TextBlock
            {
                Text = "▾",
                Foreground = Chrome.SoftText,
                FontSize = 9,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            _colorButton = new Button
            {
                Content = colorRow,
                Padding = new Thickness(6, 3, 6, 3),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _colorButton.Click += delegate { OpenColorMenu(); };
            _statusSection.Children.Add(_colorButton);
            panel.Children.Add(_statusSection);

            // L'OBJECTIF et la LIMITE d'un écrit (1.1.0, Rémi) : un nombre et
            // son unité (mots, signes, pages). L'objectif se remplit à mesure
            // qu'on écrit ; la limite dépassée s'écrit en rouge et cercle la
            // carte de rouge au tableau.
            _goalSection = new StackPanel { Margin = new Thickness(0, 0, 0, 10), IsVisible = false };
            _goalSection.Children.Add(InspectorLabel("Objectif du texte",
                "Le but à atteindre — en mots, en signes (espaces comprises) ou en pages", 0));
            _goalBox = GoalNumberBox();
            _goalUnit = GoalUnitBox();
            _goalSection.Children.Add(GoalRow(_goalBox, _goalUnit));
            var track = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 0) };
            _goalFillCol = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
            _goalRestCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            track.ColumnDefinitions.Add(_goalFillCol);
            track.ColumnDefinitions.Add(_goalRestCol);
            var trackBg = new Border { Background = Chrome.BarBgLight, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3) };
            Grid.SetColumnSpan(trackBg, 2);
            track.Children.Add(trackBg);
            var fill = new Border { Background = Chrome.Accent, CornerRadius = new CornerRadius(3), Tag = "goal-fill" };
            Grid.SetColumn(fill, 0);
            track.Children.Add(fill);
            Skin.Meter(fill, track, delegate { return Chrome.Accent.Color; }); // dégradé fixe sous « Museum » (25/11)
            _goalSection.Children.Add(track);
            _goalLabel = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, Tag = "goal-label" };
            _goalSection.Children.Add(_goalLabel);
            _goalSection.Children.Add(InspectorLabel("Limite du texte",
                "Le plafond à ne pas dépasser sinon on vous engueule", 8));
            _limitBox = GoalNumberBox();
            _limitUnit = GoalUnitBox();
            _goalSection.Children.Add(GoalRow(_limitBox, _limitUnit));
            _limitLabel = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, Tag = "limit-label" };
            _goalSection.Children.Add(_limitLabel);
            _goalBox.LostFocus += delegate { CommitGoal(); };
            _limitBox.LostFocus += delegate { CommitGoal(); };
            _goalUnit.SelectionChanged += delegate { CommitGoal(); };
            _limitUnit.SelectionChanged += delegate { CommitGoal(); };
            panel.Children.Add(_goalSection);

            // Les TAGS d'une fiche (1.1.0, Rémi) : des puces supprimables, un
            // champ qui en ajoute un à la fois (Entrée) ; le filtre par tag
            // de la bibliothèque les reprend.
            _tagsSection = new StackPanel { Margin = new Thickness(0, 0, 0, 10), IsVisible = false };
            _tagsSection.Children.Add(InspectorLabel("Tags",
                "Des mots libres pour retrouver la fiche (y'a un filtre en haut du tableau Fiches)", 0));
            _tagChips = new WrapPanel();
            _tagsSection.Children.Add(_tagChips);
            // Un sélecteur éditable (27/10, Rémi) : taper propose les tags déjà
            // employés dans le projet, cliquer une suggestion pose le tag aussitôt ;
            // Entrée pose ce qui est tapé.
            _tagInput = new ComboBox { IsEditable = true, PlaceholderText = "Ajouter un tag, puis Entrée", Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "tag-input" };
            Suggestions.Attach(_tagInput,
                delegate { return _project == null ? new List<string>() : SheetTags.All(_project); },
                delegate(string chosen) { _tagInput.Text = chosen; AddTagFromInput(); }, false, true);
            // La FLÈCHE (31/10, Rémi) : la liste native montre tous les tags du
            // projet (remplie à chaque rafraîchissement) ; un choix pose le tag.
            _tagInput.DropDownClosed += delegate
            {
                if (_loadingInspector || _tagInput.SelectedIndex < 0) return;
                var chosen = _tagInput.SelectedItem as string;
                _tagInput.SelectedIndex = -1;
                if (string.IsNullOrEmpty(chosen)) return;
                _tagInput.Text = chosen;
                AddTagFromInput();
            };
            _tagInput.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Return && e.Key != Key.Enter) return;
                e.Handled = true;
                AddTagFromInput();
            };
            _tagsSection.Children.Add(_tagInput);
            panel.Children.Add(_tagsSection);

            // Options d'un plan (batch 35) : le mot des nouvelles colonnes.
            _planSection = new StackPanel { Margin = new Thickness(0, 0, 0, 10), IsVisible = false };
            _planSection.Children.Add(new TextBlock
            {
                Text = "Nom des colonnes",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4),
                [ToolTip.TipProperty] = "Comment vos colonnes sont nommées par défaut (\"chapitre\" rend \"chapitre 1\", etc...)"});
            _planColumnWord = new TextBox();
            _planColumnWord.TextChanged += delegate
            {
                if (_loadingInspector || _current == null || _current.Kind != ItemKind.Plan || _current.Plan == null) return;
                var word = (_planColumnWord.Text ?? "").Trim();
                _current.Plan.ColumnWord = word.Length == 0 ? PlanInfo.DefaultColumnWord : word;
                MarkDirty();
            };
            _planSection.Children.Add(_planColumnWord);
            panel.Children.Add(_planSection);

            // Personnages présents dans un écrit (batch 47) : les fiches
            // Personnage dont un nom apparaît, les plus présentes d'abord,
            // avec leur étape d'évolution pour cet écrit s'il y en a une.
            _presenceSection = new StackPanel { Margin = new Thickness(0, 0, 0, 10), IsVisible = false };
            _presenceSection.Children.Add(new TextBlock
            {
                Text = "Personnages présents",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4),
                [ToolTip.TipProperty] = "Quels personnages sont nommés dans cet écrit"});
            _presencePanel = new StackPanel();
            _presenceSection.Children.Add(_presencePanel);
            panel.Children.Add(_presenceSection);
            panel.Children.Add(BuildScenePanel()); // la fiche de la scène du curseur (21/11)

            _synopsisLabel = new TextBlock
            {
                Text = "Synopsis",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4)
            };
            panel.Children.Add(_synopsisLabel);

            _synopsisBox = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 90,
                VerticalContentAlignment = VerticalAlignment.Top,
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto
            };
            _synopsisBox.TextChanged += OnSynopsisChanged;
            panel.Children.Add(_synopsisBox);

            _notesLabel = new TextBlock
            {
                Text = "Notes",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 4)
            };
            panel.Children.Add(_notesLabel);

            _notesBox = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 90,
                VerticalContentAlignment = VerticalAlignment.Top,
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                [ToolTip.TipProperty] = "Notes de travail — affichées en priorité sur les cartes du tableau"
            };
            _notesBox.TextChanged += OnNotesChanged;
            panel.Children.Add(_notesBox);

            // Les stats vivent repliées dans un accordion pour ne pas
            // surcharger le panneau ; l'état ouvert/fermé est un réglage de
            // l'application (persistant).
            // Objectif du livre (batch 32) : la barre de progression — orange
            // pour les chapitres présents, vert pour ceux marqués Terminé —
            // juste au-dessus des statistiques. Clic : Options du livre.
            _progressSection = new StackPanel
            {
                Margin = new Thickness(0, 14, 0, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
                [ToolTip.TipProperty] = "Objectif du livre — clic : Options du livre…",
                Background = Brushes.Transparent
            };
            // Le dessin de la barre vit dans BookProgressBar (b41, partagé
            // avec l'Accueil) ; les colonnes restent exposées aux sondes.
            _bookBar = new BookProgressBar();
            _progressLabel = _bookBar.Label;
            _progPresent = _bookBar.Present;
            _progRest = _bookBar.Rest;
            _progDone = _bookBar.Done;
            _progUndone = _bookBar.Undone;
            _progressSection.Children.Add(_bookBar);
            _paceLabel = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                IsVisible = false
            };
            _progressSection.Children.Add(_paceLabel);
            _progressSection.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) {
                if (_current != null && _current.Kind == ItemKind.Book) _binder.BookOptions(_current);
            };
            _progressSection.IsVisible = false;
            panel.Children.Add(_progressSection);

            _statsSection = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            _statsChevron = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M0,0 L4,4 0,8"),
                Stroke = Chrome.SoftText,
                StrokeThickness = 1.6,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 6, 0)
            };
            var statsHeader = new StackPanel { Orientation = Orientation.Horizontal };
            statsHeader.Children.Add(_statsChevron);
            statsHeader.Children.Add(new TextBlock
            {
                Text = "Statistiques",
                Foreground = Chrome.SoftText,
                FontSize = 12
            });
            var statsToggle = new Border
            {
                Background = Brushes.Transparent, // hit-test sur toute la ligne
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = statsHeader
            };
            statsToggle.PointerPressed += delegate(object sender, PointerPressedEventArgs e) {
                AppSettings.StatsExpanded = !AppSettings.StatsExpanded;
                AppSettings.Save();
                ApplyStatsExpansion();
            };
            _statsSection.Children.Add(statsToggle);

            _inspStats = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(10, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            _statsSection.Children.Add(_inspStats);
            ApplyStatsExpansion();
            panel.Children.Add(_statsSection);

            _linksLabel = new TextBlock
            {
                Text = "Liens",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, 14, 0, 4)
            };
            panel.Children.Add(_linksLabel);
            _linksPanel = new StackPanel();
            panel.Children.Add(_linksPanel);

            _inspDates = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 11,
                Margin = new Thickness(0, 14, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            panel.Children.Add(_inspDates);

            // Livre : Métadonnées et Publication (batch 32) ont quitté
            // l'inspecteur pour deux onglets du rail (batch 39).

            return new Border
            {
                [!Border.BackgroundProperty] = Skin.SidePanelBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = new ScrollViewer
                {
                    [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                    Content = panel
                }
            };
        }

        private Control BuildStatusBar()
        {
            var bar = new Border
            {
                [!Border.BackgroundProperty] = Skin.BarBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(10, 2, 10, 2)
            };
            DockPanel.SetDock(bar, Dock.Bottom);

            var dock = new DockPanel { MinHeight = 20 }; // la hauteur du curseur de zoom, même quand il est caché (07/10)

            // Zoom control, rightmost: − 100 % + (Ctrl+molette works too).
            _zoomPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(14, 0, 0, 0)
            };
            var zoomPanel = _zoomPanel;
            // Réinitialiser (flèche qui tourne — l'icône « arrow-counter-
            // clockwise » de Rémi, 14/09) + curseur 50–300 % (batch 34).
            var reset = new Button
            {
                Width = 22,
                Height = 20,
                Padding = new Thickness(0),
                Focusable = false,
                [ToolTip.TipProperty] = "Revenir à 100 %",
                Content = Icons.Make("arrow-counter-clockwise", 13, Chrome.Ink)
            };
            reset.Click += delegate { ApplyZoom(100); };
            _zoomSlider = new Slider
            {
                Minimum = 50,
                Maximum = 300,
                Value = AppSettings.Zoom,
                TickFrequency = 10,
                IsSnapToTickEnabled = true,
                LargeChange = 10,
                SmallChange = 10,
                Width = 120,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 4, 0),
                [ToolTip.TipProperty] = "Zoom de la page (" + Ui.CommandKey + "+molette)",
                Focusable = false
            };
            _zoomSlider.ValueChanged += delegate
            {
                if (_syncingZoom) return;
                ApplyZoom(_zoomSlider.Value);
            };
            _zoomLabel = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 44,
                TextAlignment = TextAlignment.Center,
                [ToolTip.TipProperty] = "Zoom de la page (" + Ui.CommandKey + "+molette) — double-clic : 100 %",
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            _zoomLabel.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (e.ClickCount == 2) ApplyZoom(100);
            };
            zoomPanel.Children.Add(reset);
            zoomPanel.Children.Add(_zoomSlider);
            zoomPanel.Children.Add(_zoomLabel);
            DockPanel.SetDock(zoomPanel, Dock.Right);
            dock.Children.Add(zoomPanel);
            _statusDock = dock;
            AttachTimelineZoom();
            AttachTemplateZoom();

            // L'objectif de session (à droite, avant le zoom) — le chemin du
            // fichier n'est plus affiché (07/10, demande de Rémi).
            _statusGoal = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0)
            };
            DockPanel.SetDock(_statusGoal, Dock.Right);
            dock.Children.Add(_statusGoal);

            // Les polices manquantes (07/10) : une pastille rouge et le compte,
            // à gauche de tout ; clic = le dialogue des remplacements. Une fois
            // toutes remplacées, la pastille s'apaise mais reste cliquable.
            _fontAlertDot = new Border
            {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(4),
                Background = Chrome.Danger, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            _fontAlertText = new TextBlock { Foreground = Chrome.Ink, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var alertRow = new StackPanel { Orientation = Orientation.Horizontal };
            alertRow.Children.Add(_fontAlertDot);
            alertRow.Children.Add(_fontAlertText);
            _fontAlert = new Border
            {
                Child = alertRow,
                Background = Brushes.Transparent,
                Padding = new Thickness(0, 0, 14, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
                IsVisible = false,
                VerticalAlignment = VerticalAlignment.Center
            };
            _fontAlert.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                if (e.InitialPressMouseButton == MouseButton.Left) ShowFontSubstitutions();
            };
            DockPanel.SetDock(_fontAlert, Dock.Left);
            dock.Children.Add(_fontAlert);

            // De gauche à droite (07/10) : mots · signes EC, PAGES du document
            // (en gras), pagination totale du livre quand l'écrit en fait partie.
            _statusRight = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_statusRight, Dock.Left);
            dock.Children.Add(_statusRight);

            _statusPages = new TextBlock
            {
                Foreground = Chrome.Ink,
                FontWeight = FontWeight.SemiBold,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0)
            };
            DockPanel.SetDock(_statusPages, Dock.Left);
            dock.Children.Add(_statusPages);

            _statusBook = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0)
            };
            DockPanel.SetDock(_statusBook, Dock.Left);
            dock.Children.Add(_statusBook);

            // Le préchauffage de l'ouverture (batch 30), VISIBLE MAIS
            // DISCRET — même doctrine que le différé : une ligne d'état,
            // jamais un modal, jamais un sablier.
            _statusWarmup = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                FontStyle = FontStyle.Italic,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0),
                IsVisible = false
            };
            DockPanel.SetDock(_statusWarmup, Dock.Right);
            dock.Children.Add(_statusWarmup);

            dock.Children.Add(new Border()); // le reste de la ligne, vide (le dernier enfant d'un DockPanel remplit)

            bar.Child = dock;
            return bar;
        }

        private void OnMarksToggled(bool visible)
        {
            AppSettings.ShowFormattingMarks = visible;
            _editor.SetFormattingMarks(visible);
            _sheetView.SetFormattingMarks(visible);
            AppSettings.Save();
        }

        /// <summary>Sets the page zoom (both editors), clamped to 50–300 %.</summary>
        private void ApplyZoom(double percent)
        {
            // Une carte mentale à l'écran (26/10) : le curseur règle la toile
            // (20-400 %), sans toucher au zoom des pages.
            if (MindMapZoomShown)
            {
                percent = Math.Max(20, Math.Min(400, Math.Round(percent / 10) * 10));
                _mindMapEditor.SetZoom(percent);
                ShowZoom(percent);
                return;
            }
            percent = Math.Max(50, Math.Min(300, Math.Round(percent / 10) * 10));
            _splitZoomed = false; // l'auteur a choisi son zoom : la vue scindée ne le rétablira pas à sa place
            AppSettings.Zoom = percent;
            _editor.SetZoom(percent / 100.0);
            _sheetView.SetZoom(percent / 100.0);
            ShowZoom(percent);
            AppSettings.Save();
        }

        private bool MindMapZoomShown
        {
            get { return _mindMapHost != null && _mindMapHost.IsVisible && _mindMapEditor != null; }
        }

        /// <summary>Le curseur et l'étiquette montrent ce zoom, sans le réappliquer.</summary>
        private void ShowZoom(double percent)
        {
            if (_zoomLabel == null) return;
            _zoomLabel.Text = percent.ToString("0") + " %";
            if (_zoomSlider != null && Math.Abs(_zoomSlider.Value - percent) > 0.01)
            {
                _syncingZoom = true;
                try { _zoomSlider.Value = percent; } finally { _syncingZoom = false; }
            }
        }

        /// <summary>Le curseur de zoom suit la vue : visible pour les pages et les
        /// cartes mentales, bornes et valeur de la vue montrée.</summary>
        private DockPanel _statusDock;

        /// <summary>Le zoom de la frise (− + « Tout voir ») prend, dans la barre d'état, la place
        /// du zoom des pages (2.0.0, Rémi : le zoom est toujours en bas à droite). Appelé quand la
        /// barre d'état puis la vue des frises existent — dans un ordre ou dans l'autre.</summary>
        private void AttachTimelineZoom()
        {
            if (_statusDock == null || _timelineView == null) return;
            var zoom = _timelineView.ZoomControls;
            if (zoom.Parent != null) return;
            // Un hôte : la visibilité de la vue commande la sienne, sans toucher à celle que la vue règle elle-même (calendrier, liste).
            var host = new Border { Child = zoom };
            host.IsVisible = _timelineView.IsVisible;
            DockPanel.SetDock(host, Dock.Right);
            _statusDock.Children.Insert(0, host);
            Ui.OnVisibilityChanged(_timelineView, delegate { host.IsVisible = _timelineView.IsVisible; });
        }

        /// <summary>Le zoom d'un gabarit de pages (2.1.0, 28/12), à la même place.</summary>
        private void AttachTemplateZoom()
        {
            if (_statusDock == null || _templateView == null) return;
            var zoom = _templateView.ZoomControls;
            if (zoom.Parent != null) return;
            var host = new Border { Child = zoom };
            host.IsVisible = _templateView.IsVisible;
            DockPanel.SetDock(host, Dock.Right);
            _statusDock.Children.Insert(0, host);
            Ui.OnVisibilityChanged(_templateView, delegate { host.IsVisible = _templateView.IsVisible; });
        }
        internal TemplateView TemplateViewForProbe { get { return _templateView; } }

        private void SyncZoomForView()
        {
            if (_zoomPanel == null || _zoomSlider == null) return;
            bool map = MindMapZoomShown;
            _zoomPanel.IsVisible = _editor.IsVisible || map;
            _syncingZoom = true;
            try
            {
                _zoomSlider.Minimum = map ? 20 : 50;
                _zoomSlider.Maximum = map ? 400 : 300;
            }
            finally { _syncingZoom = false; }
            ShowZoom(map ? _mindMapEditor.Zoom : AppSettings.Zoom);
        }

        // ============================================================= project lifecycle

        /// <summary>Installe un projet dans la fenêtre, l'anneau d'activité
        /// visible pendant (0.50.0) — le travail est synchrone.</summary>
        private void LoadProject(Project project, string path)
        {
            _busy.Run(delegate { LoadProjectCore(project, path); });
        }

        private void LoadProjectCore(Project project, string path)
        {
            // Les écrans basculés de l'ancien projet ne se rembobinent pas dans le nouveau.
            _navBack.RemoveAll(delegate(NavStep step) { return step.Id == null; });
            _navForward.Clear();
            CloseSplit(); // le volet scindé appartient au projet qu'on quitte (21/11)
            // Les styles globaux (22/09) : le projet se met d'accord avec les
            // réglages avant que quiconque lise sa feuille. S'il a POUSSÉ ses
            // styles vers les réglages, il est marqué modifié : son empreinte
            // doit atteindre le .plot, sans quoi il repousserait à chaque
            // ouverture (revue 22/09). Tirer ne salit pas : relire n'est pas
            // modifier, et tirer à nouveau est sans effet.
            GlobalStyles.Sync(project);
            // Les polices incorporées du projet (04/12) : le moteur les sert dès la première composition,
            // avant celles du poste. Un projet qui n'en emporte pas remet le moteur sur le poste seul.
            ProjectFontStore.Use(project);
            _project = project;
            _path = path;
            RelationKinds.Active = project.RelationSchema; // les natures de relation du projet (1.1.0)
            RememberDisk(path, project.SaveId); // la référence du disque (1.0.3)
            AcquireLock(path);                  // « ce projet est ouvert sur … »
            _current = null; _inspected = null; _inspectedGroup = null; _inspectedCategory = null;
            _dirty = false;
            CodeModuleHost.Instance.NotifyProjectChanged(); // un autre projet : les liens des cartes se relisent (26/10 soir)
            _readOnlyBanner.IsVisible = project.ReadOnlyNewerFormat
                ? true : false;
            _history.Clear();
            _wordCache.Clear();
            _pageCountCache.Clear();
            _sessionGoal = 0;
            ResetSprint();
            _editor.SetStyleSheet(project.Styles);
            _stylesBefore = project.Styles.Clone(); // la base des points d'annulation de styles (28/09)
            _editor.SetProject(project);
            _editor.ApplyPageSetup(project.Page);
            _editor.Clear();
            _sheetView.SetStyleSheet(project.Styles);
            _sheetView.SetProject(project);
            _sheetView.ApplyPageSetup(project.Page);
            _sheetView.Clear();
            _searchPanel.SetProject(project);
            _versionsPanel.SetProject(project);
            if (_compareWindow != null) _compareWindow.Close();
            _mediaView.Clear();
            _corkboard.Clear();
            CloseJournal(); // la fenêtre du journal ne survit pas au projet (25/11)
            _journalView.Clear();
            _pinnedPanel.SetProject(project, project.Styles);
            _binder.ExpansionKey = IsTutorialPath(path) ? null : path; // la Pile dépliée telle que laissée (31/10)
            _binder.LoadProject(project, _history);
            _dictionaryView.Load(project); // le Lexique du rail édite par lui (18/09)
            _lexiconPanel.Show(null, true);
            _lexiconShown = false;
            ResolveSidePin();
            BeginRecovery(); // la session de secours (18/09)
            // Chauffe le cache de mots : les comptes existants deviennent la
            // référence des deltas du journal (rien n'est crédité à l'ouverture).
            ProjectWords();
            ShowItem(null);
            UpdateRecentMenu();
            UpdateTitle();
            UpdateStats();
            UpdateInspector();
            if (GlobalStyles.LastSyncPushed) MarkDirty();
            // Batch 30 : les textes se préparent dès l'ouverture, par
            // tranches oisives — le premier clic sur un chapitre est chaud.
            StartTextWarmup();
            _linkNoticeKey = null;
            Ui.Post(DispatcherPriority.Background, new Action(CheckImageLinks)); // des fichiers liés ont-ils changé depuis la dernière fois ? (lot E, 07/12)
            try { _lastSavedBytes = path != null && File.Exists(path) ? new FileInfo(path).Length : 0; }
            catch (IOException) { _lastSavedBytes = 0; }
            ScheduleAchievementCheck();
            // Sélection initiale (batch 41) : le dernier item ouvert encore
            // valide (existant, hors Corbeille), sinon l'Accueil — un projet
            // neuf montre le tableau de bord, un roman rouvert son chapitre.
            // Par le chemin normal (rail, inspecteur, colonne de droite),
            // mais SANS réécrire la date du récent (A2) : le drapeau couvre
            // la restauration.
            var recents = Recents.Valid(project);
            var first = recents.Count > 0
                ? project.FindById(recents[0].ItemId)
                : project.Category(Project.KeyHome);
            // Les onglets enregistrés (1.1.0, v42) reprennent leur rangée ;
            // l'élément de l'onglet actif passe devant le dernier récent.
            first = TabsRestore(project, first);
            if (first != null)
            {
                _restoringSelection = true;
                try { _binder.SelectItem(first.Id); }
                finally { _restoringSelection = false; }
            }
        }

        /// <summary>Renomme le projet — le crayon à côté du nom, à l'Accueil
        /// (batch 43). Le nom choisi prime désormais sur le nom du fichier.</summary>
        private async void RenameProject()
        {
            if (_project == null) return;
            var answer = await InputDialog.Ask(this, "Renommer le projet", "Nom du projet :", _project.Name);
            if (answer == null || answer.Trim().Length == 0) return;
            _project.Name = answer.Trim();
            MarkDirty();
            UpdateTitle();
            _homeView.Refresh();
            UpdateInspector();
        }

        /// <summary>Le nom du fichier ne s'impose plus au projet (batch 43) :
        /// un nom choisi par l'utilisateur (manifeste « name ») prime ; le nom
        /// du fichier ne sert que de repli au défaut « Sans titre ».</summary>
        private static void AdoptFileName(Project project, string path)
        {
            if (string.IsNullOrEmpty(project.Name) || project.Name == "Sans titre")
                project.Name = System.IO.Path.GetFileNameWithoutExtension(path);
        }

        /// <summary>Un .plot que le SYSTÈME demande d'ouvrir (macOS : double-clic
        /// dans le Finder, 1.0.3-patch-b) : avant que la fenêtre soit chargée,
        /// il attend comme l'argument de la ligne de commande ; après, le
        /// projet en cours est confirmé (enregistrer ?) puis remplacé.</summary>
        public async void OpenFromSystem(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            // Un .plot seulement (07/10) : AppKit relaie AUSSI comme « fichier à
            // ouvrir » tout argument de la ligne de commande qui désigne un
            // fichier existant — « --settings réglages.json » d'une sonde ou
            // d'une capture ouvrait le JSON comme projet et proposait son .bak.
            // Un fichier de relecture (02/12) : le mode relecture, dans sa fenêtre, à côté du projet ouvert.
            if (string.Equals(System.IO.Path.GetExtension(path), BetaFile.Extension, StringComparison.OrdinalIgnoreCase))
            {
                OpenReviewFromSystem(path); // seule si aucun projet n'est ouvert (macOS, 03/12), à côté sinon
                return;
            }
            if (!string.Equals(System.IO.Path.GetExtension(path), PlotFile.Extension, StringComparison.OrdinalIgnoreCase)) return;
            if (!IsLoaded) { PendingOpen = path; return; }
            LeaveReviewOnly(); // la coquille cachée derrière une relecture seule revient pour le projet
            if (!await ConfirmDiscard()) return;
            OpenFile(path);
        }

        public void OpenFile(string path)
        {
            // Un verrou étranger vivant (1.0.3) : on demande avant de lire.
            if (PlotLock.Probe(path) != null) { OpenFileAfterLock(path); return; }
            OpenFileCore(path);
        }

        private async void OpenFileAfterLock(string path)
        {
            if (await ConfirmForeignLock(path)) OpenFileCore(path);
        }

        private void OpenFileCore(string path)
        {
            _busy.Begin();
            _busy.Pump();
            try
            {
                var warnings = new List<string>();
                var project = PlotFile.Load(path, warnings);
                InstallOpened(project, path, warnings);
            }
            catch (Exception error)
            {
                TryRecoverFromBackup(path, error);
            }
            finally { _busy.End(); }
        }

        /// <summary>L'ouverture depuis l'accueil (14/09) : la lecture du .plot
        /// (la part longue d'un gros projet) se fait HORS du fil d'interface,
        /// pour que l'indicateur de chargement de l'accueil vive ; le projet
        /// est ensuite installé sur le fil d'interface, comme OpenFile.
        /// PlotFile et le modèle ne touchent à rien de WPF. « finished » est
        /// toujours appelé, réussite ou non — l'accueil regarde HasProjectPath.</summary>
        public async void OpenFileInBackground(string path, Action finished)
        {
            // Un verrou étranger vivant (1.0.3) : on demande avant de lire —
            // la boîte appartient à l'accueil, qui attend « finished ».
            if (!await ConfirmForeignLock(path)) { if (finished != null) finished(); return; }
            var warnings = new List<string>();
            _busy.Begin(); // rendu dans le BeginInvoke ci-dessous, réussite ou non
            System.Threading.Tasks.Task.Factory
                .StartNew(delegate { return PlotFile.Load(path, warnings); })
                .ContinueWith(delegate(System.Threading.Tasks.Task<Project> done)
                {
                    var failure = done.Exception == null ? null : done.Exception.GetBaseException();
                    var project = failure == null ? done.Result : null;
                    Ui.Post(DispatcherPriority.Background, new Action(delegate
                    {
                        try
                        {
                            if (failure != null) TryRecoverFromBackup(path, failure);
                            else InstallOpened(project, path, warnings);
                        }
                        catch (Exception error)
                        {
                            TryRecoverFromBackup(path, error);
                        }
                        finally { _busy.End(); }
                        if (finished != null) finished();
                    }));
                });
        }

        /// <summary>Le projet lu : installé, ajouté aux récents, l'accueil
        /// relâché, le .tmp orphelin nettoyé, les réserves montrées.</summary>
        private void InstallOpened(Project project, string path, List<string> warnings)
        {
            // Une COPIE HORODATÉE ouverte directement (1.1.0, 30/10) : elle
            // n'est pas modifiée sur place — le projet repris n'a pas de
            // chemin, Enregistrer demandera où, et le nom est celui du projet
            // d'origine, sans la date.
            if (Backups.IsBackupName(path))
            {
                project.Name = Backups.ProjectNameOf(path) ?? project.Name;
                project.DiskIndex = null;
                LoadProject(project, null);
                if (_welcome != null) _welcome.Release();
                _dirty = true;
                UpdateTitle();
                var date = Backups.DateOf(path);
                warnings.Insert(0, "Vous ouvrez une copie de sauvegarde" + (date == null ? "" : " du " + date.Value.ToString("dd/MM/yyyy HH:mm"))
                    + ". Elle n'est pas modifiée sur place : Fichier › Enregistrer demandera où enregistrer le projet repris.");
                MessageDialog.Show(this, string.Join("\n\n— ", warnings.ToArray()), AppName, MessageButtons.OK, MessageIcon.Information);
                return;
            }
            AdoptFileName(project, path);
            LoadProject(project, path);
            // Un projet est ouvert : l'accueil (13/09) se retire — quel
            // que soit le chemin qui a mené ici (tuile, sonde, argument).
            if (_welcome != null) _welcome.Release();
            RememberRecent(path, project);
            AppSettings.Save();
            UpdateRecentMenu();

            // Un .tmp orphelin signale une sauvegarde interrompue (crash en
            // pleine écriture). Le .plot est resté intact — l'écriture est
            // atomique — mais le débris ne doit pas rester en silence.
            var orphan = path + ".tmp";
            if (File.Exists(orphan))
            {
                try { File.Delete(orphan); } catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                warnings.Insert(0, "Une sauvegarde précédente a été interrompue "
                    + "(fichier temporaire « .tmp » retrouvé, maintenant supprimé). "
                    + "Le projet ouvert est la dernière sauvegarde complète.");
            }

            if (warnings.Count > 0)
                MessageDialog.Show(this,
                    "Le projet s'est ouvert, avec des réserves :\n\n— "
                    + string.Join("\n— ", warnings.ToArray()),
                    AppName, MessageButtons.OK, MessageIcon.Warning);
        }

        /// <summary>The .plot itself is unreadable: offer the rolling .bak
        /// (written at every successful save), then the timestamped copies
        /// from the newest down (1.1.0, 30/10), before giving up.</summary>
        private async void TryRecoverFromBackup(string path, Exception error)
        {
            var bak = path + ".bak";
            var candidates = new List<string>();
            if (File.Exists(bak)) candidates.Add(bak);
            foreach (var copy in Backups.List(path)) candidates.Add(copy.Path);
            if (candidates.Count == 0)
            {
                MessageDialog.Show(this,
                    "Impossible d'ouvrir le projet :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Error);
                return;
            }
            var first = candidates[0];
            var answer = MessageDialog.Show(this,
                "Impossible d'ouvrir le projet :\n" + error.Message + "\n\n"
                + "Une copie de secours existe (" + DescribeCopy(first, bak) + ")"
                + (candidates.Count > 1 ? ", et " + (candidates.Count - 1) + " copie" + (candidates.Count > 2 ? "s" : "") + " horodatée" + (candidates.Count > 2 ? "s" : "") + " plus ancienne" + (candidates.Count > 2 ? "s" : "") : "")
                + ".\nL'ouvrir à la place ?",
                AppName, MessageButtons.YesNo, MessageIcon.Warning);
            if (await answer != MessageResult.Yes) return;
            Exception last = null;
            foreach (var candidate in candidates)
            {
                try
                {
                    var warnings = new List<string>();
                    var project = PlotFile.Load(candidate, warnings);
                    AdoptFileName(project, path);
                    // Le projet vit sous son chemin normal : le prochain Ctrl+S
                    // remplacera le .plot corrompu. Marqué modifié pour que la
                    // fermeture propose cet enregistrement.
                    LoadProject(project, path);
                    _dirty = true;
                    UpdateTitle();
                    if (candidate != first)
                        warnings.Insert(0, "La copie la plus récente était illisible elle aussi ; c'est une copie plus ancienne qui s'est ouverte ("
                            + DescribeCopy(candidate, bak) + ").");
                    if (warnings.Count > 0)
                        MessageDialog.Show(this,
                            "La copie de secours s'est ouverte, avec des réserves :\n\n— "
                            + string.Join("\n— ", warnings.ToArray()),
                            AppName, MessageButtons.OK, MessageIcon.Warning);
                    return;
                }
                catch (Exception bakError) { last = bakError; }
            }
            MessageDialog.Show(this,
                (candidates.Count > 1 ? "Les copies de secours sont illisibles elles aussi :\n" : "La copie de secours est illisible elle aussi :\n") + (last == null ? "" : last.Message),
                AppName, MessageButtons.OK, MessageIcon.Error);
        }

        private static string DescribeCopy(string candidate, string bak)
        {
            if (candidate == bak)
                return "dernier enregistrement réussi, du " + File.GetLastWriteTime(bak).ToString("dd/MM/yyyy HH:mm");
            var date = Backups.DateOf(candidate) ?? File.GetLastWriteTime(candidate);
            return "copie horodatée du " + date.ToString("dd/MM/yyyy HH:mm");
        }

        /// <summary>« Ouvrir le dossier des sauvegardes » (Fichier, 1.1.0,
        /// 30/10) : les copies horodatées du projet ouvert, dans l'explorateur.</summary>
        private void OpenBackupFolder()
        {
            if (_path == null) return;
            var folder = Backups.FolderFor(_path);
            if (!Directory.Exists(folder))
            {
                MessageDialog.Show(this,
                    "Aucune copie horodatée pour l'instant : la première viendra au prochain enregistrement"
                    + (AppSettings.BackupsEnabled ? "." : " — les copies sont désactivées (Préférences › Projet › Sauvegardes)."),
                    "Sauvegardes", MessageButtons.OK, MessageIcon.Information);
                return;
            }
            try { AppPlatform.OpenWithShell(folder); }
            catch (Exception ex)
            {
                MessageDialog.Show(this, "Le dossier des sauvegardes n'a pas pu être ouvert :\n" + ex.Message,
                    "Sauvegardes", MessageButtons.OK, MessageIcon.Warning);
            }
        }

        private async void DoNew()
        {
            if (!await ConfirmDiscard()) return;
            var fresh = await ProjectTemplateDialog.Ask(this); // vide, ou bâti sur un modèle s'il y en a (21/11)
            if (fresh == null) return;
            LoadProject(fresh, null);
        }

        internal string ProjectPathForPreferences { get { return _path; } }
        internal void CommitForPreferences() { CommitActive(); }

        // ============================================================= accueil (13/09)

        private WelcomeWindow _welcome;
        private Border _welcomeVeil;
        private Control _shellRoot;

        /// <summary>Vrai quand un projet ENREGISTRÉ est ouvert — l'accueil
        /// s'en sert pour savoir si l'ouverture a réussi.</summary>
        public bool HasProjectPath { get { return _path != null; } }

        /// <summary>Montre l'accueil par-dessus une fenêtre vide et
        /// désactivée ; tout revient quand il se retire.</summary>
        /// <summary>Le voile de l'accueil, posé : l'image de fond, l'interface
        /// éteinte dessous. Dès la construction quand on part sans projet (1.1.0 :
        /// plus de « flash » de l'application vide avant l'accueil), et par ShowWelcome.</summary>
        private void ShowVeil()
        {
            // Un peu de couleur au démarrage (13/09) : assets/background.jpg
            // à côté de l'exe, en remplissage proportionnel derrière
            // l'accueil — son centre est blanc, l'accueil le recouvre.
            // Absent ou illisible : le voile blanc cassé, simplement.
            var background = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                System.IO.Path.Combine("assets", "background.jpg"));
            if (File.Exists(background) && !(_welcomeVeil.Background is ImageBrush))
            {
                try
                {
                    var image = new Bitmap(background);
                    _welcomeVeil.Background = new ImageBrush(image)
                    {
                        Stretch = Stretch.UniformToFill,
                        AlignmentX = AlignmentX.Center,
                        AlignmentY = AlignmentY.Center
                    };
                }
                catch { }
            }
            _welcomeVeil.IsVisible = true;
            _shellRoot.IsEnabled = false;
        }

        private void HideVeil()
        {
            _welcomeVeil.IsVisible = false;
            _shellRoot.IsEnabled = true;
        }

        /// <summary>Sonde (29/10) : la coquille réactivée (le voile de l'accueil
        /// de la démo désactive tout dessous — les états « grisé » du ruban ne
        /// se lisent qu'une coquille active).</summary>
        internal void HideVeilForProbe() { HideVeil(); }

        public void ShowWelcome()
        {
            if (_welcome != null) return;
            ShowVeil();
            _welcome = new WelcomeWindow(this);
            // Un clic sur le voile (hors du papier de l'accueil) ramène
            // l'accueil devant — sans propriétaire, la coquille passait
            // par-dessus et cachait le seul écran utilisable (27/09).
            EventHandler<PointerPressedEventArgs> raise = delegate { if (_welcome != null) _welcome.Activate(); };
            _welcomeVeil.PointerPressed += raise;
            _welcome.Closed += delegate
            {
                _welcomeVeil.PointerPressed -= raise;
                _welcome = null;
                HideVeil();
                // Une mise à jour préparée pendant l'accueil, pas encore proposée
                // par un toast (le statut de l'accueil le disait) : le toast
                // maintenant, dans la coquille — sauf si l'app se ferme (02/10).
                if (_preparedUpdate != null && !_updateToastShown && IsVisible) OfferPreparedUpdate(_preparedUpdate);
            };
            // PROPRIÉTAIRE : la fenêtre d'accueil reste au-dessus de la
            // coquille (fenêtre possédée), comme Owner = shell en WPF.
            _welcome.Show(this);
        }

        /// <summary>La tuile « + » de l'accueil : un projet n'existe qu'une
        /// fois enregistré quelque part — le dialogue d'enregistrement
        /// d'abord, le projet vide ensuite, écrit sur-le-champ.</summary>
        public async Task<bool> NewProjectWithSaveDialog()
        {
            var dialogPath = await Ui.PickSaveFile(this, "Enregistrer le nouveau projet", PlotFile.SaveFilter, "Sans titre" + PlotFile.Extension);
            if (dialogPath == null) return false;
            var fresh = await ProjectTemplateDialog.Ask(this); // vide, ou bâti sur un modèle s'il y en a (21/11)
            if (fresh == null) return false;
            return await CreateProjectAt(fresh, dialogPath);
        }

        /// <summary>Le projet neuf, ouvert et écrit à cet endroit. L'écriture
        /// tourne sur un fil de fond (01/10) : on l'ATTEND avant de juger —
        /// regarder le disque tout de suite voyait « pas de fichier », rendait
        /// faux, et l'accueil restait devant un projet pourtant créé (21/11, Rémi).</summary>
        internal async Task<bool> CreateProjectAt(Project fresh, string dialogPath)
        {
            LoadProject(fresh, null);
            _path = dialogPath;
            AdoptPath(_path); // verrou et référence du disque suivent (1.0.3)
            AdoptFileName(_project, _path);
            SaveProject(false, true); // le sélecteur a déjà fait confirmer un remplacement
            await SaveCompletion();
            if (!File.Exists(_path)) { _path = null; UpdateTitle(); return false; }
            if (_binder.ExpansionKey == null && !IsTutorialPath(_path)) { _binder.ExpansionKey = _path; _binder.RememberExpansion(); } // un projet neuf enregistré : la Pile se retient désormais
            RememberRecent(_path, _project);
            AppSettings.Save();
            UpdateRecentMenu();
            UpdateTitle();
            return true;
        }

        /// <summary>Aide → Vérifier les mises à jour (standard de la famille
        /// Stargazer) : la vérification en fond, puis le verdict — et
        /// l'installation sur place si une version est publiée.</summary>
        // ============================================================= mises à jour

        private Updater.Prepared _preparedUpdate; // téléchargée au lancement, prête à poser (01/10)
        private MenuItem _updatesMenu;
        private bool _updateCheckRunning;
        private bool _updateToastShown;          // le toast « prête » n'est montré qu'une fois par lancement (02/10)
        private Updater.Check _lastUpdateCheck;  // le dernier verdict de GitHub (02/10), lu par l'accueil
        private Updater.Check _lastBetaCheck;    // le verdict beta (13/10) : la seconde ligne de l'accueil, rien d'autre

        /// <summary>Ce que l'accueil affiche au pied (02/10) : le verdict de
        /// la dernière vérification (null tant qu'elle n'a pas répondu).</summary>
        public Updater.Check LastUpdateCheck { get { return _lastUpdateCheck; } }
        /// <summary>Vrai pendant que GitHub est interrogé (« vérification… »).</summary>
        public bool UpdateCheckRunning { get { return _updateCheckRunning; } }
        /// <summary>Vrai quand la mise à jour est téléchargée et déballée.</summary>
        public bool UpdatePrepared { get { return _preparedUpdate != null; } }
        /// <summary>Vrai quand le lancement ne vérifie jamais (sonde, démo, capture).</summary>
        public bool UpdateCheckSkipped { get { return _launch != null && _launch.Isolated; } }
        /// <summary>La beta en cours (13/10), null tant que GitHub n'a pas
        /// répondu : l'accueil en fait sa seconde ligne. Ni toast, ni menu
        /// Aide — la beta ne se télécharge que par cette ligne.</summary>
        public Updater.Check LastBetaCheck { get { return _lastBetaCheck; } }
        /// <summary>Levé sur le fil UI à chaque pas : vérification lancée,
        /// verdict reçu, mise à jour prête. L'accueil s'y abonne.</summary>
        public event Action UpdateStateChanged;

        private void RaiseUpdateState()
        {
            var handler = UpdateStateChanged;
            if (handler != null) handler();
        }

        /// <summary>La vérification SILENCIEUSE du lancement (01/10) : quelques
        /// secondes après l'ouverture, GitHub est interrogé sur un fil de
        /// fond ; le verdict remonte aussitôt à l'accueil (« Vous êtes à jour »
        /// ou « Nouvelle version X disponible », 02/10) ; s'il y a plus récent,
        /// l'archive est téléchargée et déballée tranquillement, puis un toast
        /// propose d'installer et le menu Aide porte un point ●. Rien ne se dit
        /// si le réseau manque. Jamais en sonde, démo ou capture (lancements
        /// isolés).</summary>
        private void ScheduleUpdateCheck()
        {
            if (UpdateCheckSkipped) return;
            // La fenêtre de lancement a déjà posé la question (04/12) : le verdict est lu tout de suite,
            // l'accueil le montre dès sa première image — plus de trois secondes d'attente, plus de
            // « vérification… » qui arrive pendant que l'on ouvre déjà un projet.
            var early = EarlyUpdate;
            EarlyUpdate = null;
            if (early != null) { RunLaunchUpdateCheck(early); return; }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += delegate
            {
                timer.Stop();
                RunLaunchUpdateCheck(null);
            };
            timer.Start();
        }

        /// <summary>Les deux questions du lancement (la dernière release, la beta en cours), posées À
        /// L'AVANCE par la fenêtre de lancement, chacune sur son fil — elles ne lèvent jamais d'exception.</summary>
        internal sealed class EarlyChecks
        {
            public System.Threading.Tasks.Task<Updater.Check> Main, Beta;
            public System.Threading.Tasks.Task All;
        }

        /// <summary>Ce que la fenêtre de lancement a lancé, à reprendre par la vérification du lancement.</summary>
        internal static EarlyChecks EarlyUpdate;

        internal static EarlyChecks StartEarlyUpdateCheck()
        {
            var version = AppVersion;
            var early = new EarlyChecks();
            early.Main = System.Threading.Tasks.Task.Run(delegate { return Updater.Run(version); });
            early.Beta = System.Threading.Tasks.Task.Run(delegate { return Updater.RunBeta(version); });
            early.All = System.Threading.Tasks.Task.WhenAll(early.Main, early.Beta);
            EarlyUpdate = early;
            return early;
        }

        private void RunLaunchUpdateCheck(EarlyChecks early)
        {
            var version = AppVersion;
            if (_updateCheckRunning || _preparedUpdate != null) return;
            _updateCheckRunning = true;
            RaiseUpdateState();
            CheckModuleUpdates(); // les DLC installés, en même temps (26/10, Mental-O)
            System.Threading.Tasks.Task.Factory.StartNew(delegate
            {
                var check = early != null ? early.Main.Result : Updater.Run(version);
                Ui.Post(DispatcherPriority.Background, new Action(delegate
                {
                    _lastUpdateCheck = check;
                    RaiseUpdateState();
                }));
                // La beta (13/10), dans la foulée : une seconde requête,
                // son verdict sur la seconde ligne de l'accueil — jamais
                // téléchargée d'avance.
                var beta = early != null ? early.Beta.Result : Updater.RunBeta(version);
                Ui.Post(DispatcherPriority.Background, new Action(delegate
                {
                    _lastBetaCheck = beta;
                    RaiseUpdateState();
                }));
                if (!check.Available || check.Latest == null) return null;
                // Le téléchargement et le déballage (60 Mo) sous la priorité normale (04/12) : ils ne
                // disputent pas le processeur à l'application que l'on est déjà en train d'utiliser.
                var thread = System.Threading.Thread.CurrentThread;
                var priority = thread.Priority;
                try
                {
                    thread.Priority = System.Threading.ThreadPriority.BelowNormal;
                    return Updater.Prepare(check.Latest);
                }
                finally { thread.Priority = priority; }
            }, System.Threading.CancellationToken.None, System.Threading.Tasks.TaskCreationOptions.LongRunning, System.Threading.Tasks.TaskScheduler.Default).ContinueWith(delegate(System.Threading.Tasks.Task<Updater.Prepared> done)
            {
                var prepared = done.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? done.Result : null;
                Ui.Post(DispatcherPriority.Background, new Action(delegate
                {
                    _updateCheckRunning = false;
                    if (prepared != null) OfferPreparedUpdate(prepared);
                    RaiseUpdateState();
                }));
            });
        }

        /// <summary>Une mise à jour prête : le point ● sur le menu Aide et le
        /// toast « Installer et redémarrer / Plus tard ». Sur l'accueil, le
        /// statut cliquable suffit (il dit « prête à installer ») : pas de toast
        /// par-dessus, la fenêtre des nouveautés fait le travail (02/10).</summary>
        private void OfferPreparedUpdate(Updater.Prepared prepared)
        {
            if (_preparedUpdate != null && _preparedUpdate != prepared) _preparedUpdate.Discard();
            _preparedUpdate = prepared;
            if (_updatesMenu != null) _updatesMenu.Header = "Vérifier les mises à jour… ●";
            if (_welcome != null) return; // le toast viendra quand l'accueil se retirera (ShowWelcome)
            _updateToastShown = true;
            ShowNotice(NoticeToast.Build("file-arrow-down-bold", "Marabook " + prepared.Info.Version + " est prête",
                "La mise à jour est téléchargée. L'installer ferme Marabook et remplace les fichiers (vos projets et réglages restent) ; une fenêtre suit l'installation, puis propose de le relancer.",
                "Installer et redémarrer", delegate { var _ = InstallPreparedUpdate(); }, "Nouveautés…", delegate { ShowUpdateNotes(this); }));
        }

        /// <summary>La fenêtre des nouveautés (02/10) : le nom de la version
        /// publiée et ses patch notes, « Installer et redémarrer » ou « Plus
        /// tard ». Ouverte par le statut de l'accueil, le toast et Aide ›
        /// Vérifier. Rien si la dernière vérification n'a rien de plus récent.</summary>
        public void ShowUpdateNotes(Window owner)
        {
            var info = _preparedUpdate != null ? _preparedUpdate.Info
                : _lastUpdateCheck != null && _lastUpdateCheck.Available ? _lastUpdateCheck.Latest : null;
            if (info == null) return;
            var _ = UpdateNotesDialog.Show(owner ?? this, info, AppVersion, _preparedUpdate != null,
                delegate { var __ = PrepareAndInstall(info); });
        }

        /// <summary>La fenêtre de la beta (13/10) : l'avertissement, les notes
        /// de la pré-release, « Télécharger la beta et redémarrer ». Ouverte
        /// par la seconde ligne de l'accueil seulement. Rien si aucune beta
        /// n'est disponible pour ce système.</summary>
        public void ShowBetaNotes(Window owner)
        {
            var check = _lastBetaCheck;
            if (check == null || !check.Available || check.Latest == null) return;
            var info = check.Latest;
            var _ = UpdateNotesDialog.Show(owner ?? this, info, AppVersion, false, delegate
            {
                // Une stable préparée au lancement ne doit pas se poser à la
                // place de la beta demandée : on l'oublie d'abord.
                if (_preparedUpdate != null && _preparedUpdate.Info != info)
                {
                    _preparedUpdate.Discard();
                    _preparedUpdate = null;
                    RaiseUpdateState();
                }
                var __ = PrepareAndInstall(info);
            });
        }

        /// <summary>Installe : la mise à jour déjà préparée telle quelle, sinon
        /// le téléchargement sous l'anneau d'abord. Faux si rien n'est posé.</summary>
        private async System.Threading.Tasks.Task<bool> PrepareAndInstall(Updater.Info info)
        {
            if (_preparedUpdate == null)
            {
                _busy.Begin();
                Updater.Prepared prepared = null;
                string error = null;
                try { prepared = await System.Threading.Tasks.Task.Run(delegate { return Updater.Prepare(info); }); }
                catch (Exception failure) { error = failure.Message; }
                finally { _busy.End(); }
                if (prepared == null)
                {
                    MessageDialog.Show(_welcome != null ? (Window)_welcome : this, "Mise à jour impossible : " + error, "Mise à jour", MessageButtons.OK, MessageIcon.Warning);
                    return false;
                }
                _preparedUpdate = prepared;
                if (_updatesMenu != null) _updatesMenu.Header = "Vérifier les mises à jour… ●";
                RaiseUpdateState();
            }
            return await InstallPreparedUpdate();
        }

        /// <summary>Pose la mise à jour préparée : enregistrement proposé,
        /// fenêtre d'installation lancée, application fermée. Faux si l'utilisateur renonce.</summary>
        private async System.Threading.Tasks.Task<bool> InstallPreparedUpdate()
        {
            var prepared = _preparedUpdate;
            if (prepared == null) return false;
            if (!await ConfirmDiscard()) return false;
            await SaveCompletion();
            try
            {
                // La nouvelle version démarre sa fenêtre d'installation ; on ne quitte qu'après son signal
                // (2.1.1) — quelques secondes, sous l'anneau.
                _busy.Begin();
                try { await System.Threading.Tasks.Task.Run(delegate { Updater.Install(prepared, AppDomain.CurrentDomain.BaseDirectory); }); }
                finally { _busy.End(); }
                _preparedUpdate = null;
                App.Exit();
                return true;
            }
            catch (Exception failure)
            {
                MessageDialog.Show(this, "Mise à jour impossible : " + failure.Message,
                    "Mise à jour", MessageButtons.OK, MessageIcon.Warning);
                return false;
            }
        }

        /// <summary>Aide › Vérifier les mises à jour : si le lancement en a
        /// déjà préparé une, la fenêtre des nouveautés tout de suite ; sinon
        /// la vérification, puis « à jour » ou la fenêtre des nouveautés, qui
        /// télécharge sous l'anneau et installe (02/10).</summary>
        private async void CheckUpdates()
        {
            var version = AppVersion;
            if (_preparedUpdate != null)
            {
                ShowUpdateNotes(this);
                return;
            }
            Updater.Check check = null;
            _updateCheckRunning = true;
            RaiseUpdateState();
            try { check = await System.Threading.Tasks.Task.Run(delegate { return Updater.Run(version); }); }
            catch (Exception) { check = null; }
            _updateCheckRunning = false;
            if (check != null) _lastUpdateCheck = check;
            RaiseUpdateState();
            if (check == null)
            {
                MessageDialog.Show(this, "Vérification impossible.", "Mise à jour",
                    MessageButtons.OK, MessageIcon.Warning);
                return;
            }
            if (!check.Available || check.Latest == null)
            {
                MessageDialog.Show(this, check.Message + " (" + version + ").", "Mise à jour",
                    MessageButtons.OK, MessageIcon.Information);
                return;
            }
            ShowUpdateNotes(this);
        }

        /// <summary>Aide › Nouveautés (07/10) : les patch notes de la version
        /// installée, embarquées dans l'assembly — relisibles à tout moment,
        /// hors ligne, avec « Fermer » pour seule issue.</summary>
        private void ShowCurrentNotes()
        {
            var _ = UpdateNotesDialog.ShowCurrent(this, AppVersion, PatchNotes.ForVersion(AppVersion));
        }

        /// <summary>Sonde : pose la largeur de la Pile sans animation.</summary>
        public void SetBinderWidthForProbe(double width)
        {
            _binderCol.Width = new GridLength(width);
        }

        private void DoOpen()
        {
            OpenProjectWithDialog(this);
        }

        /// <summary>« Ouvrir… » : le dialogue de fichier (posé sur owner —
        /// l'accueil quand il est là), puis OpenFile, qui relâche l'accueil.</summary>
        public async void OpenProjectWithDialog(Window owner)
        {
            // Le RÉSULTAT, pas la tâche (02/12, Rémi : Fichier › Ouvrir puis Échap émettait un rapport) : la tâche
            // n'est jamais nulle, et un dialogue annulé envoyait un chemin nul à l'ouverture.
            var path = await AskProjectFile(owner);
            if (path != null) OpenFile(path);
        }

        /// <summary>Le dialogue de fichier seul (14/09) : le chemin choisi, ou
        /// null — l'accueil s'en sert pour ouvrir ensuite en fond, avec son
        /// indicateur de chargement.</summary>
        public async Task<string> AskProjectFile(Window owner)
        {
            if (!await ConfirmDiscard()) return null;
            return await Ui.PickOpenFile(owner ?? this, "Ouvrir un projet", PlotFile.OpenFilter);
        }

        private bool _autosaveWarned; // un seul avertissement par panne de sauvegarde automatique

        /// <summary>La dernière erreur d'enregistrement (pile complète), null
        /// après une réussite — la sonde le lit.</summary>
        public string LastSaveError;

        private void DoSave()
        {
            SaveProject(false);
        }

        /// <summary>silent : la sauvegarde automatique — un échec (fichier
        /// verrouillé par OneDrive, un antivirus…) se dit une fois, en toast,
        /// pas en boîte modale toutes les deux minutes (revue 22/09).</summary>
        private void SaveProject(bool silent) // un seul « DoSave » : les sondes le cherchent par réflexion
        {
            SaveProject(silent, false);
        }

        /// <summary>force : l'auteur a choisi d'écraser un fichier modifié en
        /// dehors de Marabook (1.0.3) — la garde ne compare plus.</summary>
        private void SaveProject(bool silent, bool force)
        {
            if (_path == null) { if (!silent) GateAround(DoSaveAsAsync); return; }
            if (silent && _resolvingSave) return; // un dialogue règle déjà l'enregistrement
            if (_project.ReadOnlyNewerFormat)
            {
                MessageDialog.Show(this,
                    "Ce projet a été enregistré avec une version plus récente de Marabook.\n"
                    + "Il est ouvert en lecture seule pour ne rien détruire : "
                    + "l'enregistrement est désactivé.",
                    AppName, MessageButtons.OK, MessageIcon.Warning);
                return;
            }
            PlotFile.SavePlan plan = null;
            var path = _path;
            // La GARDE du .plot (1.0.3) : modifié en dehors de Marabook depuis
            // la référence ? On demande (ou l'automatique se suspend).
            // Une écriture encore en route (ou pas encore jugée) : le disque
            // va porter SON empreinte — on ne compare pas à l'ancienne, et
            // l'écriture qui suit attend celle-là (pas de faux conflit).
            var inFlight = _saveDone != null && !_saveDone.Task.IsCompleted;
            if (!force && !inFlight)
            {
                var state = DiskStateOf(path);
                if (state != DiskState.Same)
                {
                    if (silent) WarnAutosaveConflict(state);
                    else GateAround(delegate { return ResolveConflictThenSave(state); });
                    return;
                }
            }
            var expectedSaveId = force ? null : inFlight ? _queuedSaveId : _diskSaveId;
            try
            {
                // Every editable view must flush before writing: the sheet body
                // (SheetView._body) is a second EditorView the plain
                // _editor.Commit() never reached — typing in a sheet then Ctrl+S
                // used to lose the text.
                _busy.Run(delegate
                {
                    CommitActive();
                    if (_editor.IsVisible) _editor.RememberView(); // l'écrit ouvert s'enregistre avec sa place (02/12)
                    // Les polices incorporées suivent ce que le projet emploie (04/12) : une famille
                    // nouvelle est lue sur ce poste, une famille qui ne sert plus quitte le fichier.
                    if (_project.EmbedFonts)
                        try { if (ProjectFontStore.Sync(_project).Changed) RefreshFontAlert(); }
                        catch (Exception) { } // l'enregistrement passe avant : au pire, les polices d'avant restent
                    // La sérialisation lit le modèle : sur le fil de l'interface.
                    plan = PlotFile.Prepare(_project);
                });
            }
            catch (Exception error)
            {
                ReportSaveError(error, silent);
                return;
            }
            _dirty = false;
            LastSaveError = null;
            DropRecovery(); // le .plot complet est à jour : le secours est périmé (18/09)
            RememberRecent(path, _project);
            AppSettings.Save();
            UpdateRecentMenu();
            UpdateTitle();
            UpdateInspector();
            _dirtySince = null;
            UnlockAchievement(Achievements.FirstProject); // le premier projet enregistré
            ScheduleAchievementCheck(); // « Damn boi, he thicc! »
            _autosaveWarned = false;

            // L'ÉCRITURE HORS DU FIL DE L'INTERFACE (01/10, performance) : le
            // deflate et le disque tournent sur un fil de fond, l'auteur reprend
            // la frappe tout de suite — l'anneau tourne jusqu'au bout. Les
            // écritures s'enchaînent dans l'ordre (un Ctrl+S pendant une
            // sauvegarde automatique attend la précédente) ; la fermeture et
            // les sondes attendent SaveCompletion().
            var previous = _saveTask ?? Task.CompletedTask;
            var done = new TaskCompletionSource<bool>();
            _saveDone = done;
            _busy.Begin();
            var written = plan.SaveId;
            _queuedSaveId = written;
            // L'ÉCRITURE DIFFÉRENTIELLE (1.1.0, 30/10) : l'index du .plot tel
            // qu'il a été lu ou écrit en dernier, lu ici sur le fil de
            // l'interface ; les entrées inchangées seront recopiées telles
            // quelles. Puis la COPIE HORODATÉE, selon les Préférences — jamais
            // pour le projet du tutoriel.
            var project = _project;
            var previousIndex = project.DiskIndex;
            var policy = TutorialActive ? null : AppSettings.BackupPolicy();
            var task = Task.Run(delegate
            {
                try { previous.Wait(); } catch (Exception) { }
                var outcome = new SaveOutcome();
                outcome.Result = PlotFile.Write(plan, path, false, expectedSaveId, previousIndex); // revérifie l'empreinte juste avant l'échange (1.0.3)
                outcome.BackupPath = Backups.Record(path, policy, DateTime.Now, out outcome.BackupError);
                return outcome;
            });
            _saveTask = task;
            task.ContinueWith(delegate(Task<SaveOutcome> finished)
            {
                Dispatcher.UIThread.Post(delegate
                {
                    try { OnSaveWritten(finished, project, path, silent, written); }
                    finally { done.TrySetResult(true); }
                });
            });
        }

        /// <summary>Ce qu'une écriture de fond rapporte (1.1.0, 30/10).</summary>
        private sealed class SaveOutcome
        {
            public PlotFile.WriteResult Result;
            public string BackupPath;   // la copie horodatée faite, ou null
            public string BackupError;  // pourquoi elle a manqué, ou null
        }

        private Task _saveTask;                      // l'écriture en cours, ou null
        private TaskCompletionSource<bool> _saveDone; // levé quand son verdict est traité
        private bool _backupWarned;                  // une copie manquée se dit une fois par session
        /// <summary>Pour la sonde : entrées recopiées / recompressées par la dernière écriture.</summary>
        public int LastSaveCopied { get; private set; }
        public int LastSavePacked { get; private set; }
        public string LastBackupPath { get; private set; }

        /// <summary>Attend que la dernière écriture lancée soit terminée ET
        /// jugée (fermeture de la fenêtre, sondes, « Enregistrer puis… »).</summary>
        public Task SaveCompletion()
        {
            return _saveDone == null ? Task.CompletedTask : _saveDone.Task;
        }

        /// <summary>Le verdict d'une écriture de fond : réussie, la taille du
        /// fichier et le toast ; échouée, le projet redevient modifié et
        /// l'erreur se dit comme avant.</summary>
        private void OnSaveWritten(Task<SaveOutcome> task, Project project, string path, bool silent, string savedId)
        {
            _busy.End();
            if (task.IsFaulted)
            {
                var error = task.Exception != null && task.Exception.InnerException != null ? task.Exception.InnerException : (Exception)task.Exception;
                _dirty = true;
                _recoveryDirty = true;
                _queuedSaveId = _diskSaveId; // rien n'a été posé : la file repart de la référence
                UpdateTitle();
                ReportSaveError(error, silent);
                return;
            }
            var outcome = task.Result;
            // L'index du fichier écrit : la prochaine écriture recopiera ce
            // qui n'aura pas bougé (1.1.0, 30/10).
            project.DiskIndex = outcome.Result.Index;
            LastSaveCopied = outcome.Result.Copied;
            LastSavePacked = outcome.Result.Packed;
            LastBackupPath = outcome.BackupPath;
            // Lot 12 : des tuiles de carte n'ont pas pu être reprises de leur fichier d'origine
            // (il a disparu ou a été remplacé pendant la session) — on le dit, toujours.
            if (outcome.Result.LostTiles > 0)
                ShowToast(null, "Carte incomplète", project.Name,
                    TimeSystem.Count(outcome.Result.LostTiles, "tuile de carte n'a pas pu être relue", "tuiles de carte n'ont pas pu être relues")
                    + " dans le fichier d'origine (déplacé ou remplacé pendant la session) : le projet est enregistré sans elles. La version d'avant est dans les sauvegardes ; réimportez l'image au besoin.", 14);
            // A10 b (06/12) : de même pour des images qui dormaient dans le fichier et n'ont pu être ni recopiées ni relues.
            if (outcome.Result.LostImages > 0)
                ShowToast(null, "Images manquantes", project.Name,
                    TimeSystem.Count(outcome.Result.LostImages, "image n'a pas pu être relue", "images n'ont pas pu être relues")
                    + " dans le fichier d'origine (déplacé ou remplacé pendant la session) : le projet est enregistré sans elles. La version d'avant est dans les sauvegardes ; réimportez-les au besoin.", 14);
            if (outcome.BackupError != null && !_backupWarned)
            {
                _backupWarned = true;
                ShowToast(null, "Copie de sauvegarde impossible", project.Name,
                    outcome.BackupError + "\nLe projet est enregistré ; vérifiez le dossier des sauvegardes (Préférences › Projet).", 8);
            }
            try { _lastSavedBytes = new FileInfo(path).Length; } catch (IOException) { }
            if (path == _path) RememberDisk(path, savedId); // la nouvelle référence du disque (1.0.3)
            // La Pile se rafraîchit à l'enregistrement (29/10, Rémi) : les
            // pastilles d'enchaînement des chapitres suivent les comptes de
            // pages mis à jour par l'écriture.
            ScheduleBinderRebuild();
            // Le toast « enregistré » (0.50.0) : à la demande explicite
            // seulement — l'automatique reste muet.
            if (!silent) { ShowSavedToast(); Sounds.Saved(); } // l'enregistrement MANUEL sonne (31/10), jamais l'automatique
        }

        private void ReportSaveError(Exception error, bool silent)
        {
            if (!silent) Sounds.Error(); // le rapport d'erreur paraît (31/10)
            {
                // La sonde lit l'échec ; la console garde la pile complète
                // (un « Object reference… » sans pile ne dit rien, 27/09).
                LastSaveError = error.ToString();
                Console.Error.WriteLine("[enregistrement] " + error);
                // Une erreur de programme (pas un fichier verrouillé) laisse un
                // rapport comme un plantage : la pile y est, le message seul
                // ne dit rien (« Object reference… », 27/09).
                var report = error is IOException || error is UnauthorizedAccessException || (_launch != null && _launch.Isolated)
                    ? null : CrashReport.Write(error, AppVersion, CrashContext());
                var detail = error.Message + (report == null ? ""
                    : "\n\nUn rapport a été écrit (Aide › Rapports de plantage) : joignez-le au signalement.");
                if (silent)
                {
                    if (_autosaveWarned) return;
                    _autosaveWarned = true;
                    ShowNotice(NoticeToast.Build(AlertLevel.Blocking, "Sauvegarde automatique impossible",
                        detail + "\n\nLe secours continue d'écrire vos textes ; réessayez Fichier › Enregistrer quand le fichier sera libre.",
                        "Enregistrer maintenant", delegate { SaveProject(false); }, "Plus tard", null));
                    return;
                }
                MessageDialog.Show(this,
                    "Impossible d'enregistrer le projet :\n" + detail,
                    AppName, MessageButtons.OK, MessageIcon.Error);
            }
        }

        private void DoSaveAs()
        {
            GateAround(DoSaveAsAsync);
        }

        /// <summary>Enregistrer sous, attendable (1.0.3) : la porte de
        /// SaveCompletion se referme quand l'écriture lancée est jugée.</summary>
        private async Task DoSaveAsAsync()
        {
            if (_project.ReadOnlyNewerFormat)
            {
                // Re-writing under another name would silently drop every field
                // this version does not know — same destruction, new path.
                MessageDialog.Show(this,
                    "Ce projet a été enregistré avec une version plus récente de Marabook.\n"
                    + "L'enregistrer avec cette version détruirait les données "
                    + "qu'elle ne connaît pas : ouvrez-le avec la version qui l'a créé.",
                    AppName, MessageButtons.OK, MessageIcon.Warning);
                return;
            }
            var dialogPath = await Ui.PickSaveFile(this, "Enregistrer sous", PlotFile.SaveFilter, _project.Name + PlotFile.Extension);
            if (dialogPath == null) return;
            _path = dialogPath;
            AdoptPath(_path); // verrou et référence du disque suivent (1.0.3)
            AdoptFileName(_project, _path);
            DoSave();
        }

        private void Autosave()
        {
            if (_project.ReadOnlyNewerFormat) return; // never write a newer format
            if (_dirty && _path != null) SaveProject(true);
        }

        /// <summary>True when it is safe to drop the current project.</summary>
        private async Task<bool> ConfirmDiscard()
        {
            if (!_dirty) return true;
            if (_project.ReadOnlyNewerFormat)
            {
                // Saving is impossible in this state: offer to leave anyway.
                var leave = MessageDialog.Show(this,
                    "Ce projet est ouvert en lecture seule (format plus récent) :\n"
                    + "les modifications ne peuvent pas être enregistrées.\n"
                    + "Continuer et les abandonner ?",
                    AppName, MessageButtons.YesNo, MessageIcon.Warning);
                return await leave == MessageResult.Yes;
            }
            var answer = MessageDialog.Show(this,
                "Enregistrer les modifications du projet « " + _project.Name + " » ?",
                AppName, MessageButtons.YesNoCancel, MessageIcon.Question);
            if (await answer == MessageResult.Cancel) return false;
            if (await answer == MessageResult.Yes)
            {
                DoSave();
                await SaveCompletion(); // l'écriture de fond, jusqu'au verdict (01/10)
                return !_dirty; // save may have been cancelled in the Save As dialog, or have failed
            }
            return true;
        }

        private bool _closeConfirmed; // la confirmation est asynchrone : on annule, on demande, on referme

        private async void OnClosingWindow(object sender, WindowClosingEventArgs e)
        {
            ReadAloud.Stop(); // la voix ne survit pas à la fenêtre
            if (!_closeConfirmed)
            {
                e.Cancel = true;
                // L'Atelier tient du travail pas enregistré (22/11) : on le dit avant de quitter.
                var pending = _atelierView == null ? null : _atelierView.PendingWork();
                if (pending != null && await MessageDialog.Show(this, _atelierView.LeaveWarningFor(pending) + "\n\nQuitter Marabook quand même ?", AppName, MessageButtons.YesNo, MessageIcon.Warning) != MessageResult.Yes) return;
                if (!await ConfirmDiscard()) return;
                await SaveCompletion(); // une écriture de fond encore en route finit avant de quitter (01/10)
                _closeConfirmed = true;
                Close();
                return;
            }
            if (_notebookPanel != null) _notebookPanel.Flush(); // le carnet part avec ce qui vient d'être écrit (14/11)
            // L'accueil se ferme avec l'app (c'est sa seule autre sortie).
            if (_welcome != null) _welcome.Release();
            // Quitter n'attend jamais la correction différée (batch 29).
            if (_correctionPage != null) _correctionPage.Stop(); // l'analyse du livre non plus (2.2.0)
            _bookView.Correction.Stop();
            _editor.ShutdownProofing();
            EndRecovery(); // fermeture propre : témoin et secours retirés (18/09)
            ReleaseLock(); // le verrou du .plot aussi (1.0.3)
            // Le .bak roulant aussi (30/10, Rémi) — seulement si le .plot est
            // bien notre dernière sauvegarde complète (empreinte + date) :
            // après un plantage, rien ne passe ici et il reste pour le secours.
            Backups.DropRollingBak(_path, _diskSaveId);
            AppSettings.BinderWidth = _binderCol.Width.Value > BinderStripWidth ? _binderCol.Width.Value : AppSettings.BinderWidth; // jamais la bande repliée (29/09)
            RememberRightWidth();
            AppSettings.Save();
        }

        // ============================================================= editing

        // ============================================================= cartes mentales (22/09)

        /// <summary>La carte dans l'éditeur du module — ou, sans module, une
        /// tuile qui invite à l'installer. Un seul éditeur par session.</summary>
        private void ShowMindMap(BinderItem item)
        {
            // Le module Mental-O (DLC Avalonia, 26/10) fournit l'éditeur ; sans lui, la carte est gardée telle quelle.
            IMindMapProvider provider = MindMapModules.Provider;
            if (provider == null)
            {
                _mindMapEditor = null;
                _mindMapItem = null;
                _mindMapHost.Children.Clear();
                _mindMapHost.Children.Add(MindMapPlaceholder(item));
                return;
            }
            if (_mindMapEditor == null)
            {
                _mindMapEditor = provider.CreateEditor();
                _mindMapEditor.Changed += delegate { MarkDirty(); ScheduleAchievementCheck(); };
                _mindMapEditor.ZoomChanged += delegate(double percent) { if (_mindMapHost.IsVisible) ShowZoom(percent); };
            }
            if (_mindMapHost.Children.Count != 1 || _mindMapHost.Children[0] != _mindMapEditor.View)
            {
                _mindMapHost.Children.Clear();
                _mindMapHost.Children.Add(_mindMapEditor.View);
            }
            _mindMapItem = item;
            _mindMapEditor.Load(item.Id, item.Title, item.MapBytes);
            RefreshModuleSection(item); // le Général montre l'inspecteur de la carte (26/10 soir)
        }

        /// <summary>Les octets de la carte modifiée reviennent dans son élément
        /// (avant un enregistrement, un changement de vue, une tuile).</summary>
        private void CommitMindMap()
        {
            if (_mindMapEditor == null || _mindMapItem == null || !_mindMapEditor.IsDirty) return;
            try { _mindMapItem.MapBytes = _mindMapEditor.Save(_mindMapItem.MapBytes); }
            catch (Exception error) { MessageDialog.Show(this, "La carte n'a pas pu être enregistrée : " + error.Message, "Cartes mentales", MessageButtons.OK, MessageIcon.Warning); }
        }

        private Control MindMapPlaceholder(BinderItem item)
        {
            var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 460 };
            panel.Children.Add(new TextBlock
            {
                Text = item.Title,
                Foreground = Chrome.Ink,
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            });
            panel.Children.Add(new TextBlock
            {
                Text = MindMaps.Inspect(item.MapBytes).Label + "\n\nCette carte mentale s'ouvre avec le module Mental-O. Installez-le depuis Préférences › DLC ; la carte est gardée telle quelle en attendant.",
                Foreground = Chrome.SoftText,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            });
            var open = Buttons.Text("Ouvrir les Préférences…", "Préférences › DLC : installer Mental-o", Buttons.Bar, Buttons.Look.Primary);
            open.HorizontalAlignment = HorizontalAlignment.Center;
            open.Margin = new Thickness(0, 14, 0, 0);
            open.Click += delegate { OpenPreferences(); };
            panel.Children.Add(open);
            return panel;
        }

        public event Action ThemeChanged; // les modules à code suivaient le thème (hôte IModuleHost retiré du portage : Mental-o après la V1)

        private void CommitActive()
        {
            CommitMindMap(); // les octets de la carte ouverte (22/09)
            // L'éditeur d'écrits n'a rien à rincer : les pages composées
            // écrivent directement dans le pivot (le classique et son Commit
            // ont disparu le 13/09).
            if (_sheetView.HasItem) _sheetView.Commit();
            if (_split != null) _split.Commit(); // la fiche du volet scindé aussi (21/11)
            // Template zones normally commit on focus loss, but a pending
            // debounced edit must not be lost by a save that races it.
            _templateView.CommitZones();
        }

        // Historique de PANNEAUX (batch 28) : précédent/suivant aux boutons
        // latéraux de la souris — d'un texte ouvert au panneau livre d'avant.
        // Un pas est soit un PANNEAU (l'id de l'élément qu'on quittait), soit un
        // ÉCRAN basculé sur place (21/11, Rémi) : le Tableau à la place des
        // cartes, la liste des fiches, le calendrier d'une frise, la vue
        // planétaire… « Précédent » défait la bascule avant de quitter le panneau.
        private sealed class NavStep
        {
            public string Id;            // un panneau ; null pour un écran
            public Control View;         // la vue qui a basculé
            public Action Back, Forward; // défaire et refaire la bascule
        }
        private readonly List<NavStep> _navBack = new List<NavStep>();
        private readonly List<NavStep> _navForward = new List<NavStep>();
        private bool _navTravelling;

        /// <summary>Une vue vient de basculer d'écran À LA MAIN : le pas entre dans l'historique.</summary>
        private void RecordScreenStep(Control view, Action back, Action forward)
        {
            if (_navTravelling || view == null || back == null || forward == null) return;
            _navBack.Add(new NavStep { View = view, Back = back, Forward = forward });
            if (_navBack.Count > 60) _navBack.RemoveAt(0);
            _navForward.Clear();
        }

        internal bool NavigateBackForProbe() { var had = _navBack.Count; NavigateHistory(true); return had > 0; }
        internal void NavigateForwardForProbe() { NavigateHistory(false); }

        /// <summary>Remonte (ou redescend) l'historique des panneaux ouverts.
        /// Un élément disparu entre-temps est sauté sans bruit.</summary>
        private void NavigateHistory(bool back)
        {
            var source = back ? _navBack : _navForward;
            while (source.Count > 0)
            {
                var step = source[source.Count - 1];
                source.RemoveAt(source.Count - 1);
                var other = back ? _navForward : _navBack;
                if (step.Id == null)
                {
                    // Un écran basculé : il ne se défait que là où il a été fait.
                    if (step.View == null || !step.View.IsEffectivelyVisible) continue;
                    other.Add(step);
                    _navTravelling = true;
                    try { if (back) step.Back(); else step.Forward(); }
                    finally { _navTravelling = false; }
                    return;
                }
                var targetId = step.Id;
                var target = targetId.Length == 0 ? null : ResolveItem(targetId); // du projet, ou le graphe (28/10)
                if (targetId.Length > 0 && target == null) continue; // disparu
                other.Add(new NavStep { Id = _current == null ? "" : _current.Id });
                _navTravelling = true;
                try
                {
                    OnBinderSelection(target);
                }
                finally { _navTravelling = false; }
                return;
            }
        }

        private void OnBinderSelection(BinderItem item)
        {
            if (Trace) Console.WriteLine("  [trace] OnBinderSelection " + (item == null ? "null" : item.Kind + " " + item.Title) + " navigating=" + _navigating + " current=" + (_current == null ? "null" : _current.Title) + " visible=" + VisibleView);
            // Phantom selections: hiding the view that holds keyboard focus
            // makes WPF re-focus a TreeViewItem, which SELECTS ITSELF
            // (TreeViewItem.OnGotFocus → Select) — reentering here mid-open
            // and flipping the center back (the « double-clic obligatoire »).
            if (_navigating) return;

            // Re-clicking the already-open item must not reload it (that would
            // commit + reset the caret); it only re-shows its view if another
            // view took over, and refreshes the side panels.
            if (item != null && item == _current && IsItemViewVisible(item))
            {
                OpenInspectorForSheet(item);
                UpdateInspector();
                UpdateStats();
                return;
            }

            // L'historique enregistre le panneau qu'on quitte — sauf pendant
            // un voyage dans l'historique lui-même.
            if (!_navTravelling && !ReferenceEquals(_current, item))
            {
                _navBack.Add(new NavStep { Id = _current == null ? "" : _current.Id });
                if (_navBack.Count > 60) _navBack.RemoveAt(0);
                _navForward.Clear();
            }
            _navigating = true;
            try
            {
                CommitActive();
                _current = item; _inspected = null; _inspectedGroup = null; _inspectedCategory = null;
                ShowItem(item);
                TabsFollow(item); // l'onglet actif montre ce que la Pile vient d'ouvrir (1.1.0)
            }
            finally
            {
                _navigating = false;
            }
            // Les récents (batch 41) : l'OUVERTURE d'un item — jamais une
            // racine, jamais la sélection fantôme (garde ci-dessus), jamais
            // la restauration à l'ouverture du projet (A2). Sans MarkDirty :
            // relire n'est pas modifier, la liste part avec la prochaine
            // vraie sauvegarde (A1). Hors HistoryManager : Ctrl+Z défait une
            // épingle, jamais une visite. Rien à voir avec _navBack (A4).
            if (item != null && !item.IsCategory && !_restoringSelection && _project != null)
                Recents.Touch(_project.Recents, item.Id, Recents.Now());
            // The phantom may have moved the tree's selection while we were
            // opening: pull it back onto the item actually shown — sans
            // BringIntoView : le défilement déplaçait la ligne sous la souris
            // entre les deux clics d'un double-clic (renommage cassé).
            if (item != null) _binder.SelectItem(item.Id, false);
            if (!_restoringSelection && !_navTravelling) OpenInspectorForSheet(item);
            UpdateInspector();
            UpdateStats();
            _searchPanel.SetCurrent(item);
            // Le panneau Versions FERMÉ ne se rebâtit pas (24/12) : il recomptait les mots de l'écrit et pesait ses
            // instantanés à chaque ouverture (270 ms sur 250 pages), pour un panneau qu'on ne regarde pas. Il se
            // met à jour quand on l'ouvre (SetRightPanel) — et tout de suite s'il est à l'écran.
            _versionsPanel.SetCurrent(item, _versionsHost.IsVisible);
        }

        /// <summary>True when the center already displays THIS item's view —
        /// identity-checked, never visibility alone: a stale _current with a
        /// merely-visible view used to swallow the first sidebar click (the
        /// « double-clic obligatoire » from a book's corkboard).</summary>
        private bool IsItemViewVisible(BinderItem item)
        {
            if (IsGraphItem(item)) // le Gros Graph et le Profiler partagent la vue : il faut aussi que ce soit la bonne page
                return _graphView != null && _graphView.IsVisible && _graphView.ProfilerShown == IsProfilerItem(item);
            if (UniverseLock.Covers(item) && !UniverseLock.IsOpen(_project)) // l'Univers fermé : sa vue est l'écran verrouillé (26/12)
                return _universeLock != null && (_universeLock.IsVisible || _universeHidden.IsVisible);
            if (IsAtelierItem(item))
                return _atelierView != null && _atelierView.IsVisible;
            if (IsReviewsItem(item))
                return _reviewsView != null && _reviewsView.IsVisible;
            if (IsCorrectionItem(item))
                return _correctionPage != null && _correctionPage.IsVisible;
            if (IsHelpItem(item))
                return _helpView != null && _helpView.IsVisible;
            if (item.Kind == ItemKind.Text)
                return _editor.IsVisible && _editor.ShowsItem(item);
            if (item.Kind == ItemKind.Sheet)
                return _sheetView.IsVisible && _sheetView.ShowsItem(item);
            if (item.Kind == ItemKind.Media)
                return _mediaView.IsVisible;
            if (item.Kind == ItemKind.Book)
                return _bookView.IsVisible && _bookView.ShowsItem(item);
            if (item.Kind == ItemKind.PageTemplate)
                return _templateView.IsVisible && _templateView.ShowsItem(item);
            if (item.IsCategory && item.CategoryKey == Project.KeySheets)
                return _sheetLibrary.IsVisible;
            if (item.IsCategory && item.CategoryKey == Project.KeyDictionary)
                return _dictionaryView.IsVisible;
            if (item.IsHomeRoot)
                return _homeView.IsVisible;
            if (item.Kind == ItemKind.Timeline)
                return _timelineView.IsVisible && _timelineView.ShowsItem(item);
            if (item.IsCategory && item.CategoryKey == Project.KeyTimelines)
                return _timelineHub.IsVisible;
            if (item.Kind == ItemKind.Map)
                return _mapView.IsVisible && _mapView.ShowsItem(item);
            if (item.IsCategory && item.CategoryKey == Project.KeyMaps)
                return _mapsHub.IsVisible;
            if (item.IsCategory && item.CategoryKey == Project.KeyAstrolabe)
                return _astrolabeHub.IsVisible;
            if (item.Kind == ItemKind.Plan)
                return _planView.IsVisible && _planView.ShowsItem(item);
            // Une carte mentale (1/11, Rémi : « les cartes mentales flickent en
            // permanence ») : sans ce cas, la carte ouverte passait pour absente,
            // la re-sélection de la Pile la rechargeait (ShowMindMap → Load,
            // toile à nouveau invisible jusqu'au recentrage), le rechargement
            // reprogrammait le Rebuild de la Pile (29/10), qui re-sélectionnait
            // la carte… toutes les 300 ms. Sans module, la tuile de remplacement
            // compte comme la vue de la carte.
            if (item.Kind == ItemKind.MindMap)
                return _mindMapHost != null && _mindMapHost.IsVisible
                    && (ReferenceEquals(_mindMapItem, item) || (_mindMapEditor == null && ReferenceEquals(_current, item)));
            return _corkboard.IsVisible && _corkboard.ShowsItem(item);
        }

        /// <summary>Ouvre un élément dans la vue qui lui revient, l'anneau
        /// d'activité visible pendant la composition (0.50.0).</summary>
        private void ShowItem(BinderItem item)
        {
            _busy.Run(delegate { ShowItemCore(item); });
        }

        private void ShowItemCore(BinderItem item)
        {
            SplitYieldTo(item); // l'élément du volet scindé s'ouvre à gauche : le volet se ferme (21/11)
            // LE bug du « double-clic obligatoire », enfin élucidé : masquer la
            // vue qui porte le focus clavier fait retomber ce focus sur un
            // TreeViewItem de la Pile — et un TreeViewItem SE SÉLECTIONNE
            // quand il reçoit le focus (TreeViewItem.OnGotFocus → Select).
            // La sélection fantôme rouvrait alors la vue précédente — le
            // remède est logique, pas focal : OnBinderSelection est gardé
            // contre la réentrance pendant ShowItem, puis ramène la sélection
            // de l'arbre sur l'élément réellement ouvert.

            HideCenterViews();
            DropStyleReportIfStale(item); // le bilan de style ne suit pas un autre écrit (09/10)
            ScheduleBinderRebuild(); // la Pile se rafraîchit à la navigation (29/10, Rémi)
            if (item == null || item.Kind != ItemKind.Text) { _statusPages.Text = ""; _statusBook.Text = ""; _docPages = 0; }

            // L'UNIVERS FERMÉ (26/12) : quelle que soit la porte (Pile, recherche rapide, onglet, historique, menu),
            // une page de l'Univers que le profil ne montre pas rend l'écran verrouillé.
            if (UniverseLock.Covers(item) && ShowUniverseLockIfClosed()) return;

            if (item != null && item.Kind == ItemKind.Text)
            {
                _sheetView.Clear();
                // The document's own page setup wins over the project default
                // (books stamp their gabarit on their documents), and a book
                // document opens at its REAL folio in the book, with its
                // header/footer decor (menu Gabarit ou gabarit de pages).
                // La table des matières (28/12) : refaite si elle se met à jour seule ; sinon telle qu'on l'a laissée.
                var opensToc = ExtraPages.IsTocPage(item);
                if (opensToc) PrepareTocForOpen(item);
                else if (ExtraPages.IsDynamic(item)) RegenerateDynamic(item); // index, notes, glossaire à jour
                _editor.FolioOffset = ComputeFolioOffset(item);
                _editor.FigureOffset = ComputeFigureOffset(item);
                _editor.Decor = PageDecor.For(item, _project);
                // La page de CET écrit, posée sans recomposer (24/12) : ApplyPageSetup recomposait d'abord l'écrit
                // qu'on QUITTE, encore attaché, avec la page du suivant — un travail jeté l'instant d'après par
                // LoadItem (280 ms en sortant d'un très long écrit). LoadItem compose l'écrit ouvert, une fois.
                _editor.SetPageSetupForLoad(item.Page ?? _project.Page);
                _editor.LoadItem(item);
                _editor.RefreshPlanButton(); // « Plan » si une colonne le raconte (b35)
                _editor.IsVisible = true;
                _editor.FocusEditor();
                if (opensToc) EnterToc(item); // son menu du rail, sa veille
                return;
            }
            if (IsGraphItem(item)) // le graphe relationnel, une page comme une autre (28/10)
            {
                ShowGraphCore();
                return;
            }
            if (IsHelpItem(item)) // le Centre d'aide (21/12)
            {
                ShowHelpCore();
                return;
            }
            if (IsAtelierItem(item)) // l'Atelier, la première page de la section Outils (21/11)
            {
                ShowAtelierCore();
                return;
            }
            if (IsReviewsItem(item)) // les Relectures (02/12)
            {
                ShowReviewsCore();
                return;
            }
            if (IsCorrectionItem(item)) // la Correction (2.2.0)
            {
                ShowCorrectionCore();
                return;
            }
            if (item != null && item.Kind == ItemKind.PageTemplate)
            {
                _editor.Clear();
                _sheetView.Clear();
                _templateView.Load(item, _project);
                _templateView.IsVisible = true;
                _templateView.Focus();
                return;
            }
            if (item != null && item.Kind == ItemKind.Book)
            {
                _editor.Clear();
                _sheetView.Clear();
                _bookView.Load(item, _history, _project);
                _bookView.IsVisible = true;
                _bookView.Focus(); // le focus logique quitte la Pile
                return;
            }
            if (item != null && item.Kind == ItemKind.MindMap)
            {
                _editor.Clear();
                _sheetView.Clear();
                ShowMindMap(item);
                _mindMapHost.IsVisible = true;
                return;
            }
            if (item != null && item.Kind == ItemKind.Timeline) // une frise (1.2.0)
            {
                _editor.Clear();
                _sheetView.Clear();
                _timelineView.Load(item, _project, _history);
                _timelineView.IsVisible = true;
                _timelineView.Focus();
                RefreshTimelineSection(item);
                return;
            }
            // La racine « Frises » (1.2.0) : la page des frises et des systèmes temporels.
            if (item != null && item.IsCategory && item.CategoryKey == Project.KeyTimelines)
            {
                _editor.Clear();
                _sheetView.Clear();
                _timelineHub.Load(_project);
                _timelineHub.IsVisible = true;
                _timelineHub.Focus();
                return;
            }
            // L'Astrolabe (16/11) : les systèmes temporels et les mondes — les frises sont en Chronologie.
            if (item != null && item.IsCategory && item.CategoryKey == Project.KeyAstrolabe)
            {
                _editor.Clear();
                _sheetView.Clear();
                _astrolabeHub.Load(_project);
                _astrolabeHub.IsVisible = true;
                _astrolabeHub.Focus();
                return;
            }
            // Les cartes (2.0.0, 16/11) : la page de la racine, l'écran d'une carte.
            if (item != null && item.IsCategory && item.CategoryKey == Project.KeyMaps)
            {
                _editor.Clear();
                _sheetView.Clear();
                _mapsHub.Load(_project);
                _mapsHub.IsVisible = true;
                _mapsHub.Focus();
                return;
            }
            if (item != null && item.Kind == ItemKind.Map)
            {
                _editor.Clear();
                _sheetView.Clear();
                _mapView.Load(item, _project, _history);
                _mapView.IsVisible = true;
                _mapView.Focus();
                return;
            }
            if (item != null && item.Kind == ItemKind.Plan)
            {
                _editor.Clear();
                _sheetView.Clear();
                _planView.Load(item, _project);
                _planView.IsVisible = true;
                _planView.Focus();
                return;
            }
            if (item != null && item.Kind == ItemKind.Sheet)
            {
                _editor.Clear();
                _sheetView.LoadItem(item, _project.TemplateOf(item));
                _sheetView.IsVisible = true;
                return;
            }
            if (item != null && item.Kind == ItemKind.Media)
            {
                _editor.Clear();
                _sheetView.Clear();
                _mediaView.LoadItem(item);
                _mediaView.IsVisible = true;
                return;
            }
            // La catégorie « Fiches » ouvre la BIBLIOTHÈQUE (batch 31) :
            // rangées par catégorie de fiches, cartes, recherche par nom.
            if (item != null && item.IsCategory
                && item.CategoryKey == Project.KeySheets)
            {
                _editor.Clear();
                _sheetView.Clear();
                _sheetLibrary.Load(_project, _history, null);
                _sheetLibrary.IsVisible = true;
                _sheetLibrary.Focus();
                return;
            }
            // Un DOSSIER de Fiches (14/09) : la même bibliothèque, à sa
            // portée — tuiles de fiches par catégorie, sous-dossiers.
            if (item != null && item.Kind == ItemKind.Folder
                && item.RootCategory().CategoryKey == Project.KeySheets)
            {
                _editor.Clear();
                _sheetView.Clear();
                _sheetLibrary.Load(_project, _history, item);
                _sheetLibrary.IsVisible = true;
                _sheetLibrary.Focus();
                return;
            }
            // La racine « Accueil » (batch 41) : les quatre blocs.
            if (item != null && item.IsHomeRoot)
            {
                _editor.Clear();
                _sheetView.Clear();
                _homeView.Load(_project);
                _homeView.IsVisible = true;
                _homeView.Focus();
                return;
            }
            // La racine « Dictionnaire » (batch 33) ouvre l'écran du
            // dictionnaire personnel : entrées, natures, formes acceptées.
            if (item != null && item.IsCategory
                && item.CategoryKey == Project.KeyDictionary)
            {
                _editor.Clear();
                _sheetView.Clear();
                _dictionaryView.Load(_project);
                _dictionaryView.IsVisible = true;
                _dictionaryView.Focus();
                return;
            }
            // Corkboard: true containers only (folders, categories). A text
            // that carries children still opens as a text, Scrivener-style.
            if (item != null && item.IsContainer)
            {
                _editor.Clear();
                _sheetView.Clear();
                _corkboard.Load(item, _history, _project);
                _corkboard.IsVisible = true;
                _corkboard.Focus();
                return;
            }
            _editor.Clear();
            _sheetView.Clear();
            _placeholder.IsVisible = true;
            _placeholder.Text = "Sélectionnez un élément dans la Pile,\nou créez un écrit (" + Ui.Keys(AppSettings.Gesture("new-text") ?? "") + ").";
        }

        /// <summary>Toutes les vues du centre se rangent (sauf la feuille du
        /// journal, qui a sa glisse) ; les vues qui tiennent des ressources
        /// les rendent.</summary>
        private void HideCenterViews()
        {
            _editor.IsVisible = false;
            _sheetView.IsVisible = false;
            _sheetLibrary.IsVisible = false;
            _dictionaryView.IsVisible = false;
            _homeView.IsVisible = false;
            _planView.IsVisible = false;
            _planView.Clear();
            _timelineView.IsVisible = false;
            _timelineView.Clear();
            _timelineHub.IsVisible = false;
            _astrolabeHub.IsVisible = false;
            if (_universeLock != null) { _universeLock.IsVisible = false; _universeHidden.IsVisible = false; }
            _mapsHub.IsVisible = false;
            _mapView.IsVisible = false;
            _mapView.Clear();
            CommitMindMap(); // la carte quittée rend ses octets (22/09)
            _mindMapHost.IsVisible = false;
            _corkboard.IsVisible = false;
            _bookView.IsVisible = false;
            _bookView.Clear();
            _templateView.IsVisible = false;
            _templateView.Clear();
            _mediaView.IsVisible = false;
            if (_graphView != null) _graphView.IsVisible = false; // le graphe relationnel (1.1.0)
            if (_reviewsView != null) _reviewsView.IsVisible = false; // les Relectures (02/12)
            if (_correctionPage != null) _correctionPage.IsVisible = false; // la Correction (2.2.0)
            if (_helpView != null) _helpView.IsVisible = false; // le Centre d'aide (21/12)
            if (_atelierView != null && _atelierView.IsVisible) { _atelierView.IsVisible = false; AtelierHidden(); } // l'Atelier (2.0.0) ; quitté, son outil rend son PDF (22/11)
            _placeholder.IsVisible = false;
        }

        /// <summary>Ouvre le JOURNAL PERSO — une fenêtre posée par-dessus l'application, comme les
        /// Préférences (25/11, Rémi ; avant : une feuille glissée sur la zone centrale, qui en chassait
        /// la vue en cours). Rien ne bouge dessous : ni la sélection de la Pile, ni l'élément ouvert,
        /// ni le rail. Elle se ferme par sa croix ou par Échap. Déjà ouverte : elle se rafraîchit et
        /// repasse devant. Pendant le tutoriel, elle est montrée sans bloquer (à regarder, pas à toucher).</summary>
        private async void ShowJournal()
        {
            if (_project == null) return;
            if (_journalDialog != null)
            {
                _journalView.Refresh();
                _journalDialog.Activate();
                return;
            }
            CommitActive(); // les mots de l'écrit en cours comptent dans le journal qu'on ouvre
            _journalView.Load(_project);
            _journalView.IsVisible = true;
            var dialog = _journalDialog = new JournalDialog(this, _journalView);
            dialog.Closed += delegate
            {
                if (!ReferenceEquals(_journalDialog, dialog)) return;
                _journalDialog = null;
                _journalView.IsVisible = false; // les rafraîchissements du journal s'arrêtent
                RefreshHomeIfShown(); // l'objectif du jour a pu être réglé : l'Accueil le reprend
                UpdateStats();
            };
            if (TutorialActive)
            {
                TutorialOpen(dialog);
                dialog.Show(this);
                return;
            }
            await Dialogs.ShowModal(dialog, this);
        }

        /// <summary>Referme le Journal perso s'il est ouvert (changement de projet, sprint lancé depuis lui).</summary>
        private void CloseJournal()
        {
            var dialog = _journalDialog;
            if (dialog != null) dialog.Close();
        }

        internal bool JournalWindowShownForProbe { get { return _journalDialog != null && _journalDialog.IsVisible; } }
        internal Window JournalWindowForProbe { get { return _journalDialog; } }
        internal void CloseJournalForProbe() { CloseJournal(); }
        internal JournalView JournalViewForProbe { get { return _journalView; } }

        // ----- routing to whichever editor is on screen -----

        private void ShowSearchInActive()
        {
            if (_sheetView.IsVisible) _sheetView.ShowSearch();
            else _editor.ShowSearch();
        }

        // La palette « Ouvrir par le nom » (Ctrl+, — 29/10, Rémi) : bâtie au
        // premier appel, posée au centre de la fenêtre, refermée au clic
        // ailleurs ou sur un résultat (qui sélectionne l'élément dans la Pile).
        private QuickOpenPalette _quickOpen;
        private Grid _shellGrid; // la grille au-dessus de tout (coquille, toasts, voile de l'accueil)

        private void ShowQuickOpen()
        {
            if (_project == null) return;
            if (_quickOpen == null) _quickOpen = new QuickOpenPalette(_shellGrid);
            _quickOpen.Sesame = SaySesame;
            _quickOpen.DevAscension = delegate { OfferWorld(null, true); };
            _quickOpen.DevLauncher = delegate { LaunchSplash.Preview(this); };
            _quickOpen.Show(_project, delegate(string id) { _binder.SelectItem(id); }, QuickDestinations());
        }

        /// <summary>Ce qui répond à son nom dans la palette sans être un élément du projet (24/12, Rémi) : les
        /// pages de la Pile et, nommément, chaque outil de l'Atelier.</summary>
        internal List<QuickDestination> QuickDestinations()
        {
            var list = new List<QuickDestination>();
            if (Profiles.Enabled(Profiles.Graph))
            {
                list.Add(new QuickDestination { Title = _graphItem.Title, Path = "Encyclopédie", Item = _graphItem, Open = delegate { _binder.SelectItem(GraphItemId, true); } });
                list.Add(new QuickDestination { Title = _profilerItem.Title, Path = "Encyclopédie", Item = _profilerItem, Open = delegate { _binder.SelectItem(ProfilerItemId, true); } });
            }
            if (_binder.AtelierItem != null) list.Add(new QuickDestination { Title = _atelierItem.Title, Path = "Outils", Item = _atelierItem, Open = ShowAtelier });
            if (_binder.ReviewsItem != null) list.Add(new QuickDestination { Title = _reviewsItem.Title, Path = "Outils", Item = _reviewsItem, Open = ShowReviews });
            if (_binder.CorrectionItem != null) list.Add(new QuickDestination { Title = "Réglages de correction", Path = "Outils", Item = _correctionItem, Open = ShowCorrection });
            if (_binder.HelpItem != null) list.Add(new QuickDestination { Title = _helpItem.Title, Path = "Outils", Item = _helpItem, Open = ShowHelpCenter });
            list.Add(new QuickDestination { Title = "Journal perso", Path = "Pile", Icon = "journal-perso", Open = ShowJournal });
            if (_binder.AtelierItem != null)
                foreach (var screen in AtelierView.AllScreens()) // ceux des modules compris (24/12)
                {
                    var key = screen.Key;
                    var box = screen.Box == null ? null : AtelierView.ScreenByKey(screen.Box);
                    list.Add(new QuickDestination { Title = screen.Title, Path = box == null ? "Atelier" : "Atelier › " + box.Title, Icon = screen.Icon, Open = delegate { ShowAtelier(); _atelierView.OpenTool(key); } });
                }
            return list;
        }

        /// <summary>LE SÉSAME (25/11/2026, Rémi) : « Je veux un monde meilleur », tapé seul dans la palette
        /// Ctrl+, puis validé — tous les skins sont débloqués (et, à terme, tout ce qui se débloque dans
        /// l'application, hors succès). Les succès eux-mêmes restent à gagner.</summary>
        private void SaySesame()
        {
            var already = AppSettings.EverythingUnlocked;
            AppSettings.EverythingUnlocked = true;
            AppSettings.Save();
            Sounds.Success();
            ShowToast(null, "Un monde meilleur", already ? "Tout est déjà débloqué." : "Tous les skins sont débloqués.", "Préférences › Personnalisation — les succès, eux, restent à gagner.", 7, false);
        }

        internal QuickOpenPalette QuickOpenForProbe { get { ShowQuickOpen(); return _quickOpen; } }
        /// <summary>La palette telle qu'elle est (sans l'ouvrir) : pour l'essai qui l'ouvre par son raccourci.</summary>
        internal QuickOpenPalette QuickOpenAsIsForProbe { get { return _quickOpen; } }

        private void InsertFootnoteInActive()
        {
            if (_sheetView.IsVisible) _sheetView.InsertFootnote();
            else _editor.InsertFootnote();
        }

        /// <summary>Format › Lien vers une fiche (Ctrl+K), le bouton de la
        /// barre des fiches, « Modifier le lien… » des menus (refonte 07/10) :
        /// le dialogue cible + texte. Sous le caret, un lien existant est
        /// proposé tel quel et réécrit ; sinon l'expression sélectionnée est
        /// le texte, et si elle est mot pour mot le nom d'une fiche ou d'un
        /// écrit, la cible est proposée d'office.</summary>
        private async void InsertLinkInActive()
        {
            if (_editor.IsVisible == false
                && _sheetView.IsVisible == false) return;
            var titles = new List<string>();
            if (Profiles.Enabled(Profiles.Sheets)) // profil sans fiches (1.1.0) : les liens ne visent que les écrits
                foreach (var item in _project.AllItems())
                    if (item.Kind == ItemKind.Sheet) titles.Add(item.Title);
            foreach (var item in _project.AllItems())
                if (item.Kind == ItemKind.Text && (_current == null || item != _current))
                    titles.Add(item.Title);
            var sheet = _sheetView.IsVisible;
            // La sélection est RELEVÉE avant le dialogue (07/10) : modal, il
            // prend le clavier et le TextBox d'une fiche replie sa sélection
            // sur le caret — le lien s'insérait alors devant l'expression au
            // lieu de la remplacer (« [[Keira Varenh]]Keira Varenh »).
            if (sheet && !_sheetView.HasLinkTarget()) return; // aucune zone de texte n'a le clavier (07/10 soir)
            var existing = sheet ? _sheetView.CaptureLinkContext() : _editor.LinkAtCaret();
            if (existing != null && TimeLinks.IsTimeLink(existing.Target)) // un lien de date : sa propre fenêtre (1.2.0)
            {
                _sheetView.ForgetLinkContext();
                InsertTimeLinkInActive();
                return;
            }
            if (!sheet) _editor.CaptureLinkContext();
            string target, text;
            if (existing != null)
            {
                target = existing.Target;
                text = existing.Text;
            }
            else
            {
                text = (sheet ? _sheetView.SelectedBodyText() : _editor.SelectedPlainText()) ?? "";
                if (text.IndexOf('\n') >= 0 || text.IndexOf("]]", StringComparison.Ordinal) >= 0) text = "";
                target = Links.MatchTitle(text, titles);
            }
            var choice = await LinkDialog.Ask(this, titles, target, text, existing != null);
            if (choice == null) { _sheetView.ForgetLinkContext(); return; }
            if (sheet) _sheetView.ApplyWikiLink(choice.Target, choice.Text);
            else _editor.ApplyWikiLink(choice.Target, choice.Text);
            Ui.Post(DispatcherPriority.Background, new Action(UpdateLinksPanel)); // après le TextChanged différé d'une fiche (07/10)
        }

        /// <summary>Sonde : le dialogue du lien comme par le menu.</summary>
        public void InsertLinkPublic() { InsertLinkInActive(); }

        /// <summary>Sonde : les textes du panneau Liens du rail Général.</summary>
        public List<string> LinksPanelTextsForProbe()
        {
            var texts = new List<string>();
            foreach (var visual in _linksPanel.GetVisualDescendants())
            {
                var block = visual as TextBlock;
                if (block != null && !string.IsNullOrEmpty(block.Text)) texts.Add(block.Text);
            }
            return texts;
        }

        /// <summary>Sonde : le curseur de zoom est-il montré ?</summary>
        public bool ZoomPanelVisibleForProbe { get { return _zoomPanel != null && _zoomPanel.IsVisible; } }

        private async void NavigateToTitle(string title)
        {
            if (FollowTimeLink(title)) return; // un lien de date ouvre sa frise (1.2.0)
            var target = _project.FindByTitle(title);
            if (target != null)
            {
                _binder.SelectItem(target.Id);
                return;
            }
            // Un lien mort (1.0.5) : la fiche se crée ici même, titre
            // pré-rempli, CATÉGORIE au choix — plus de fiche parachutée dans
            // la première catégorie. Sans fiches (profil, 1.1.0) : rien.
            if (!Profiles.Enabled(Profiles.Sheets)) return;
            var choice = await NewSheetDialog.Ask(this, _project, null, title,
                "Aucun élément ne s'intitule « " + title + " » — la fiche sera créée :");
            if (choice == null) return;
            var sheets = _project.Category(Project.KeySheets);
            var home = _project.FindSheetCategory(choice.CategoryId);
            var sheet = new BinderItem
            {
                Kind = ItemKind.Sheet,
                Title = choice.Title,
                CategoryId = home != null ? home.Id : null,
                TemplateId = _project.BaseTemplateIdOf(home)
            };
            _history.Run(new History.AddItemAction(sheets, sheet, -1));
            MarkDirty();
            _binder.SelectItem(sheet.Id);
        }

        private void OnEditorEdited()
        {
            var perf = Perf.Begin();
            MarkDirty();
            Perf.End("abonnés : marquer modifié", perf);
            perf = Perf.Begin();
            OnEditorEditedCore();
            Perf.End("abonnés : capture du jour, pages, statistiques", perf);
        }

        private void OnEditorEditedCore()
        {
            // Le miroir épinglé suit l'original en cours de frappe (b47).
            if (_sidePin != null && _sidePin == _current) { _pinTimer.Stop(); _pinTimer.Start(); }
            // La capture quotidienne (b38, lot C) : à la première modification
            // du jour, l'état d'AVANT la frappe (la pile locale du composé s'en
            // souvient) — une par jour et par item, débrayable (Préférences).
            if (_current != null && _project != null && AppSettings.DailySnapshot) GuardDailySnapshot(_current);
            // The edited document's page count is stale (book folio offsets).
            if (_current != null)
            {
                // La composition à l'écran connaît déjà le compte (22/09) :
                // rien à recomposer plus tard pour la Pile ou le livre.
                // …sauf si l'écrit s'affiche sur une autre page que celle du
                // livre (09/10) : le cache compte alors sur le gabarit.
                var pages = EditorCountIsBookCount(_current) ? _editor.PrintPageCount : null;
                if (pages.HasValue) _pageCountCache[_current.Id] = pages.Value;
                else _pageCountCache.Remove(_current.Id);
            }
            _statsTimer.Stop();
            _statsTimer.Start();
        }

        private readonly HashSet<string> _dailyPending = new HashSet<string>();
        /// <summary>Au-delà, la capture du jour se prépare hors du fil d'interface.</summary>
        internal const int DailyAsyncChars = 120000;

        /// <summary>LA CAPTURE DU JOUR, SANS ACCROC (21/11). Elle fige l'état d'avant la première
        /// frappe du jour : sérialiser un écrit de 250 pages prenait 0,6 s, EN PLEINE FRAPPE.
        /// Pour un long écrit, la copie d'avant (un point d'annulation, que plus rien ne modifie)
        /// est sérialisée sur un autre fil, puis rangée au retour. Un écrit ordinaire reste
        /// capturé sur-le-champ, comme avant.</summary>
        private void GuardDailySnapshot(BinderItem item)
        {
            if (item.Kind != ItemKind.Text || SnapshotStore.HasToday(_project, item.Id, null) || _dailyPending.Contains(item.Id)) return;
            var atOpen = _editor.DocumentAtOpen();
            var project = _project;
            var size = 0;
            if (atOpen != null) foreach (var paragraph in atOpen.Paragraphs) size += PivotEdit.FlatLength(paragraph);
            if (atOpen == null || size < DailyAsyncChars || _launch.Probe && !DailyAsyncInProbe)
            {
                if (SnapshotStore.GuardDaily(project, item, atOpen, true, AppSettings.SnapshotCap) != null) OnSnapshotsChanged();
                return;
            }
            _dailyPending.Add(item.Id);
            System.Threading.Tasks.Task.Run(delegate
            {
                Snapshot prepared = null;
                try { prepared = SnapshotStore.Prepare(item, atOpen, "", SnapshotOrigin.Daily); }
                catch (Exception) { }
                Avalonia.Threading.Dispatcher.UIThread.Post(delegate
                {
                    _dailyPending.Remove(item.Id);
                    if (prepared == null || !ReferenceEquals(project, _project) || project.FindById(item.Id) == null) return;
                    if (SnapshotStore.HasToday(project, item.Id, null)) return;
                    if (SnapshotStore.Commit(project, prepared, AppSettings.SnapshotCap)) OnSnapshotsChanged();
                });
            });
        }

        /// <summary>Sonde : jouer la capture hors fil même en sonde (elle y est sinon immédiate, pour les étapes qui la lisent aussitôt).</summary>
        internal bool DailyAsyncInProbe;

        private void OnSynopsisChanged(object sender, TextChangedEventArgs e)
        {
            if (_loadingInspector || InspectedItem == null || InspectedItem.IsCategory) return;
            InspectedItem.Synopsis = _synopsisBox.Text;
            MarkDirty();
        }

        private void OnNotesChanged(object sender, TextChangedEventArgs e)
        {
            if (_loadingInspector || InspectedItem == null || InspectedItem.IsCategory) return;
            InspectedItem.Notes = _notesBox.Text;
            MarkDirty();
        }

        /// <summary>Unified Ctrl+Z / Ctrl+Y: the text editor claims the action
        /// while the writer types in it (its own native stack), the Binder
        /// history takes over otherwise. Prevents the window-level gesture from
        /// ever swallowing a text undo/redo into the (often empty) Pile stack.</summary>
        private async void DoUndo()
        {
            // L'outil de l'Atelier d'abord (25/12) : Chop-Chop annule son dernier geste sur les pages.
            var tool = _atelierView == null ? null : _atelierView.UndoOwner;
            if (tool != null && tool.CanUndo) { tool.Undo(); RefreshHistoryMenu(); return; }
            if (SplitOpen && _split.HasKeyboard && _split.TryUndo()) return; // le clavier est dans le volet scindé : c'est lui qu'on annule (21/11)
            if (_editor.IsVisible && _editor.TryUndo()) return;
            if (_sheetView.IsVisible && _sheetView.TryUndo()) return;
            if (_templateView.IsVisible) _templateView.CommitZones(); // la frappe en attente dans une zone de gabarit devient une étape (28/12)
            if (!_history.CanUndo) return;
            // Une annulation qui détruit du contenu (29/09 : Rémi a perdu des
            // fiches en défaisant leur création) demande d'abord.
            var destructive = _history.PeekUndo as History.IDestructiveUndo;
            var warning = destructive == null ? null : destructive.UndoWarning;
            if (warning != null)
            {
                var answer = await MessageDialog.Show(this, warning + "\n\nAnnuler quand même ?",
                    "Annuler", MessageButtons.YesNo, MessageIcon.Warning);
                if (answer != MessageResult.Yes) return;
                if (!_history.CanUndo) return;
            }
            var undoing = _history.PeekUndo;
            _history.Undo();
            AfterHistoryJump();
            NotifyHistoryStep(true, UndoNature.Of(undoing), null);
        }

        private void DoRedo()
        {
            var tool = _atelierView == null ? null : _atelierView.UndoOwner;
            if (tool != null && tool.CanRedo) { tool.Redo(); RefreshHistoryMenu(); return; }
            if (SplitOpen && _split.HasKeyboard && _split.TryRedo()) return;
            if (_editor.IsVisible && _editor.TryRedo()) return;
            if (_sheetView.IsVisible && _sheetView.TryRedo()) return;
            if (!_history.CanRedo) return;
            var redoing = _history.PeekRedo;
            _history.Redo();
            AfterHistoryJump();
            NotifyHistoryStep(false, UndoNature.Of(redoing), null);
        }

        /// <summary>CE QU'UN CTRL+Z VIENT DE RENDRE (30/11, Rémi) : dès qu'il ne
        /// s'agit pas du texte qu'on a sous les yeux — une suppression, une
        /// mise en forme, un réglage, un signalement ignoré — une notification
        /// dit quoi, pour qu'on ne défasse pas à la chaîne sans le savoir. Une
        /// seule à la fois : la suivante remplace la précédente. Sans son.</summary>
        private void NotifyHistoryStep(bool undone, string label, string detail)
        {
            if (string.IsNullOrEmpty(label)) return;
            LastHistoryNoticeForProbe = (undone ? "Annulé : " : "Rétabli : ") + label;
            for (var i = _toastHost.Children.Count - 1; i >= 0; i--)
                if (Equals(_toastHost.Children[i].Tag, "toast-history")) _toastHost.Children.RemoveAt(i);
            ShowToast(null, undone ? "Annulé" : "Rétabli", label, detail, 4, false);
            if (_toastHost.Children.Count > 0) _toastHost.Children[_toastHost.Children.Count - 1].Tag = "toast-history";
        }

        internal string LastHistoryNoticeForProbe;
        internal void DoUndoForProbe() { DoUndo(); }
        /// <summary>Sonde : le menu Édition s'ouvre ; « Annuler » et « Rétablir » y sont-ils actifs ?</summary>
        internal bool[] EditMenuOpenedForProbe()
        {
            _editMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            return new[] { _undoMenu.IsEnabled, _redoMenu.IsEnabled };
        }
        /// <summary>Sonde : l'historique du PROJET a un geste à rétablir (laissé, parfois, par une sonde jouée avant).</summary>
        internal bool ProjectRedoForProbe { get { return _history.CanRedo; } }
        internal void RefreshShortcutsForProbe() { RefreshShortcuts(); }
        internal int ToastsForProbe { get { return _toastHost.Children.Count; } }
        internal void ClearToastsForProbe() { _toastHost.Children.Clear(); }
        internal SearchPanel SearchPanelForProbe { get { return _searchPanel; } }
        internal void SetCalmForProbe(bool calm) { SetCalmMode(calm); }
        internal void DoRedoForProbe() { DoRedo(); }
        internal int HistoryToastsForProbe
        {
            get
            {
                var count = 0;
                foreach (var child in _toastHost.Children) if (Equals(child.Tag, "toast-history")) count++;
                return count;
            }
        }

        private void AfterHistoryJump()
        {
            MarkDirty();
            // The current item may have been removed (undone add) or brought back.
            if (_current != null && _project.FindById(_current.Id) == null)
            {
                _current = null; _inspected = null; _inspectedGroup = null;
                ShowItem(null);
                UpdateInspector();
                UpdateStats();
            }
            TabsPrune(); // un ajout annulé emporte son onglet (1.1.0)
        }

        /// <summary>« ANNULER » ET « RÉTABLIR » DISENT CE QUE LA TOUCHE FERA (24/12, revue 2.0.0) : le menu ne
        /// suivait que l'historique du projet, alors que DoUndo et DoRedo essaient d'abord le volet scindé,
        /// l'éditeur, puis la fiche — « Annuler » restait grisé pendant qu'on écrivait. Les mêmes sources,
        /// dans le même ordre.</summary>
        private bool CanUndoNow()
        {
            var tool = _atelierView == null ? null : _atelierView.UndoOwner;
            if (tool != null && tool.CanUndo) return true;
            return (SplitOpen && _split.HasKeyboard && _split.CanUndo) || (_editor.IsVisible && _editor.CanUndo)
                || (_sheetView.IsVisible && _sheetView.CanUndo) || _history.CanUndo;
        }

        private bool CanRedoNow()
        {
            var tool = _atelierView == null ? null : _atelierView.UndoOwner;
            if (tool != null && tool.CanRedo) return true;
            return (SplitOpen && _split.HasKeyboard && _split.CanRedo) || (_editor.IsVisible && _editor.CanRedo)
                || (_sheetView.IsVisible && _sheetView.CanRedo) || _history.CanRedo;
        }

        private void RefreshHistoryMenu()
        {
            _undoMenu.IsEnabled = CanUndoNow();
            _redoMenu.IsEnabled = CanRedoNow();
        }

        private void OnHistoryChanged()
        {
            RefreshHistoryMenu();
            ScheduleAchievementCheck(); // états, épingles, fiches, plans…
        }

        private DispatcherTimer _sectionsTimer;

        /// <summary>LES AGRÉGATS RESTÉS À L'ÉCRAN (24/12, Rémi) : la liste d'un agrégat se calcule à l'affichage de sa
        /// fiche. Une fiche qui RESTE affichée — épinglée au rail, dans le volet scindé, ou au centre pendant qu'on
        /// écrit dans le volet — ne se réaffiche pas : toute modification du projet la fait donc recalculer, un
        /// instant après la dernière frappe (rien ne se passe si aucune fiche montrée ne porte d'agrégat).</summary>
        private void TouchSections()
        {
            var pinned = _sidePin != null && _sidePin.Kind == ItemKind.Sheet && _pinnedHost != null && _pinnedHost.IsVisible && _sidePin.Document != null
                && SheetSections.Find(_sidePin.Document.ToPlainText() ?? "").Count > 0;
            var shown = (_sheetView != null && _sheetView.IsVisible && _sheetView.HasSections) || (SplitOpen && _split.SheetHasSections);
            if (!pinned && !shown) return;
            if (_sectionsTimer == null)
            {
                _sectionsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
                _sectionsTimer.Tick += delegate { _sectionsTimer.Stop(); RefreshShownSections(); };
            }
            _sectionsTimer.Stop();
            _sectionsTimer.Start();
        }

        internal void RefreshShownSections()
        {
            if (_project == null) return;
            if (_sidePin != null && _sidePin.Kind == ItemKind.Sheet) RefreshSidePin();
            if (_sheetView != null && _sheetView.IsVisible) _sheetView.RefreshSections();
            if (SplitOpen) _split.RefreshSections();
        }

        private DispatcherTimer _editionTimer;
        internal int EditionRefreshesForProbe;

        /// <summary>La Pile et le rail rattrapent ce qui a été tapé dans l'onglet Édition.</summary>
        internal void FlushEditionTyping()
        {
            if (_editionTimer == null || !_editionTimer.IsEnabled) return;
            _editionTimer.Stop();
            EditionRefreshesForProbe++;
            UpdateInspector();
            _binder.Rebuild();
        }

        private void MarkDirty()
        {
            TouchSections();
            if (_graphView != null) _graphView.Stale = true; // le graphe se recalculera à sa prochaine ouverture (28/10)
            _recoveryDirty = true; // le secours suit chaque modification (18/09)
            if (_dirty) return;
            _dirty = true;
            if (_dirtySince == null) _dirtySince = DateTime.Now; // « Vivre dangereusement »
            UpdateTitle();
        }

        // ============================================================= import / export

        private const string DocumentImportFilter =
            "Documents (*.docx;*.odt;*.rtf;*.md;*.txt;*.doc;*.gdoc;*.pdf)|*.docx;*.odt;*.rtf;*.md;*.txt;*.doc;*.gdoc;*.pdf|" +
            "Tous les fichiers (*.*)|*.*";

        private async void ImportDocuments()
        {
            var dialogPaths = await Ui.PickOpenFiles(this, "", DocumentImportFilter);
            if (dialogPaths == null || dialogPaths.Length == 0) return;
            var container = _binder.CurrentContainer();
            dialogPaths = await PreparePdfImport(dialogPaths);
            if (dialogPaths.Length == 0) return;
            ImportDocumentFiles(container, dialogPaths, true);
        }

        // ---------------------------------------------------------------- l'import PDF (21/11)

        private static bool IsPdfPath(string path) { return System.IO.Path.GetExtension(path ?? "").ToLowerInvariant() == ".pdf"; }

        /// <summary>Sonde : la réponse à la question « télécharger PdfPig ? » sans fenêtre (null = la poser).</summary>
        internal bool? PdfPigAnswerForProbe;
        /// <summary>Sonde : une archive locale à installer au lieu du téléchargement.</summary>
        internal string PdfPigPackageForProbe;
        internal string LastPdfPromptForProbe;
        private readonly List<string> _pdfImportNotes = new List<string>();

        /// <summary>AVANT D'IMPORTER UN PDF (21/11, Rémi) : PdfPig, la
        /// bibliothèque qui les lit, n'est pas livrée avec Marabook. Si elle
        /// manque, on le DIT et on demande ; sur un oui, elle est téléchargée
        /// depuis NuGet, vérifiée, installée, puis l'import continue. Sur un
        /// non (ou un échec), les PDF sont retirés du lot, le reste s'importe.</summary>
        private async Task<string[]> PreparePdfImport(string[] paths)
        {
            var any = false;
            foreach (var path in paths) if (IsPdfPath(path)) any = true;
            if (!any || PdfPigBridge.Installed) return paths;
            var others = new List<string>();
            foreach (var path in paths) if (!IsPdfPath(path)) others.Add(path);
            LastPdfPromptForProbe = Exchange.PdfPigPackage.Prompt;
            var accepted = PdfPigAnswerForProbe ?? (await MessageDialog.Show(this, Exchange.PdfPigPackage.Prompt, "Importer un PDF", MessageButtons.YesNo, MessageIcon.Question) == MessageResult.Yes);
            if (!accepted) return others.ToArray();
            ShowToast(null, "Import PDF", "Téléchargement de PdfPig…", Exchange.PdfPigPackage.DownloadMegabytes + " Mo depuis " + Exchange.PdfPigPackage.Host + " — l'import suivra.", 8);
            var local = PdfPigPackageForProbe;
            var problem = await Task.Run(delegate { return local != null ? Task.FromResult(PdfPigBridge.InstallFromFile(local)) : PdfPigBridge.DownloadAndInstall(); });
            if (problem != null)
            {
                if (PdfPigAnswerForProbe == null) await MessageDialog.Show(this, problem, "Importer un PDF", MessageButtons.OK, MessageIcon.Warning);
                else ShowToast(null, "Import PDF", null, problem, 5);
                return others.ToArray();
            }
            ShowToast(null, "Import PDF", "PdfPig est installée", "Version " + Exchange.PdfPigPackage.Version + ", vérifiée. Les prochains PDF s'importeront sans rien télécharger.", 5);
            return paths;
        }

        /// <summary>Le lot déposé à la souris : même question avant, si un PDF en fait partie.</summary>
        private async void ImportDocumentsPrepared(BinderItem container, string[] paths, bool select)
        {
            paths = await PreparePdfImport(paths);
            if (paths.Length > 0) ImportDocumentFiles(container, paths, select);
        }

        internal List<string> LastSkippedImagesForProbe = new List<string>();

        internal async Task ImportDocumentsForProbe(BinderItem container, string[] paths)
        {
            paths = await PreparePdfImport(paths);
            if (paths.Length > 0) ImportDocumentFiles(container, paths, false);
        }

        /// <summary>Les extensions que « Importer des documents » sait lire —
        /// les mêmes pour le glisser-déposer (29/09).</summary>
        private static readonly string[] DocumentExtensions = { ".docx", ".odt", ".rtf", ".md", ".markdown", ".txt", ".doc", ".gdoc", ".pdf" };

        public static bool IsDocumentPath(string path)
        {
            var ext = System.IO.Path.GetExtension(path ?? "").ToLowerInvariant();
            return Array.IndexOf(DocumentExtensions, ext) >= 0;
        }

        /// <summary>Des fichiers de l'Explorateur / du Finder déposés sur la
        /// Pile ou un tableau (29/09) : dans Écrits (racine, livre, partie,
        /// dossier), les documents deviennent des écrits du conteneur visé ;
        /// ailleurs (Recherche), ils entrent en médias comme avant. Un fichier
        /// qui n'est pas un document, lâché dans Écrits, est signalé — jamais
        /// importé en douce ailleurs.</summary>
        internal void ImportDroppedFiles(BinderItem container, string[] paths) // internal : la sonde le joue sans souris
        {
            if (_project == null || container == null || paths == null || paths.Length == 0) return;
            if (!container.CanHaveChildren) container = container.Parent;
            if (container == null) return;
            if (container.RootCategory().CategoryKey != Project.KeyWritings)
            {
                _binder.ImportMediaFiles(container, paths);
                return;
            }
            var documents = new List<string>();
            var others = new List<string>();
            foreach (var path in paths)
                (IsDocumentPath(path) ? documents : others).Add(path);
            if (documents.Count > 0) ImportDocumentsPrepared(container, documents.ToArray(), false);
            if (others.Count > 0)
            {
                var names = new List<string>();
                foreach (var path in others) names.Add(System.IO.Path.GetFileName(path));
                MessageDialog.Show(this,
                    "Dans Écrits, seuls les documents s'importent par glisser-déposer (Word, LibreOffice, RTF, Markdown, texte brut, PDF). "
                    + "Pour les autres fichiers, déposez-les dans Recherche :\n\n" + string.Join("\n", names.ToArray()),
                    AppName, MessageButtons.OK, MessageIcon.Information);
            }
        }

        /// <summary>Importe des documents comme écrits de « parent » (menu
        /// Fichier › Importer, ou glisser-déposer). select = ouvrir le dernier
        /// importé ; sinon la Pile et les tableaux se rafraîchissent sur place.</summary>
        private void ImportDocumentFiles(BinderItem parent, string[] paths, bool select)
        {
            if (parent == null || paths == null || paths.Length == 0) return;
            var items = new List<BinderItem>();
            var errors = new List<string>();
            var skippedImages = new List<string>(); // « document — 2 images EMF » (21/11)
            _pdfImportNotes.Clear();
            foreach (var path in paths)
            {
                var name = System.IO.Path.GetFileNameWithoutExtension(path);
                var skipped = new List<string>();
                try
                {
                    Exchange.ImportedImages.SkippedSink = skipped.Add;
                    var document = ImportOneDocument(path);
                    Exchange.ImportedImages.SkippedSink = null;
                    if (skipped.Count > 0) skippedImages.Add("« " + System.IO.Path.GetFileName(path) + " » — " + Exchange.ImportedImages.Describe(skipped));
                    if (document == null) continue; // .gdoc guidance already shown
                    items.Add(new BinderItem { Kind = ItemKind.Text, Title = name, Document = document });
                }
                catch (Exception error)
                {
                    errors.Add(name + " — " + error.Message);
                }
                finally { Exchange.ImportedImages.SkippedSink = null; }
            }
            LastSkippedImagesForProbe = skippedImages;
            if (items.Count > 0)
            {
                _history.Run(new History.AddItemsAction(parent, items));
                MarkDirty();
                // Imports may have merged new named styles into the sheet.
                _editor.SetStyleSheet(_project.Styles);
                _stylesBefore = _project.Styles.Clone(); // nouvelle base, sans point d'annulation (28/09)
                _sheetView.SetStyleSheet(_project.Styles); SplitReload();
                if (select) _binder.SelectItem(items[items.Count - 1].Id);
                else { _binder.Rebuild(); RefreshOpenCorkboards(); UpdateInspector(); }
            }
            if (errors.Count > 0)
                MessageDialog.Show(this, "Documents non importés :\n\n" + string.Join("\n", errors.ToArray()),
                    AppName, MessageButtons.OK, MessageIcon.Warning);
            // Les images que l'import n'a pas pu reprendre (EMF, WMF, SVG…) : dites, avec le remède (21/11).
            if (skippedImages.Count > 0 && !_launch.Probe)
                MessageDialog.Show(this, "Images non reprises à l'import :\n\n" + string.Join("\n", skippedImages.ToArray()) + "\n\n" + Exchange.ImportedImages.SkippedAdvice,
                    AppName, MessageButtons.OK, MessageIcon.Information);
            // Un PDF importé dit ce qui a été DÉDUIT de sa mise en page (21/11) : l'auteur sait quoi relire.
            if (_pdfImportNotes.Count > 0)
                ShowToast(null, _pdfImportNotes.Count > 1 ? "PDF importés" : "PDF importé", null, string.Join("\n", _pdfImportNotes.ToArray()), 9);
            // Les personnages du texte importé (b49) : proposés, jamais imposés — ni proposés sans fiches (profil, 1.1.0).
            if (items.Count > 0 && Profiles.Enabled(Profiles.Sheets))
                OfferCharacters(items, items.Count == 1 ? items[0].Title : items.Count + " documents importés", false);
        }

        private TextDocument ImportOneDocument(string path)
        {
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            // Les images du document entrent dans le magasin du projet (23/09).
            if (ext == ".docx") return Exchange.Docx.Import(path, _project.Styles, _project);
            if (ext == ".odt") return Exchange.Odt.Import(path, _project.Styles, _project);
            if (ext == ".rtf") return Exchange.Rtf.Import(path, _project.Styles, _project); // images \pict (0.50.0)
            if (ext == ".md" || ext == ".markdown")
                return Exchange.MarkdownExchange.Import(File.ReadAllText(path), System.IO.Path.GetDirectoryName(path), _project); // ![…](fichier)
            if (ext == ".txt") return TextDocument.FromPlainText(File.ReadAllText(path));
            if (ext == ".doc")
                return Exchange.Docx.Import(Exchange.ExternalBridge.DocToDocx(path), _project.Styles, _project);
            if (ext == ".pdf")
            {
                // PdfPig lit les mots, Marabook refait les paragraphes (21/11) ; un PDF scanné n'a rien à lire.
                var imported = PdfPigBridge.Import(path);
                if (imported.NoText) throw new InvalidOperationException(Exchange.PdfImport.Summary(imported));
                _pdfImportNotes.Add(System.IO.Path.GetFileName(path) + " : " + Exchange.PdfImport.Summary(imported));
                return imported.Document;
            }
            if (ext == ".gdoc")
            {
                MessageDialog.Show(this, Exchange.ExternalBridge.GdocGuidance,
                    AppName, MessageButtons.OK, MessageIcon.Information);
                return null;
            }
            throw new InvalidOperationException("format non pris en charge (" + ext + ")");
        }

        /// <summary>L'OBJECTIF JOURNALIER (04/12, Rémi) : il a quitté le Journal pour une fenêtre à lui,
        /// ouverte par « Régler l'objectif » de l'Accueil.</summary>
        private async void ShowDailyGoal()
        {
            if (_project == null) return;
            var answer = await DailyGoalDialog.Ask(this, _project.Journal.DailyGoal);
            if (answer == null || answer.Value == _project.Journal.DailyGoal) return;
            _project.Journal.DailyGoal = answer.Value;
            MarkDirty();
            if (_homeView.IsVisible) _homeView.Refresh();
            _journalView.Refresh();
            UpdateStats();
        }

        // ---------------------------------------------------------------- importer depuis un .plot (04/12)

        private async void ImportFromPlotDialog()
        {
            if (_project == null) return;
            var path = await Ui.PickOpenFile(this, "", PlotFile.OpenFilter);
            if (path == null) return;
            await ImportFromPlot(path, null);
        }

        /// <summary>IMPORTER DEPUIS UN .PLOT (2.0.0, 04/12, Rémi) : l'autre projet est relu du disque,
        /// la fenêtre laisse choisir (« Tout » ou au détail) et dit les conflits, puis l'import se
        /// fait en UNE action annulable. choose = la sonde, qui coche à la place de la fenêtre.</summary>
        internal async Task<PlotImport.Outcome> ImportFromPlot(string path, Action<PlotImport> choose)
        {
            if (_project == null) return null;
            if (_path != null && PlotTiles.SamePath(path, _path))
            {
                if (choose == null) await MessageDialog.Show(this, "C'est le projet ouvert : il n'a rien à s'importer à lui-même.", "Importer depuis un .plot", MessageButtons.OK, MessageIcon.Information);
                return null;
            }
            Project source = null;
            Exception failure = null;
            var warnings = new List<string>();
            _busy.Begin();
            try { source = await Task.Run(delegate { return PlotFile.Load(path, warnings); }); }
            catch (Exception error) { failure = error; }
            finally { _busy.End(); }
            if (failure != null || source == null)
            {
                if (choose == null) await MessageDialog.Show(this, "Ce fichier n'a pas pu être lu : " + (failure == null ? "il est vide." : failure.Message), "Importer depuis un .plot", MessageButtons.OK, MessageIcon.Warning);
                return null;
            }
            if (source.ReadOnlyNewerFormat)
            {
                if (choose == null) await MessageDialog.Show(this, "Ce projet a été enregistré par un Marabook plus récent : mettez Marabook à jour pour en importer des éléments.", "Importer depuis un .plot", MessageButtons.OK, MessageIcon.Warning);
                return null;
            }
            var import = new PlotImport(source, _project);
            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (choose != null) choose(import);
            else
            {
                var any = import.Sections().Count > 0;
                foreach (var frame in PlotImport.Frames) if (import.FrameCount(frame) > 0) any = true;
                if (!any)
                {
                    await MessageDialog.Show(this, "« " + name + " » n'a rien que ce projet n'ait déjà.", "Importer depuis un .plot", MessageButtons.OK, MessageIcon.Information);
                    return null;
                }
                if (!await PlotImportDialog.Show(this, import, name)) return null;
            }
            if (!import.HasSelection) return null;
            CommitCurrentForImport();
            PlotImport.Outcome outcome = null;
            _busy.Run(delegate { outcome = import.Apply(); });
            if (outcome == null || outcome.Empty)
            {
                if (choose == null) await MessageDialog.Show(this, "Rien à importer : tout était déjà dans ce projet.", "Importer depuis un .plot", MessageButtons.OK, MessageIcon.Information);
                return outcome;
            }
            _history.Run(new History.PlotImportAction(outcome)); // OnHistoryApplied rafraîchit tout
            if (choose == null)
            {
                var lines = new List<string> { outcome.Summary };
                foreach (var note in outcome.Notes) lines.Add(note.Text);
                lines.Add(Ui.ActionKeys("undo") + " annule tout l'import d'un coup.");
                var warned = outcome.Notes.Exists(delegate(PlotImport.Note note) { return note.Warning; });
                await MessageDialog.Show(this, string.Join("\n\n", lines.ToArray()), "Importer depuis un .plot", MessageButtons.OK, warned ? MessageIcon.Warning : MessageIcon.Information);
            }
            return outcome;
        }

        /// <summary>Ce qui est en cours de frappe rejoint le modèle avant que l'import ne le lise.</summary>
        private void CommitCurrentForImport()
        {
            try { CommitActive(); }
            catch (Exception) { }
        }

        /// <summary>Un import depuis un .plot vient d'être posé, défait ou refait : tout ce qui montre
        /// le projet suit — la Pile, les styles, les polices, les fiches, les frises, les cartes.</summary>
        private void AfterPlotImport(PlotImport.Outcome outcome)
        {
            MarkDirty();
            _project.ForgetIndex();
            if (outcome.FontsChanged) ProjectFontStore.Use(_project);
            if (outcome.StylesChanged) ApplyStyleSheet();
            ApplyFontSubstitutions();
            RefreshFontAlert();
            RefreshOpenCorkboards();
            if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
            if (_dictionaryView.IsVisible) _dictionaryView.Refresh();
            RefreshTimelineViews();
            RefreshMapViews();
            UpdateInspector();
        }

        private async void ImportScrivener()
        {
            if (!await ConfirmDiscard()) return;
            var dialogPath = await Ui.PickOpenFile(this, "", Exchange.Scrivener.Filter);
            if (dialogPath == null) return;
            try
            {
                var project = Exchange.Scrivener.Import(dialogPath);
                LoadProject(project, null);
                _dirty = true; // freshly migrated, not yet saved as .plot
                UpdateTitle();
                MessageDialog.Show(this,
                    "Projet Scrivener importé. Pensez à l'enregistrer au format .plot (" + Ui.ActionKeys("save") + ").",
                    AppName, MessageButtons.OK, MessageIcon.Information);
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Import Scrivener impossible :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Error);
            }
        }

        private static string SafeFileName(string name)
        {
            return Persistence.FileNames.Clean(name, "document");
        }

        // ============================================================= styles

        private async void OpenStylesDialog()
        {
            CommitActive();
            // Le résultat est null quand le dialogue est annulé (Échap, Annuler,
            // la croix) : tester la TÂCHE ne suffisait pas, et la feuille nulle
            // faisait planter le point d'annulation puis chaque enregistrement
            // (rapports du 28/09 11h24-11h27).
            var sheet = await StylesDialog.Show(this, _project.Styles, StyleScopeContext.ForItem(_project, _current));
            if (sheet == null || _project == null) return;
            _project.Styles = sheet;
            ApplyStyleSheet();
            if (_bookView.IsVisible) _bookView.RefreshStyles(); // feuille remplacée (revue 22/09)
            MarkDirty();
        }

        /// <summary>La feuille du projet a changé (dialogue, onglet Styles du
        /// livre, Préférences) : les styles globaux remontent aux réglages,
        /// l'éditeur et les fiches se rechargent.</summary>
        private void ApplyStyleSheet()
        {
            RememberStylesForUndo();
            GlobalStyles.Push(_project);
            _editor.SetStyleSheet(_project.Styles);
            _editor.Reload();
            _sheetView.SetStyleSheet(_project.Styles); SplitReload();
            _sheetView.ReloadBody();
        }

        /// <summary>Pour la sonde : la feuille du projet a été éditée en place
        /// (comme par l'onglet Styles du livre) — même chemin que l'événement.</summary>
        public void StylesEditedInPlace()
        {
            if (_project == null) return;
            ApplyStyleSheet();
            MarkDirty();
        }

        /// <summary>La feuille vient de changer (28/09) : la feuille d'AVANT
        /// devient un point d'annulation sur l'écrit ouvert, et la feuille
        /// d'après est clonée pour le prochain changement. Rien pendant une
        /// restauration (ce serait un point de trop).</summary>
        private void RememberStylesForUndo()
        {
            if (_project == null || _project.Styles == null) return;
            if (!_restoringStyles && _stylesBefore != null) _editor.PushStylesUndo(_stylesBefore);
            _stylesBefore = _project.Styles.Clone();
        }

        /// <summary>Le diagramme relationnel (1.1.0) : l'éditeur des natures de
        /// relation du projet, en plein écran. Appliqué, le schéma du projet
        /// change (les fiches ne changent que si l'on a renommé une nature
        /// qu'elles emploient, et après accord) : la fiche ouverte se refait.</summary>
        private async void OpenRelationsEditor()
        {
            if (_project == null || !Profiles.Enabled(Profiles.Sheets)) return;
            CommitActive();
            var applied = await RelationsEditorWindow.Open(this, _project);
            if (!applied || _project == null) return;
            RelationKinds.Active = _project.RelationSchema;
            MarkDirty();
            if (_current != null && _current.Kind == ItemKind.Sheet)
                _sheetView.LoadItem(_current, _project.TemplateOf(_current));
        }

        private async void OpenTemplatesDialog()
        {
            CommitActive();
            var templates = await TemplatesDialog.Show(this, _project.Templates, _project);
            if (templates == null || _project == null) return; // annulé (28/09)
            _project.Templates = templates;
            // Re-render the current sheet: its fields may have changed.
            if (_current != null && _current.Kind == ItemKind.Sheet)
                _sheetView.LoadItem(_current, _project.TemplateOf(_current));
            MarkDirty();
        }

        // ============================================================= page setup

        private void InsertPageBreakInActive()
        {
            if (_editor.IsVisible) _editor.InsertPageBreak();
        }

        private void InsertImageInActive()
        {
            if (_sheetView.IsVisible) _sheetView.InsertImage();
            else if (_editor.IsVisible) _editor.InsertImage();
        }

        private void RouteToActiveEditor(string what)
        {
            var sheet = _sheetView.IsVisible;
            if (!sheet && _editor.IsVisible == false) return;
            if (what == "rule") { if (sheet) _sheetView.InsertRule(); else _editor.InsertRule(); }
            else if (what == "separator") { if (sheet) _sheetView.InsertSeparator(); else _editor.InsertSeparator(); }
        }

        // « Paramètres du projet » a disparu le 22/09 : l'auteur vit dans
        // Préférences › Auteur (et par livre), le séparateur de scène est un
        // style (Préférences › Styles globaux, ou l'onglet Styles du livre).

        // ============================================================= printing (phase 4a)

        /// <summary>What preview/print applies to: the open text or sheet, or
        /// the selected folder/category assembled in reading order (continuous
        /// pagination across its documents).</summary>
        private TextDocument BuildPrintable(out string name)
        {
            PageSetup setup;
            return BuildPrintable(out name, out setup);
        }

        private TextDocument BuildPrintable(out string name, out PageSetup setup)
        {
            name = null;
            setup = _project.Page;
            CommitActive();
            if (_current != null
                && (_current.Kind == ItemKind.Text || _current.Kind == ItemKind.Sheet))
            {
                name = _current.Title;
                if (_current.Page != null) setup = _current.Page;
                // Une fiche qui porte un agrégat s'imprime avec sa liste, figée (24/12, Rémi) — jamais avec sa marque.
                if (_current.Kind == ItemKind.Sheet && _current.Document != null)
                {
                    var source = _current.Document.ToPlainText() ?? "";
                    if (SheetSections.Find(source).Count > 0) return Links.Strip(TextDocument.FromPlainText(SheetSections.Expand(source, _project, _current)));
                }
                return Links.Strip(_current.Document); // marques de [[liens]] retirées (18/09)
            }
            if (_current != null && _current.IsContainer)
            {
                name = _current.Title;
                // A book's pages follow its gabarit, whatever the project says.
                if (_current.Kind == ItemKind.Book && _current.Book != null)
                    setup = _current.Book.Template;
                return Links.Strip(Exchange.Compiler.Build(_project, _current, new Exchange.CompileOptions
                {
                    TitlePage = false,
                    ChapterHeadings = false,
                    PageBreakPerText = true
                }));
            }
            MessageDialog.Show(this,
                "Sélectionnez un écrit, une fiche ou un dossier à mettre en pages.",
                AppName, MessageButtons.OK, MessageIcon.Information);
            return null;
        }

        private void ShowPrintPreview()
        {
            string name;
            PageSetup setup;
            var document = BuildPrintable(out name, out setup);
            if (document == null) return;
            try
            {
                var offset = _current != null && _current.Kind == ItemKind.Text
                    ? ComputeFolioOffset(_current) : 0;
                var decor = _current != null && _current.Kind == ItemKind.Text
                    ? PageDecor.For(_current, _project) : null;
                PreviewPdf(document, setup, name, new Print.PdfExportOptions(), decor, offset); // l'aperçu = le PDF dans la visionneuse (trois OS)
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Aperçu impossible :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Error);
            }
        }

        private void PrintCurrent()
        {
            string name;
            PageSetup setup;
            var document = BuildPrintable(out name, out setup);
            if (document == null) return;
            try
            {
                var offset = _current != null && _current.Kind == ItemKind.Text
                    ? ComputeFolioOffset(_current) : 0;
                var decor = _current != null && _current.Kind == ItemKind.Text
                    ? PageDecor.For(_current, _project) : null;
                PreviewPdf(document, setup, name, new Print.PdfExportOptions(), decor, offset); // imprimer = le PDF dans la visionneuse (trois OS)
                UnlockAchievement(Achievements.OldSchool); // « À l'ancienne »
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Impression impossible :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Error);
            }
        }

        /// <summary>4b-2 : the home-grown print-ready PDF (embedded subset
        /// fonts, trim/bleed boxes, crop marks) — no printer driver involved.</summary>
        // ============================================================= EPUB (22/09)

        private bool TextOrBookActive()
        {
            return _current != null && (_current.Kind == ItemKind.Text || _current.Kind == ItemKind.Book);
        }

        // ---------------------------------------------------------------- l'Encyclopédie (31/10)

        private void ExportEncyclopediaAll()
        {
            ExportEncyclopedia(Exchange.EncyclopediaSelection.All());
        }

        /// <summary>L'EXPORT DES FICHES (1.1.0, 31/10, Rémi) : le dialogue
        /// (fiches cochées, options), un dossier choisi, le dossier
        /// « <Titre> » écrit dedans (HTML), les options retenues dans le
        /// projet, l'accueil ouvert dans le navigateur.</summary>
        private async void ExportEncyclopedia(Exchange.EncyclopediaSelection preset)
        {
            if (_project == null) return;
            CommitActive();
            var answer = await EncyclopediaExportDialog.Ask(this, _project, preset, Exchange.Encyclopedia.DefaultOptions(_project));
            if (answer == null) return;
            // Ce qui est entré dans la fenêtre est gardé dès maintenant (1/11, Rémi) : même si l'on renonce au dossier, ou si l'export échoue.
            RememberEncyclopediaOptions(answer.Options);
            string folder;
            try
            {
                var titled = answer.Options.TitleFor(_project);
                // Le dialogue d'enregistrement plutôt que le sélecteur de dossier (plantage du 1/11, voir Ui.PickFolder) : l'emplacement et le nom du dossier en un geste.
                folder = await Ui.PickNewFolder(this, "Où poser le dossier de l'Encyclopédie ?", SafeFileName(titled));
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Le choix du dossier a échoué : " + error.Message, "Encyclopédie", MessageButtons.OK, MessageIcon.Warning);
                return;
            }
            if (folder == null) return;
            try
            {
                if (System.IO.File.Exists(folder)) throw new InvalidOperationException("un fichier porte déjà ce nom — choisissez un autre nom de dossier.");
                if (EncyclopediaOptions.IsData(answer.Options.Format))
                {
                    // 21/11 — les fiches en données : Markdown (un fichier par fiche) ou CSV (un tableau par catégorie).
                    var data = Exchange.Encyclopedia.Build(_project, answer.Selection, Exchange.SheetData.DataOptions(answer.Options), AppSettings.Lexicon);
                    var markdown = answer.Options.Format == EncyclopediaOptions.FormatMarkdown;
                    var files = markdown ? Exchange.SheetData.WriteMarkdown(folder, data) : Exchange.SheetData.WriteCsv(folder, data);
                    ShowToast(null, markdown ? "Fiches exportées en Markdown" : "Fiches exportées en CSV", data.Title,
                        data.SheetCount + (data.SheetCount > 1 ? " fiches" : " fiche") + " — " + files.Count + (files.Count > 1 ? " fichiers" : " fichier") + " dans " + folder, 6);
                    if (answer.Options.OpenAfter)
                    {
                        try { AppPlatform.OpenWithShell(folder); }
                        catch { }
                    }
                    return;
                }
                var document = Exchange.Encyclopedia.Build(_project, answer.Selection, Skin.DressExport(answer.Options), AppSettings.Lexicon); // au skin de l'application (21/11)
                var written = Exchange.HtmlEncyclopedia.Write(folder, document, _project);
                ShowToast(null, "Encyclopédie exportée", document.Title,
                    document.SheetCount + (document.SheetCount > 1 ? " fiches" : " fiche") + (document.Lexicon.Count > 0 ? ", le Lexique" : "") + " — " + written.Count + " fichiers dans " + folder, 6);
                if (answer.Options.OpenAfter)
                {
                    try { AppPlatform.OpenWithShell(System.IO.Path.Combine(folder, Exchange.HtmlEncyclopedia.IndexFile)); }
                    catch { }
                }
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "L'export de l'Encyclopédie a échoué : " + error.Message, "Encyclopédie", MessageButtons.OK, MessageIcon.Warning);
            }
        }

        /// <summary>Les options de l'Encyclopédie appartiennent à l'œuvre : le
        /// projet les retient (et se salit) quand elles changent.</summary>
        private void RememberEncyclopediaOptions(EncyclopediaOptions options)
        {
            if (_project == null || options == null) return;
            var before = _project.Encyclopedia == null ? null : _project.Encyclopedia.Signature();
            if (before == options.Signature()) return;
            _project.Encyclopedia = options.Clone();
            MarkDirty();
        }

        /// <summary>Sonde : toutes les fiches, options d'office, dans ce dossier ; rend le nombre de fichiers écrits.</summary>
        internal int ExportSheetDataForProbe(string folder, bool markdown)
        {
            var data = Exchange.Encyclopedia.Build(_project, Exchange.EncyclopediaSelection.All(), Exchange.SheetData.DataOptions(Exchange.Encyclopedia.DefaultOptions(_project)), AppSettings.Lexicon);
            return (markdown ? Exchange.SheetData.WriteMarkdown(folder, data) : Exchange.SheetData.WriteCsv(folder, data)).Count;
        }

        internal int ExportEncyclopediaForProbe(string folder)
        {
            var document = Exchange.Encyclopedia.Build(_project, Exchange.EncyclopediaSelection.All(), Skin.DressExport(Exchange.Encyclopedia.DefaultOptions(_project)), AppSettings.Lexicon);
            return Exchange.HtmlEncyclopedia.Write(folder, document, _project).Count;
        }

        /// <summary>Le BAT dans l'aperçu (4b-3) : produit le PDF EXACT dans un
        /// fichier temporaire et l'ouvre dans la visionneuse du système —
        /// boîtes, fond perdu, traits et imposition compris.</summary>
        private bool PreviewPdf(TextDocument document, PageSetup setup, string name,
            Print.PdfExportOptions options, PageDecor decor, int folioOffset, StyleSheet styles = null)
        {
            try
            {
                var composition = Print.Composer.Compose(
                    document, styles ?? _project.Styles.EffectiveFor(_current), setup, _project, new AvaloniaFontEngine());
                composition.DefaultDecor = decor;
                composition.FolioOffset = folioOffset;
                var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                    "marabook-bat-" + SafeFileName(name) + ".pdf");
                Print.PdfWriter.Write(path, composition, options);
                AppPlatform.OpenWithShell(path);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ============================================================= folio de livre

        // Page counts per document (composition), so a book document opens at
        // its real folio without recomposing the whole book every time.
        private readonly Dictionary<string, int> _pageCountCache = new Dictionary<string, int>();

        /// <summary>Pages of the book preceding this document. Every document
        /// opens on a RECTO (odd folio) — feuillet reasoning, InDesign-style —
        /// so an odd running count gets a blank verso.</summary>
        private int ComputeFolioOffset(BinderItem item)
        {
            var book = item.EnclosingBook();
            if (book == null || book.Book == null || book == item) return 0;
            // Le compte vit dans le modèle (BookFlow.FolioOffset, 02/12) : un écrit hors pagination
            // (chapitrage) ne le fait pas avancer. Écrit introuvable (déplacé ?) : 0, comme un document seul.
            return BookFlow.FolioOffset(book, item, PageCountOf);
        }

        private static void CollectBookTexts(BinderItem root, List<BinderItem> texts)
        {
            BookFlow.Texts(root, texts); // Hors-livre exclu (29/09) : ni folios, ni pages, ni statistiques
        }

        /// <summary>L'enchaînement des pages d'un livre (18/10) : le folio de
        /// la dernière page de ce chapitre s'il est IMPAIR et que le livre
        /// veut l'avertissement, 0 sinon — la pastille de la Pile et du
        /// tableau Textes, l'entrée « Unifier » du menu.</summary>
        private int ChapterOddEnd(BinderItem text)
        {
            if (text == null || _project == null || text.Kind != ItemKind.Text || text.IsInsideOutOfBook()) return 0;
            var book = text.EnclosingBook();
            if (!BookFlow.Enabled(book)) return 0;
            return BookFlow.Analyse(book, PageCountOf).OddEnd(text);
        }

        /// <summary>« Unifier » (18/10) : une page blanche à la fin du chapitre
        /// — un paragraphe vide avec saut de page, au gabarit du document.
        /// Annulable ; l'éditeur, la Pile, le tableau du livre et la
        /// check-list suivent.</summary>
        private void UnifyChapter(BinderItem text)
        {
            if (text == null || text.Kind != ItemKind.Text || text.Document == null) return;
            TextParagraph added = null;
            var shell = this;
            Action refresh = delegate
            {
                shell._pageCountCache.Remove(text.Id);
                shell.MarkDirty();
                if (shell._current == text && shell._editor.ShowsItem(text))
                {
                    shell._editor.ApplyPageSetup(text.Page ?? shell._project.Page);
                    shell._editor.LoadItem(text);
                }
                shell._binder.Rebuild();
                if (shell._current != null && shell._current.Kind == ItemKind.Book) shell._bookView.Load(shell._current, shell._history, shell._project);
                shell.RefreshOpenCorkboards();
            };
            _history.Run(new DelegateAction(
                delegate { added = BookFlow.Unify(text.Document); refresh(); },
                delegate { if (added != null) text.Document.Paragraphs.Remove(added); refresh(); }));
        }

        // Sonde (18/10) : le compte de pages d'un texte, « Unifier », l'enchaînement.
        internal int PageCountForProbe(BinderItem text) { _pageCountCache.Remove(text.Id); return PageCountOf(text); }
        internal void UnifyForProbe(BinderItem text) { UnifyChapter(text); }
        internal int ChapterOddEndForProbe(BinderItem text) { return ChapterOddEnd(text); }
        internal bool UndoForProbe() { if (!_history.CanUndo) return false; _history.Undo(); return true; }

        /// <summary>LES ILLUSTRATIONS D'UN LIVRE (B3 bis, 05/12) : chaque image
        /// à légende ou numérotée de ses écrits, dans l'ordre du texte, avec
        /// le folio de la page où la composition la pose. Les figures se
        /// numérotent à la suite d'un écrit à l'autre (ImageFigures).</summary>
        private List<ExtraPages.FigureEntry> CollectFigures(BinderItem book)
        {
            var entries = new List<ExtraPages.FigureEntry>();
            var texts = new List<BinderItem>();
            BookFlow.Texts(book, texts);
            var figure = 0;
            foreach (var text in texts)
            {
                if (text.Document == null || ExtraPages.IsDynamic(text)) continue;
                var any = false;
                foreach (var paragraph in text.Document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                        if (run.ImageId != null && run.Image != null && run.Image.HasCaption) any = true;
                if (!any) continue;
                try
                {
                    var engine = new Print.CompositionEngine(Links.Strip(text.Document), _project.Styles.EffectiveFor(text),
                        BookInfo.CountingPageFor(text, _project), _project, true, new AvaloniaFontEngine());
                    engine.FigureOffset = figure;
                    engine.ComposeAll();
                    var folioOffset = text.OffPagination ? -1 : ComputeFolioOffset(text);
                    var seen = new HashSet<TextRun>();
                    for (var k = 0; k < engine.Current.Pages.Count; k++)
                        foreach (var image in engine.Current.Pages[k].Images)
                        {
                            var layout = image.Run.Image;
                            if (layout == null || !layout.HasCaption || !seen.Add(image.Run)) continue;
                            var label = layout.CaptionText(image.Figure);
                            if (label.Length == 0) continue; // un crédit seul n'entre pas dans la table
                            entries.Add(new ExtraPages.FigureEntry
                            {
                                Label = label,
                                Credit = layout.Credit,
                                Folio = folioOffset < 0 ? 0 : folioOffset + k + 1
                            });
                        }
                }
                catch { }
                figure += ImageFigures.Count(text.Document);
            }
            return entries;
        }

        internal List<ExtraPages.FigureEntry> CollectFiguresForProbe(BinderItem book) { return CollectFigures(book); }

        /// <summary>Les figures numérotées des écrits qui précèdent celui-ci dans son livre.</summary>
        private int ComputeFigureOffset(BinderItem item)
        {
            if (item == null) return 0;
            var book = item.EnclosingBook();
            if (book == null || book.Book == null || book == item) return 0;
            return ImageFigures.Offset(book, item);
        }

        private int PageCountOf(BinderItem text)
        {
            int pages;
            if (_pageCountCache.TryGetValue(text.Id, out pages)) return pages;
            try
            {
                var composition = Print.Composer.Compose(Links.Strip(text.Document),
                    _project.Styles.EffectiveFor(text), BookInfo.CountingPageFor(text, _project), _project, new AvaloniaFontEngine());
                pages = Math.Max(1, composition.Pages.Count);
            }
            catch { pages = 1; }
            _pageCountCache[text.Id] = pages;
            return pages;
        }

        // ============================================================= préchauffage (b30)
        // À l'ouverture d'un projet, les textes se préparent EN AVANCE, par
        // tranches à priorité oisive (jamais un gel de la saisie) : nombre de
        // pages de chaque écrit (folios, table des matières), passe locale de
        // correction paragraphe par paragraphe (cache par contenu du pilote),
        // suggestions d'orthographe en file d'arrière-plan. Le premier clic
        // sur un chapitre trouve tout prêt — mesuré : 6,6 s → ~50 ms sur un
        // chapitre de 18 000 caractères fautif.

        private List<BinderItem> _warmupItems;
        private int _warmupIndex;
        private int _warmupParagraph; // -1 = étape « nombre de pages » de l'écrit
        private int _warmupGeneration; // ouvrir un autre projet retire la pompe
        private DispatcherTimer _warmupTailTimer; // fin de la file de suggestions

        private void StartTextWarmup()
        {
            _warmupGeneration++;
            if (_warmupTailTimer != null) _warmupTailTimer.Stop();
            _warmupItems = new List<BinderItem>();
            foreach (var item in _project.AllItems())
                if (item.Kind == ItemKind.Text) _warmupItems.Add(item);
            _warmupIndex = 0;
            _warmupParagraph = -1;
            if (_warmupItems.Count == 0)
            {
                _statusWarmup.IsVisible = false;
                return;
            }
            UpdateWarmupStatus();
            ScheduleWarmupStep();
        }

        private void ScheduleWarmupStep()
        {
            var generation = _warmupGeneration;
            Ui.Post(DispatcherPriority.ApplicationIdle, new Action(delegate { WarmupStep(generation); }));
        }

        /// <summary>UNE tranche de préchauffage (quelques ms), puis la main
        /// revient au Dispatcher — la frappe et les clics passent toujours
        /// avant. Les bornes sont relues à CHAQUE tranche : l'utilisateur
        /// édite peut-être déjà pendant que la pompe tourne.</summary>
        private void WarmupStep(int generation)
        {
            if (generation != _warmupGeneration) return; // autre projet
            if (_warmupIndex >= _warmupItems.Count) { FinishWarmup(); return; }
            var item = _warmupItems[_warmupIndex];
            if (_warmupParagraph < 0)
            {
                PageCountOf(item); // folios, table des matières, tri « Pages »
                _warmupParagraph = 0;
            }
            else if (_warmupParagraph < item.Document.Paragraphs.Count)
            {
                // Vérification coupée (bouton « Vérifier ») : le comptage de
                // pages reste utile, la passe de correction n'a pas de sens.
                if (AppSettings.ProofEnabled)
                    _editor.WarmParagraph(item.Document, _warmupParagraph);
                _warmupParagraph++;
            }
            else
            {
                _warmupIndex++;
                _warmupParagraph = -1;
                UpdateWarmupStatus();
            }
            if (_warmupIndex >= _warmupItems.Count) FinishWarmup();
            else ScheduleWarmupStep();
        }

        private void UpdateWarmupStatus()
        {
            _statusWarmup.Text = "Préparation des textes… "
                + Math.Min(_warmupIndex + 1, _warmupItems.Count)
                + "/" + _warmupItems.Count;
            _statusWarmup.IsVisible = true;
        }

        /// <summary>La pompe a fini ses tranches ; la file de suggestions
        /// d'arrière-plan peut encore tourner — l'indicateur le dit, puis
        /// s'éteint de lui-même.</summary>
        private void FinishWarmup()
        {
            if (_editor.PendingSuggestions == 0)
            {
                _statusWarmup.IsVisible = false;
                return;
            }
            _statusWarmup.Text = "Préparation des suggestions…";
            if (_warmupTailTimer == null)
            {
                _warmupTailTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(500)
                };
                _warmupTailTimer.Tick += delegate
                {
                    if (_editor.PendingSuggestions > 0) return;
                    _warmupTailTimer.Stop();
                    _statusWarmup.IsVisible = false;
                };
            }
            _warmupTailTimer.Start();
        }

        /// <summary>Total pages of a book (recto starts included) — feeds the
        /// « page finale impaire » danger icon in the Pile.</summary>
        /// <summary>Sonde : le compte de pages en cache d'un écrit (0 sans).</summary>
        public int CachedPageCountForProbe(BinderItem text)
        {
            int pages;
            return text != null && _pageCountCache.TryGetValue(text.Id, out pages) ? pages : 0;
        }

        /// <summary>Vrai quand la composition à l'écran de cet écrit (sa page
        /// propre) compte les mêmes pages que le livre (09/10) : même mise en
        /// page que le gabarit — la césure, elle, suit toujours l'écrit.</summary>
        private bool EditorCountIsBookCount(BinderItem text)
        {
            if (text == null || _project == null) return false;
            var shown = text.Page ?? _project.Page;
            return shown != null && shown.SameLayout(BookInfo.CountingPageFor(text, _project));
        }

        /// <summary>Le manuscrit d'un livre tel que « Publier » le compose
        /// (09/10) : compilé sans page de titre ni têtes de chapitre, chaque
        /// document sur un recto, marques de [[liens]] retirées (elles
        /// restaient dans le PDF publié).</summary>
        private TextDocument CompileForPublish(BinderItem book)
        {
            return Links.Strip(Exchange.Compiler.Build(_project, book, new Exchange.CompileOptions
            {
                TitlePage = false,
                ChapterHeadings = false,
                PageBreakPerText = true,
                RectoChapterStarts = true // chaque document ouvre un recto
            }));
        }

        /// <summary>Sonde (09/10) : le total du livre comme le panneau
        /// Publication le compte, et le manuscrit compilé comme « Publier ».</summary>
        public int BookPageTotalForProbe(BinderItem book) { _pageCountCache.Clear(); return BookPageTotal(book); }
        public TextDocument CompileForPublishForProbe(BinderItem book) { return CompileForPublish(book); }

        private int BookPageTotal(BinderItem book)
        {
            if (book == null || _project == null) return 0; // sans BookInfo aussi (07/10) : la pagination de la barre d'état
            var texts = new List<BinderItem>();
            CollectBookTexts(book, texts);
            var total = 0;
            foreach (var text in texts)
            {
                if (total % 2 == 1) total++; // chaque document ouvre un recto
                total += PageCountOf(text);
            }
            return total;
        }

        // ============================================================= pages extra

        /// <summary>Corkboard « Nouveau document ▾ » : adds a document at the
        /// end of the book — plain, or one of the extra pages (liminaires,
        /// table des matières, éditeur, soutien), pre-filled from the model
        /// and marked IsExtraPage (no folio).</summary>
        /// <summary>L'image de la tuile d'un écrit ou d'un livre, depuis le
        /// menu ⋮ d'une carte (12/09) : la sélection ne bouge pas, le tableau
        /// se redessine.</summary>
        private void CardImageRequested(BinderItem item, bool remove)
        {
            if (remove) _binder.RemoveCardImage(item);
            else _binder.ChangeCardImage(item);
            RefreshOpenCorkboards();
        }

        private async void NewBookDocument(BinderItem book, string kind)
        {
            if (kind == "empty-trash") { _binder.EmptyTrash(); return; } // le bouton du tableau de la corbeille (30/09)
            if (kind == "plan") { _binder.NewPlan(book); return; } // racine Plans (b35)
            if (kind == "mindmap") { _binder.NewMindMap(book); return; } // racine Cartes mentales (22/09)
            if (kind == "mindmap-import") { _binder.ImportMindMapDialog(book); RefreshOpenCorkboards(); return; }
            // Les boutons de tête des racines Écrits et Recherche (12/09).
            if (kind == "root-text") { _binder.NewText(book); return; }
            if (kind == "root-folder") { _binder.NewFolder(book); return; }
            if (kind == "root-book") { _binder.NewBook(book); return; }
            if (kind == "import") { _binder.ImportMediaDialog(book); RefreshOpenCorkboards(); return; }
            if (book == null || book.Book == null) return;
            BinderItem item;
            if (kind == "outside")
            {
                // Un document HORS-LIVRE (29/09) : dans le dossier Hors-livre du
                // livre, créé au premier usage — ni renommable, ni déplaçable.
                var title = await InputDialog.Ask(this, "Nouveau document hors-livre",
                    "Titre du document :", "Notes");
                if (title == null) return;
                var outside = book.OutOfBookFolder();
                if (outside == null)
                {
                    outside = new BinderItem { Kind = ItemKind.Folder, Title = BinderItem.OutOfBookTitle, IsOutOfBook = true, Icon = "svg:exclude" };
                    _history.Run(new AddItemAction(book, outside, -1));
                }
                item = new BinderItem { Kind = ItemKind.Text, Title = title };
                item.Document = TextDocument.FromPlainText("");
                _history.Run(new AddItemAction(outside, item, -1));
                MarkDirty();
                _binder.Rebuild();
                if (_current == book) _bookView.Load(book, _history, _project);
                return;
            }
            if (kind == null)
            {
                var title = await InputDialog.Ask(this, "Nouveau document",
                    "Titre du document :", "Nouveau document");
                if (title == null) return;
                item = new BinderItem { Kind = ItemKind.Text, Title = title };
                item.Document = TextDocument.FromPlainText("");
                item.Page = book.Book.Template.Clone(); // suit le gabarit intérieur
            }
            else if (kind == "folder")
            {
                // Une PARTIE : dossier purement indicatif — la compilation et
                // les folios le traversent (CollectBookTexts/Compiler récursifs).
                var title = await InputDialog.Ask(this, "Nouvelle partie",
                    "Nom de la partie :", "Partie");
                if (title == null) return;
                item = new BinderItem { Kind = ItemKind.Folder, Title = title };
            }
            else
            {
                item = ExtraPages.Create(kind, book, _project);
                item.Page = book.Book.Template.Clone();
            }
            // Une page extra se place d'elle-même selon sa section (b49) :
            // liminaire en tête, page de fin après le corps, annexe en queue —
            // l'auteur la déplace ensuite à sa guise.
            var index = ExtraPages.SectionOf(item) != null ? ExtraPages.InsertIndex(book, ExtraPages.SectionOf(item)) : -1;
            _history.Run(new AddItemAction(book, item, index));
            if (ExtraPages.IsDynamic(item)) RegenerateDynamic(item);
            MarkDirty();
            _pageCountCache.Clear();
            _binder.Rebuild();
            if (_current == book) _bookView.Load(book, _history, _project);
        }

        /// <summary>Rebâtit une page dynamique d'après le livre (b49) : la
        /// table des matières, l'index, les notes de fin ou le glossaire.</summary>
        private void RegenerateDynamic(BinderItem page)
        {
            var book = page.EnclosingBook();
            if (book == null || book.Book == null) return;
            ExtraPages.EnsureStyle(_project);
            var lines = ExtraPages.LinesFor(book.Book.Template, _project);
            var story = new List<BinderItem>();
            BookProgress.StoryTexts(book, story); // le récit seul : ni liminaire, ni page de fin, ni annexe
            if (page.IsToc || page.ExtraKind == ExtraPages.KindToc)
            {
                // La table suit « Afficher dans la table des matières » (chapitrage du 02/12) : tout écrit
                // du livre qui le veut, récit ou non, dans l'ordre des pages ; hors pagination = sans numéro.
                // Ses réglages et sa fabrication : MainWindow.Toc.cs (2.1.0, 28/12).
                FillTocPage(page);
            }
            else if (page.ExtraKind == ExtraPages.KindIndex)
            {
                // Les fiches Personnage et Lieu, par leurs noms (Presence), avec
                // le folio d'ouverture de chaque écrit qui les nomme.
                var entries = new List<ExtraPages.IndexEntry>();
                foreach (var sheet in _project.AllItems())
                {
                    if (sheet.Kind != ItemKind.Sheet || sheet.IsDescendantOf(_project.Trash)) continue;
                    var category = _project.TopSheetCategoryOf(sheet);
                    if (category == null) continue;
                    var isCharacter = Achievements.IsCharacterCategory(category.Name);
                    var isPlace = category.Name.Trim().ToLowerInvariant().StartsWith("lieu");
                    if (!isCharacter && !isPlace) continue;
                    var names = Presence.NamesOf(sheet, _project.TemplateOf(sheet));
                    if (names.Count == 0) continue;
                    var entry = new ExtraPages.IndexEntry { Name = sheet.Title, Category = isCharacter ? "Personnages" : "Lieux" };
                    foreach (var text in story)
                        if (Presence.CountIn(text.Document.ToPlainText(), names) > 0)
                            entry.Folios.Add(ComputeFolioOffset(text) + 1);
                    if (entry.Folios.Count > 0) entries.Add(entry);
                }
                ExtraPages.FillIndex(page.Document, entries, lines);
            }
            else if (page.ExtraKind == ExtraPages.KindFigures)
            {
                ExtraPages.FillFigures(page.Document, CollectFigures(book), lines);
            }
            else if (page.ExtraKind == ExtraPages.KindEndnotes)
            {
                var chapters = new List<ExtraPages.EndnoteChapter>();
                foreach (var text in story)
                {
                    var chapter = new ExtraPages.EndnoteChapter { Title = text.Title };
                    foreach (var note in text.Document.Footnotes) chapter.Notes.Add(note.Text);
                    chapters.Add(chapter);
                }
                ExtraPages.FillEndnotes(page.Document, chapters, lines);
            }
            else if (page.ExtraKind == ExtraPages.KindGlossary)
            {
                var entries = new List<ExtraPages.GlossaryEntry>();
                foreach (var word in _project.Lexicon)
                    if (!string.IsNullOrEmpty(word.Definition) && word.Definition.Trim().Length > 0)
                        entries.Add(new ExtraPages.GlossaryEntry { Word = word.Word, Definition = word.Definition.Trim() });
                ExtraPages.FillGlossary(page.Document, entries, lines);
            }
            else return;
            _pageCountCache.Remove(page.Id); // son nombre de pages a pu changer
        }

        // ============================================================= gabarits de pages

        private async void NewPageTemplate(BinderItem book)
        {
            var title = await InputDialog.Ask(this, "Nouveau gabarit",
                "Nom du gabarit (ex. « Corps de texte », « Ouverture de chapitre ») :",
                "Corps de texte");
            if (title == null) return;
            var gabarit = new BinderItem
            {
                Kind = ItemKind.PageTemplate,
                Title = title,
                TemplateColor = ItemIcons.TintSwatches[1] // indigo par défaut
            };
            gabarit.Parent = book;
            book.Children.Add(gabarit);
            MarkDirty();
            _binder.Rebuild();
            _binder.SelectItem(gabarit.Id); // ouvre la vue du gabarit
        }

        private async void ExportPageTemplate(BinderItem gabarit)
        {
            var dialogPath = await Ui.PickSaveFile(this, "", Persistence.GabaritFile.Filter, SafeFileName(gabarit.Title) + Persistence.GabaritFile.Extension);
            if (dialogPath == null) return;
            try
            {
                Persistence.GabaritFile.Export(gabarit, dialogPath);
                MessageDialog.Show(this, "Gabarit exporté :\n" + dialogPath,
                    AppName, MessageButtons.OK, MessageIcon.Information);
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Export impossible :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Error);
            }
        }

        private async void ImportPageTemplate(BinderItem book)
        {
            var dialogPath = await Ui.PickOpenFile(this, "", Persistence.GabaritFile.Filter);
            if (dialogPath == null) return;
            try
            {
                var gabarit = Persistence.GabaritFile.Import(dialogPath);
                gabarit.Parent = book;
                book.Children.Add(gabarit);
                MarkDirty();
                _binder.Rebuild();
                if (_current == book) _bookView.Load(book, _history, _project);
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Import impossible :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Error);
            }
        }

        /// <summary>« Copier vers un autre livre » : facilite les séries.</summary>
        private async void CopyPageTemplate(BinderItem gabarit)
        {
            var books = new List<BinderItem>();
            foreach (var item in _project.AllItems())
                if (item.Kind == ItemKind.Book && item != gabarit.EnclosingBook())
                    books.Add(item);
            if (books.Count == 0)
            {
                MessageDialog.Show(this, "Aucun autre livre dans ce projet.",
                    AppName, MessageButtons.OK, MessageIcon.Information);
                return;
            }
            var titles = new List<string>();
            foreach (var book in books) titles.Add(book.Title);
            var choice = await PickDialog.Ask(this, "Copier le gabarit", "Vers quel livre copier « " + gabarit.Title + " » ?", titles, "Copier");
            if (choice == null) return;
            foreach (var book in books)
                if (book.Title == choice)
                {
                    var copy = Persistence.GabaritFile.Duplicate(gabarit);
                    copy.Parent = book;
                    book.Children.Add(copy);
                    MarkDirty();
                    _binder.Rebuild();
                    return;
                }
        }

        /// <summary>« Appliquer un gabarit » depuis le menu ⋮ d'une carte —
        /// à un document ou à toute la sélection (groupée).</summary>
        private async void ApplyPageTemplateTo(List<BinderItem> targets)
        {
            if (targets == null || targets.Count == 0) return;
            var book = targets[0].EnclosingBook();
            if (book == null) return;
            var gabarits = new List<BinderItem>();
            foreach (var child in book.Children)
                if (child.Kind == ItemKind.PageTemplate) gabarits.Add(child);
            if (gabarits.Count == 0)
            {
                MessageDialog.Show(this,
                    "Ce livre n'a pas encore de gabarit de pages (vue du livre → Nouveau gabarit).",
                    AppName, MessageButtons.OK, MessageIcon.Information);
                return;
            }
            var titles = new List<string> { "(aucun gabarit)" };
            foreach (var gabarit in gabarits) titles.Add(gabarit.Title);
            var choice = await PickDialog.Ask(this, "Gabarit de pages",
                targets.Count > 1 ? "Quel gabarit appliquer à ces " + targets.Count + " écrits ?" : "Quel gabarit appliquer à « " + targets[0].Title + " » ?",
                titles, "Appliquer");
            if (choice == null) return;
            string id = null;
            foreach (var gabarit in gabarits)
                if (gabarit.Title == choice) id = gabarit.Id;
            foreach (var target in targets)
                if (target.Kind == ItemKind.Text) target.PageTemplateId = id;
            MarkDirty();
            _binder.Rebuild();
            // La vue courante (livre) redessine ses cartes avec les pastilles.
            if (_current != null && _current.Kind == ItemKind.Book)
                _bookView.Load(_current, _history, _project);
        }

        // ============================================================= session goal

        // ============================================================= sprints (b48)

        /// <summary>Édition › Lancer un sprint… : une durée (15, 25, 45 min ou
        /// libre) et un objectif de mots ; la pastille suit, le journal
        /// consigne à la fin. Un sprint en cours est d'abord arrêté.</summary>
        // ------------------------------------------------------------ le profil d'utilisation (1.1.0)

        /// <summary>Le profil cache des fonctionnalités, jamais ne les casse : les
        /// menus, les boutons de l'Accueil, la Pile, le livre, le ruban, le Journal
        /// et l'inspecteur se refont. Un sprint en cours se clôt si les sprints
        /// disparaissent.</summary>
        private void ApplyProfile()
        {
            var sheets = Profiles.Enabled(Profiles.Sheets);
            var plans = Profiles.Enabled(Profiles.Plans);
            var sprints = Profiles.Enabled(Profiles.Sprints);
            if (_sprintMenu != null) _sprintMenu.IsVisible = sprints;
            // Le graphe relationnel (28/10) : caché pour l'éditeur·ice ; s'il
            // était ouvert, l'Accueil le remplace.
            var graph = Profiles.Enabled(Profiles.Graph);
            if (_graphMenu != null) _graphMenu.IsVisible = graph;
            if (!graph && _graphView != null && _graphView.IsVisible && _project != null)
            {
                var home = _project.Category(Project.KeyHome);
                if (home != null) _binder.SelectItem(home.Id);
            }
            if (_sheetsMenu != null) _sheetsMenu.IsVisible = sheets;
            if (_namesMenu != null) _namesMenu.IsVisible = sheets;
            if (_newSheetMenu != null) _newSheetMenu.IsVisible = sheets;
            if (_templatesMenu != null) _templatesMenu.IsVisible = sheets;
            if (_insertLinkMenu != null) _insertLinkMenu.IsVisible = sheets;
            if (_homeStartSheet != null) _homeStartSheet.IsVisible = sheets;
            if (_homeStartPlan != null) _homeStartPlan.IsVisible = plans;
            if (!sprints && (_sprintActive || _sprintFinished)) CloseSprint();
            if (_binder != null) _binder.Rebuild();
            RefreshUniverseLock(); // l'écran verrouillé suit le profil et le cinquième personnage (26/12)
            if (_bookView != null) _bookView.ApplyProfile();
            if (_corkboard != null) _corkboard.Refresh();
            if (_editor != null) _editor.ApplyProfile();
            if (_journalView != null) _journalView.ApplyProfile();
            if (_homeView != null && _homeView.IsVisible) _homeView.Refresh();
            if (_project != null) UpdateInspector();
        }

        /// <summary>Sonde : les entrées de menu que le profil cache.</summary>
        internal bool SprintMenuShownForProbe { get { return _sprintMenu != null && _sprintMenu.IsVisible; } }
        internal bool NewSheetMenuShownForProbe { get { return _newSheetMenu != null && _newSheetMenu.IsVisible; } }
        internal bool SheetsMenuShownForProbe { get { return _sheetsMenu != null && _sheetsMenu.IsVisible; } }
        /// <summary>Sonde : les statiques des relations reprennent le schéma du projet (ce que fait l'éditeur en se fermant).</summary>
        internal void AdoptRelationSchemaForProbe() { if (_project != null) RelationKinds.Active = _project.RelationSchema; }

        private async void StartSprint()
        {
            if (_project == null || !Profiles.Enabled(Profiles.Sprints)) return; // profil sans sprints (1.1.0) : le raccourci se tait
            var choice = await SprintDialog.Ask(this);
            if (choice == null) return;
            BeginSprint(choice.Minutes, choice.Goal);
        }

        /// <summary>Le sprint part : la pastille, le minuteur, la carte de l'Accueil.</summary>
        private void BeginSprint(int minutes, int goal)
        {
            if (_sprintActive) FinishSprint();
            _sessionGoal = goal;
            _sessionBaseWords = ProjectWords();
            _sprintStart = DateTime.Now;
            _sprintMinutes = minutes;
            _sprintActive = true;
            _sprintFinished = false;
            _sprintPill.BorderBrush = Chrome.Accent;
            _sprintPill.IsVisible = true;
            _sprintTimer.Start();
            TickSprint();
            UpdateStats();
            RefreshHomeIfShown();
        }

        private int SprintWords()
        {
            return Math.Max(0, ProjectWords() - _sessionBaseWords);
        }

        private void TickSprint()
        {
            if (!_sprintActive) return;
            // La carte de l'Accueil décompte avec la pastille (25/11) : elle restait figée au lancement.
            if (_homeView != null && _homeView.IsVisible) _homeView.TickSprint();
            var elapsed = DateTime.Now - _sprintStart;
            var words = SprintWords();
            var culture = CultureInfo.CurrentCulture;
            if (_sprintMinutes > 0)
            {
                var left = TimeSpan.FromMinutes(_sprintMinutes) - elapsed;
                if (left <= TimeSpan.Zero) { FinishSprint(); return; }
                _sprintText.Text = "⏱ " + left.ToString(@"mm\:ss") + "   ·   " + words.ToString("N0", culture)
                    + (_sessionGoal > 0 ? " / " + _sessionGoal.ToString("N0", culture) : "") + " mots"
                    + (_sessionGoal > 0 && words >= _sessionGoal ? " — objectif atteint !" : "");
            }
            else
                _sprintText.Text = "⏱ " + elapsed.ToString(@"hh\:mm\:ss") + "   ·   " + words.ToString("N0", culture)
                    + (_sessionGoal > 0 ? " / " + _sessionGoal.ToString("N0", culture) : "") + " mots"
                    + (_sessionGoal > 0 && words >= _sessionGoal ? " — objectif atteint !" : "");
        }

        /// <summary>Le sprint s'achève (temps écoulé, ou arrêt) : consigné dans
        /// le journal, la pastille passe au vert et reste jusqu'à la croix.</summary>
        private void FinishSprint()
        {
            if (!_sprintActive) return;
            _sprintTimer.Stop();
            _sprintActive = false;
            _sprintFinished = true;
            var elapsedMinutes = (int)Math.Round((DateTime.Now - _sprintStart).TotalMinutes);
            var words = SprintWords();
            var culture = CultureInfo.CurrentCulture;
            _project.Journal.Sprints.Add(new SprintRecord
            {
                Date = _sprintStart.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                Minutes = _sprintMinutes,
                Elapsed = Math.Max(_sprintMinutes > 0 ? Math.Min(_sprintMinutes, elapsedMinutes) : elapsedMinutes, 0),
                Words = words,
                Goal = _sessionGoal
            });
            MarkDirty();
            _sprintPill.BorderBrush = Chrome.Ok;
            _sprintText.Text = "Sprint terminé — " + words.ToString("N0", culture) + (words > 1 ? " mots" : " mot")
                + " en " + Math.Max(1, elapsedMinutes) + " min"
                + (_sessionGoal > 0 && words >= _sessionGoal ? " — objectif atteint !" : "");
            if (_journalView.IsVisible) _journalView.Refresh();
            RefreshHomeIfShown();
        }

        /// <summary>La croix : un sprint en cours s'arrête (et se consigne),
        /// une pastille finie se referme ; l'objectif de la barre d'état s'efface.</summary>
        private void CloseSprint()
        {
            if (_sprintActive) FinishSprint();
            _sprintFinished = false;
            _sprintPill.IsVisible = false;
            _sessionGoal = 0;
            UpdateStats();
            RefreshHomeIfShown();
        }

        /// <summary>Changement de projet : le sprint en cours est oublié
        /// (jamais consigné dans un autre journal).</summary>
        private void ResetSprint()
        {
            if (_sprintTimer != null) _sprintTimer.Stop();
            _sprintActive = false;
            _sprintFinished = false;
            if (_sprintPill != null) _sprintPill.IsVisible = false;
        }

        // — Sonde (25/11) : un sprint lancé sans dialogue, reculé dans le temps, un battement du minuteur.
        internal void BeginSprintForProbe(int minutes, int goal) { BeginSprint(minutes, goal); }
        internal void AgeSprintForProbe(int seconds) { _sprintStart = _sprintStart.AddSeconds(-seconds); }
        internal void TickSprintForProbe() { TickSprint(); }
        internal void CloseSprintForProbe() { CloseSprint(); }
        internal Border RailLockForProbe { get { return _railLock; } }

        private SprintStatus SprintStatusNow()
        {
            if (!_sprintActive && !_sprintFinished) return null;
            if (!Profiles.Enabled(Profiles.Sprints)) return null;
            var elapsed = DateTime.Now - _sprintStart;
            var status = new SprintStatus
            {
                Active = _sprintActive,
                Finished = _sprintFinished,
                Written = SprintWords(),
                Goal = _sessionGoal,
                Minutes = _sprintMinutes,
                Elapsed = (int)Math.Round(elapsed.TotalMinutes)
            };
            status.SecondsLeft = _sprintMinutes > 0
                ? Math.Max(0, (int)(TimeSpan.FromMinutes(_sprintMinutes) - elapsed).TotalSeconds) : -1;
            return status;
        }

        private void RefreshHomeIfShown()
        {
            if (_homeView != null && _homeView.IsVisible) _homeView.Refresh();
        }

        // ============================================================= journal perso

        /// <summary>Credits a net word delta to today's journal entry, refreshes
        /// the journal view when visible, and fires the goal fanfare when the
        /// daily target is crossed.</summary>
        private void AddJournalWords(int delta)
        {
            _project.Journal.Add(WritingJournal.Today(), delta);
            if (_journalView.IsVisible) _journalView.Refresh();
            if (delta > 0)
            {
                CheckDailyGoal();
                // Compteurs globaux des succès (12/09) : à 300 %, en mode calme.
                if (AppSettings.Zoom >= 300) AppSettings.WordsAtMaxZoom += delta;
                if (_calmMode) AppSettings.WordsInCalm += delta;
                ScheduleAchievementCheck();
            }
        }

        /// <summary>One fanfare per day: the celebration date is persisted in
        /// the journal so reopening the project stays quiet.</summary>
        private void CheckDailyGoal()
        {
            var journal = _project.Journal;
            var today = WritingJournal.Today();
            if (journal.DailyGoal <= 0) return;
            if (journal.WordsOn(today) < journal.DailyGoal) return;
            if (journal.LastCelebrated == today) return;
            journal.LastCelebrated = today;
            MarkDirty();
            ShowGoalToast(journal.DailyGoal);
        }

        /// <summary>Le petit truc visuel : un toast accent glisse au bas de la
        /// zone centrale, s'attarde, puis s'efface — l'écriture n'est jamais
        /// interrompue.</summary>
        private void ShowGoalToast(int goal)
        {
            var text = new TextBlock
            {
                Text = "🎉  Objectif du jour atteint — "
                    + goal.ToString("N0", CultureInfo.CurrentCulture) + " mots !",
                Foreground = Brushes.White,
                FontSize = 14,
                FontWeight = FontWeight.SemiBold
            };
            var toast = new Border
            {
                Background = Chrome.Accent,
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(20, 10, 20, 10),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 34),
                IsHitTestVisible = false,
                Opacity = 0,
                Child = text,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    Opacity = 0.3,
                    BlurRadius = 12,
                    OffsetY = 2
                },
                RenderTransform = new TranslateTransform(0, 16)
            };
            _centerHost.Children.Add(toast);

            Ui.SlideIn(toast, 0, 16, 260);
            Ui.FadeOutLater(toast, 4, 500, delegate { _centerHost.Children.Remove(toast); });
        }

        // ============================================================= succès (12/09/2026)

        /// <summary>Une vérification coalescée : les gestes qui peuvent
        /// débloquer un succès arrivent en rafale (frappe, historique), on
        /// mesure une fois, un peu après.</summary>
        private void ScheduleAchievementCheck()
        {
            if (_achievementTimer == null)
            {
                _achievementTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(900)
                };
                _achievementTimer.Tick += delegate { _achievementTimer.Stop(); CheckAchievements(); };
            }
            _achievementTimer.Stop();
            _achievementTimer.Start();
        }

        /// <summary>Mesure les faits (projet + réglages + fenêtre) et débloque
        /// ce qui vient d'être gagné, un toast par succès.</summary>
        private void CheckAchievements()
        {
            if (TutorialActive) return; // le tutoriel ne débloque rien (29/10) — hors « Tour du proprio », au retour à l'accueil
            var now = DateTime.Now;
            var facts = Achievements.Gather(_project, CachedPageCount, CachedBookPages, AppSettings.BlankSince, now, AppSettings.Achievements.Keys);
            facts.PermanentlyDeleted = AppSettings.PermanentlyDeleted;
            facts.UsageStreak = AppSettings.UsageStreak;
            facts.PlotBytes = _lastSavedBytes;
            facts.AccentChanged = AppSettings.AccentColor != null
                && !string.Equals(AppSettings.AccentColor, Chrome.DefaultAccent, StringComparison.OrdinalIgnoreCase);
            if (_project != null) facts.LexiconEntries += AppSettings.Lexicon.Count;
            facts.AllProofOptions = AppSettings.SpellEnabled && AppSettings.GrammarEnabled
                && AppSettings.TypographyEnabled && AppSettings.StyleEnabled;
            facts.WordsAtMaxZoom = AppSettings.WordsAtMaxZoom;
            facts.WordsInCalm = AppSettings.WordsInCalm;
            facts.OpenHours = (now - _appStart).TotalHours;
            facts.DirtyHours = _dirty && _dirtySince != null ? (now - _dirtySince.Value).TotalHours : 0;
            foreach (var action in AppSettings.Actions)
            {
                string gesture;
                if (AppSettings.Shortcuts.TryGetValue(action.Id, out gesture)
                    && !string.Equals(gesture ?? "", action.DefaultGesture ?? "", StringComparison.OrdinalIgnoreCase))
                    facts.ShortcutsChanged++;
            }
            facts.ModuleHolds = Modules.Holding(_project); // succès des modules (DLC)
            var earned = Achievements.Earned(facts, AppSettings.Achievements.Keys);
            foreach (var id in earned) UnlockAchievement(id);
            // Les succès secrets à condition : ceux qui débloquent un skin (25/11).
            foreach (var id in Achievements.SecretsEarned(facts, AppSettings.Achievements.Keys)) UnlockAchievement(id);
        }

        /// <summary>Le compte de pages déjà mesuré d'un écrit (cache du batch
        /// 30) — jamais une composition rien que pour un succès.</summary>
        private int CachedPageCount(BinderItem text)
        {
            int pages;
            return _pageCountCache.TryGetValue(text.Id, out pages) ? pages : 0;
        }

        /// <summary>Même règle pour un livre : la somme des comptes déjà
        /// mesurés (BookPageTotal composerait tout le livre).</summary>
        private int CachedBookPages(BinderItem book)
        {
            var texts = new List<BinderItem>();
            CollectBookTexts(book, texts);
            var total = 0;
            foreach (var text in texts)
            {
                if (total % 2 == 1) total++;
                total += CachedPageCount(text);
            }
            return total;
        }

        /// <summary>Un succès secret cliqué (31/10, Rémi) : « Il suffit d'être
        /// curieux » se GAGNE ou se PERD au clic — on alterne.</summary>
        private void OnSecretAchievementClicked(string id)
        {
            if (id != Achievements.Curious) return;
            if (AppSettings.Achievements.ContainsKey(id))
            {
                AppSettings.Achievements.Remove(id);
                AppSettings.Save();
                if (_journalView.IsVisible) _journalView.RefreshAchievements();
                return;
            }
            UnlockAchievement(id);
        }

        internal void ClickSecretAchievementForProbe(string id) { OnSecretAchievementClicked(id); }

        private void UnlockAchievement(string id)
        {
            var achievement = Achievements.Find(id);
            if (achievement == null || AppSettings.Achievements.ContainsKey(id)) return;
            if (TutorialActive && id != Achievements.Tutorial) return; // rien pendant le tutoriel (29/10)
            AppSettings.Achievements[id] = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            AppSettings.Save();
            ShowAchievementToast(achievement);
            Sounds.Success(); // un seul son pour une volée de succès (31/10)
            if (_journalView.IsVisible) _journalView.RefreshAchievements();
            // Un palier peut tomber dans la foulée.
            if (!Achievements.IsTier(id)) ScheduleAchievementCheck();
        }

        /// <summary>Développement : reverrouille un succès (le Roi avec lui).</summary>
        /// <summary>« Nettoyage en profondeur » (12/09) : un écrit vu à plus de
        /// cent fautes d'orthographe, puis revu à zéro.</summary>
        private void TrackDeepClean()
        {
            if (_current == null || _current.Kind != ItemKind.Text || !_editor.ShowsItem(_current)) return;
            var count = _editor.SpellingFindingCount;
            if (count > 100) _deepCleanCandidates.Add(_current.Id);
            else if (count == 0 && _deepCleanCandidates.Remove(_current.Id)) UnlockAchievement(Achievements.DeepClean);
        }

        /// <summary>Aide › Réinitialiser les succès (22/09) : tous les succès
        /// reverrouillés et les compteurs qui ne servent qu'à eux remis à
        /// zéro — l'état d'origine, sur confirmation.</summary>
        private async void ResetAchievements()
        {
            var answer = MessageDialog.Show(this,
                "Réinitialiser les succès ?\n\nTous les succès obtenus seront reverrouillés, sur tous vos projets, "
                + "et leurs compteurs (jours d'usage, suppressions, mots en mode calme…) repartent de zéro. "
                + "Ils se regagnent ensuite normalement.",
                AppName, MessageButtons.YesNo, MessageIcon.Question);
            if (await answer != MessageResult.Yes) return;
            AppSettings.ResetAchievements();
            AppSettings.Save();
            if (_journalView.IsVisible) _journalView.RefreshAchievements();
            MessageDialog.Show(this, "Les succès sont réinitialisés.", AppName, MessageButtons.OK, MessageIcon.Information);
        }

        private void RevokeAchievement(string id)
        {
            AppSettings.Achievements.Remove(id);
            if (!Achievements.IsTier(id))
                foreach (var tier in new[] { "petit-nerd", "poisson-panerd", "nerdinator", Achievements.Emperor })
                    AppSettings.Achievements.Remove(tier);
            AppSettings.Save();
            if (_journalView.IsVisible) _journalView.RefreshAchievements();
        }

        /// <summary>Le toast de succès, façon Steam : l'image, le nom, la
        /// description ; il glisse depuis la droite, s'attarde, s'efface. Les
        /// toasts s'empilent si plusieurs tombent ensemble.</summary>
        private void ShowAchievementToast(Achievement achievement)
        {
            var badge = AchievementBadge.Build(achievement, true, 48);
            ShowToast(badge, "Succès débloqué", achievement.Name, achievement.Description, achievement.Reward == null ? 6 : 9, false, achievement.Reward); // le son du succès suffit
        }

        /// <summary>Le toast « enregistré » (0.50.0) : la carte des succès, sans
        /// icône, après un Fichier › Enregistrer — jamais pour l'automatique.</summary>
        private void ShowSavedToast()
        {
            if (_project == null || _path == null) return;
            var detail = System.IO.Path.GetFileName(_path) + " · " + DateTime.Now.ToString("HH:mm");
            ShowToast(null, "Projet enregistré", _project.Name, detail, 3, false); // le son de l'enregistrement suffit
        }

        /// <summary>La carte qui glisse depuis la droite et s'efface seule :
        /// une icône (ou rien), une amorce, un titre, un détail. Inerte : elle
        /// ne bloque jamais un clic dessous.</summary>
        private void ShowToast(Control badge, string kicker, string title, string description, double seconds)
        {
            ShowToast(badge, kicker, title, description, seconds, true);
        }

        /// <summary>sound : la notification sonne (31/10, Rémi) — sauf
        /// l'enregistrement et le succès, qui ont leur propre son.</summary>
        private void ShowToast(Control badge, string kicker, string title, string description, double seconds, bool sound, string strong = null)
        {
            if (sound) Sounds.Notification();
            var row = new DockPanel();
            if (badge != null)
            {
                badge.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(badge, Dock.Left);
                row.Children.Add(badge);
            }
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 300 };
            text.Children.Add(new TextBlock
            {
                Text = kicker,
                Foreground = Chrome.SoftText,
                FontSize = 10,
                FontWeight = FontWeight.SemiBold
            });
            text.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Chrome.Ink,
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrEmpty(description))
                text.Children.Add(new TextBlock
                {
                    Text = description,
                    Foreground = Chrome.SoftText,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                });
            // Ce qu'un succès débloque (25/11) : à la ligne, en gras.
            if (!string.IsNullOrEmpty(strong))
                text.Children.Add(new TextBlock { Text = strong, Foreground = Chrome.Ink, FontSize = 11, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Tag = "toast-reward" });
            row.Children.Add(text);
            // L'ombre vit sur un cadre VIDE dessous (correctif 0.50.0) : un
            // DropShadowEffect posé sur le cadre qui porte le texte le rend
            // flou (le piège connu des papers). UseLayoutRounding pour des
            // bords nets pendant le glissement.
            var card = new Grid { };
            card.Children.Add(new Border
            {
                Background = Chrome.RaisedBg,
                CornerRadius = new CornerRadius(10),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    Opacity = 0.3,
                    BlurRadius = 14,
                    OffsetY = 2
                }
            });
            var frame = new Border
            {
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 16, 10),
                Child = row
            };
            card.Children.Add(frame);
            // Série « Museum » (24/11) : le titre en garalde, un filet qui fait le tour du toast,
            // et la plaque de métal sur un succès (le toast à écusson) — le cadre du dessous porte le fond.
            if (Skin.Museum)
            {
                Skin.Title(text.Children[1] as TextBlock);
                if (badge != null) frame.Background = Skin.Plaque();
                card.Children.Add(new OrbitLine(frame));
                // L'ombre en BoxShadow, pas en effet : sous un filet qui tourne, un effet était refloué à chaque image.
                var under = card.Children[0] as Border;
                if (under != null)
                {
                    under.Effect = null;
                    under.BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 2, Blur = 14, Color = Color.FromArgb(0x4D, 0, 0, 0) });
                }
            }
            var toast = new Border
            {
                Margin = new Thickness(0, 8, 0, 0),
                Opacity = 0,
                IsHitTestVisible = false, // un succès ne bloque jamais un clic dessous
                Child = card,
                RenderTransform = new TranslateTransform(60, 0)
            };
            _toastHost.Children.Add(toast);

            Ui.SlideIn(toast, 60, 0, 320);
            Ui.FadeOutLater(toast, seconds, 600, delegate { _toastHost.Children.Remove(toast); });
        }

        private int ProjectWords()
        {
            var total = 0;
            foreach (var item in _project.AllItems())
            {
                if (item.Kind != ItemKind.Text) continue;
                int words;
                if (!_wordCache.TryGetValue(item.Id, out words))
                {
                    words = TextStats.Compute(item.Document.ToPlainText()).Words;
                    _wordCache[item.Id] = words;
                }
                total += words;
            }
            return total;
        }

        // ============================================================= view toggles

        private void ToggleBinder()
        {
            AppSettings.BinderVisible = !AppSettings.BinderVisible;
            if (!AppSettings.BinderVisible && _binderCol.Width.Value > BinderStripWidth)
                AppSettings.BinderWidth = _binderCol.Width.Value;
            AnimateBinder();
            AppSettings.Save();
        }

        private int _binderMotion; // la génération de la course en cours

        /// <summary>Le repli et le dépli de la Pile GLISSENT (30/09) : la
        /// largeur de la colonne court d'une valeur à l'autre en 240 ms,
        /// ease-in-out cubique, image par image (RequestAnimationFrame, comme
        /// SmoothScroll — ColumnDefinition n'a pas de Transitions). Au dépli
        /// la Pile est montrée d'abord, au repli la bande n'apparaît qu'à la
        /// fin ; ApplyPanelVisibility pose l'état final, comme avant. Une
        /// bascule pendant la course reprend de la largeur du moment.</summary>
        private void AnimateBinder()
        {
            var binderOn = AppSettings.BinderVisible && !_calmMode;
            var from = _binderCol.Width.Value;
            var to = binderOn ? AppSettings.BinderWidth : !_calmMode ? BinderStripWidth : 0;
            var top = AppSettings.Animations ? TopLevel.GetTopLevel(this) : null; // Préférences › Général › Animations (1.0.6)
            if (top == null || Math.Abs(to - from) < 1) { ApplyPanelVisibility(); return; }
            _binder.ClipToBounds = true; // la Pile se rogne au lieu de déborder sur le centre
            _binder.IsVisible = true;
            if (_binderStrip != null) _binderStrip.IsVisible = false;
            _binderSplit.IsVisible = false;
            var generation = ++_binderMotion;
            var started = DateTime.Now;
            Action frame = null;
            frame = delegate
            {
                if (generation != _binderMotion) return;
                var t = Math.Min(1, (DateTime.Now - started).TotalMilliseconds / 240.0);
                var eased = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
                _binderCol.Width = new GridLength(from + (to - from) * eased);
                if (t >= 1) ApplyPanelVisibility();
                else top.RequestAnimationFrame(delegate { frame(); });
            };
            frame();
        }

        private void ToggleInspector()
        {
            SetRightPanel(RightPanels.Toggle(AppSettings.RightPanel, RightPanel.Inspector));
        }

        // ============================================================= mode calme

        private void ToggleCalmMode()
        {
            SetCalmMode(!_calmMode);
        }

        /// <summary>Mode calme : plus que les pages. Menus, barre d'état, Pile,
        /// inspecteur et rubans s'effacent ; la pastille flottante (ou Échap)
        /// ramène tout. Transitoire — rien n'est persisté.</summary>
        private void SetCalmMode(bool calm)
        {
            if (_calmMode == calm) return;
            if (calm)
            {
                // Mémorise les largeurs réelles avant de replier les panneaux.
                if (_binderCol.Width.Value > BinderStripWidth) AppSettings.BinderWidth = _binderCol.Width.Value;
                if (_inspectorCol.Width.Value > 0 && !_rightAnimating) AppSettings.InspectorWidth = _inspectorCol.Width.Value;
            }
            _calmMode = calm;
            _menuBar.IsVisible = calm ? false : true;
            _statusBar.IsVisible = _menuBar.IsVisible;
            _calmExit.IsVisible = calm ? true : false;
            ApplyPanelVisibility();
            if (_tabStrip != null) _tabStrip.IsVisible = TabsOn() && !calm; // la rangée d'onglets se retire aussi (1.1.0)
            _editor.SetCalm(calm);
            _sheetView.SetCalm(calm);
        }

        private void ApplyPanelVisibility()
        {
            var binderOn = AppSettings.BinderVisible && !_calmMode;
            _binder.IsVisible = binderOn ? true : false;
            _binderSplit.IsVisible = _binder.IsVisible;
            // Repliée (29/09) : la bande du caret de réouverture — sauf en
            // mode calme, où rien ne reste.
            var strip = !binderOn && !_calmMode;
            if (_binderStrip != null) _binderStrip.IsVisible = strip ? true : false;
            _binderCol.Width = binderOn ? new GridLength(AppSettings.BinderWidth)
                : strip ? new GridLength(BinderStripWidth) : new GridLength(0);
            _binderMenu.IsChecked = binderOn;

            // La colonne de droite (batch 39) : le panneau actif est-il
            // disponible dans le contexte courant ? Sinon, rien — les règles
            // sont dans RightPanels.Available, pas ici.
            var shown = DisplayedRightPanel();
            // La colonne ne s'ouvre que lorsqu'un panneau a quelque chose à
            // montrer (1.0.3) : plus de « Rien à montrer ici » — le panneau
            // choisi reste en mémoire et revient dès qu'il est disponible. Et
            // elle GLISSE comme la Pile : au repli, le panneau reste affiché
            // le temps de la course.
            var anyRight = shown != RightPanel.None;
            var collapsing = !anyRight && _inspectorCol.Width.Value > 0.5;
            if (!collapsing) ShowRightHost(shown);
            AnimateRightColumn(anyRight ? AppSettings.InspectorWidth : 0,
                collapsing ? delegate { ShowRightHost(RightPanel.None); } : (Action)null);
            _inspectorMenu.IsChecked = shown == RightPanel.Inspector;
            _searchMenu.IsChecked = shown == RightPanel.Search;
            _versionsMenu.IsChecked = shown == RightPanel.Versions;
            if (_editor != null) _editor.CorrectionPanelChecked = shown == RightPanel.Correction;
            UpdateRail();
        }

        // ============================================================= colonne de droite (b39)

        /// <summary>Un seul hôte visible dans la colonne de droite, rogné à
        /// la colonne (il ne déborde pas pendant la course).</summary>
        private void ShowRightHost(RightPanel shown)
        {
            var hosts = new[] { _inspector, _correctionHost, _searchHost, _versionsHost, _pinnedHost, _lexiconHost, _notebookHost, _calculatorHost, _styleReportHost, _mapSkyHost, _mapShapesHost, _mapNavigationHost, _imageHost, _tocHost };
            var panels = new[] { RightPanel.Inspector, RightPanel.Correction, RightPanel.Search, RightPanel.Versions, RightPanel.Pinned, RightPanel.Lexicon, RightPanel.Notebook, RightPanel.Calculator, RightPanel.StyleReport, RightPanel.MapSky, RightPanel.MapShapes, RightPanel.MapNavigation, RightPanel.Image, RightPanel.Toc };
            for (var i = 0; i < hosts.Length; i++)
            {
                if (hosts[i] == null) continue;
                hosts[i].ClipToBounds = true;
                hosts[i].IsVisible = shown == panels[i] ? true : false;
            }
        }

        private int _rightMotion; // la génération de la course en cours
        private bool _rightAnimating;
        private bool _rightAnimationsOnAfterOpen; // après l'ouverture de la fenêtre (jamais en sonde)
        /// <summary>La colonne de droite et le journal glissent : fenêtre ouverte,
        /// hors sonde, et Préférences › Général › Animations coché (1.0.6).</summary>
        private bool _rightAnimationsOn { get { return _rightAnimationsOnAfterOpen && AppSettings.Animations; } }

        /// <summary>La colonne de droite glisse comme la Pile (1.0.3) : même
        /// course de 240 ms, ease-in-out cubique, image par image. Sans
        /// fenêtre (démarrage), en sonde, ou à largeur égale : posée d'un coup.
        /// Le séparateur n'apparaît qu'à l'arrivée ; « done » aussi.</summary>
        private void AnimateRightColumn(double to, Action done)
        {
            var from = _inspectorCol.Width.Value;
            var top = _rightAnimationsOn ? TopLevel.GetTopLevel(this) : null;
            if (top == null || Math.Abs(to - from) < 1)
            {
                _rightMotion++;
                _rightAnimating = false;
                FreezeRightHosts(double.NaN);
                _inspectorCol.Width = new GridLength(to);
                _inspectorSplit.IsVisible = to > 0 ? true : false;
                if (done != null) done();
                return;
            }
            _inspectorSplit.IsVisible = false;
            _rightAnimating = true;
            // Pendant la course (hotfix 1.0.3-a), les panneaux gardent leur
            // largeur d'arrivée : la colonne ne fait que les rogner — sinon
            // chaque image recomposait tout le panneau (le miroir d'un long
            // écrit se renvoyait ligne à ligne à chaque image : lenteur).
            FreezeRightHosts(Math.Max(from, to));
            var generation = ++_rightMotion;
            var started = DateTime.Now;
            Action frame = null;
            frame = delegate
            {
                if (generation != _rightMotion) return;
                var t = Math.Min(1, (DateTime.Now - started).TotalMilliseconds / 240.0);
                var eased = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
                _inspectorCol.Width = new GridLength(from + (to - from) * eased);
                if (t >= 1)
                {
                    _rightAnimating = false;
                    _inspectorSplit.IsVisible = to > 0 ? true : false;
                    FreezeRightHosts(double.NaN);
                    if (done != null) done();
                }
                else top.RequestAnimationFrame(delegate { frame(); });
            };
            frame();
        }

        /// <summary>Les hôtes de la colonne de droite à largeur FIXE (le temps
        /// de la course) ou libre (NaN).</summary>
        private void FreezeRightHosts(double width)
        {
            var hosts = new Control[] { _inspector, _correctionHost, _searchHost, _versionsHost, _pinnedHost, _lexiconHost, _notebookHost, _calculatorHost, _styleReportHost, _mapSkyHost, _mapShapesHost, _mapNavigationHost, _imageHost, _tocHost };
            foreach (var host in hosts)
            {
                if (host == null) continue;
                host.Width = width;
                host.HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            }
        }

        /// <summary>Le panneau à montrer : l'actif s'il est disponible, sinon rien.</summary>
        private RightPanel ShownRightPanel()
        {
            // L'onglet « Image » ne survit pas à son image (05/12) : écrit quitté, image effacée — l'onglet d'avant revient.
            if (AppSettings.RightPanel == RightPanel.Image && !HasImagePanel)
                AppSettings.RightPanel = _panelBeforeImage == RightPanel.Image ? RightPanel.Inspector : _panelBeforeImage;
            // Le menu « Table des matières » ne survit pas à sa table (28/12) : page quittée — l'onglet d'avant revient.
            if (AppSettings.RightPanel == RightPanel.Toc && !HasTocPanel)
                AppSettings.RightPanel = _panelBeforeToc == RightPanel.Toc || _panelBeforeToc == RightPanel.Image ? RightPanel.Inspector : _panelBeforeToc;
            return IsPanelAvailable(AppSettings.RightPanel) ? AppSettings.RightPanel : RightPanel.None;
        }

        /// <summary>Le panneau AFFICHÉ : le choisi s'il est disponible ; rail
        /// VERROUILLÉ (hotfix 1.0.3-a) et colonne voulue ouverte, le premier
        /// panneau disponible du contexte (Général, sinon Recherche…) — la
        /// colonne ne se replie pas d'elle-même, et le panneau choisi reste
        /// en mémoire pour revenir avec son contexte.</summary>
        private RightPanel DisplayedRightPanel()
        {
            var shown = ShownRightPanel();
            if (!AppSettings.RailLocked || shown != RightPanel.None || AppSettings.RightPanel == RightPanel.None
                || _calmMode || _project == null) return shown;
            foreach (var candidate in RightPanels.Offered(PanelKind(), PanelHomeRoot(), HasLexiconPanel, HasStyleReport, HasCalculatorPanel, HasTocPanel))
                if (IsPanelAvailable(candidate)) return candidate;
            return shown;
        }

        private bool IsPanelAvailable(RightPanel panel)
        {
            return RightPanels.Available(panel, _calmMode, _project != null, PanelKind(), PanelHomeRoot(), _sidePin != null, HasLexiconPanel, HasStyleReport, HasCalculatorPanel, HasImagePanel, HasTocPanel);
        }

        /// <summary>La nature qui décide du panneau de droite (30/09) : la
        /// tuile inspectée quand il y en a une (une fiche cliquée dans la
        /// bibliothèque a son Général), sinon l'élément courant.</summary>
        private ItemKind? PanelKind()
        {
            if (_inspectedGroup != null) return _inspectedGroup[0].Kind; // le lot (1.0.3) : la nature de son premier
            return _inspected != null ? (ItemKind?)_inspected.Kind : CurrentKind();
        }

        /// <summary>Une racine qui GARDE son Général : l'Accueil (b43) et la
        /// page du Gros Graph (31/10, Rémi : ses outils y vivent) — les
        /// autres racines de la Pile ont l'onglet grisé.</summary>
        private bool PanelHomeRoot()
        {
            // …et la racine Fiches le temps qu'une sous-catégorie cliquée s'y montre (25/11).
            return _inspectedCategory != null || (_inspected == null && (CurrentIsHomeRoot() || IsGraphItem(_current)));
        }

        /// <summary>La nature de l'élément courant, null sans sélection — ce
        /// qui décide des onglets offerts par le rail.</summary>
        private ItemKind? CurrentKind()
        {
            return _current == null ? (ItemKind?)null : _current.Kind;
        }

        /// <summary>L'élément courant est-il la racine Accueil ? Elle seule,
        /// parmi les racines, garde un panneau Général (batch 43).</summary>
        private bool CurrentIsHomeRoot()
        {
            return _current != null && _current.IsHomeRoot;
        }

        /// <summary>LE seul endroit qui change le panneau actif — rail,
        /// raccourcis, menus, bouton du ruban, croix des panneaux y passent.
        /// Un panneau indisponible dans le contexte ne devient jamais actif.</summary>
        private void SetRightPanel(RightPanel panel)
        {
            if (panel != RightPanel.None && !IsPanelAvailable(panel)) return;
            // Le rail replié emporte le Bilan de style (09/10) : il ne vit
            // que le temps où on le regarde.
            if (panel == RightPanel.None && HasStyleReport) _styleReportItem = null;
            RememberRightWidth();
            AppSettings.RightPanel = panel;
            AppSettings.Save();
            ApplyPanelVisibility();
        }

        /// <summary>La largeur de la colonne de droite est retenue pour le
        /// panneau qui l'occupe : l'épinglé a la sienne (1,25 × la Pile par
        /// défaut, 14/09), les autres partagent InspectorWidth.</summary>
        private void RememberRightWidth()
        {
            var width = _inspectorCol.Width.Value;
            if (width <= 0 || _rightAnimating) return; // jamais une largeur de mi-course (1.0.3)
            // Une seule largeur pour la colonne de droite (29/09) : réglée à
            // la main, elle reste — l'épinglé ne la faisait plus sauter.
            AppSettings.PinnedWidth = width;
            AppSettings.InspectorWidth = width;
        }

        // ============================================================= le rail (b39)

        /// <summary>Le rail : fond de barre, filet à gauche, quatre onglets de
        /// 32 px — l'inspecteur (il décrit l'élément courant), un filet, puis
        /// les trois outils. Il ne se masque pas ; il suit seulement le mode
        /// calme et le journal, comme le reste de la colonne.</summary>
        private Border _vitrail;
        private KintsugiLayer _kintsugi;
        private Grid _sideGrid;
        private string _vitrailClip;

        /// <summary>« Ascension » (25/11, Rémi : « la texture derrière la Pile est trop uniforme ») : la texture de
        /// vitrail n'est plus peinte NETTE sous la Pile ni sous le rail — elle y est rognée, et ces colonnes portent
        /// la leur, dépolie par leur verre (Skin.Glass.cs). Refait quand une colonne change de largeur.</summary>
        private void ClipVitrail()
        {
            if (_vitrail == null || _sideGrid == null) return;
            if (!Skin.GroundTextured) // le vitrail d'« Ascension », les fissures d'or d'« Assermenté »
            {
                if (_vitrailClip != null) { _vitrail.Clip = null; _vitrailClip = null; }
                return;
            }
            var origin = _sideGrid.TranslatePoint(new Point(0, 0), _vitrail);
            if (!origin.HasValue) return;
            double left = _binderCol.ActualWidth, right = _inspectorCol.ActualWidth + _railCol.ActualWidth;
            var full = new Rect(_vitrail.Bounds.Size);
            var box = new Rect(origin.Value, _sideGrid.Bounds.Size);
            if (_kintsugi != null) _kintsugi.PlaceCenter(new Rect(box.X + left, box.Y, Math.Max(0, box.Width - left - right), box.Height));
            var key = full.Width + "|" + full.Height + "|" + box.X + "|" + box.Y + "|" + box.Width + "|" + box.Height + "|" + left + "|" + right;
            if (key == _vitrailClip) return;
            _vitrailClip = key;
            var clip = new GeometryGroup { FillRule = FillRule.EvenOdd };
            clip.Children.Add(new RectangleGeometry(full));
            if (left > 0) clip.Children.Add(new RectangleGeometry(new Rect(box.X, box.Y, left, box.Height)));
            if (right > 0) clip.Children.Add(new RectangleGeometry(new Rect(box.Right - right, box.Y, right, box.Height)));
            _vitrail.Clip = clip;
        }

        internal bool VitrailClippedForProbe { get { return _vitrail != null && _vitrail.Clip is GeometryGroup && ((GeometryGroup)_vitrail.Clip).Children.Count >= 2; } }

        private Border BuildRail()
        {
            _railStack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            // Le VERROU (hotfix 1.0.3-a) : en bas du rail, collé au bas de la
            // fenêtre — verrouillé, la colonne de droite ne s'ouvre ni ne se
            // replie plus d'elle-même ; ouvert ou fermé, c'est à la main.
            _railLock = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(4, 4, 4, 6),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            // L'infobulle à GAUCHE de l'icône, flèche vers elle (25/11, Rémi) : collé au bas de la
            // fenêtre, le verrou n'avait pas la place dessous — la bulle sautait au-dessus, flèche en l'air.
            ToolTip.SetPlacement(_railLock, PlacementMode.Left);
            ToolTip.SetHorizontalOffset(_railLock, -2);
            ToolTip.SetVerticalOffset(_railLock, 0);
            _railLock.PointerReleased += delegate { ToggleRailLock(); };
            _railLock.PointerEntered += delegate { _railLock.Background = Chrome.Border; };
            _railLock.PointerExited += delegate { UpdateRailLock(); };
            UpdateRailLock();
            var layout = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(_railLock, Dock.Bottom);
            layout.Children.Add(_railLock);
            layout.Children.Add(_railStack);
            return new Border
            {
                [!Border.BackgroundProperty] = Skin.SideBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = layout
            };
        }

        private void ToggleRailLock()
        {
            AppSettings.RailLocked = !AppSettings.RailLocked;
            AppSettings.Save();
            UpdateRailLock();
        }

        /// <summary>L'icône du verrou suit l'état : cadenas fermé en accent
        /// quand le rail est verrouillé, cadenas ouvert en encre sinon.</summary>
        private void UpdateRailLock()
        {
            if (_railLock == null) return;
            var locked = AppSettings.RailLocked;
            _railLock.Background = Brushes.Transparent;
            _railLock.Child = Icons.Make(locked ? "lock" : "lock-open", 16, locked ? Chrome.Accent : Chrome.Ink);
            ((Control)_railLock.Child).HorizontalAlignment = HorizontalAlignment.Center;
            ((Control)_railLock.Child).VerticalAlignment = VerticalAlignment.Center;
            ToolTip.SetTip(_railLock, locked ? "Rail verrouillé" : "Verrouiller le rail pour pas qu'il vous emmerde");
        }

        /// <summary>Les onglets suivent la nature de l'élément courant
        /// (RightPanels.Offered) : un écrit a Correction et Versions, un livre
        /// Métadonnées et Publication, le reste Général et Recherche. Ceux
        /// qui décrivent l'élément d'abord, un filet, puis les outils.</summary>
        private void RebuildRailTabs(RightPanel[] offered)
        {
            _railOffered = offered;
            _railStack.Children.Clear();
            _railTabs.Clear();
            _railBadge = null;
            _railBadgeText = null;
            _railTocBadge = null;
            var separated = false;
            var mapSeparated = false;
            foreach (var panel in offered)
            {
                // Les onglets de la carte ouverte (lot 12) : en bas, sous leur propre filet.
                if (!mapSeparated && RightPanels.BelongsToMap(panel))
                {
                    mapSeparated = true;
                    _railStack.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(9, 6, 9, 6), Tag = "rail-map-separator" });
                }
                if (!separated && !RightPanels.DescribesCurrent(panel))
                {
                    separated = true;
                    if (_railStack.Children.Count > 0) // pas de filet orphelin en tête (racines sans Général, b43)
                        _railStack.Children.Add(new Border
                        {
                            Height = 1,
                            Background = Chrome.Border,
                            Margin = new Thickness(9, 2, 9, 6)
                        });
                }
                _railStack.Children.Add(RailTab(panel));
            }
        }

        /// <summary>Un hôte de la colonne de droite pour un panneau-outil :
        /// même habillage que le panneau de correction (fond de barre, filet
        /// à gauche, titre, liste défilante).</summary>
        private static Border ToolHost(string title, Control content)
        {
            var panel = new DockPanel();
            var head = new TextBlock
            {
                Text = title,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            };
            DockPanel.SetDock(head, Dock.Top);
            panel.Children.Add(head);
            panel.Children.Add(new ScrollViewer
            {
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                Content = content
            });
            return new Border
            {
                [!Border.BackgroundProperty] = Skin.SidePanelBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(12, 10, 12, 10),
                Child = panel
            };
        }

        /// <summary>Un onglet du rail : l'icône, l'infobulle « nom — raccourci »
        /// posée à gauche, flèche vers l'onglet (c'est ainsi qu'on apprend un
        /// raccourci sans manuel), et pour Correction la pastille du nombre
        /// de signalements.</summary>
        private Border RailTab(RightPanel panel)
        {
            string icon, name, gesture = null;
            switch (panel)
            {
                case RightPanel.Inspector:
                    icon = "article-bold"; name = "Général"; gesture = AppSettings.Gesture("toggle-inspector"); break;
                case RightPanel.Correction:
                    icon = "file-magnifying-glass"; name = "Détails de correction"; break;
                case RightPanel.Search:
                    icon = "magnifying-glass-bold"; name = "Recherche dans le projet"; gesture = AppSettings.Gesture("project-search"); break;
                case RightPanel.Versions:
                    icon = "git-branch"; name = "Versions de l'écrit"; gesture = AppSettings.Gesture("versions-panel"); break;
                case RightPanel.Pinned:
                    icon = "push-pin-bold"; name = "Épinglé au rail"; break;
                case RightPanel.Lexicon:
                    icon = "pile-dictionnaire"; name = "Lexique — la définition d'un mot du dictionnaire personnel"; break;
                case RightPanel.Notebook:
                    icon = "notebook"; name = "Carnet — vos notes, gardées d'un projet à l'autre"; break;
                case RightPanel.Calculator:
                    icon = "pile-frises"; name = "Calculateur de dates"; break;
                case RightPanel.StyleReport:
                    icon = "exam-bold"; name = "Bilan de style de l'écrit ouvert"; break;
                case RightPanel.MapSky:
                    icon = "carte-ciel"; name = "Jour, nuit et saisons de la carte"; break;
                case RightPanel.MapShapes:
                    icon = "carte-reperes"; name = "Zones et repères de la carte"; break;
                case RightPanel.MapNavigation:
                    icon = "carte-navigation"; name = "Repères de navigation de la carte"; break;
                case RightPanel.Image: // l'icône d'« Insérer une image » (05/12, Rémi)
                    icon = "image-square-bold"; name = "Image — les réglages de l'image sélectionnée dans l'écrit"; break;
                case RightPanel.Toc: // l'icône des listes à puces de l'éditeur (28/12, Rémi)
                    icon = "list-bullets"; name = "Table des matières — format, signe de conduite, contenu et mise à jour"; break;
                default:
                    icon = "book-open-text-bold"; name = "Publication du livre"; break;
            }
            var glyph = (Control)Icons.Make(icon, 16, Chrome.Ink);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            var content = new Grid();
            content.Children.Add(glyph);
            if (panel == RightPanel.Correction)
            {
                // La pastille vit DANS l'onglet (coin bas droit, jamais
                // rognée), couleurs inversées selon que l'onglet est actif.
                _railBadgeText = new TextBlock
                {
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    Margin = new Thickness(4, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                _railBadge = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    MinWidth = 16,
                    Height = 16,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Child = _railBadgeText,
                    IsVisible = false
                };
                content.Children.Add(_railBadge);
            }
            if (panel == RightPanel.Toc)
            {
                // La pastille « à mettre à jour » (28/12) : un point d'alerte au coin de l'onglet,
                // tant que les pages du livre ont bougé depuis que la table a été faite.
                _railTocBadge = new Border
                {
                    Width = 9,
                    Height = 9,
                    CornerRadius = new CornerRadius(5),
                    Background = Chrome.Warn,
                    BorderBrush = Chrome.PaperBg,
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3, 3, 0),
                    IsVisible = false,
                    Tag = "rail-toc-badge"
                };
                content.Children.Add(_railTocBadge);
            }
            var tip = new ToolTip
            {
                Content = string.IsNullOrEmpty(gesture)
                    ? name : name + " — " + AppSettings.DisplayGesture(gesture)
            };
            var tab = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(4, 0, 4, 4),
                Background = Brushes.Transparent,
                [ToolTip.TipProperty] = tip,
                Child = content
            };
            tab.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) { ClickRailTab(panel); };
            tab.PointerEntered += delegate
            {
                if (ShownRightPanel() != panel && IsPanelAvailable(panel)) tab.Background = Chrome.Border;
            };
            tab.PointerExited += delegate { UpdateRail(); };
            _railTabs[panel] = tab;
            return tab;
        }

        /// <summary>Un clic : l'onglet actif replie la colonne, tout autre
        /// devient le panneau actif ; un onglet grisé ne réagit pas.</summary>
        private void ClickRailTab(RightPanel panel)
        {
            if (!IsPanelAvailable(panel)) return;
            SetRightPanel(RightPanels.Toggle(AppSettings.RightPanel, panel));
            if (AppSettings.RightPanel != panel) return;
            if (panel == RightPanel.Search) _searchPanel.FocusQuery();
            if (panel == RightPanel.Versions) _versionsPanel.SetCurrent(_current);
        }

        /// <summary>L'onglet actif porte l'accent (comme les onglets du ruban,
        /// b34), un onglet indisponible est grisé sans disparaître — le rail
        /// ne change jamais de taille, on garde le repère.</summary>
        private void UpdateRail()
        {
            if (_rail == null) return;
            var railOn = !_calmMode;
            _rail.IsVisible = railOn ? true : false;
            _railCol.Width = new GridLength(railOn ? RailWidth : 0);
            var offered = RightPanels.Offered(PanelKind(), PanelHomeRoot(), HasLexiconPanel, HasStyleReport, HasCalculatorPanel, HasTocPanel);
            if (!ReferenceEquals(offered, _railOffered)) RebuildRailTabs(offered);
            UpdatePinTip();
            UpdateRailLock();
            var shown = DisplayedRightPanel();
            foreach (var pair in _railTabs)
            {
                var available = IsPanelAvailable(pair.Key);
                var active = shown == pair.Key;
                var tab = pair.Value;
                tab.Background = active ? Chrome.Accent : Brushes.Transparent;
                tab.Opacity = available ? 1.0 : 0.35;
                tab.Cursor = available ? new Cursor(StandardCursorType.Hand) : new Cursor(StandardCursorType.Arrow);
                var glyph = ((Grid)tab.Child).Children[0] as Avalonia.Controls.Shapes.Path;
                if (glyph != null) glyph.Fill = active ? Chrome.PaperBg : Chrome.Ink;
            }
            UpdateTocBadge();
            if (_railBadge == null) return;
            var count = _editor != null ? _editor.FindingCount : 0;
            _railBadge.IsVisible = count > 0 ? true : false;
            _railBadgeText.Text = count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);
            // Une pastille de compteur est en DANGER, pas en accent (b40) :
            // elle signale ce qui attend, elle ne se confond pas avec l'actif.
            var correctionActive = shown == RightPanel.Correction;
            _railBadge.Background = correctionActive ? Chrome.PaperBg : Chrome.Danger;
            _railBadgeText.Foreground = correctionActive ? Chrome.Danger : Chrome.PaperBg;
        }

        private void ToggleRulers()
        {
            AppSettings.ShowRulers = !AppSettings.ShowRulers;
            _rulersMenu.IsChecked = AppSettings.ShowRulers;
            AppSettings.Save();
            _editor.UpdateRulers();
            _sheetView.UpdateRulers();
        }

        private void ToggleDarkTheme()
        {
            AppSettings.DarkTheme = !AppSettings.DarkTheme;
            _darkMenu.IsChecked = AppSettings.DarkTheme;
            ApplyAppearance();
            AppSettings.Save();
        }

        /// <summary>Re-applies the mutable chrome brushes and the themed styles
        /// after any appearance change (dark theme, accent, white paper).</summary>
        internal void ApplyAppearanceFromOutside() { ApplyAppearance(); } // la fenêtre de relecture change le thème (02/12)

        private void ApplyAppearance()
        {
            Chrome.Toggle(AppSettings.DarkTheme);
            App.ApplyTheme(AppSettings.DarkTheme);
            if (_darkMenu != null) _darkMenu.IsChecked = AppSettings.DarkTheme; // le commutateur des Préférences (22/09)
            var themeHandler = ThemeChanged; // les modules à code suivent le thème (22/09)
            if (themeHandler != null) themeHandler();
            if (_sheetView != null) _sheetView.OnThemeChanged(); // l'arbre généalogique fige ses teintes au dessin (1.1.1)
            // « Ascension » (25/11) habille les rubriques de la Pile et l'anneau de l'Accueil à leur fabrication : on les refait.
            if (_binder != null && _project != null) _binder.Rebuild();
            if (_homeView != null && _homeView.IsVisible) _homeView.Refresh();
            CodeModuleHost.Instance.SetDarkTheme(AppSettings.DarkTheme); // Mental-O en DLC (26/10)
            // Accessibilité (22/11) : le curseur épais ou fixe et les liens soulignés se lisent au dessin — les textes ouverts se redessinent.
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this))
            {
                var composed = visual as ComposedView;
                if (composed == null) continue;
                composed.RedrawPages();
                composed.RefreshCaretNow();
            }
            ScheduleAppearanceReload();
        }

        private Avalonia.Threading.DispatcherTimer _appearanceReload;

        /// <summary>Un skin ou un mode changé (2.0.0, 21/12, Rémi) : la page ouverte se RECHARGE, pour que
        /// tout ce qui fige ses teintes à la fabrication (tuiles, cartes, tableaux) prenne aussitôt le
        /// nouvel habit. Une seule fois par rafale : un curseur des Préférences prévient à chaque cran,
        /// le rechargement attend un quart de seconde de calme. L'écrit ouvert — au centre comme dans le
        /// volet scindé — vient d'être redessiné sur place : son curseur, sa note ouverte et son image
        /// choisie ne bougent pas.</summary>
        private void ScheduleAppearanceReload()
        {
            if (_appearanceReload == null)
            {
                // En sonde, sans attendre : un rechargement différé tomberait au milieu du contrôle suivant.
                _appearanceReload = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_launch != null && _launch.Probe ? 1 : 250) };
                _appearanceReload.Tick += delegate { _appearanceReload.Stop(); ReloadForAppearance(); };
            }
            _appearanceReload.Stop();
            _appearanceReload.Start();
        }

        private void ReloadForAppearance()
        {
            if (_project == null || _current == null || _staging) return;
            if (SplitOpen) _split.OnThemeChanged(); // une fiche dans le volet : son arbre fige ses teintes au dessin
            if (_current.Kind == ItemKind.Text && _editor.IsVisible) return;
            if (!IsItemViewVisible(_current)) return; // un écran basculé (Tableau, Accueil…) : il se relit à son retour
            CommitActive();
            ReloadCurrentView();
        }

        internal void ReloadForAppearanceForProbe() { if (_appearanceReload != null) _appearanceReload.Stop(); ReloadForAppearance(); }

        private string _preferencesTab; // l'onglet à montrer d'abord (Aide › Catalogue de DLC…, 1/11)

        private async void OpenPreferences()
        {
            var dialog = new PreferencesDialog(this, _project);
            // Les Préférences rouvrent sur le DERNIER ONGLET VISITÉ (26/11, Rémi), sauf demande expresse (Aide › Catalogue de DLC…).
            if (_preferencesTab == null) _preferencesTab = AppSettings.PreferencesTab;
            dialog.Closed += delegate
            {
                var last = dialog.Tabs.SelectedItem as TabItem;
                var header = last == null ? null : last.Header as string;
                if (header != null && header != AppSettings.PreferencesTab) { AppSettings.PreferencesTab = header; AppSettings.Save(); }
            };
            if (_preferencesTab != null)
            {
                foreach (var entry in dialog.Tabs.Items)
                {
                    var tab = entry as TabItem;
                    if (tab != null && string.Equals(tab.Header as string, _preferencesTab, StringComparison.Ordinal)) dialog.Tabs.SelectedItem = tab;
                }
                _preferencesTab = null;
            }
            dialog.AppearanceChanged += ApplyAppearance;
            dialog.AppearanceChanged += ScheduleAchievementCheck; // « Pimp my write »
            dialog.TabsChanged += ApplyTabsSettings; // bascule et plafond des onglets (1.1.0)
            dialog.ProjectTouched += delegate { if (_project != null) MarkDirty(); }; // une couleur du projet retirée de la palette (22/11)
            dialog.ShortcutsChanged += ScheduleAchievementCheck;  // « Picky eater »
            dialog.CorrectionRequested += ShowCorrection; // 2.2.0 : la correction se règle dans sa page
            dialog.ShortcutsChanged += RefreshShortcuts;
            // Styles globaux édités dans les Préférences (22/09) : le projet
            // ouvert les reprend aussitôt.
            dialog.GlobalStylesChanged += delegate
            {
                if (_project == null) return;
                if (GlobalStyles.PushFromSettings(_project))
                {
                    RememberStylesForUndo(); // un point d'annulation par changement (28/09)
                    _editor.SetStyleSheet(_project.Styles);
                    _editor.Reload();
                    _sheetView.SetStyleSheet(_project.Styles); SplitReload();
                    _sheetView.ReloadBody();
                    if (_bookView.IsVisible) _bookView.RefreshStyles(); // styles ajoutés/retirés (revue 22/09)
                    MarkDirty();
                }
            };
            await Dialogs.ShowModal(dialog, this);
            // « Complexe de Dieu » (1/11, Rémi) : le nom d'auteur des Préférences est le sien.
            if (Achievements.IsGodName(AppSettings.DefaultAuthor) && !AppSettings.Achievements.ContainsKey(Achievements.GodComplex)) UnlockAchievement(Achievements.GodComplex);
        }

        // ============================================================= displays

        private void UpdateTitle()
        {
            Title = AppName + " — " + _project.Name + (_dirty ? " *" : "");
        }

        /// <summary>Le tutoriel ne compte pas parmi les récents (31/10, Rémi) :
        /// ni au menu, ni à l'accueil — son projet est une copie au chaud.</summary>
        private static void RememberRecent(string path, Project project)
        {
            if (IsTutorialPath(path)) return;
            AppSettings.AddRecentFile(path);
            AppSettings.RememberSignature(path, project); // de quoi relier un projet déplacé (1.1.1)
        }

        /// <summary>Le menu des récents refait (1.1.1 : l'accueil retire ou relie un projet introuvable).</summary>
        public void RefreshRecentMenu() { UpdateRecentMenu(); }

        private void UpdateRecentMenu()
        {
            AppSettings.RecentFiles.RemoveAll(IsTutorialPath); // un tutoriel retenu par une version d'avant
            _recentMenu.Items.Clear();
            foreach (var recent in AppSettings.RecentFiles)
            {
                var path = recent;
                var entry = new MenuItem { Header = System.IO.Path.GetFileNameWithoutExtension(path), [ToolTip.TipProperty] = path };
                entry.Click += async delegate
                {
                    if (!File.Exists(path))
                    {
                        MessageDialog.Show(this, "Ce fichier n'existe plus :\n" + path,
                            AppName, MessageButtons.OK, MessageIcon.Warning);
                        return;
                    }
                    if (!await ConfirmDiscard()) return;
                    OpenFile(path);
                };
                _recentMenu.Items.Add(entry);
            }
            _recentMenu.IsEnabled = _recentMenu.Items.Count > 0;
        }

        /// <summary>Une tuile cliquée au tableau (29/09) : le Général du rail
        /// passe à cet élément — état, couleur, synopsis, notes s'éditent
        /// sans l'ouvrir. Null (Échap, clic dans le vide) : retour à
        /// l'élément ouvert.</summary>
        private void InspectCard(BinderItem item)
        {
            _inspected = item;
            _inspectedGroup = null;
            if (item != null && _inspectedCategory != null) { _inspectedCategory = null; _sheetLibrary.ClearCategorySelection(); } // une fiche remplace la sous-catégorie (25/11)
            if (IsBookPart(item)) OpenGeneralPanel(); // une partie cliquée ouvre le Général (25/11)
            OpenInspectorForSheet(item);
            UpdateInspector();
        }

        /// <summary>Une fiche cliquée montre ses détails (30/09) : le Général
        /// s'ouvre s'il était replié — dans la Pile comme sur une tuile de la
        /// bibliothèque. Un autre panneau choisi (Recherche…) reste.</summary>
        private void OpenInspectorForSheet(BinderItem item)
        {
            if (item == null || item.Kind != ItemKind.Sheet || AppSettings.RightPanel != RightPanel.None) return;
            if (AppSettings.RailLocked) return; // verrouillé (hotfix 1.0.3-a) : rien ne s'ouvre tout seul
            SetRightPanel(RightPanel.Inspector);
        }

        private void UpdateInspector()
        {
            _loadingInspector = true;
            if (_inspectedGroup != null)
            {
                // La sélection multiple (1.0.3) : le Général en mode lot.
                ShowBatchInspector(_inspectedGroup);
                _loadingInspector = false;
                if (!AppSettings.RailLocked && AppSettings.RightPanel != RightPanel.None
                    && !IsPanelAvailable(AppSettings.RightPanel) && IsPanelAvailable(RightPanel.Inspector))
                    SetRightPanel(RightPanel.Inspector);
                else
                    ApplyPanelVisibility();
                return;
            }
            if (_batchSection.IsVisible)
            {
                // Retour du mode lot : ce qu'il avait masqué et que la suite ne
                // repose pas d'elle-même.
                _batchSection.IsVisible = false;
                _statsSection.IsVisible = (_inspStats.Text ?? "").Length > 0 ? true : false;
            }
            if (CategoryInspected())
            {
                // Une sous-catégorie de fiches cliquée au tableau (25/11) : le Général à son visage.
                ShowCategoryInspector(_inspectedCategory);
                _loadingInspector = false;
                ApplyPanelVisibility();
                return;
            }
            if (_groupCategoryMode)
            {
                // Retour de ce visage : comme pour le mode lot.
                _groupCategoryMode = false;
                _groupSection.IsVisible = false;
                _statsSection.IsVisible = (_inspStats.Text ?? "").Length > 0 ? true : false;
            }
            var item = InspectedItem; // la tuile cliquée au tableau, sinon l'élément ouvert (29/09)
            if (item == null)
            {
                _inspTitle.Text = _project.Name;
                _inspKind.Text = "Projet";
                _synopsisBox.Text = "";
                _synopsisBox.IsEnabled = false;
                _notesBox.Text = "";
                _notesBox.IsEnabled = false;
                _statusSection.IsVisible = false;
                _planSection.IsVisible = false;
                _goalSection.IsVisible = false;
                _tagsSection.IsVisible = false;
                SetInspectorFieldVisibility(true, false);
                RefreshModuleSection(null);
                RefreshTimelineSection(null);
                RefreshMapSection(null);
            }
            else
            {
                _inspTitle.Text = item.Title;
                var template = item.Kind == ItemKind.Sheet
                    ? _project.TemplateOf(item) : null;
                _inspKind.Text = IsProfilerItem(item) ? "Tableau des présences"
                               : IsGraphItem(item) ? "Graphe relationnel"
                               : IsAtelierItem(item) ? "Outils"
                               : IsReviewsItem(item) ? "Bêta-lectures et comités de lecture"
                               : IsCorrectionItem(item) ? "Ce que Marabook relève, et à quel niveau"
                               : IsHelpItem(item) ? "Aides, tutoriel et FAQ"
                               : item.IsCategory ? "Catégorie"
                               : item.Kind == ItemKind.Folder ? "Dossier"
                               : item.Kind == ItemKind.Sheet
                                    ? "Fiche" + (template != null ? " — " + template.Name : "")
                               : item.Kind == ItemKind.Media
                                    ? "Document" + (item.MediaExtension ?? "")
                               : item.Kind == ItemKind.Book ? "Livre"
                               : item.Kind == ItemKind.PageTemplate ? "Gabarit de pages"
                               : item.Kind == ItemKind.Plan ? "Plan"
                               : item.Kind == ItemKind.MindMap ? "Carte mentale"
                               : item.Kind == ItemKind.Map ? "Carte"
                               : item.Kind == ItemKind.Timeline ? "Frise — " + Timelines.SystemOf(_project, item).Name
                               : "Écrit";
                _synopsisBox.Text = item.Synopsis ?? "";
                _synopsisBox.IsEnabled = !item.IsCategory;
                _notesBox.Text = item.Notes ?? "";
                _notesBox.IsEnabled = !item.IsCategory;
                // Sheets have no synopsis (their cards show notes only); a page
                // gabarit has neither; notes exist on texts and sheets. Les
                // CATÉGORIES (Écrits…) non plus (batch 28) : l'encart vide ne
                // servait à rien.
                SetInspectorFieldVisibility(
                    item.Kind != ItemKind.Sheet
                        && item.Kind != ItemKind.PageTemplate
                        && item.Kind != ItemKind.Plan // un plan : la couleur, rien d'autre (b35)
                        && item.Kind != ItemKind.Book // le synopsis d'un livre vit dans Édition (b43)
                        && item.Kind != ItemKind.MindMap // une carte : l'inspecteur du module (26/10 soir)
                        && item.Kind != ItemKind.Timeline // une frise : son propre panneau (1.2.0)
                        && item.Kind != ItemKind.Map      // une carte : son panneau est dans son écran (16/11)
                        && !item.IsCategory,
                    item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet);
                RefreshModuleSection(item);
                RefreshTimelineSection(item);
                RefreshMapSection(item);

                // État (textes seulement) + couleur de carte (documents,
                // fiches, médias — et dossiers, dont les boîtes de livre).
                var showStatus = item.Kind == ItemKind.Text;
                var showColor = item.Kind == ItemKind.Text
                    || item.Kind == ItemKind.Sheet
                    || item.Kind == ItemKind.Media
                    || item.Kind == ItemKind.Folder
                    || item.Kind == ItemKind.Plan;
                _statusSection.IsVisible = showStatus || showColor
                    ? true : false;
                _statusLabel.IsVisible = showStatus ? true : false;
                _statusCombo.IsVisible = _statusLabel.IsVisible;
                _colorLabel.IsVisible = showColor ? true : false;
                _colorButton.IsVisible = _colorLabel.IsVisible;
                if (showStatus)
                {
                    var index = Array.IndexOf(TextStatus.Keys, item.Status);
                    _statusCombo.SelectedIndex = index < 0 ? 0 : index + 1;
                }
                if (showColor) RebuildColorSwatches();
                var isPlan = item.Kind == ItemKind.Plan;
                _planSection.IsVisible = isPlan ? true : false;
                if (isPlan && item.Plan != null) _planColumnWord.Text = item.Plan.ColumnWord;
                RefreshGoalBars(); // l'objectif et la limite d'un écrit (1.1.0)
                RefreshTagChips(); // les tags d'une fiche (1.1.0)
            }
            RefreshPartSection(); // une partie de livre cliquée au tableau : son nom, ses options (25/11)
            _loadingInspector = false;

            // À l'Accueil, le Général s'efface derrière les raccourcis
            // « Commencer » (batch 43).
            var homeRoot = CurrentIsHomeRoot();
            _homeStartSection.IsVisible = homeRoot ? true : false;
            _inspTitle.IsVisible = homeRoot ? false : true;
            _inspKind.IsVisible = _inspTitle.IsVisible;
            _inspDates.IsVisible = _inspTitle.IsVisible;
            if (homeRoot)
            {
                _statusSection.IsVisible = false;
                _goalSection.IsVisible = false;
                _tagsSection.IsVisible = false;
                SetInspectorFieldVisibility(false, false);
                RefreshModuleSection(null);
                RefreshTimelineSection(null);
            }

            // Le plan d'un livre ou d'un dossier (batch 35).
            var linkedPlan = item != null && (item.Kind == ItemKind.Book || item.Kind == ItemKind.Folder) && Profiles.Enabled(Profiles.Plans)
                ? _project.PlanForContainer(item.Id) : null;
            _inspPlanLink.Tag = linkedPlan;
            _inspPlanLink.Text = linkedPlan == null ? "" : "⇱ Plan : " + linkedPlan.Title;
            _inspPlanLink.IsVisible = linkedPlan != null ? true : false;

            // La visibilité de la barre de droite dépend du niveau courant
            // (projet = masquée) : resynchronisée à chaque navigation. Un
            // panneau que la nature du nouvel élément n'offre pas (Correction
            // sur un livre, Métadonnées sur un écrit…) cède la place au
            // Général — ce qu'on voit est l'état (batch 39).
            if (!AppSettings.RailLocked && AppSettings.RightPanel != RightPanel.None
                && !IsPanelAvailable(AppSettings.RightPanel) && IsPanelAvailable(RightPanel.Inspector))
                SetRightPanel(RightPanel.Inspector);
            else
                ApplyPanelVisibility();

            UpdateLinksPanel();
            UpdatePresenceSection();
            UpdateScenePanel();
            RefreshGraphSection(); // les outils de la Carte du Gros Graph (31/10)

            _inspDates.Text = string.IsNullOrEmpty(_project.CreatedAt) ? ""
                : "Créé le " + Dates.Display(_project.CreatedAt) + "\nModifié le " + Dates.Display(_project.ModifiedAt);

            UpdateBookProgress();
        }

        // ------------------------------------------ objectif, limite, tags (1.1.0)

        private static TextBlock InspectorLabel(string text, string tip, double top)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                Margin = new Thickness(0, top, 0, 4),
                [ToolTip.TipProperty] = tip
            };
        }

        private static TextBox GoalNumberBox()
        {
            var box = new TextBox { HorizontalAlignment = HorizontalAlignment.Stretch, [ToolTip.TipProperty] = "Un nombre"}; // pleine largeur, comme « Remplacer par » (31/10, Rémi)
            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Return && e.Key != Key.Enter) return;
                e.Handled = true;
                var top = TopLevel.GetTopLevel(box);
                if (top != null && top.FocusManager != null) top.FocusManager.ClearFocus(); // LostFocus commet
            };
            return box;
        }

        private static ComboBox GoalUnitBox()
        {
            var combo = new ComboBox { MinWidth = 92, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            foreach (var unit in TextGoal.Units) combo.Items.Add(TextGoal.Label(unit));
            combo.SelectedIndex = 0;
            return combo;
        }

        private static Control GoalRow(TextBox box, ComboBox unit)
        {
            // L'unité à droite, le nombre prend le reste (31/10).
            var row = new DockPanel();
            DockPanel.SetDock(unit, Dock.Right);
            unit.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(unit);
            row.Children.Add(box);
            return row;
        }

        /// <summary>Le nombre et l'unité tapés deviennent l'objectif et la
        /// limite de l'écrit montré ; les barres et le tableau suivent.</summary>
        private void CommitGoal()
        {
            if (_loadingInspector) return;
            var item = InspectedItem;
            if (item == null || item.Kind != ItemKind.Text) return;
            var goal = TextGoal.Parse(_goalBox.Text);
            var goalUnit = TextGoal.Units[Math.Max(0, Math.Min(TextGoal.Units.Length - 1, _goalUnit.SelectedIndex))];
            var limit = TextGoal.Parse(_limitBox.Text);
            var limitUnit = TextGoal.Units[Math.Max(0, Math.Min(TextGoal.Units.Length - 1, _limitUnit.SelectedIndex))];
            var changed = goal != item.Goal || goalUnit != item.GoalUnit || limit != item.Limit || limitUnit != item.LimitUnit;
            item.Goal = goal;
            item.GoalUnit = goalUnit;
            item.Limit = limit;
            item.LimitUnit = limitUnit;
            _loadingInspector = true;
            _goalBox.Text = goal > 0 ? goal.ToString() : "";
            _limitBox.Text = limit > 0 ? limit.ToString() : "";
            _loadingInspector = false;
            if (!changed) { RefreshGoalBars(); return; }
            MarkDirty();
            RefreshGoalBars();
            RefreshOpenCorkboards(); // le liseré rouge d'une limite dépassée
        }

        /// <summary>La mesure d'un écrit dans l'unité d'un objectif.</summary>
        private int MeasureOf(BinderItem item, string unit)
        {
            switch (TextGoal.Normalize(unit))
            {
                case TextGoal.Chars: return CharsOfItem(item);
                case TextGoal.Pages: return PageCountOf(item);
                default: return WordsOfItem(item);
            }
        }

        /// <summary>La limite de cet écrit est-elle franchie ? (la carte du
        /// tableau se cercle de rouge.)</summary>
        private bool LimitExceeded(BinderItem item)
        {
            if (item == null || item.Kind != ItemKind.Text || item.Limit <= 0) return false;
            return TextGoal.Exceeded(MeasureOf(item, item.LimitUnit), item.Limit);
        }

        /// <summary>Les champs, la barre et les libellés de l'objectif et de
        /// la limite, depuis l'écrit montré — à chaque navigation et à chaque
        /// pause de frappe (UpdateStats).</summary>
        private void RefreshGoalBars()
        {
            var item = InspectedItem;
            var text = item != null && item.Kind == ItemKind.Text && !item.IsCategory;
            _goalSection.IsVisible = text ? true : false;
            if (!text) return;
            var was = _loadingInspector;
            _loadingInspector = true;
            try
            {
                if (!_goalBox.IsFocused) _goalBox.Text = item.Goal > 0 ? item.Goal.ToString() : "";
                if (!_limitBox.IsFocused) _limitBox.Text = item.Limit > 0 ? item.Limit.ToString() : "";
                _goalUnit.SelectedIndex = Array.IndexOf(TextGoal.Units, TextGoal.Normalize(item.GoalUnit));
                _limitUnit.SelectedIndex = Array.IndexOf(TextGoal.Units, TextGoal.Normalize(item.LimitUnit));
            }
            finally { _loadingInspector = was; }
            var culture = CultureInfo.CurrentCulture;
            if (item.Goal > 0)
            {
                var measured = MeasureOf(item, item.GoalUnit);
                var ratio = TextGoal.Ratio(measured, item.Goal);
                _goalFillCol.Width = new GridLength(ratio, GridUnitType.Star);
                _goalRestCol.Width = new GridLength(1 - ratio, GridUnitType.Star);
                var reached = measured >= item.Goal;
                _goalLabel.Text = measured.ToString("N0", culture) + " / " + TextGoal.Count(item.Goal, item.GoalUnit)
                    + " — " + (reached ? "objectif atteint" : (ratio * 100).ToString("0", culture) + " %");
                _goalLabel.Foreground = reached ? Chrome.Ok : Chrome.SoftText;
            }
            else
            {
                _goalFillCol.Width = new GridLength(0, GridUnitType.Star);
                _goalRestCol.Width = new GridLength(1, GridUnitType.Star);
                _goalLabel.Text = "Aucun objectif";
                _goalLabel.Foreground = Chrome.SoftText;
            }
            if (item.Limit > 0)
            {
                var measured = MeasureOf(item, item.LimitUnit);
                var over = TextGoal.Exceeded(measured, item.Limit);
                _limitLabel.Text = measured.ToString("N0", culture) + " / " + TextGoal.Count(item.Limit, item.LimitUnit)
                    + (over ? " — limite dépassée de " + TextGoal.Count(measured - item.Limit, item.LimitUnit) : "");
                _limitLabel.Foreground = over ? Chrome.Danger : Chrome.SoftText;
                _limitLabel.FontWeight = over ? FontWeight.SemiBold : FontWeight.Normal;
            }
            else
            {
                _limitLabel.Text = "Aucune limite";
                _limitLabel.Foreground = Chrome.SoftText;
                _limitLabel.FontWeight = FontWeight.Normal;
            }
        }

        /// <summary>Sonde (1.1.0) : ce que la colonne de droite montre et pourquoi.</summary>
        internal string RightStateForProbe
        {
            get
            {
                return "panneau=" + DisplayedRightPanel() + " réglé=" + AppSettings.RightPanel + " courant=" + (_current == null ? "-" : _current.Title)
                    + " inspecté=" + (_inspected == null ? "-" : _inspected.Title) + " lot=" + (_inspectedGroup == null ? "-" : _inspectedGroup.Count.ToString())
                    + " épingle=" + (_sidePin != null) + " lexique=" + HasLexiconPanel + " bilan=" + HasStyleReport;
            }
        }

        /// <summary>Sonde (1.1.0) : les libellés de l'objectif et de la limite.</summary>
        internal string GoalLabelForProbe { get { return _goalLabel.Text ?? ""; } }
        internal string LimitLabelForProbe { get { return _limitLabel.Text ?? ""; } }
        internal bool GoalSectionVisibleForProbe { get { return _goalSection.IsVisible; } }
        internal void SetGoalForProbe(int goal, string goalUnit, int limit, string limitUnit)
        {
            _goalBox.Text = goal.ToString();
            _goalUnit.SelectedIndex = Array.IndexOf(TextGoal.Units, goalUnit);
            _limitBox.Text = limit.ToString();
            _limitUnit.SelectedIndex = Array.IndexOf(TextGoal.Units, limitUnit);
            CommitGoal();
        }

        /// <summary>Les puces des tags de la fiche montrée.</summary>
        private void RefreshTagChips()
        {
            RefreshTagChoices();
            var item = InspectedItem;
            var sheet = item != null && item.Kind == ItemKind.Sheet;
            _tagsSection.IsVisible = sheet ? true : false;
            _tagChips.Children.Clear();
            if (!sheet) return;
            foreach (var tag in item.Tags)
            {
                var tagRef = tag;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = tag, FontSize = 12, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
                var remove = new Border
                {
                    Child = new TextBlock { Text = "×", FontSize = 13, Foreground = Chrome.SoftText, VerticalAlignment = VerticalAlignment.Center },
                    Padding = new Thickness(5, 0, 2, 0),
                    Background = Brushes.Transparent,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    [ToolTip.TipProperty] = "Retirer le tag « " + tag + " »"
                };
                remove.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
                {
                    if (e.InitialPressMouseButton != MouseButton.Left) return;
                    e.Handled = true;
                    EditSheetTags(item, delegate { SheetTags.Remove(item, tagRef); });
                };
                row.Children.Add(remove);
                _tagChips.Children.Add(new Border
                {
                    Child = row,
                    Background = Chrome.BarBgLight,
                    BorderBrush = Chrome.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(9, 2, 6, 2),
                    Margin = new Thickness(0, 0, 5, 5),
                    Tag = "tag:" + tag // sonde
                });
            }
            if (item.Tags.Count == 0)
                _tagChips.Children.Add(new TextBlock { Text = "Aucun tag", Foreground = Chrome.FaintText, FontSize = 11, Margin = new Thickness(0, 0, 0, 2) });
        }

        private void AddTagFromInput()
        {
            var item = InspectedItem;
            if (item == null || item.Kind != ItemKind.Sheet) return;
            var tag = SheetTags.Normalize(_tagInput.Text);
            _tagInput.Text = "";
            if (tag.Length == 0 || SheetTags.Has(item, tag)) return;
            EditSheetTags(item, delegate { SheetTags.Add(item, tag); });
        }

        /// <summary>Un changement de tags, annulable comme un champ de la
        /// fiche ; la bibliothèque et la Pile suivent.</summary>
        private void EditSheetTags(BinderItem sheet, Action change)
        {
            var before = SheetSnapshot.Capture(_project, sheet);
            change();
            _history.Push(new SheetEditAction(_project, sheet, before, SheetSnapshot.Capture(_project, sheet), "tags-set"));
            MarkDirty();
            RefreshTagChips();
            if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
        }

        /// <summary>Sonde (1.1.0) : poser un tag par le champ du Général.</summary>
        /// <summary>Les tags du projet dans la liste native du champ (la flèche) —
        /// sans toucher à la frappe en cours ni à la sélection.</summary>
        private void RefreshTagChoices()
        {
            if (_tagInput == null) return;
            var typed = _tagInput.Text;
            var tags = _project == null ? new List<string>() : SheetTags.All(_project);
            var same = _tagInput.ItemCount == tags.Count;
            if (same) for (var i = 0; i < tags.Count; i++) if (!Equals(_tagInput.Items[i], tags[i])) { same = false; break; }
            if (same) return;
            _tagInput.Items.Clear();
            foreach (var tag in tags) _tagInput.Items.Add(tag);
            _tagInput.SelectedIndex = -1;
            if ((_tagInput.Text ?? "") != (typed ?? "")) _tagInput.Text = typed;
        }

        internal void AddTagForProbe(string tag) { _tagInput.Text = tag; AddTagFromInput(); }
        internal ComboBox TagInputForProbe { get { return _tagInput; } }
        internal List<string> TagChipsForProbe()
        {
            var list = new List<string>();
            foreach (var child in _tagChips.Children) { var border = child as Border; if (border != null && border.Tag is string) list.Add((string)border.Tag); }
            return list;
        }
        internal bool TagsSectionVisibleForProbe { get { return _tagsSection.IsVisible; } }

        /// <summary>Un bouton des raccourcis « Commencer » du Général de
        /// l'Accueil (b43) — pleine largeur, empilés.</summary>
        private Button HomeStartButton(string label, Buttons.Look look, Action onClick)
        {
            var button = Buttons.Text(label, null, Buttons.Bar, look);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Margin = new Thickness(0, 0, 0, 6);
            button.Click += delegate { onClick(); };
            return button;
        }

        /// <summary>La barre d'objectif du livre : orange = chapitres présents,
        /// vert = présents ET terminés, sur le nombre visé.</summary>
        private void UpdateBookProgress()
        {
            if (_current == null || _current.Kind != ItemKind.Book)
            {
                _progressSection.IsVisible = false;
                return;
            }
            _progressSection.IsVisible = true;
            _bookBar.Show(BookProgress.Of(_current), "Objectif : aucun — définir dans les Options du livre…");
            // Le rythme (b48) : échéance et taille, réglés dans les Options du livre.
            var pace = BookPace.Of(_current, WordsOfItem, CharsOfItem, DateTime.Today);
            var text = pace.Describe(CultureInfo.CurrentCulture);
            _paceLabel.Text = text;
            _paceLabel.IsVisible = text.Length > 0 ? true : false;
        }

        /// <summary>Les mots d'un écrit, depuis le cache (chauffé à l'ouverture).</summary>
        private int WordsOfItem(BinderItem item)
        {
            int words;
            if (_wordCache.TryGetValue(item.Id, out words)) return words;
            words = TextStats.Compute(item.Document.ToPlainText()).Words;
            _wordCache[item.Id] = words;
            return words;
        }

        /// <summary>Les caractères (espaces comprises) d'un écrit — à la demande.</summary>
        private int CharsOfItem(BinderItem item)
        {
            return TextStats.Compute(item.Document.ToPlainText()).Sec;
        }

        /// <summary>La pastille du bouton reflète la couleur de carte de
        /// l'élément courant (batch 43 — l'ancienne rangée de pastilles).</summary>
        private void RebuildColorSwatches()
        {
            var value = InspectedItem == null ? null : InspectedItem.CardColor;
            _colorDot.Background = value == null
                ? Brushes.Transparent
                : new SolidColorBrush(Ink.Parse(value).ToColor());
            ToolTip.SetTip(_colorButton, value == null ? "Aucune couleur" : ColorPalette.Describe(value));
        }

        /// <summary>Le menu du bouton couleur : le nuancier, les couleurs
        /// personnalisées du projet, « Nouvelle couleur… ».</summary>
        private void OpenColorMenu()
        {
            if (InspectedItem == null) return;
            var menu = new ContextMenu();
            // Le nuancier partagé (22/11) : les noms de la palette, ses couleurs personnalisées.
            ColorMenus.Fill(menu, this, _project, InspectedItem.CardColor, SetCardColor);
            menu.PlacementTarget = _colorButton;
            menu.Placement = PlacementMode.Bottom;
            Ui.ShowMenu(menu, _colorButton); // une cible, sinon Avalonia lève (28/09)
        }

        private MenuItem ColorMenuItem(string value)
        {
            var active = InspectedItem != null && InspectedItem.CardColor == value;
            var item = new MenuItem
            {
                Header = value == null ? "Aucune couleur" : value,
                FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal,
                Icon = new Border
                {
                    Width = 14,
                    Height = 14,
                    CornerRadius = new CornerRadius(7),
                    Background = value == null
                        ? Brushes.Transparent
                        : new SolidColorBrush(Ink.Parse(value).ToColor()),
                    BorderBrush = active ? (IBrush)Chrome.Ink : Chrome.Border,
                    BorderThickness = new Thickness(active ? 2 : 1)
                }
            };
            item.Click += delegate { SetCardColor(value); };
            return item;
        }

        private void SetCardColor(string value)
        {
            if (InspectedItem == null) return;
            InspectedItem.CardColor = value;
            MarkDirty();
            RebuildColorSwatches();
            RefreshOpenCorkboards();
        }

        /// <summary>Les cartes reflètent état/couleur sans attendre une
        /// navigation : rafraîchit le corkboard ou la vue livre affichés.</summary>
        private void RefreshOpenCorkboards()
        {
            if (_corkboard.IsVisible) _corkboard.Refresh();
            if (_bookView.IsVisible) _bookView.RefreshCards();
        }

        /// <summary>Chevron + body of the « Statistiques » accordion.</summary>
        private void ApplyStatsExpansion()
        {
            var open = AppSettings.StatsExpanded;
            _statsChevron.Data = Geometry.Parse(open ? "M0,0 L4,4 8,0" : "M0,0 L4,4 0,8");
            _inspStats.IsVisible = open ? true : false;
        }

        /// <summary>Le Général d'une carte mentale (26/10 soir) : l'inspecteur du
        /// module — réglages de la boîte, du texte, du lien ou du groupe choisi
        /// sur la toile — à la place du synopsis et des notes.</summary>
        private void RefreshModuleSection(BinderItem item)
        {
            if (_moduleSection == null) return;
            var inspector = item != null && item.Kind == ItemKind.MindMap && _mindMapEditor != null
                && _mindMapItem != null && ReferenceEquals(_mindMapItem, item) ? _mindMapEditor.Inspector : null;
            if (!ReferenceEquals(_moduleSection.Content, inspector)) _moduleSection.Content = inspector;
            _moduleSection.IsVisible = inspector != null;
        }

        /// <summary>Les outils de la Carte du Gros Graph dans le Général (31/10,
        /// Rémi) : posés quand la page du graphe est devant avec sa Carte,
        /// retirés sinon (la matrice des Présences garde ses filtres en tête).</summary>
        private void RefreshGraphSection()
        {
            if (_graphSection == null || _graphView == null) return;
            var shown = _graphView.IsVisible && _graphView.MapShown && _current == _graphItem && _inspected == null; // un nœud cliqué : sa fiche seule (31/10)
            var tools = shown ? _graphView.ToolsPanel : null;
            if (!ReferenceEquals(_graphSection.Content, tools)) _graphSection.Content = tools;
            _graphSection.IsVisible = shown;
        }

        private void SetInspectorFieldVisibility(bool synopsis, bool notes)
        {
            _synopsisLabel.IsVisible = synopsis ? true : false;
            _synopsisBox.IsVisible = _synopsisLabel.IsVisible;
            _notesLabel.IsVisible = notes ? true : false;
            _notesBox.IsVisible = _notesLabel.IsVisible;
        }

        /// <summary>Outgoing [[links]] of the current item and every item that
        /// references it, both clickable.</summary>
        private void UpdateLinksPanel()
        {
            _linksPanel.Children.Clear();
            // Un plan ne montre pas de liens (batch 43) : ses [[liens]] de
            // briques rendaient la liste confuse. L'Accueil non plus (son
            // Général = les raccourcis, rien d'autre).
            var hidden = _current != null && (_current.Kind == ItemKind.Plan || _current.Kind == ItemKind.Timeline || _current.Kind == ItemKind.Map || _current.IsHomeRoot);
            _linksLabel.IsVisible = hidden ? false : true;
            _linksPanel.IsVisible = _linksLabel.IsVisible;
            if (hidden) return;
            if (_current == null || _current.IsCategory)
            {
                _linksPanel.Children.Add(new TextBlock
                {
                    Text = "—",
                    Foreground = Chrome.SoftText,
                    FontSize = 12
                });
                return;
            }

            // Outgoing: the [[targets]] of this item's own text (« [[Cible|texte]] » compris, 18/09).
            foreach (var title in Links.Targets(_current.SearchText()))
            {
                if (TimeLinks.IsTimeLink(title)) // un lien de date : « E5.902 — Frise »
                {
                    string frise, notation;
                    if (TimeLinks.Split(title, out frise, out notation))
                        _linksPanel.Children.Add(LinkRow("arrow-right-bold", notation + " — " + frise, title, Timelines.FindByTitle(_project, frise) != null, true));
                    continue;
                }
                _linksPanel.Children.Add(LinkRow("arrow-right-bold", title, title, _project.FindByTitle(title) != null));
            }

            // Incoming: items whose text links to this title.
            foreach (var item in _project.AllItems())
            {
                if (item == _current || item.IsCategory) continue;
                if (item.Kind != ItemKind.Text && item.Kind != ItemKind.Sheet) continue;
                if (!Links.LinksTo(item.SearchText(), _current.Title)) continue;
                _linksPanel.Children.Add(LinkRow("arrow-up-left-bold", item.Title, item.Title, true));
            }

            if (_linksPanel.Children.Count == 0)
                _linksPanel.Children.Add(new TextBlock
                {
                    Text = "Aucun lien",
                    Foreground = Chrome.SoftText,
                    FontSize = 12
                });
        }

        /// <summary>Une ligne du panneau des liens : la flèche livrée (b36 —
        /// sortant → / entrant ↖) puis le titre.</summary>
        private Control LinkRow(string icon, string label, string targetTitle, bool resolved, bool time = false)
        {
            var brush = resolved ? (time ? (IBrush)Chrome.Time : Chrome.Accent) : Chrome.SoftText;
            var row = new DockPanel
            {
                Margin = new Thickness(0, 1, 0, 1),
                [ToolTip.TipProperty] = resolved ? "Ouvrir" : "Cible inexistante (" + Ui.CommandKey + "+clic dans le texte pour la créer)",
                Background = Brushes.Transparent
            };
            var arrow = Icons.Make(icon, 10, brush) as Control;
            if (arrow != null)
            {
                arrow.VerticalAlignment = VerticalAlignment.Center;
                arrow.Margin = new Thickness(0, 0, 5, 0);
                DockPanel.SetDock(arrow, Dock.Left);
                row.Children.Add(arrow);
            }
            row.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                Foreground = brush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (resolved)
            {
                row.Cursor = new Cursor(StandardCursorType.Hand);
                row.PointerPressed += delegate(object sender, PointerPressedEventArgs e) { NavigateToTitle(targetTitle); };
            }
            return row;
        }

        /// <summary>« Personnages présents » (b47) : sur un écrit seulement.</summary>
        private void UpdatePresenceSection()
        {
            var isText = _current != null && _current.Kind == ItemKind.Text && !_current.OffStory;
            _presenceSection.IsVisible = isText ? true : false;
            _presencePanel.Children.Clear();
            if (!isText) return;
            var project = _project;
            var rows = Presence.In(_current, project, delegate(BinderItem sheet)
            {
                var category = project.TopSheetCategoryOf(sheet);
                return category != null && Achievements.IsCharacterCategory(category.Name);
            });
            if (rows.Count == 0)
            {
                _presencePanel.Children.Add(new TextBlock { Text = "—", Foreground = Chrome.SoftText, FontSize = 12 });
                return;
            }
            var shown = 0;
            foreach (var row in rows)
            {
                if (shown++ >= 12)
                {
                    _presencePanel.Children.Add(new TextBlock
                    {
                        Text = "… et " + (rows.Count - 12) + " autres",
                        Foreground = Chrome.SoftText,
                        FontSize = 11,
                        Margin = new Thickness(0, 2, 0, 0)
                    });
                    break;
                }
                var sheet = row.Text;
                var line = new DockPanel { Margin = new Thickness(0, 1, 0, 1), Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent, [ToolTip.TipProperty] = "Ouvrir la fiche" };
                var count = new TextBlock
                {
                    Text = row.Count.ToString(CultureInfo.InvariantCulture),
                    Foreground = Chrome.SoftText,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                };
                DockPanel.SetDock(count, Dock.Right);
                line.Children.Add(count);
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = sheet.Title, FontSize = 12, Foreground = Chrome.Accent, TextTrimming = TextTrimming.CharacterEllipsis });
                var step = Presence.StepIn(sheet, _current.Id);
                if (step != null)
                    text.Children.Add(new TextBlock
                    {
                        Text = step.Note.Trim(),
                        FontSize = 11,
                        FontStyle = FontStyle.Italic,
                        Foreground = Chrome.SoftText,
                        TextWrapping = TextWrapping.Wrap
                    });
                line.Children.Add(text);
                line.PointerPressed += delegate(object sender, PointerPressedEventArgs e) { _binder.SelectItem(sheet.Id); };
                _presencePanel.Children.Add(line);
            }
        }

        // ============================================================= épinglé sur le côté (b47)

        /// <summary>Épingle un écrit ou une fiche : le projet le retient, le
        /// panneau le rend, la colonne l'affiche.</summary>
        private void PinToSide(BinderItem item)
        {
            if (item == null || (item.Kind != ItemKind.Text && item.Kind != ItemKind.Sheet)) return;
            _sidePin = item;
            _project.SidePinId = item.Id;
            _pinnedPanel.Show(item);
            // Rail verrouillé et colonne repliée (hotfix 1.0.3-a) : l'épingle
            // se pose, l'onglet s'allume, la colonne ne s'ouvre pas toute seule.
            if (!(AppSettings.RailLocked && AppSettings.RightPanel == RightPanel.None)) SetRightPanel(RightPanel.Pinned);
            UpdateRail();
        }

        internal void PinToSideForProbe(BinderItem item) { PinToSide(item); }
        internal void UnpinSideForProbe() { UnpinSide(); }

        private void UnpinSide()
        {
            if (_sidePin == null) return;
            _sidePin = null;
            _project.SidePinId = null;
            _pinnedPanel.Clear();
            if (AppSettings.RightPanel == RightPanel.Pinned) SetRightPanel(RightPanel.Inspector);
            else ApplyPanelVisibility();
        }

        /// <summary>À l'ouverture : l'id du projet redevient un item — s'il
        /// existe encore et ne dort pas à la corbeille.</summary>
        private void ResolveSidePin()
        {
            _sidePin = null;
            var item = string.IsNullOrEmpty(_project.SidePinId) ? null : _project.FindById(_project.SidePinId);
            if (item != null && (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet)
                && item.RootCategory().CategoryKey != Project.KeyTrash)
                _sidePin = item;
            else _project.SidePinId = null;
            _pinnedPanel.Show(_sidePin);
            if (_sidePin == null && AppSettings.RightPanel == RightPanel.Pinned) AppSettings.RightPanel = RightPanel.Inspector;
        }

        /// <summary>Après un changement de la Pile : l'épinglé jeté ou
        /// supprimé lâche l'épingle, sinon le miroir se rafraîchit (titre…).</summary>
        private void ValidateSidePin()
        {
            if (_sidePin == null) return;
            var alive = _project.FindById(_sidePin.Id) == _sidePin
                && _sidePin.RootCategory().CategoryKey != Project.KeyTrash;
            if (!alive) { UnpinSide(); return; }
            RefreshSidePin();
        }

        private void RefreshSidePin()
        {
            if (_sidePin == null || _pinnedHost.IsVisible == false) return;
            _pinnedPanel.Refresh();
        }

        /// <summary>L'infobulle de l'onglet Épinglé dit ce qui est épinglé.</summary>
        private void UpdatePinTip()
        {
            Border tab;
            if (!_railTabs.TryGetValue(RightPanel.Pinned, out tab)) return;
            var tip = ToolTip.GetTip(tab) as ToolTip;
            if (tip == null) return;
            tip.Content = _sidePin == null
                ? "Épinglé au rail — rien pour l'instant : clic droit sur un écrit ou une fiche › « Épingler au rail »"
                : "Épinglé au rail — " + _sidePin.Title;
        }

        private void UpdateStats()
        {
            if (_current != null && _current.Kind == ItemKind.Text && _editor.HasItem)
            {
                // Incrémental (22/09) : la composition recompte le seul
                // paragraphe modifié — 200 ms de moins par pause sur 280 pages.
                var stats = _editor.CompositionStats() ?? TextStats.Compute(_editor.PlainText());
                // Journal perso : le delta net du document ouvert est crédité au
                // jour courant (cache chauffé au chargement et aux imports, donc
                // un premier passage sans référence ne crédite jamais un stock).
                int before;
                if (_wordCache.TryGetValue(_current.Id, out before) && stats.Words != before)
                    AddJournalWords(stats.Words - before);
                _wordCache[_current.Id] = stats.Words;
                _statusRight.Text = stats.ShortLabel();
                _inspStats.Text = stats.LongLabel();
                if (_goalSection.IsVisible && InspectedItem == _current) RefreshGoalBars(); // l'objectif se remplit à mesure (1.1.0)
            }
            else if (_current != null && _current.Kind == ItemKind.Sheet && _sheetView.HasItem)
            {
                // Batch 43 : plus de statistiques dans le Général d'une fiche —
                // la barre d'état garde son décompte discret.
                var stats = TextStats.Compute(_sheetView.BodyPlainText());
                _statusRight.Text = stats.ShortLabel();
                _inspStats.Text = "";
            }
            else if (_current != null && _current.Kind == ItemKind.MindMap)
            {
                // Pas de commit de la carte pour des statistiques (1/11, Rémi :
                // le commit validait la boîte en cours d'édition et sortait le
                // caret, 400 ms après chaque geste) : les derniers octets commis suffisent.
                var summary = MindMaps.Inspect(_current.MapBytes);
                _statusRight.Text = summary.Label;
                _inspStats.Text = summary.Label;
            }
            else if (_current != null && _current.Kind == ItemKind.Map && _mapView.IsVisible)
            {
                _statusRight.Text = _mapView.StatusLabel;
                _inspStats.Text = _mapView.StatusLabel;
            }
            else if (_current != null && _current.Kind == ItemKind.Timeline && _timelineView.IsVisible)
            {
                _statusRight.Text = _timelineView.StatusLabel;
                _inspStats.Text = ""; // le panneau de la frise dit tout
            }
            else if (_current != null && _current.Kind == ItemKind.Book)
            {
                _statusRight.Text = "";
                _inspStats.Text = BookStatsLabel(_current);
                UpdateBookProgress();
            }
            else
            {
                _statusRight.Text = "";
                _inspStats.Text = "";
            }
            _statsSection.IsVisible = (_inspStats.Text ?? "").Length > 0
                ? true : false;

            var goal = "";
            if (_sessionGoal > 0)
            {
                var written = Math.Max(0, ProjectWords() - _sessionBaseWords);
                var culture = CultureInfo.CurrentCulture;
                goal = "objectif : " + written.ToString("N0", culture)
                     + " / " + _sessionGoal.ToString("N0", culture) + " mots"
                     + (written >= _sessionGoal ? " — atteint !" : "");
            }
            _statusGoal.Text = goal;
            UpdateBookPagination();
            RefreshFontAlert();
        }

        private int _docPages; // les pages de l'écrit ouvert (PageInfoChanged)

        /// <summary>La pagination totale du livre (07/10) quand l'écrit ouvert
        /// en fait partie : « Livre : 120 pages » (comptes en cache, celui de
        /// l'écrit ouvert posé par la composition à l'écran).</summary>
        private void UpdateBookPagination()
        {
            if (_current == null || _current.Kind != ItemKind.Text || _project == null) { _statusBook.Text = ""; return; }
            var book = _current.EnclosingBook();
            if (book == null || _current.IsOutOfBook) { _statusBook.Text = ""; return; }
            if (_docPages > 0 && EditorCountIsBookCount(_current)) _pageCountCache[_current.Id] = _docPages;
            var total = BookPageTotal(book);
            _statusBook.Text = total > 0 ? "Livre : " + total.ToString("N0", CultureInfo.CurrentCulture) + (total > 1 ? " pages" : " page") : "";
        }

        /// <summary>Les polices manquantes (07/10) : l'inventaire du projet
        /// contre le catalogue installé ; la pastille est rouge tant qu'une
        /// police manquante n'a pas de remplacement, calme quand toutes en
        /// ont (le dialogue reste accessible pour y revenir).</summary>
        public void RefreshFontAlert()
        {
            if (_project == null || _fontAlert == null) { if (_fontAlert != null) _fontAlert.IsVisible = false; return; }
            List<string> missing;
            // Une police incorporée au projet ne manque pas, même absente du poste (04/12).
            try
            {
                var present = FontCatalog.Names();
                if (_project.EmbedFonts) foreach (var face in _project.FontFaces) present.Add(face.Family);
                missing = FontAudit.Missing(_project, present);
            }
            catch (Exception) { missing = new List<string>(); }
            _missingFonts = missing;
            if (missing.Count == 0) { _fontAlert.IsVisible = false; return; }
            var unresolved = 0;
            foreach (var family in missing)
                if (string.Equals(AppSettings.SubstituteFont(family), family, StringComparison.OrdinalIgnoreCase)) unresolved++;
            // ORANGE, et ce qui est FAIT (26/11, Rémi) : une police qui manque est remplacée d'office — la pastille
            // rouge « 1 police manquante », en permanence dans la barre, avait l'air d'une alarme.
            string firstUnresolved = null;
            foreach (var family in missing)
                if (firstUnresolved == null && string.Equals(AppSettings.SubstituteFont(family), family, StringComparison.OrdinalIgnoreCase)) firstUnresolved = family;
            _fontAlertDot.Background = unresolved > 0 ? (IBrush)Chrome.Warn : Chrome.Ok;
            _fontAlertText.Text = unresolved > 0
                ? (unresolved > 1 ? unresolved + " polices remplacées" : firstUnresolved + " remplacée")
                : "Tout va bien"; // toutes remplacées par un choix de l'auteur (09/10) — le dialogue dit lesquelles
            // Plus d'infobulle sur les infos de la barre (10/10, Rémi) : le clic ouvre le dialogue, qui dit tout.
            _fontAlert.IsVisible = true;
        }

        /// <summary>Les polices manquantes de la sonde (07/10).</summary>
        public IList<string> MissingFontsForProbe { get { return _missingFonts; } }
        public string FontAlertTextForProbe { get { return _fontAlertText.Text; } }
        public Border FontAlertForProbe { get { return _fontAlert; } } // plus d'infobulle pour la repérer (10/10)

        /// <summary>Le dialogue des remplacements, puis tout se recompose
        /// avec les polices remplaçantes (faces oubliées, comptes de pages
        /// à refaire).</summary>
        private async void ShowFontSubstitutions()
        {
            if (_missingFonts.Count == 0) return;
            var applied = await FontSubstitutionDialog.Show(this, new List<string>(_missingFonts), _project);
            if (!applied) return;
            ApplyFontSubstitutions();
        }

        /// <summary>La bascule « Incorporer les polices du projet » (Préférences › Projet, 04/12) : posée,
        /// les polices employées sont lues sur ce poste et rangées dans le projet ; coupée, elles en
        /// sortent. Le projet est marqué modifié, tout se recompose avec les faces qui servent désormais.</summary>
        public ProjectFontStore.SyncReport SetEmbedFonts(bool on)
        {
            if (_project == null) return new ProjectFontStore.SyncReport();
            ProjectFontStore.SyncReport report = null;
            _busy.Run(delegate
            {
                _project.EmbedFonts = on;
                report = ProjectFontStore.Sync(_project);
            });
            MarkDirty();
            ApplyFontSubstitutions();
            RefreshFontAlert();
            return report ?? new ProjectFontStore.SyncReport();
        }

        /// <summary>Après un changement des remplacements (dialogue ou sonde).</summary>
        public void ApplyFontSubstitutions()
        {
            AvaloniaFontEngine.InvalidateFaces();
            _pageCountCache.Clear();
            _editor.RecomposeAll();
            _binder.Rebuild();
            UpdateStats();
        }

        /// <summary>Statistiques d'un livre pour l'inspecteur : nombre de
        /// textes du récit, répartition par état, mots/signes (liminaires et
        /// TdM COMPRIS — tout ce qui s'imprime compte, batch 28) et le total
        /// de pages du livre (recto d'ouverture par document inclus).</summary>
        private string BookStatsLabel(BinderItem book)
        {
            var all = new List<BinderItem>();
            CollectBookTexts(book, all);
            var texts = new List<BinderItem>();
            foreach (var text in all)
                if (text.IsStory) texts.Add(text);
            var words = 0;
            var signs = 0;
            foreach (var text in all) // extras et TdM compris
            {
                var stats = TextStats.Compute(text.Document.ToPlainText());
                words += stats.Words;
                signs += stats.Sec;
            }
            var culture = CultureInfo.CurrentCulture;
            var label = "Textes : " + texts.Count.ToString("N0", culture);
            foreach (var key in TextStatus.Keys)
            {
                var count = 0;
                foreach (var text in texts) if (text.Status == key) count++;
                if (count > 0)
                    label += "\n" + TextStatus.Label(key) + " : "
                        + count.ToString("N0", culture);
            }
            label += "\nMots : " + words.ToString("N0", culture)
                  + "\nSignes : " + signs.ToString("N0", culture)
                  + "\nPages : " + BookPageTotal(book).ToString("N0", culture);
            return label;
        }

        /// <summary>« À propos de Marabook », depuis le menu de l'application sur Mac (26/12).</summary>
        internal void ShowAboutFromSystemMenu() { ShowAbout(); }
        internal void MarkDirtyForProbe() { MarkDirty(); }

        private void ShowAbout()
        {
            UnlockAchievement(Achievements.About); // « Enfin quelqu'un qui en a quelque chose à faire ! »
            AboutDialog.Show(this);
        }

        /// <summary>« Ouvrir le dossier d'installation » (Aide, 01/10) : le
        /// répertoire de l'exécutable dans l'explorateur du système.</summary>
        private void OpenInstallFolder()
        {
            try { AppPlatform.OpenWithShell(AppContext.BaseDirectory); }
            catch (Exception ex)
            {
                MessageDialog.Show(this, "Le dossier d'installation n'a pas pu être ouvert :\n" + ex.Message,
                    "Dossier d'installation", MessageButtons.OK, MessageIcon.Warning);
            }
        }
    }

    /// <summary>Minimal ICommand wrapper for code-built key bindings.</summary>
    public class DelegateCommand : ICommand
    {
        private readonly Action _execute;

        public DelegateCommand(Action execute)
        {
            _execute = execute;
        }

        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) { return true; }
        public void Execute(object parameter) { _execute(); }
    }
}
