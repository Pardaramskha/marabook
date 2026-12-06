using System;
using System.Collections.Generic;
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
using Marabook.History;
using Marabook.Model;
using Profiles = Marabook.Settings.Profiles;

namespace Marabook.App
{
    /// <summary>The corkboard: one index card per child of the selected folder
    /// (or category). Card text is read-only: notes first, else the start of
    /// the text for written documents, empty for sheets; sheets show their main
    /// image, media a thumbnail. Cards reorder by drag &amp; drop (undoable),
    /// double-click opens the item.</summary>
    public class CorkboardView : Border
    {
        private readonly WrapPanel _cards;
        private StackPanel _planActions; // racine Plans : « + Nouveau plan » (b35)
        private StackPanel _mindMapActions; // racine Cartes mentales (22/09)
        private WrapPanel _bookActions;    // livre : Nouvel écrit / Nouvelle partie / Nouvelle liminaire / page de fin / annexe (14/09, b49) — replié si étroit
        private readonly List<Control> _extraPageActions = new List<Control>(); // les trois boutons de pages extra, masquables par le profil (1.1.0)
        private readonly List<Control> _extraFilter = new List<Control>();      // le filtre « Extras : » du tableau, idem
        private bool _extraPagesShown = true;
        private Buttons.MenuEntry[] _bookNewEntries;
        internal bool ExtraPageButtonsShownForProbe { get { return _extraPagesShown; } }
        internal List<string> BookNewLabelsForProbe { get { return Buttons.NewMenuLabelsForProbe(_bookNewEntries); } }
        /// <summary>Tutoriel (29/10) : la rangée des boutons d'un livre (liminaires, pages de fin, annexes…).</summary>
        internal Control BookActionsForTutorial { get { return _bookActions; } }
        private StackPanel _folderActions; // dossier d'Écrits : Nouvel écrit / Nouveau sous-dossier (14/09)
        private StackPanel _writingsActions; // racine Écrits : Nouvel écrit / dossier / livre (12/09)
        private StackPanel _researchActions; // racine Recherche : Importer des fichiers (12/09)
        private StackPanel _trashActions;    // racine Corbeille : Vider la corbeille (30/09)
        private BinderItem _folder;
        // La page livre (22/09) a deux corkboards : « Textes » (les écrits et
        // leurs boutons) et « Gabarits & Format » (les gabarits seuls).
        public bool BookTexts = true;
        public bool BookTemplates = true;
        private HistoryManager _history;
        private Project _project; // image store lookups

        private BinderItem _dragCandidate;
        private Point _dragStart;

        // Cartes sélectionnables (multi avec Ctrl) — le double-clic ouvre.
        private readonly HashSet<string> _selected = new HashSet<string>();

        // LES FILTRES (batch 28) : tri signes/pages asc-desc, statut,
        // annotations, extras — affichage seulement, le modèle ne bouge pas.
        private ToggleButton _filterToggle;
        private Border _filterBar;
        private ComboBox _filterSort, _filterStatus, _filterAnnotations, _filterExtras;
        private bool _filterSyncing;

        /// <summary>Compte de pages d'un texte (tri « Pages ») — câblé par la
        /// coquille (cache de composition de MainWindow) ; null = tri neutre.</summary>
        public Func<BinderItem, int> PageCounter;
        // L'enchaînement des pages (18/10) : le folio impair de la dernière
        // page d'un chapitre, 0 = rien — la pastille à côté du titre.
        public Func<BinderItem, int> ChapterOddEnd;
        // La LIMITE d'un écrit dépassée (1.1.0) : la coquille mesure ; la
        // carte se cercle de rouge et le dit en pied.
        public Func<BinderItem, bool> LimitExceeded;

        private readonly WrapPanel _templateCards; // section gabarits (livres)
        private readonly Border _templateSeparator;
        private readonly StackPanel _documentActions; // « Nouveau document ▾ »

        public event Action<BinderItem> Navigate;
        public event Action<BinderItem> NewTabRequested; // clic molette sur une carte : dans un nouvel onglet (1/11)
        public event Action Changed; // synopsis edited or cards reordered
        // Des fichiers de l'Explorateur / du Finder déposés sur le tableau
        // (29/09) : (conteneur visé, chemins). La coquille importe — documents
        // dans Écrits, médias dans Recherche. Non branché = dépôt refusé.
        public event Action<BinderItem, string[]> FilesDropped;
        // Un clic simple sur une tuile (29/09) : la carte choisie — le Général
        // du rail montre son état, sa couleur, son synopsis sans l'ouvrir ;
        // null = plus de sélection (Échap, clic dans le vide).
        public event Action<BinderItem> CardSelected;
        // La sélection multiple (1.0.3) : la liste à chaque changement (vide
        // = plus rien) ; le menu du lot vient de la coquille ; Suppr sur
        // plusieurs cartes.
        public event Action<List<BinderItem>> SelectionChanged;
        public Func<List<BinderItem>, ContextMenu> BatchMenuProvider;
        public event Action<List<BinderItem>> DeleteManyRequested;
        public event Action<BinderItem> ExportRequested;      // menu ⋮
        public event Action<BinderItem> DeleteRequested;      // menu ⋮ (corbeille)
        // Le menu de la Pile pour le même item (14/09) : les tuiles offrent
        // épingler à l'accueil / au rail, renommer, icône, image, supprimer
        // (avec confirmation) — le corkboard n'ajoute que ce qui est à lui.
        public Func<BinderItem, ContextMenu> MenuProvider;
        public event Action<BinderItem> RenameRequested;      // menu ⋮ (b43)
        public event Action<BinderItem, bool> CardImageRequested; // image de tuile (12/09) : (élément, retirer)
        public event Action<List<BinderItem>> ApplyTemplateRequested; // gabarit sur la sélection
        public event Action<List<BinderItem>> ChapteringRequested;    // « Chapitrage & Pagination… » (02/12)
        public event Action<BinderItem> NewTemplateRequested;    // livre
        public event Action<BinderItem> ImportTemplateRequested; // livre
        public event Action<BinderItem> ExportTemplateRequested; // gabarit
        public event Action<BinderItem> CopyTemplateRequested;   // gabarit
        public event Action<BinderItem> DuplicateTemplateRequested; // gabarit : Dupliquer (30/09)
        // Livres : « Nouveau document » et sa flèche — le second argument est
        // la sorte de page extra (ExtraPages.Kind*), null = document simple.
        public event Action<BinderItem, string> NewDocumentRequested;

        /// <summary>The selected cards, in reading order.</summary>
        public List<BinderItem> SelectedItems()
        {
            var result = new List<BinderItem>();
            if (_folder == null) return result;
            CollectSelected(_folder, result); // parties comprises
            return result;
        }

        /// <summary>La sélection a changé : visuels, puis la carte choisie
        /// (CardSelected) et la liste entière (SelectionChanged).</summary>
        private void AnnounceSelection(BinderItem single)
        {
            _selectedPartId = null; // une carte choisie, ou plus rien : la partie montrée au rail est lâchée (25/11)
            PaintPartBoxes();
            RefreshSelectionVisuals();
            var chosen = CardSelected;
            if (chosen != null) chosen(single);
            var changed = SelectionChanged;
            if (changed != null) changed(SelectedItems());
        }

        // ------------------------------------------------ la partie montrée au rail (25/11)

        /// <summary>UNE PARTIE DE LIVRE CLIQUÉE (25/11, Rémi) : un clic sur son nom ou sur le fond de sa
        /// boîte la montre dans le Général du rail (nom, couleur, options), comme une carte — sans
        /// l'ouvrir. Elle est remplacée dès que l'on clique ailleurs ou sur un écrit.</summary>
        private string _selectedPartId;
        private readonly Dictionary<string, Border> _partBoxes = new Dictionary<string, Border>();

        private void SelectPart(BinderItem folder)
        {
            if (folder == null) return;
            _selected.Clear();
            RefreshSelectionVisuals();
            _selectedPartId = folder.Id;
            PaintPartBoxes();
            var chosen = CardSelected;
            if (chosen != null) chosen(folder);
            var changed = SelectionChanged;
            if (changed != null) changed(SelectedItems());
        }

        private void PaintPartBoxes()
        {
            foreach (var pair in _partBoxes) pair.Value.BorderThickness = new Thickness(pair.Key == _selectedPartId ? 2.6 : 1.4);
        }

        /// <summary>La partie que le rail montre, ou null.</summary>
        internal string SelectedPartIdForProbe { get { return _selectedPartId; } }
        internal Border PartBoxForProbe(string id) { Border box; return _partBoxes.TryGetValue(id, out box) ? box : null; }
        internal void SelectPartForProbe(BinderItem folder) { SelectPart(folder); }

        /// <summary>Plus aucune carte choisie (la coquille, après un lot).</summary>
        public void ClearSelection()
        {
            if (_selected.Count == 0) return;
            _selected.Clear();
            AnnounceSelection(null);
        }

        /// <summary>La sonde : choisir ces cartes comme Ctrl+clic l'aurait fait.</summary>
        internal void SelectForProbe(IEnumerable<string> ids)
        {
            _selected.Clear();
            BinderItem last = null;
            foreach (var id in ids) { _selected.Add(id); last = FindChild(id); }
            AnnounceSelection(last);
        }

        private void CollectSelected(BinderItem parent, List<BinderItem> result)
        {
            foreach (var child in parent.Children)
            {
                if (_selected.Contains(child.Id)) result.Add(child);
                CollectSelected(child, result);
            }
        }

        private ViewBanner _banner;
        internal ViewBanner BannerForProbe { get { return _banner; } }

        /// <summary>Le bandeau quitte le tableau (01/12/2026, Rémi) : la page Livre le pose AU-DESSUS de ses
        /// onglets, où il reste quel que soit l’onglet. Le tableau continue de le tenir à jour (titre, actions).</summary>
        internal ViewBanner TakeBanner()
        {
            var frame = _banner.Parent as Panel;
            if (frame != null) frame.Children.Remove(_banner);
            return _banner;
        }

        /// <summary>« Nouveau gabarit… » et « Importer… » vivent ailleurs (le bandeau de la page Livre) : la
        /// rangée de boutons ne se pose plus à la suite des cartes de gabarit.</summary>
        public bool TemplateActionsElsewhere;

        public CorkboardView()
        {
            Focusable = true; // le focus logique quitte la Pile à l'affichage
            Skin.GlowGround(this); // Chrome.WindowBg, ou transparent sur le fond d'un skin (21/11), sa lueur sous « Ascension » (25/11)
            _templateCards = new WrapPanel { Margin = new Thickness(16, 12, 16, 4), IsVisible = false };
            _templateSeparator = new Border
            {
                Height = 1,
                Background = Chrome.Border,
                Margin = new Thickness(24, 6, 24, 2),
                IsVisible = false
            };
            _documentActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, 8, 24, 0),
                IsVisible = false
            };
            BuildDocumentActions();
            // Livre (14/09) : « Nouvel écrit » (principal), « Nouvelle partie »,
            // « Nouvelle liminaire » (le menu des pages extra) — tout en haut.
            _bookActions = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0),
                IsVisible = false
            };
            // UN bouton « Nouveau ▾ » (26/11, Rémi) : cinq boutons « Nouveau… » passaient sur deux lignes. Les trois
            // sections de pages extra (b49 : liminaires, pages de fin, annexes) y ouvrent leur menu, sur ce même bouton.
            Button bookNew = null;
            Func<bool> extras = delegate { return _extraPagesShown; };
            _bookNewEntries = new[]
            {
                new Buttons.MenuEntry("plus-bold", "Écrit", delegate { RequestNewDocument(null); }, "Un écrit à la fin du livre, au gabarit du livre"),
                new Buttons.MenuEntry("folder-bold", "Partie", delegate { RequestNewDocument("folder"); }, "Une partie : un dossier indicatif, traversé par la compilation et les folios"),
                new Buttons.MenuEntry("file-dashed-bold", "Liminaire…", delegate { OpenExtraMenu(bookNew, ExtraPages.SectionFront); }, "Avant le corps du livre", extras),
                new Buttons.MenuEntry("file-dashed-bold", "Page de fin…", delegate { OpenExtraMenu(bookNew, ExtraPages.SectionBack); }, "Après le corps du livre", extras),
                new Buttons.MenuEntry("file-dashed-bold", "Annexe…", delegate { OpenExtraMenu(bookNew, ExtraPages.SectionAnnex); }, "Tout à la fin", extras)
            };
            bookNew = Buttons.NewMenu("Un écrit, une partie, une page liminaire, de fin ou une annexe", Buttons.Bar, _bookNewEntries);
            bookNew.Margin = new Thickness(0, 0, 0, 6);
            _bookActions.Children.Add(bookNew);
            // Dossier d'Écrits (14/09) : « Nouvel écrit » (principal), « Nouveau sous-dossier ».
            _folderActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0),
                IsVisible = false
            };
            var folderText = Buttons.IconText("plus-bold", "Nouvel écrit",
                null, Buttons.Bar, Buttons.Look.Primary);
            folderText.Click += delegate { RequestNewDocument("root-text"); };
            _folderActions.Children.Add(folderText);
            var subFolder = Buttons.IconText("folder-bold", "Nouveau sous-dossier",
                null, Buttons.Bar, Buttons.Look.Outline);
            subFolder.Margin = new Thickness(8, 0, 0, 0);
            subFolder.Click += delegate { RequestNewDocument("root-folder"); };
            _folderActions.Children.Add(subFolder);
            _planActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0),
                IsVisible = false
            };
            var newPlan = Buttons.IconText("plus-bold", "Nouveau plan",
                null, Buttons.Bar, Buttons.Look.Primary); // principal (14/09)
            newPlan.Click += delegate { RequestNewDocument("plan"); };
            _planActions.Children.Add(newPlan);
            // Racine Cartes mentales (22/09) : une carte neuve, un .tea importé.
            _mindMapActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0),
                IsVisible = false
            };
            var newMap = Buttons.IconText("plus-bold", "Nouvelle carte mentale",
                null, Buttons.Bar, Buttons.Look.Primary);
            newMap.Click += delegate { RequestNewDocument("mindmap"); };
            _mindMapActions.Children.Add(newMap);
            var importMap = Buttons.IconText("file-arrow-down-bold", "Importer un .tea…",
                null, Buttons.Bar, Buttons.Look.Outline);
            importMap.Margin = new Thickness(8, 0, 0, 0);
            importMap.Click += delegate { RequestNewDocument("mindmap-import"); };
            _mindMapActions.Children.Add(importMap);
            // Racine Écrits (12/09) : un bouton principal et deux secondaires.
            _writingsActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0),
                IsVisible = false
            };
            var newText = Buttons.IconText("plus-bold", "Nouvel écrit",
                null, Buttons.Bar, Buttons.Look.Primary);
            newText.Click += delegate { RequestNewDocument("root-text"); };
            _writingsActions.Children.Add(newText);
            var newFolder = Buttons.IconText("folder-bold", "Nouveau dossier",
                null, Buttons.Bar, Buttons.Look.Outline);
            newFolder.Margin = new Thickness(8, 0, 0, 0);
            newFolder.Click += delegate { RequestNewDocument("root-folder"); };
            _writingsActions.Children.Add(newFolder);
            var newBook = Buttons.IconText("book-bold", "Nouveau livre",
                null, Buttons.Bar, Buttons.Look.Outline);
            newBook.Margin = new Thickness(8, 0, 0, 0);
            newBook.Click += delegate { RequestNewDocument("root-book"); };
            _writingsActions.Children.Add(newBook);
            // Racine Recherche (12/09) : l'import en bouton principal.
            _researchActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0),
                IsVisible = false
            };
            var import = Buttons.IconText("file-arrow-down-bold", "Importer des fichiers",
                null, Buttons.Bar, Buttons.Look.Primary);
            import.Click += delegate { RequestNewDocument("import"); };
            _researchActions.Children.Add(import);
            _trashActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0),
                IsVisible = false
            };
            var empty = Buttons.IconText("trash-bold", "Vider la corbeille",
                null, Buttons.Bar, Buttons.Look.Primary);
            empty.Click += delegate { RequestNewDocument("empty-trash"); };
            _trashActions.Children.Add(empty);
            _cards = new WrapPanel { Margin = new Thickness(16, 8, 16, 16) };
            var layout = new StackPanel();
            BuildFilterHeader(); // bâtit « Filtres » et « Curation », que le bandeau reçoit
            // LA LIGNE DU HAUT (25/11, Rémi) : les boutons de création à gauche (une seule de ces
            // rangées se montre à la fois) et, collé à droite de la même ligne, « Curation » —
            // l'ancien « Tableau », qui vivait une ligne plus bas, à côté des filtres.
            // LE BANDEAU (26/11, Rémi) : l'icône et le titre de ce qu'on regarde, et TOUTES les actions à droite —
            // « Filtres », « Curation », puis les boutons de création (une seule de ces rangées se montre à la
            // fois), le principal contre le bord. Il reste en place quand les cartes défilent.
            _banner = new ViewBanner();
            _filterToggle.Margin = new Thickness(0);
            _outlineToggle.Margin = new Thickness(0);
            _outlineToggle.VerticalAlignment = VerticalAlignment.Center;
            _banner.Actions.Children.Add(_filterToggle);
            _banner.Actions.Children.Add(_outlineToggle);
            foreach (var actions in new Panel[] { _bookActions, _folderActions, _planActions, _mindMapActions, _writingsActions, _researchActions, _trashActions })
            {
                ViewBanner.Adopt(actions);
                _banner.Actions.Children.Add(actions);
            }
            layout.Children.Add(BuildFilterBar());
            layout.Children.Add(_cards);
            layout.Children.Add(BuildOutliner());

            // Barre d'insertion pendant le glisser : un trait vertical accent
            // là où la carte sera déposée (avant la carte survolée).
            _dropBar = new Border
            {
                Width = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = Chrome.Accent,
                IsVisible = false
            };
            _dropOverlay = new Canvas { IsHitTestVisible = false };
            _dropOverlay.Children.Add(_dropBar);
            var host = new Grid();
            host.Children.Add(layout);
            host.Children.Add(_dropOverlay);

            var scroll = new ScrollViewer
            {
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                Content = host
            };
            var frame = new DockPanel();
            DockPanel.SetDock(_banner, Dock.Top);
            frame.Children.Add(_banner);
            frame.Children.Add(scroll);
            Child = frame;
            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, OnBoardDragOver);
            AddHandler(DragDrop.DropEvent, OnBoardDrop);
            AddHandler(DragDrop.DragLeaveEvent, delegate { HideDropBar(); });

            // Un clic dans le vide (ou Échap) désélectionne les cartes.
            PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                Focus();
                if (_selected.Count == 0 && _selectedPartId == null) return;
                if (IsWithinCard(e.Source as Visual)) return;
                _selected.Clear();
                AnnounceSelection(null); // lâche aussi la partie que le rail montrait (25/11)
            };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && _selected.Count == 0 && _selectedPartId != null) { AnnounceSelection(null); e.Handled = true; return; }
                if (_selected.Count == 0) return;
                if (Ui.IsAction(e, "delete")) // le raccourci des Préférences (02/12)
                {
                    // Suppr sur le tableau (30/09) : la carte choisie part à la
                    // corbeille (avec la confirmation du menu) — tout le lot
                    // quand il y en a un (1.0.3).
                    if (_selected.Count > 1)
                    {
                        var many = DeleteManyRequested;
                        var targets = SelectedItems();
                        targets.RemoveAll(delegate(BinderItem i) { return i.IsCategory; });
                        if (many != null && targets.Count > 0) { e.Handled = true; many(targets); return; }
                    }
                    BinderItem chosenItem = null;
                    foreach (var card in AllCards())
                    {
                        var candidate = card.Tag as BinderItem;
                        if (candidate != null && _selected.Contains(candidate.Id)) { chosenItem = candidate; break; }
                    }
                    if (chosenItem == null || chosenItem.IsCategory) return;
                    e.Handled = true;
                    var remove = DeleteRequested;
                    if (remove != null) remove(chosenItem);
                    return;
                }
                if (e.Key != Key.Escape) return;
                _selected.Clear();
                AnnounceSelection(null);
                e.Handled = true;
            };
            Ui.OnSizeChanged(_cards, delegate { UpdateFolderBoxWidths(); });
        }

        /// <summary>Vrai si le clic est parti d'une CARTE (Border à Tag
        /// BinderItem) — faux sur le fond, Y COMPRIS le fond d'une boîte de
        /// partie : son Grid hôte porte aussi le BinderItem et avalait la
        /// désélection (la « bordure qui persiste » du batch 28).</summary>
        private static bool IsWithinCard(Visual source)
        {
            while (source != null)
            {
                var element = source as Border;
                if (element != null && element.Tag is BinderItem) return true;
                source = source is Visual
                    ? ((source) as Visual)?.GetVisualParent()
                    : null;
            }
            return false;
        }

        // ============================================================= filtres

        /// <summary>Le bouton « Filtres », au bord droit, au-dessus des
        /// cartes — visible dès que le dossier contient des textes.</summary>
        private Control BuildFilterHeader()
        {
            // Icône + libellé (batch 40) : le tri seul ne dit pas « filtrer ».
            _filterToggle = Buttons.IconTextToggle("sort-descending-bold", "Filtres",
                null, Buttons.Bar);
            _filterToggle.Margin = new Thickness(8, 0, 0, 0);
            _filterToggle.IsVisible = false;
            _filterToggle.Click += delegate
            {
                _filterBar.IsVisible = _filterToggle.IsChecked == true
                    ? true : false;
            };
            // LA CURATION (l'outliner du 21/11, « Tableau » jusqu'au 24/11) : les mêmes écrits, en lignes
            // et en colonnes. Sur la ligne du haut, à droite des boutons de création (25/11, Rémi).
            _outlineToggle = Buttons.IconTextToggle("list-dashes-bold", "Curation",
                "Les écrits en tableau : état, mots, point de vue, lieu, moment, personnages et synopsis, ligne à ligne. Recliquez pour revenir aux cartes.", Buttons.Bar);
            _outlineToggle.Tag = "outline-toggle";
            _outlineToggle.VerticalAlignment = VerticalAlignment.Top;
            _outlineToggle.Margin = new Thickness(8, SheetLibraryView.TopGap, 24, 0);
            _outlineToggle.IsVisible = false;
            _outlineToggle.IsChecked = Marabook.Settings.AppSettings.OutlinerShown;
            _outlineToggle.Click += delegate
            {
                var shown = _outlineToggle.IsChecked == true;
                SetOutliner(shown);
                // Un écran à part entière : « Précédent » ramène aux cartes (21/11, Rémi).
                ScreenSteps.Record(this, delegate { SetOutliner(!shown); }, delegate { SetOutliner(shown); });
            };
            return null;
        }

        private ToggleButton _outlineToggle;
        private OutlinerView _outliner;

        /// <summary>Le Tableau à la place des cartes, ou l'inverse.</summary>
        internal void SetOutliner(bool shown)
        {
            _outlineToggle.IsChecked = shown;
            Marabook.Settings.AppSettings.OutlinerShown = shown;
            Marabook.Settings.AppSettings.Save();
            Rebuild();
        }
        /// <summary>Tableau : renseigner une scène (écrit, numéro) ; ouvrir un écrit au début d'une scène (écrit, paragraphe).</summary>
        public event Action<BinderItem, int> SceneEditRequested;
        public event Action<BinderItem, int> SceneOpenRequested;

        private Control BuildOutliner()
        {
            _outliner = new OutlinerView { IsVisible = false };
            _outliner.Navigate += delegate(BinderItem item) { var handler = Navigate; if (handler != null) handler(item); };
            _outliner.NavigateScene += delegate(BinderItem item, int paragraph) { var handler = SceneOpenRequested; if (handler != null) handler(item, paragraph); };
            _outliner.SceneEditRequested += delegate(BinderItem item, int scene) { var handler = SceneEditRequested; if (handler != null) handler(item, scene); };
            _outliner.ItemChanged += delegate { var handler = Changed; if (handler != null) handler(); };
            return _outliner;
        }

        /// <summary>Le Tableau vaut pour un manuscrit : un livre, la racine Écrits, un de ses dossiers.</summary>
        private bool OutlinerAllowed()
        {
            if (_folder == null || !BookTexts) return false;
            if (_folder.Kind == ItemKind.Book) return true;
            var root = _folder.RootCategory();
            return root != null && root.CategoryKey == Project.KeyWritings;
        }

        internal bool OutlinerShownForProbe { get { return _outliner != null && _outliner.IsVisible; } }
        internal OutlinerView OutlinerForProbe { get { return _outliner; } }
        internal ToggleButton OutlineToggleForProbe { get { return _outlineToggle; } }
        /// <summary>Les fiches de scène ont changé ailleurs (rail, annulation) : le Tableau se relit.</summary>
        public void RefreshOutliner() { if (_outliner != null && _outliner.IsVisible) _outliner.Refresh(); }

        /// <summary>Le bandeau déroulé : tri, statut, annotations, extras, et
        /// le bouton qui efface tout.</summary>
        private Control BuildFilterBar()
        {
            _filterBar = new Border
            {
                Background = Chrome.BarBgLight,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(24, 6, 24, 0),
                Padding = new Thickness(10, 6, 10, 6),
                IsVisible = false
            };
            var row = new WrapPanel();

            row.Children.Add(FilterLabel("Tri :"));
            _filterSort = FilterCombo(new[]
            {
                "—", "Signes ↑", "Signes ↓", "Pages ↑", "Pages ↓"
            }, 92);
            row.Children.Add(_filterSort);

            row.Children.Add(FilterLabel("Statut :"));
            _filterStatus = new ComboBox
            {
                Width = 110,
                Margin = new Thickness(0, 0, 12, 0)
            };
            _filterStatus.Items.Add("Tous");
            foreach (var key in TextStatus.Keys)
                _filterStatus.Items.Add(TextStatus.Label(key));
            _filterStatus.SelectedIndex = 0;
            _filterStatus.SelectionChanged += OnFilterChanged;
            row.Children.Add(_filterStatus);

            row.Children.Add(FilterLabel("Annotations :"));
            _filterAnnotations = FilterCombo(new[]
            { "Peu importe", "Avec", "Sans" }, 96);
            row.Children.Add(_filterAnnotations);

            var extrasLabel = FilterLabel("Récit :");
            row.Children.Add(extrasLabel);
            _filterExtras = FilterCombo(new[]
            { "Peu importe", "Hors récit", "Récit" }, 96);
            row.Children.Add(_filterExtras);
            _extraFilter.Add(extrasLabel);
            _extraFilter.Add(_filterExtras);

            var clear = new Button
            {
                Content = "Effacer les filtres",
                Padding = new Thickness(8, 1, 8, 1),
                Focusable = false,
                [ToolTip.TipProperty] = "Tout remettre à neutre"
            };
            clear.Click += delegate
            {
                _filterSyncing = true;
                _filterSort.SelectedIndex = 0;
                _filterStatus.SelectedIndex = 0;
                _filterAnnotations.SelectedIndex = 0;
                _filterExtras.SelectedIndex = 0;
                _filterSyncing = false;
                Rebuild();
            };
            row.Children.Add(clear);

            _filterBar.Child = row;
            return _filterBar;
        }

        private static TextBlock FilterLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
        }

        private ComboBox FilterCombo(string[] entries, double width)
        {
            var combo = new ComboBox { Width = width, Margin = new Thickness(0, 0, 12, 0) };
            foreach (var entry in entries) combo.Items.Add(entry);
            combo.SelectedIndex = 0;
            combo.SelectionChanged += OnFilterChanged;
            return combo;
        }

        private void OnFilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_filterSyncing && _folder != null) Rebuild();
        }

        private bool FiltersActive
        {
            get
            {
                return _filterSort != null
                    && (_filterSort.SelectedIndex > 0
                        || _filterStatus.SelectedIndex > 0
                        || _filterAnnotations.SelectedIndex > 0
                        || _filterExtras.SelectedIndex > 0);
            }
        }

        private bool PassesFilters(BinderItem text)
        {
            if (_filterStatus.SelectedIndex > 0
                && text.Status != TextStatus.Keys[_filterStatus.SelectedIndex - 1])
                return false;
            if (_filterAnnotations.SelectedIndex > 0)
            {
                var annotated = text.Document.AnnotationOrder(false).Count > 0;
                if (annotated != (_filterAnnotations.SelectedIndex == 1)) return false;
            }
            if (_filterExtras.SelectedIndex > 0)
            {
                var extra = !text.IsStory; // hors récit (chapitrage du 02/12) : l'ancienne « page extra »
                if (extra != (_filterExtras.SelectedIndex == 1)) return false;
            }
            return true;
        }

        /// <summary>Applique filtres et tri aux TEXTES d'un conteneur — les
        /// dossiers, fiches et médias passent tels quels. Avec un tri actif,
        /// les textes se rangent après le reste, triés entre eux ; sans tri,
        /// l'ordre du modèle est respecté (le modèle ne bouge JAMAIS).</summary>
        private List<BinderItem> ArrangeChildren(IEnumerable<BinderItem> children)
        {
            var texts = new List<BinderItem>();
            var others = new List<BinderItem>();
            var mixed = new List<BinderItem>();
            foreach (var child in children)
            {
                if (child.Kind == ItemKind.PageTemplate) continue;
                if (child.Kind == ItemKind.Text)
                {
                    if (!PassesFilters(child)) continue;
                    texts.Add(child);
                    mixed.Add(child);
                }
                else
                {
                    others.Add(child);
                    mixed.Add(child);
                }
            }
            var sort = _filterSort == null ? 0 : _filterSort.SelectedIndex;
            if (sort == 0) return mixed;
            var ascending = sort == 1 || sort == 3;
            var byPages = sort >= 3;
            var measures = new Dictionary<string, int>();
            foreach (var text in texts)
                measures[text.Id] = byPages
                    ? (PageCounter != null ? PageCounter(text) : 1)
                    : TextStats.Compute(text.Document.ToPlainText()).Sec;
            texts.Sort(delegate(BinderItem a, BinderItem b)
            {
                var compare = measures[a.Id].CompareTo(measures[b.Id]);
                return ascending ? compare : -compare;
            });
            var result = new List<BinderItem>(others);
            result.AddRange(texts);
            return result;
        }

        /// <summary>Chaque boîte de partie occupe la largeur du tableau : dans
        /// le WrapPanel, elle force ainsi son propre retour à la ligne.</summary>
        private void UpdateFolderBoxWidths()
        {
            foreach (var child in _cards.Children)
            {
                var host = child as Grid;
                // Les boîtes de partie, et les titres de section de la racine
                // Écrits (12/09), occupent toute la largeur.
                if (host == null || !(host.Tag is BinderItem || (host.Tag as string) == "section")) continue;
                var width = _cards.Bounds.Width - host.Margin.Left - host.Margin.Right;
                if (width > 240) host.Width = width;
            }
        }

        private Canvas _dropOverlay;
        private Border _dropBar;

        private void HideDropBar()
        {
            _dropBar.IsVisible = false;
        }

        /// <summary>Trait d'insertion à GAUCHE de la carte visée (le dépôt
        /// insère avant elle), ou à droite de la dernière (dépôt en fin).</summary>
        private void ShowDropBar(Border card, bool after)
        {
            Point origin;
            try
            {
                origin = card.TranslatePoint(
                    new Point(after ? card.Bounds.Width + card.Margin.Right + 1
                                    : -card.Margin.Left + 1, 0), _dropOverlay) ?? new Point();
            }
            catch { HideDropBar(); return; }
            _dropBar.Height = Math.Max(24, card.Bounds.Height);
            Canvas.SetLeft(_dropBar, origin.X);
            Canvas.SetTop(_dropBar, origin.Y);
            _dropBar.IsVisible = true;
        }

        /// <summary>La dernière carte de la rangée des documents, pour marquer
        /// le dépôt « en fin de liste » sur l'espace vide.</summary>
        private Border LastCard()
        {
            var cards = AllCards();
            return cards.Count == 0 ? null : cards[cards.Count - 1];
        }

        public void Load(BinderItem folder, HistoryManager history, Project project)
        {
            // Toute NAVIGATION repart sans sélection (batch 28) : revenir sur
            // le même dossier gardait des bordures accent fantômes. Les
            // rebuilds internes (Refresh) préservent, eux, la sélection.
            _selected.Clear();
            _folder = folder;
            _history = history;
            _project = project;
            Rebuild();
        }

        /// <summary>Toutes les cartes du tableau, y compris CELLES DES BOÎTES
        /// de partie (les livres imbriquent des dossiers).</summary>
        private List<Border> AllCards()
        {
            var cards = new List<Border>();
            foreach (var top in _cards.Children)
            {
                var card = top as Border;
                if (card != null && card.Tag is BinderItem) { cards.Add(card); continue; }
                var host = top as Grid; // boîte de partie
                if (host == null || host.Children.Count == 0) continue;
                var boxBorder = host.Children[0] as Border;
                var inner = boxBorder == null ? null : boxBorder.Child as WrapPanel;
                if (inner == null) continue;
                foreach (var child in inner.Children)
                {
                    var nested = child as Border;
                    if (nested != null && nested.Tag is BinderItem) cards.Add(nested);
                }
            }
            return cards;
        }

        private string _anchorId; // la dernière carte cliquée (l'ancre du MAJ+clic, 1.0.5)

        /// <summary>MAJ+clic (1.0.5) : toutes les cartes entre l'ancre (la
        /// dernière carte cliquée, sinon la première sélectionnée) et
        /// celle-ci, dans l'ordre du tableau, parties comprises.</summary>
        private bool RangeSelect(string id)
        {
            var order = new List<string>();
            foreach (var card in AllCards())
            {
                var item = card.Tag as BinderItem;
                if (item != null) order.Add(item.Id);
            }
            var anchor = _anchorId;
            if (anchor == null || !order.Contains(anchor))
                foreach (var candidate in order) if (_selected.Contains(candidate)) { anchor = candidate; break; }
            if (anchor == null) return false;
            var a = order.IndexOf(anchor);
            var b = order.IndexOf(id);
            if (a < 0 || b < 0) return false;
            for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++) _selected.Add(order[i]);
            return true;
        }

        /// <summary>Sonde (1.0.5) : le MAJ+clic sur cette carte, l'ancre étant la dernière cliquée.</summary>
        internal bool RangeSelectForProbe(string anchorId, string id)
        {
            _anchorId = anchorId;
            var ok = RangeSelect(id);
            RefreshSelectionVisuals();
            return ok;
        }

        private void RefreshSelectionVisuals()
        {
            foreach (var card in AllCards())
            {
                var item = card.Tag as BinderItem;
                if (item == null) continue;
                var selected = _selected.Contains(item.Id);
                // La divergence de gabarit n'est plus un liseré (22/09) mais
                // une icône d'alerte à côté du titre : la bordure ne dit que
                // la sélection.
                card.BorderBrush = selected ? (IBrush)Chrome.Accent : Chrome.Border;
                card.BorderThickness = new Thickness(selected ? 2 : 1);
                card.Margin = new Thickness(selected ? 7 : 8);
            }
        }

        /// <summary>Vrai quand un texte du livre ne suit pas le gabarit du
        /// livre (liseré orange, menu « Appliquer le gabarit »).</summary>
        private bool IsDivergent(BinderItem item)
        {
            if (item == null || item.Kind != ItemKind.Text || _project == null || _folder == null)
                return false;
            var book = _folder.EnclosingBook();
            if (book == null || book.Book == null) return false;
            var effective = item.Page ?? _project.Page;
            return !effective.SameLayout(book.Book.Template);
        }

        /// <summary>The ⋮ options menu, top right of every card.</summary>
        private Control BuildCardMenu(BinderItem item)
        {
            var button = Buttons.Icon("dots-three-vertical-bold", "Options de la carte", Buttons.Compact, Buttons.Look.Calm);
            button.Margin = new Thickness(4, 0, 0, 0);
            button.Foreground = Chrome.SoftText;
            button.Cursor = new Cursor(StandardCursorType.Arrow); // la flèche sur les trois points, la main sur la carte (27/10, Rémi)
            DockPanel.SetDock(button, Dock.Right);
            var itemRef = item;
            button.Click += delegate
            {
                var menu = BuildCardOptionsMenu(itemRef);
                menu.PlacementTarget = button;
                Ui.ShowMenu(menu, button); // une cible, sinon Avalonia lève (28/09)
            };
            return button;
        }

        /// <summary>Le menu d'options d'une carte — servi par le bouton ⋮ ET
        /// par le clic droit sur la carte (batch 28).</summary>
        private ContextMenu BuildCardOptionsMenu(BinderItem itemRef)
        {
            {
                var menu = new ContextMenu();
                var provided = MenuProvider == null ? null : MenuProvider(itemRef);
                if (provided == null)
                {
                    var rename = new MenuItem { Header = "Renommer…" };
                    rename.Click += delegate
                    {
                        var handler = RenameRequested;
                        if (handler != null) handler(itemRef);
                    };
                    menu.Items.Add(rename);
                }
                if (provided == null && (itemRef.Kind == ItemKind.Text || itemRef.Kind == ItemKind.Book))
                {
                    // L'image de tuile (12/09) : elle remplace l'extrait.
                    var picture = new MenuItem
                    {
                        Header = itemRef.ImageId == null ? "Image de la carte…" : "Changer l'image de la carte…"
                    };
                    picture.Click += delegate
                    {
                        var handler = CardImageRequested;
                        if (handler != null) handler(itemRef, false);
                    };
                    menu.Items.Add(picture);
                    if (itemRef.ImageId != null)
                    {
                        var clear = new MenuItem { Header = "Retirer l'image de la carte" };
                        clear.Click += delegate
                        {
                            var handler = CardImageRequested;
                            if (handler != null) handler(itemRef, true);
                        };
                        menu.Items.Add(clear);
                    }
                }
                if (provided == null && (itemRef.Kind == ItemKind.Text || itemRef.Kind == ItemKind.Sheet)) // le menu commun a son « Exporter… » (22/11)
                {
                    var export = new MenuItem { Header = "Exporter…" };
                    export.Click += delegate
                    {
                        var handler = ExportRequested;
                        if (handler != null) handler(itemRef);
                    };
                    menu.Items.Add(export);
                }
                if (provided == null && IsDivergent(itemRef) && Profiles.Enabled(Profiles.BookFormat)) // idem : « Appliquer le gabarit du livre »
                {
                    var bookRef = _folder.EnclosingBook();
                    var applyBook = new MenuItem { Header = "Appliquer le gabarit du livre au document" };
                    applyBook.Click += delegate
                    {
                        if (itemRef.Page == null) itemRef.Page = bookRef.Book.Template.Clone();
                        else itemRef.Page.ApplyLayout(bookRef.Book.Template);
                        Rebuild();
                        var changed = Changed;
                        if (changed != null) changed();
                    };
                    menu.Items.Add(applyBook);
                }
                if (itemRef.Kind == ItemKind.Text && _folder != null
                    && _folder.EnclosingBook() != null && Profiles.Enabled(Profiles.BookFormat))
                {
                    var apply = new MenuItem { Header = "Appliquer un gabarit…" };
                    apply.Click += delegate
                    {
                        var handler = ApplyTemplateRequested;
                        if (handler == null) return;
                        // Sur une carte de la sélection : toute la sélection.
                        var targets = _selected.Contains(itemRef.Id) && _selected.Count > 1
                            ? SelectedItems() : new List<BinderItem> { itemRef };
                        handler(targets);
                    };
                    menu.Items.Add(apply);
                }
                if (itemRef.Kind == ItemKind.Text && _folder != null
                    && _folder.EnclosingBook() != null && Profiles.Enabled(Profiles.BookExtraPages))
                {
                    // « Chapitrage & Pagination… » (02/12, Rémi) remplace « Marquer comme page extra » :
                    // la fenêtre dit, réglage par réglage, ce que l'écrit fait dans le livre. Sur une
                    // carte de la sélection : toute la sélection. Depuis la Pile, l'entrée vient d'elle.
                    if (provided == null)
                    {
                        var chaptering = new MenuItem { Header = "Chapitrage & Pagination…", Tag = "chaptering" };
                        chaptering.Click += delegate
                        {
                            var handler = ChapteringRequested;
                            if (handler == null) return;
                            var targets = _selected.Contains(itemRef.Id) && _selected.Count > 1
                                ? SelectedItems().FindAll(delegate(BinderItem each) { return each.Kind == ItemKind.Text; }) : new List<BinderItem> { itemRef };
                            handler(targets);
                        };
                        menu.Items.Add(chaptering);
                    }
                }
                if (provided != null)
                {
                    // Les entrées de la Pile, à la suite (un MenuItem n'a qu'un parent).
                    var items = new List<object>();
                    foreach (var entry in provided.Items) items.Add(entry);
                    provided.Items.Clear();
                    if (menu.Items.Count > 0 && items.Count > 0) menu.Items.Add(new Separator());
                    foreach (var entry in items)
                        if (!(entry is Separator && (menu.Items.Count == 0 || menu.Items[menu.Items.Count - 1] is Separator)))
                            menu.Items.Add(entry);
                    return menu;
                }
                if (menu.Items.Count > 0) menu.Items.Add(new Separator());
                var delete = new MenuItem { Header = "Envoyer à la corbeille", Foreground = BinderView.SoftDeleteInk }; // suppression douce, en orange (29/09)
                delete.Click += delegate
                {
                    var handler = DeleteRequested;
                    if (handler != null) handler(itemRef);
                };
                menu.Items.Add(delete);
                return menu;
            }
        }

        public void Clear()
        {
            _folder = null;
            _selected.Clear();
            _cards.Children.Clear();
        }

        public bool ShowsItem(BinderItem item) { return _folder == item; }

        /// <summary>Redessine les cartes (état/couleur édités dans
        /// l'inspecteur pendant que le tableau est affiché).</summary>
        public void Refresh()
        {
            if (_folder == null) return;
            // Une carte supprimée (corbeille) ne reste pas « sélectionnée ».
            _selected.RemoveWhere(delegate(string id)
            {
                var item = _project == null ? null : _project.FindById(id);
                return item == null || !item.IsDescendantOf(_folder);
            });
            Rebuild();
        }

        /// <summary>The page gabarit applied to a document, when any.</summary>
        private BinderItem AppliedTemplate(BinderItem item)
        {
            if (item.Kind != ItemKind.Text || item.PageTemplateId == null || _project == null)
                return null;
            var gabarit = _project.FindById(item.PageTemplateId);
            return gabarit != null && gabarit.Kind == ItemKind.PageTemplate ? gabarit : null;
        }

        private void Rebuild()
        {
            _partBoxes.Clear();
            _cards.Children.Clear();
            _templateCards.Children.Clear();
            _cards.IsVisible = true;
            _outliner.IsVisible = false;
            _outlineToggle.IsVisible = false;
            _banner.SetItem(_folder);
            if (_folder == null) { _outliner.Clear(); return; }
            _bookActions.IsVisible = _folder.Kind == ItemKind.Book && BookTexts ? true : false;
            // Le profil (1.1.0) peut cacher les pages éditeur : leurs boutons et leur filtre.
            var extraPages = Profiles.Enabled(Profiles.BookExtraPages);
            _extraPagesShown = extraPages; // les entrées « Liminaire… », « Page de fin… », « Annexe… » du bouton « Nouveau ▾ »
            foreach (var control in _extraPageActions) control.IsVisible = extraPages;
            foreach (var control in _extraFilter) control.IsVisible = extraPages;
            _folderActions.IsVisible = _folder.Kind == ItemKind.Folder && _folder.RootCategory().CategoryKey == Project.KeyWritings
                ? true : false;
            _planActions.IsVisible = IsRoot(Project.KeyPlans) ? true : false;
            _mindMapActions.IsVisible = IsRoot(Project.KeyMindMaps) ? true : false;
            _writingsActions.IsVisible = IsRoot(Project.KeyWritings) ? true : false;
            _researchActions.IsVisible = IsRoot(Project.KeyResearch) ? true : false;
            _trashActions.IsVisible = IsRoot(Project.KeyTrash) ? true : false;
            _trashActions.IsEnabled = _folder.Children.Count > 0;

            // Livres (14/09) : deux SECTIONS titrées comme les catégories de
            // fiches — « Gabarits » (les cartes de gabarit et leurs boutons),
            // puis « Écrits » (les documents et les parties).
            if (_folder.Kind == ItemKind.Book && BookTemplates)
            {
                var gabarits = 0;
                foreach (var child in _folder.Children)
                    if (child.Kind == ItemKind.PageTemplate) gabarits++;
                AddSectionHeader("Gabarits", gabarits);
                foreach (var child in _folder.Children)
                    if (child.Kind == ItemKind.PageTemplate)
                        _cards.Children.Add(BuildTemplateCard(child));
                if (!TemplateActionsElsewhere) _cards.Children.Add(BuildTemplateActions());
            }
            if (_folder.Kind == ItemKind.Book && !BookTexts)
            {
                // L'onglet Gabarits & Format : rien que les gabarits.
                _filterToggle.IsVisible = false;
                _filterBar.IsVisible = false;
                UpdateFolderBoxWidths();
                return;
            }
            if (_folder.Kind == ItemKind.Book && BookTemplates)
            {
                var texts = 0;
                foreach (var child in _folder.Children)
                    if (child.Kind != ItemKind.PageTemplate) texts++;
                AddSectionHeader("Écrits", texts);
            }

            // Le bouton Filtres n'apparaît que devant des textes (récursif :
            // les parties d'un livre comptent).
            var hasTexts = ContainsTexts(_folder);
            _filterToggle.IsVisible = hasTexts ? true : false;
            if (!hasTexts) _filterBar.IsVisible = false;
            else if (_filterToggle.IsChecked == true)
                _filterBar.IsVisible = true;
            // Le Tableau prend la place des cartes (et de leurs filtres : il a les siens).
            _outlineToggle.IsVisible = hasTexts && OutlinerAllowed() && Outline.HasTexts(_folder);
            _outlineToggle.IsChecked = Marabook.Settings.AppSettings.OutlinerShown;
            if (_outlineToggle.IsVisible && Marabook.Settings.AppSettings.OutlinerShown)
            {
                _filterToggle.IsVisible = false;
                _filterBar.IsVisible = false;
                _cards.IsVisible = false;
                _outliner.IsVisible = true;
                _outliner.Load(_folder, _project);
                return;
            }

            var documents = 0;
            var arranged = ArrangeChildren(_folder.Children);
            if (IsRoot(Project.KeyWritings))
            {
                // La racine Écrits (12/09) : trois sections — les livres, les
                // dossiers, les écrits seuls (affichage seulement : l'ordre du
                // modèle, et donc de la Pile, ne bouge pas).
                var books = new List<BinderItem>();
                var folders = new List<BinderItem>();
                var loose = new List<BinderItem>();
                foreach (var child in arranged)
                {
                    if (child.Kind == ItemKind.Book) books.Add(child);
                    else if (child.Kind == ItemKind.Folder) folders.Add(child);
                    else loose.Add(child);
                }
                documents += AddSection("Livres", books);
                documents += AddSection("Dossiers", folders);
                documents += AddSection("Écrits", loose);
            }
            else foreach (var child in arranged)
            {
                if (child.IsOutOfBook) continue; // sa section vit en queue (29/09)
                // Dans un LIVRE, un dossier est une PARTIE : une boîte à bords
                // ronds qui contient les cartes de ses documents.
                if (_folder.Kind == ItemKind.Book && child.Kind == ItemKind.Folder)
                    _cards.Children.Add(BuildFolderBox(child));
                else
                    _cards.Children.Add(BuildCard(child));
                documents++;
            }
            if (documents == 0)
                _cards.Children.Add(new TextBlock
                {
                    Text = FiltersActive
                        ? "(aucun texte ne passe les filtres)"
                        : _folder.Kind == ItemKind.Book
                            ? "(livre sans document)"
                        : IsRoot(Project.KeyPlans)
                            ? "(aucun plan — clic droit sur « Plans » dans la Pile, ou « + Nouveau plan »)"
                        : IsRoot(Project.KeyMindMaps)
                            ? (MindMapModules.Provider == null
                                ? "(les cartes mentales demandent le module Mental-o — Préférences › DLC)"
                                : "(aucune carte — « Nouvelle carte mentale », ou importez un .tea)")
                        : IsRoot(Project.KeyWritings)
                            ? "(rien encore — « Nouvel écrit » ou « Nouveau livre » pour commencer)"
                        : IsRoot(Project.KeyResearch)
                            ? "(rien encore — « Importer des fichiers » pour commencer)"
                            : "(dossier vide)",
                    Foreground = Chrome.SoftText,
                    Margin = new Thickness(12)
                });
            // Le HORS-LIVRE (29/09) : en queue du tableau d'un livre, après un
            // filet — notes, lettres d'accompagnement… hors du livre, de ses
            // statistiques, de l'export et de la publication.
            if (_folder.Kind == ItemKind.Book && BookTexts) AddOutOfBookSection();
            UpdateFolderBoxWidths();
        }

        /// <summary>La section Hors-livre d'un livre : un filet, le titre, la
        /// note explicative, les cartes des documents du dossier Hors-livre,
        /// et « Nouveau document » (NewDocumentRequested, sorte « outside »).</summary>
        private void AddOutOfBookSection()
        {
            var rule = new Grid { Tag = "section", Margin = new Thickness(8, 22, 8, 4), Height = 1, Background = Chrome.Border };
            _cards.Children.Add(rule);
            var header = new Grid { Tag = "section", Margin = new Thickness(8, 8, 8, 2) };
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(new TextBlock
            {
                Text = BinderItem.OutOfBookTitle,
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = Chrome.Ink,
                VerticalAlignment = VerticalAlignment.Center
            });
            var folder = _folder.OutOfBookFolder();
            var count = 0;
            if (folder != null) foreach (var child in folder.Children) if (child.Kind == ItemKind.Text) count++;
            title.Children.Add(new TextBlock
            {
                Text = count.ToString(),
                FontSize = 11,
                Foreground = Chrome.SoftText,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(title);
            _cards.Children.Add(header);
            var note = new Grid { Tag = "section", Margin = new Thickness(8, 0, 8, 6) };
            note.Children.Add(new TextBlock
            {
                Text = "Documents non comptabilisés dans le livre, ses statistiques, et laissés hors export et publication. "
                    + "Utilisable pour des notes additionnelles ou des lettres d'accompagnement aux maisons d'édition.",
                FontSize = 12,
                Foreground = Chrome.SoftText,
                TextWrapping = TextWrapping.Wrap
            });
            _cards.Children.Add(note);
            if (folder != null)
                foreach (var child in ArrangeChildren(folder.Children))
                    if (child.Kind == ItemKind.Text) _cards.Children.Add(BuildCard(child));
            var create = Buttons.IconText("plus-bold", "Nouveau document",
                "Un document hors-livre : notes, lettre d'accompagnement… — dans le dossier Hors-livre du livre",
                Buttons.Bar, Buttons.Look.Outline);
            create.Margin = new Thickness(8, 6, 8, 12);
            create.VerticalAlignment = VerticalAlignment.Top;
            create.Click += delegate
            {
                var handler = NewDocumentRequested;
                if (handler != null) handler(_folder, "outside");
            };
            _cards.Children.Add(create);
        }

        private bool IsRoot(string key)
        {
            return _folder != null && _folder.IsCategory && _folder.CategoryKey == key;
        }

        /// <summary>Une section de la racine Écrits : un titre sur toute la
        /// largeur (retour à la ligne forcé, cf. UpdateFolderBoxWidths), puis
        /// les cartes. Rien si la section est vide. Rend le nombre de cartes.</summary>
        private int AddSection(string title, List<BinderItem> items)
        {
            if (items.Count == 0) return 0;
            AddSectionHeader(title, items.Count);
            foreach (var item in items) _cards.Children.Add(BuildCard(item));
            return items.Count;
        }

        /// <summary>Le titre d'une section (racine Écrits, livre) : sur toute
        /// la largeur, le compte à côté, un filet dessous.</summary>
        private void AddSectionHeader(string title, int count)
        {
            var header = new Grid { Tag = "section", Margin = new Thickness(8, 12, 8, 4) };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = Chrome.Ink,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock
            {
                Text = count.ToString(),
                FontSize = 11,
                Foreground = Chrome.SoftText,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            var line = new Border
            {
                Height = 1,
                Background = Chrome.Border,
                Margin = new Thickness(0, 6, 0, 0),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            header.Children.Add(line);
            header.Children.Add(row);
            _cards.Children.Add(header);
        }

        private static bool ContainsTexts(BinderItem folder)
        {
            foreach (var child in folder.Children)
            {
                if (child.Kind == ItemKind.Text) return true;
                if (child.Kind == ItemKind.Folder && ContainsTexts(child)) return true;
            }
            return false;
        }

        /// <summary>La boîte d'une partie : bordure fine à bords ronds (gris
        /// clair, ou la couleur du dossier avec un fond éclairci), le nom posé
        /// DANS la bordure, les cartes des documents à l'intérieur.</summary>
        private Control BuildFolderBox(BinderItem folder)
        {
            var accent = folder.CardColor != null
                ? (Color?)Ink.Parse(folder.CardColor).ToColor() : null;
            var borderBrush = accent.HasValue
                ? (IBrush)new SolidColorBrush(accent.Value) : Chrome.Border;
            var fill = accent.HasValue
                ? (IBrush)new SolidColorBrush(Chrome.Blend(accent.Value,
                    Chrome.WindowBg.Color, 0.88))
                : Brushes.Transparent;

            // La boîte occupe toute la largeur du tableau (retour à la ligne
            // forcé, cf. UpdateFolderBoxWidths) : les cartes s'y répartissent.
            var inner = new WrapPanel { Margin = new Thickness(2, 8, 2, 2) };
            var count = 0;
            foreach (var child in ArrangeChildren(folder.Children))
            {
                inner.Children.Add(BuildCard(child));
                count++;
            }
            if (count == 0)
                inner.Children.Add(new TextBlock
                {
                    Text = FiltersActive
                        ? "(aucun texte de cette partie ne passe les filtres)"
                        : "(glissez des documents dans cette partie)",
                    Foreground = Chrome.SoftText,
                    FontSize = 12,
                    Margin = new Thickness(14, 10, 14, 10)
                });

            var box = new Border
            {
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1.4),
                CornerRadius = new CornerRadius(10),
                Background = fill,
                Margin = new Thickness(0, 9, 0, 0), // place pour la légende
                Padding = new Thickness(4, 8, 4, 4),
                [DragDrop.AllowDropProperty] = true,
                Child = inner
            };
            var folderRef = folder;
            // Le fond de la boîte, cliqué : la partie se montre au rail (25/11). Une carte se choisit elle-même.
            _partBoxes[folder.Id] = box;
            if (folder.Id == _selectedPartId) box.BorderThickness = new Thickness(2.6);
            box.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(box).Properties.IsLeftButtonPressed || IsWithinCard(e.Source as Visual)) return;
                Focus();
                SelectPart(folderRef);
                e.Handled = true; // le clic « dans le vide » du tableau ne la lâche pas aussitôt
            };
            // Les LISIÈRES de la boîte (bande haute, bande basse) déposent
            // AVANT ou APRÈS la partie dans le livre — une carte peut donc
            // passer devant une partie (batch 35) ; le fond de la boîte,
            // lui, fait entrer la carte dans la partie.
            box.AddHandler(DragDrop.DragOverEvent, delegate(object sender, DragEventArgs e)
            {
                if (FilesOver(e)) return;
                e.DragEffects = e.Data.Contains("MarabookCard")
                    ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
                if (e.DragEffects != DragDropEffects.Move) return;
                var edge = BoxEdge(box, e.GetPosition(box));
                if (edge == 0) HideDropBar();
                else ShowDropBar(box, edge > 0);
            });
            box.AddHandler(DragDrop.DropEvent, delegate(object sender, DragEventArgs e)
            {
                if (DropFiles(folderRef, e)) return; // fichiers du système : dans la partie
                HideDropBar();
                var dragged = FindChild((string)e.Data.Get("MarabookCard"));
                if (dragged == null || dragged == folderRef
                    || folderRef.IsDescendantOf(dragged)) return;
                var edge = BoxEdge(box, e.GetPosition(box));
                if (edge != 0) MoveBeside(dragged, folderRef, edge > 0);
                else
                {
                    // Dépôt sur le fond de la boîte : la carte rejoint la partie.
                    _history.Run(new MoveItemAction(dragged, folderRef, -1));
                    Rebuild();
                    var handler = Changed;
                    if (handler != null) handler();
                }
                e.Handled = true;
            });

            // Légende : le nom coupe la bordure (fond du tableau derrière).
            var legend = new Border
            {
                Background = Chrome.WindowBg,
                Padding = new Thickness(6, 0, 6, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(24, 0, 0, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
                [ToolTip.TipProperty] = "Partie « " + folder.Title + " »",
                Child = new TextBlock
                {
                    Text = folder.Title,
                    Foreground = accent.HasValue
                        ? (IBrush)new SolidColorBrush(accent.Value) : Chrome.SoftText,
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold
                }
            };
            legend.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(legend).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                // Un clic sur le nom : la partie se montre au rail (25/11) ; deux : elle s'ouvre.
                if (e.ClickCount != 2) { Focus(); SelectPart(folderRef); return; }
                var handler = Navigate;
                if (handler != null) handler(folderRef);
            };
            // La légende (le nom de la partie) dépose AVANT la partie.
            DragDrop.SetAllowDrop(legend, true);
            legend.AddHandler(DragDrop.DragOverEvent, delegate(object sender, DragEventArgs e)
            {
                if (FilesOver(e)) return;
                e.DragEffects = e.Data.Contains("MarabookCard") ? DragDropEffects.Move : DragDropEffects.None;
                if (e.DragEffects == DragDropEffects.Move) ShowDropBar(box, false);
                e.Handled = true;
            });
            legend.AddHandler(DragDrop.DropEvent, delegate(object sender, DragEventArgs e)
            {
                if (DropFiles(folderRef, e)) return; // fichiers du système : dans la partie
                HideDropBar();
                var dragged = FindChild((string)e.Data.Get("MarabookCard"));
                if (dragged == null || dragged == folderRef || folderRef.IsDescendantOf(dragged)) return;
                MoveBeside(dragged, folderRef, false);
                e.Handled = true;
            });

            var host = new Grid { Margin = new Thickness(8, 4, 8, 6), Tag = folder };
            host.Children.Add(box);
            host.Children.Add(legend);
            return host;
        }

        /// <summary>-1 = bande haute (avant la partie), +1 = bande basse
        /// (après), 0 = le fond (dans la partie).</summary>
        private static int BoxEdge(Border box, Point position)
        {
            const double band = 16;
            if (position.Y < band) return -1;
            if (position.Y > box.Bounds.Height - band) return 1;
            return 0;
        }

        /// <summary>Place la carte juste avant ou juste après la partie, dans
        /// le parent de celle-ci (public par réflexion : la sonde s'en sert).</summary>
        private void MoveBeside(BinderItem dragged, BinderItem folder, bool after)
        {
            var parent = folder.Parent;
            if (parent == null || dragged == null || dragged == folder || folder.IsDescendantOf(dragged)) return;
            var index = parent.Children.IndexOf(folder) + (after ? 1 : 0);
            var oldIndex = dragged.Parent == parent ? parent.Children.IndexOf(dragged) : -1;
            if (oldIndex >= 0 && oldIndex < index) index--;
            if (oldIndex == index && dragged.Parent == parent) return;
            _history.Run(new MoveItemAction(dragged, parent, index));
            Rebuild();
            var handler = Changed;
            if (handler != null) handler();
        }

        /// <summary>A gabarit card: blueprint tinted with its color, name,
        /// ⋮ menu (Exporter, Copier vers un autre livre, Supprimer). Le
        /// double-clic ouvre la maquette.</summary>
        private Control BuildTemplateCard(BinderItem gabarit)
        {
            var card = new Border
            {
                Width = 170,
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = Skin.TileGround(),
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(8, 4, 8, 4),
                Padding = new Thickness(10, 8, 4, 8),
                Tag = gabarit
            };
            var row = new DockPanel();
            var menu = BuildTemplateMenu(gabarit);
            row.Children.Add(menu);
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            var brush = gabarit.TemplateColor != null
                ? (IBrush)new SolidColorBrush(Ink.Parse(gabarit.TemplateColor).ToColor())
                : Chrome.SoftText;
            var icon = Icons.Make("blueprint-bold", 14, brush) as Control;
            if (icon != null)
            {
                icon.VerticalAlignment = VerticalAlignment.Center;
                icon.Margin = new Thickness(0, 0, 7, 0);
                left.Children.Add(icon);
            }
            left.Children.Add(new TextBlock
            {
                Text = gabarit.Title,
                Foreground = Chrome.Ink,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 110
            });
            row.Children.Add(left);
            card.Child = row;
            var gabaritRef = gabarit;
            card.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (e.ClickCount != 2) return;
                e.Handled = true;
                var handler = Navigate;
                if (handler != null) handler(gabaritRef);
            };
            TileFrame.Dress(card); // « Ascension », lot 2 : la double bordure des tuiles
            CardLift.Attach(card); // soulèvement au survol (b35)
            return card;
        }

        private Control BuildTemplateMenu(BinderItem gabarit)
        {
            var button = new Button
            {
                Content = Icons.Make("dots-three-vertical-bold", 13, Chrome.SoftText),
                Cursor = new Cursor(StandardCursorType.Arrow),
                Width = 24,
                Height = 22,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Focusable = false,
                [ToolTip.TipProperty] = "Options du gabarit"
            };
            DockPanel.SetDock(button, Dock.Right);
            var gabaritRef = gabarit;
            button.Click += delegate
            {
                var menu = new ContextMenu { PlacementTarget = button };
                var export = new MenuItem { Header = "Exporter (.marag)…" };
                export.Click += delegate
                { var h = ExportTemplateRequested; if (h != null) h(gabaritRef); };
                menu.Items.Add(export);
                var copy = new MenuItem { Header = "Copier vers un autre livre…" };
                copy.Click += delegate
                { var h = CopyTemplateRequested; if (h != null) h(gabaritRef); };
                menu.Items.Add(copy);
                var duplicate = new MenuItem { Header = "Dupliquer" };
                duplicate.Click += delegate
                { var h = DuplicateTemplateRequested; if (h != null) h(gabaritRef); };
                menu.Items.Add(duplicate);
                menu.Items.Add(new Separator());
                var delete = new MenuItem { Header = "Envoyer à la corbeille", Foreground = BinderView.SoftDeleteInk }; // suppression douce, en orange (29/09)
                delete.Click += delegate
                { var h = DeleteRequested; if (h != null) h(gabaritRef); };
                menu.Items.Add(delete);
                Ui.ShowMenu(menu, button); // une cible, sinon Avalonia lève (28/09)
            };
            return button;
        }

        private Control BuildTemplateActions()
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 4, 8, 4)
            };
            // « Nouveau gabarit » est le bouton principal de l'onglet
            // Gabarits & Format (22/09).
            var create = Buttons.IconText("plus-bold", "Nouveau gabarit…",
                null, Buttons.Bar, Buttons.Look.Primary);
            create.Margin = new Thickness(0, 0, 8, 0);
            create.Click += delegate
            { var h = NewTemplateRequested; if (h != null && _folder != null) h(_folder); };
            panel.Children.Add(create);
            var import = Buttons.IconText("file-arrow-down-bold", "Importer…", "(.marag ou .usgab)", Buttons.Bar, Buttons.Look.Outline);
            import.Click += delegate
            { var h = ImportTemplateRequested; if (h != null && _folder != null) h(_folder); };
            panel.Children.Add(import);
            return panel;
        }

        /// <summary>« Nouveau document » + flèche (livres) : le bouton crée un
        /// document en fin de liste ; la flèche déroule les pages extra —
        /// liminaires, table des matières, page éditeur, page de soutien.</summary>
        private void BuildDocumentActions()
        {
            var create = new Button
            {
                Content = "Nouveau document",
                Padding = new Thickness(8, 3, 8, 3),
                [ToolTip.TipProperty] = "Ajouter un document à la fin du livre"
            };
            create.Click += delegate { RequestNewDocument(null); };
            _documentActions.Children.Add(create);
            var arrow = new Button
            {
                Content = Icons.Make("caret-down-bold", 11, Chrome.SoftText),
                Width = 22,
                Padding = new Thickness(0, 3, 0, 3),
                Margin = new Thickness(2, 0, 0, 0),
                [ToolTip.TipProperty] = "Liminaires, pages de fin, annexes…"
            };
            arrow.Click += delegate { OpenExtraMenu(arrow, null); };
            _documentActions.Children.Add(arrow);
        }

        /// <summary>Le menu des pages extra d'une section (b49) — liminaires,
        /// pages de fin ou annexes ; section null = les trois à la suite (la
        /// flèche de « Nouveau document »). Chaque page se place d'elle-même
        /// dans le livre selon sa section, puis se déplace librement.</summary>
        private void OpenExtraMenu(Control anchor, string section)
        {
            var menu = new ContextMenu { PlacementTarget = anchor };
            if (section == null)
            {
                // Partie : un dossier purement indicatif — la compilation et
                // les folios l'ignorent, le corkboard l'affiche en boîte.
                AddExtraEntry(menu, "Dossier (partie)", "folder",
                    "Sans effet sur la compilation ni les folios");
                menu.Items.Add(new Separator());
            }
            if (section == null || section == ExtraPages.SectionFront)
            {
                if (section == null) menu.Items.Add(new MenuItem { Header = "Liminaires", IsEnabled = false });
                AddExtraEntry(menu, "Page vierge", ExtraPages.KindBlank,
                    null);
                AddExtraEntry(menu, "Pages de titre", ExtraPages.KindTitle,
                    null);
                AddExtraEntry(menu, "Dédicace", ExtraPages.KindDedication,
                    null);
                AddExtraEntry(menu, "Épigraphe", ExtraPages.KindEpigraph,
                    null);
                AddExtraEntry(menu, "Préface ou avant-propos", ExtraPages.KindPreface,
                    null);
                AddExtraEntry(menu, "Note de l'auteur", ExtraPages.KindAuthorNote,
                    null);
                AddExtraEntry(menu, "Page de direction d'anthologie", ExtraPages.KindDirection,
                    null);
                AddExtraEntry(menu, "Page d'avertissement", ExtraPages.KindWarning,
                    null);
                AddExtraEntry(menu, "Table des matières", ExtraPages.KindToc,
                    null);
                AddExtraEntry(menu, "Page éditeur", ExtraPages.KindPublisher,
                    null);
                AddExtraEntry(menu, "Page soutien", ExtraPages.KindSupport,
                    null);
            }
            if (section == null || section == ExtraPages.SectionBack)
            {
                if (section == null) { menu.Items.Add(new Separator()); menu.Items.Add(new MenuItem { Header = "Pages de fin", IsEnabled = false }); }
                AddExtraEntry(menu, "Page vierge", ExtraPages.KindBlankBack,
                    null);
                AddExtraEntry(menu, "Postface", ExtraPages.KindPostface,
                    null);
                AddExtraEntry(menu, "Remerciements", ExtraPages.KindThanks,
                    null);
                AddExtraEntry(menu, "À propos de l'auteur", ExtraPages.KindAboutAuthor,
                    null);
                AddExtraEntry(menu, "Table des matières", ExtraPages.KindTocBack,
                    null);
                AddExtraEntry(menu, "Achevé d'imprimer", ExtraPages.KindColophon,
                    null);
            }
            if (section == null || section == ExtraPages.SectionAnnex)
            {
                if (section == null) { menu.Items.Add(new Separator()); menu.Items.Add(new MenuItem { Header = "Annexes", IsEnabled = false }); }
                AddExtraEntry(menu, "Annexe vierge", ExtraPages.KindBlankAnnex,
                    null);
                AddExtraEntry(menu, "Glossaire", ExtraPages.KindGlossary,
                    null);
                if (Profiles.Enabled(Profiles.Sheets)) // l'index vient des fiches (1.1.0)
                    AddExtraEntry(menu, "Index des personnages et des lieux", ExtraPages.KindIndex,
                        null);
                AddExtraEntry(menu, "Chronologie", ExtraPages.KindChronology,
                    null);
                AddExtraEntry(menu, "Bibliographie", ExtraPages.KindBibliography,
                    null);
                AddExtraEntry(menu, "Notes de fin", ExtraPages.KindEndnotes,
                    null);
                AddExtraEntry(menu, "Cartes et illustrations", ExtraPages.KindIllustrations,
                    null);
                AddExtraEntry(menu, "Table des illustrations", ExtraPages.KindFigures,
                    "La liste des images du livre qui ont une légende, avec leur numéro de figure et leur page — rebâtie d'après le livre");
            }
            Ui.ShowMenu(menu, anchor); // une cible, sinon Avalonia lève (28/09)
        }

        private void AddExtraEntry(ContextMenu menu, string label, string kind, string tip)
        {
            var entry = new MenuItem { Header = label, [ToolTip.TipProperty] = tip };
            var kindRef = kind;
            entry.Click += delegate { RequestNewDocument(kindRef); };
            menu.Items.Add(entry);
        }

        private void RequestNewDocument(string kind)
        {
            var handler = NewDocumentRequested;
            if (handler != null && _folder != null) handler(_folder, kind);
        }

        private Control BuildCard(BinderItem item)
        {
            var selected = _selected.Contains(item.Id);
            // Un livre à couverture (30/09) : la tuile EST le livre, vu de face.
            var cover = item.Kind == ItemKind.Book && _project != null ? _project.FindImage(item.ImageId) : null;
            var coverSource = cover == null ? null : MediaView.TryImage(cover.Bytes, 320);
            if (coverSource != null)
            {
                // Une CARTE comme les autres (03/10) : fond, coins ronds,
                // liseré de sélection et ombre de survol sur le même élément,
                // autour de la couverture ET du titre avec son ⋮.
                var mockup = new Border
                {
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Width = 210,
                    Background = Skin.TileGround(),
                    BorderBrush = selected ? (IBrush)Chrome.Accent : Chrome.Border,
                    BorderThickness = new Thickness(selected ? 2 : 1),
                    CornerRadius = new CornerRadius(8),
                    Margin = new Thickness(selected ? 7 : 8), // épaisseur compensée
                    Padding = new Thickness(8, 10, 8, 8),
                    Tag = item,
                    [DragDrop.AllowDropProperty] = true,
                    Child = BuildBookMockup(item, coverSource)
                };
                WireCard(mockup, item);
                return mockup;
            }
            // La limite du texte dépassée (1.1.0) : le liseré ROUGE prime.
            var over = item.Kind == ItemKind.Text && LimitExceeded != null && LimitExceeded(item);
            var card = new Border
            {
                Width = 210,
                MinHeight = 130,
                Cursor = new Cursor(StandardCursorType.Hand), // la main sur toute carte (27/10, Rémi)
                Background = Skin.TileGround(),
                // La sélection et le liseré de divergence colorent la bordure ;
                // la couleur personnelle vit en dégradé dans la barre de titre.
                BorderBrush = over ? Chrome.Danger : selected ? (IBrush)Chrome.Accent : Chrome.Border,
                BorderThickness = new Thickness(selected || over ? 2 : 1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(selected || over ? 7 : 8), // épaisseur compensée
                Tag = item,
                [DragDrop.AllowDropProperty] = true
            };
            if (over) ToolTip.SetTip(card, "La limite du texte est dépassée");

            var layout = new DockPanel();

            var titleBar = new Border
            {
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(5, 5, 0, 0),
                Padding = new Thickness(10, 4, 4, 4)
            };
            if (item.CardColor != null)
            {
                // Couleur personnelle : dégradé plein sous le bouton ⋮ à
                // droite, fondu jusqu'à la moitié de la barre de titre.
                var accent = Ink.Parse(item.CardColor).ToColor();
                var fade = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative)
                };
                fade.GradientStops.Add(new GradientStop(
                    Color.FromArgb(0, accent.R, accent.G, accent.B), 0.5));
                fade.GradientStops.Add(new GradientStop(accent, 1.0));
                titleBar.Background = Skin.TileFade(accent) ?? fade; // série « Museum » : une tranche en S (24/11)
            }
            DockPanel.SetDock(titleBar, Dock.Top);
            var titleRow = new DockPanel();
            if (!item.IsCategory) titleRow.Children.Add(BuildCardMenu(item));
            var titleLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleLeft.Children.Add(ItemIcons.Render(item, 11, Chrome.SoftText));
            // Gabarit appliqué : l'icône blueprint teintée de sa couleur, le
            // nom du gabarit en infobulle.
            var gabarit = AppliedTemplate(item);
            if (gabarit != null)
            {
                var brush = gabarit.TemplateColor != null
                    ? (IBrush)new SolidColorBrush(Ink.Parse(gabarit.TemplateColor).ToColor())
                    : Chrome.SoftText;
                var badge = Icons.Make("blueprint-bold", 11, brush) as Control;
                if (badge != null)
                {
                    badge.VerticalAlignment = VerticalAlignment.Center;
                    badge.Margin = new Thickness(0, 0, 5, 0);
                    ToolTip.SetTip(badge, "Gabarit : " + gabarit.Title);
                    titleLeft.Children.Add(badge);
                }
            }
            // Un texte qui ne suit pas la mise en page du livre (22/09) : une
            // icône « danger » orange à côté du titre — le liseré orange de
            // la carte était trop discret.
            var enclosing = _folder == null ? null : _folder.EnclosingBook();
            var divergent = enclosing != null && enclosing.Book != null && item.Kind == ItemKind.Text
                && _project != null && !item.IsInsideOutOfBook() && Profiles.Enabled(Profiles.BookFormat) && IsDivergent(item); // le Hors-livre ne suit pas le gabarit (29/09) ; profil sans gabarits (1.1.0)
            if (divergent)
            {
                var warning = Icons.Make("warning-fill", 12, new SolidColorBrush(Color.FromRgb(230, 126, 34))) as Control;
                if (warning != null)
                {
                    warning.VerticalAlignment = VerticalAlignment.Center;
                    warning.Margin = new Thickness(0, 0, 5, 0);
                    ToolTip.SetTip(warning, "Ce document ne suit pas la mise en page du livre (clic droit > appliquer le gabarit du livre).");
                    titleLeft.Children.Add(warning);
                }
            }
            // Un chapitre qui finit sur une page impaire (18/10) : la pastille
            // d'enchaînement, la même que dans la Pile et sur « Unifier ».
            var oddEnd = enclosing != null && item.Kind == ItemKind.Text && ChapterOddEnd != null ? ChapterOddEnd(item) : 0;
            if (oddEnd > 0)
            {
                var flow = BinderView.FlowIcon(12);
                if (flow != null)
                {
                    flow.Margin = new Thickness(0, 0, 5, 0);
                    ToolTip.SetTip(flow, "Ce chapitre finit sur une page impaire (p. " + oddEnd + ") : un verso blanc suivra. Clic droit › Unifier ajoute cette page blanche à sa fin.");
                    titleLeft.Children.Add(flow);
                }
            }
            titleLeft.Children.Add(new TextBlock
            {
                Text = item.Title,
                Foreground = Chrome.Ink,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, // centré si la barre grandit (29/09)
                MaxWidth = 150 - (divergent ? 17 : 0) - (oddEnd > 0 ? 17 : 0)
            });
            titleRow.Children.Add(titleLeft);
            titleBar.Child = titleRow;
            layout.Children.Add(titleBar);

            var body = new StackPanel();

            // Pictures first: media thumbnail, or a sheet's main image.
            byte[] pictureBytes = null;
            if (item.Kind == ItemKind.Media && MediaView.IsImage(item.MediaExtension))
                pictureBytes = item.MediaBytes;
            else if ((item.Kind == ItemKind.Sheet || item.Kind == ItemKind.Text
                || item.Kind == ItemKind.Book) && _project != null)
            {
                var image = _project.FindImage(item.ImageId);
                if (image != null) pictureBytes = image.Bytes;
            }
            // L'image de tuile d'un écrit ou d'un livre (12/09) REMPLACE
            // l'extrait du texte et les notes ; la fiche garde image + notes.
            var imageOnly = false;
            if (pictureBytes != null)
            {
                var thumb = MediaView.TryImage(pictureBytes, 200);
                if (thumb != null)
                {
                    imageOnly = item.Kind == ItemKind.Text || item.Kind == ItemKind.Book;
                    body.Children.Add(new Image
                    {
                        Source = thumb,
                        Stretch = Stretch.Uniform,
                        MaxHeight = imageOnly ? 130 : 90,
                        Margin = new Thickness(8, 8, 8, imageOnly ? 8 : 0)
                    });
                }
            }

            // Card text, read-only: notes first; else the beginning of the text
            // for written documents; sheets without notes stay blank.
            var text = imageOnly ? "" : (item.Notes ?? "").Trim();
            if (item.Kind == ItemKind.Plan)
            {
                // Une carte de plan (batch 35) : sa couleur et son étendue.
                var columns = item.Plan == null ? 0 : item.Plan.Columns.Count;
                var bricks = 0;
                if (item.Plan != null) foreach (var column in item.Plan.Columns) bricks += column.Entries.Count;
                text = columns == 0 ? "Plan vide"
                    : columns + (columns > 1 ? " colonnes" : " colonne") + " · " + bricks + (bricks > 1 ? " briques" : " brique");
            }
            if (item.Kind == ItemKind.MindMap)
            {
                // Une tuile de carte mentale (22/09) : la vignette du module
                // (boîtes et liens en schéma) si le module est là, sur toute la
                // largeur de la carte comme une image de tuile, puis le compte
                // lu par Marabook lui-même — sans extrait des boîtes (27/10, Rémi).
                var summary = MindMaps.Inspect(item.MapBytes);
                var provider = MindMapModules.Provider;
                var thumbnail = provider == null || item.MapBytes == null ? null : provider.Thumbnail(item.MapBytes, 210 - 2 - 16, 96);
                if (thumbnail != null)
                {
                    thumbnail.Margin = new Thickness(8, 8, 8, 0);
                    body.Children.Add(thumbnail);
                }
                text = summary.Label;
                if (provider == null) text += "\n(module Mental-o absent : Préférences › DLC)";
            }
            if (text.Length == 0 && item.Kind == ItemKind.Text && !imageOnly)
            {
                text = item.Document.ToPlainText().Trim();
                if (text.Length > 220) text = text.Substring(0, 220).TrimEnd() + "…";
            }
            if (text.Length > 0)
                body.Children.Add(new TextBlock
                {
                    Text = text,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Chrome.SoftText,
                    FontSize = 12,
                    Padding = new Thickness(8),
                    MaxHeight = 150,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

            // LE DOS DE LA CARTE (skins « Museum », 26/11, Rémi) : une carte sans image, sans notes et sans extrait
            // — un document de Recherche, un dossier — restait vide ; elle montre son icône et ce qu'elle est.
            if (Skin.Museum && body.Children.Count == 0)
            {
                var back = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 16, 8, 10), Tag = "card-back" };
                var mark = ItemIcons.Render(item, 30, Chrome.FaintText) as Control;
                if (mark != null) { mark.HorizontalAlignment = HorizontalAlignment.Center; mark.Opacity = 0.8; back.Children.Add(mark); }
                var kind = item.IsCategory ? "Catégorie" : item.Kind == ItemKind.Folder ? "Dossier" : item.Kind == ItemKind.Sheet ? "Fiche" : item.Kind == ItemKind.Book ? "Livre"
                    : item.Kind == ItemKind.Media ? "Document" + (string.IsNullOrEmpty(item.MediaExtension) ? "" : " " + item.MediaExtension.TrimStart('.').ToUpperInvariant())
                    : item.Kind == ItemKind.Text ? "Écrit vierge" : item.Kind == ItemKind.Plan ? "Plan" : item.Kind == ItemKind.MindMap ? "Carte mentale" : "";
                if (kind.Length > 0) back.Children.Add(new TextBlock { Text = kind.ToUpper(System.Globalization.CultureInfo.CurrentCulture), Foreground = Chrome.FaintText, FontSize = 11, LetterSpacing = 1.4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 0) });
                body.Children.Add(back);
            }

            // Pied de carte : pastille d'état + compteur d'annotations.
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(10, 2, 10, 5)
            };
            if (item.Status != null && TextStatus.Label(item.Status).Length > 0)
            {
                footer.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(
                        Ink.Parse(TextStatus.ColorOf(item.Status)).ToColor()),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 1, 5, 0)
                });
                footer.Children.Add(new TextBlock
                {
                    Text = TextStatus.Label(item.Status),
                    Foreground = Chrome.SoftText,
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                });
            }
            if (over)
                footer.Children.Add(new TextBlock
                {
                    Text = "Limite dépassée",
                    Foreground = Chrome.Danger,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0),
                    Tag = "over-limit" // sonde
                });
            // Un écrit dit sa place (b49) — Liminaire, Page de fin, Annexe — ou, dans le corps
            // du texte, qu'il n'est pas un chapitre (chapitrage du 02/12) ; un chapitre ne dit rien.
            var placeBadge = item.EnclosingBook() != null ? Chaptering.Badge(item) : null;
            if (placeBadge != null)
                footer.Children.Add(new TextBlock
                {
                    Tag = "chaptering-badge",
                    Text = placeBadge,
                    Foreground = Chrome.FaintText,
                    FontSize = 10,
                    FontStyle = FontStyle.Italic,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                });
            var annotationCount = item.Kind == ItemKind.Text
                ? item.Document.AnnotationOrder(false).Count : 0;
            if (annotationCount > 0)
            {
                footer.Children.Add(new Border
                {
                    Width = 5,
                    Height = 9,
                    CornerRadius = new CornerRadius(2.5),
                    Background = new SolidColorBrush(Color.FromRgb(0xC9, 0xA2, 0x27)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 1, 5, 0)
                });
                footer.Children.Add(new TextBlock
                {
                    Text = annotationCount + (annotationCount > 1 ? " annotations" : " annotation"),
                    Foreground = Chrome.SoftText,
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center,
                    [ToolTip.TipProperty] = "Annotations de révision dans ce document"
                });
            }
            if (footer.Children.Count > 0)
            {
                DockPanel.SetDock(footer, Dock.Bottom);
                layout.Children.Add(footer);
            }
            layout.Children.Add(body);

            card.Child = layout;
            WireCard(card, item);
            return card;
        }

        /// <summary>Le contenu de la tuile d'un livre à couverture (30/09) :
        /// la couverture seule avec son ombre portée (01/10 : plus de bloc de
        /// pages ni de dos) ; dessous, le titre et le ⋮. La sélection et
        /// l'ombre de survol sont celles de la carte qui l'entoure (03/10 —
        /// avant, un halo autour de la seule couverture).</summary>
        private Control BuildBookMockup(BinderItem item, Avalonia.Media.Imaging.Bitmap coverSource)
        {
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            var book = new Grid { Width = 156, Height = 216 };
            // La première de couverture seule, avec son ombre portée (01/10 :
            // plus de bloc de pages ni de dos — la couverture suffit).
            book.Children.Add(new Border
            {
                Width = 150, Height = 210,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(2, 5, 5, 2),
                ClipToBounds = true,
                Background = Chrome.CardBg,
                BoxShadow = new BoxShadows(new BoxShadow { OffsetX = 2, OffsetY = 6, Blur = 14, Color = Color.FromArgb(0x55, 0, 0, 0) }),
                Child = new Image { Source = coverSource, Stretch = Stretch.UniformToFill }
            });
            book.HorizontalAlignment = HorizontalAlignment.Center;
            book.Margin = new Thickness(0, 4, 0, 2);
            stack.Children.Add(book);
            var titleRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            titleRow.Children.Add(BuildCardMenu(item));
            titleRow.Children.Add(new TextBlock
            {
                Text = item.Title,
                FontWeight = FontWeight.SemiBold,
                FontSize = 13,
                Foreground = Chrome.Ink,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(24, 0, 0, 0) // l'équilibre du ⋮ à droite
            });
            stack.Children.Add(titleRow);
            return stack;
        }

        /// <summary>Les branchements communs d'une tuile : clic (sélection,
        /// double-clic = ouvrir), clic droit (options), glisser-déposer,
        /// soulèvement au survol.</summary>
        private void WireCard(Border card, BinderItem item)
        {
            card.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (e.GetCurrentPoint(card).Properties.IsMiddleButtonPressed) // clic molette : un nouvel onglet (1/11)
                {
                    e.Handled = true;
                    var tab = NewTabRequested;
                    if (tab != null) tab(item);
                    return;
                }
                _dragCandidate = item;
                _dragStart = e.GetPosition(this);
                if (e.ClickCount == 2)
                {
                    // Le double-clic ouvre (document comme livre).
                    _dragCandidate = null;
                    e.Handled = true;
                    var handler = Navigate;
                    if (handler != null) handler(item);
                }
            };
            // Le clic simple SÉLECTIONNE (Ctrl = multi) — il n'ouvre plus.
            card.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) {
                if (e.InitialPressMouseButton != MouseButton.Left) return; // le droit ne touche pas à la sélection (1.0.3)
                if (_dragCandidate != item) return; // un glisser est parti
                _dragCandidate = null;
                if ((e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift && !Ui.HasCommand(e.KeyModifiers) && RangeSelect(item.Id))
                {
                    // MAJ+clic (1.0.5) : la plage entre l'ancre et la carte.
                }
                else if (Ui.HasCommand(e.KeyModifiers))
                {
                    if (!_selected.Remove(item.Id)) _selected.Add(item.Id);
                    _anchorId = item.Id;
                }
                else
                {
                    _selected.Clear();
                    _selected.Add(item.Id);
                    _anchorId = item.Id;
                }
                AnnounceSelection(_selected.Contains(item.Id) ? item : null);
            };
            // Clic droit : les mêmes options que le bouton ⋮ (batch 28). Une
            // carte divergente garde son ContextMenu propre (« appliquer le
            // gabarit du livre »), qui prime.
            if (!item.IsCategory)
                card.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
                {
                    if (e.InitialPressMouseButton != MouseButton.Right) return;
                    _dragCandidate = null;
                    if (card.ContextMenu != null) return;
                    // Sur une carte HORS de la sélection : elle devient la
                    // sélection ; sur une sélection multiple : le menu du lot (1.0.3).
                    if (!_selected.Contains(item.Id)) { _selected.Clear(); _selected.Add(item.Id); AnnounceSelection(item); }
                    var menu = _selected.Count > 1 && BatchMenuProvider != null ? BatchMenuProvider(SelectedItems()) : null;
                    if (menu == null) menu = BuildCardOptionsMenu(item);
                    menu.Placement = PlacementMode.Pointer;
                    // Avalonia exige une CIBLE de placement, même au pointeur :
                    // Open() sans cible = ArgumentNullException, et le clic
                    // droit sur une carte emportait l'application (28/09).
                    Ui.ShowMenu(menu, card);
                    e.Handled = true;
                };
            card.PointerMoved += OnCardMouseMove;
            card.AddHandler(DragDrop.DragOverEvent, delegate(object sender, DragEventArgs e)
            {
                if (FilesOver(e)) return;
                e.DragEffects = e.Data.Contains("MarabookCard")
                    ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
                if (e.DragEffects == DragDropEffects.Move) ShowDropBar(card, false);
            });
            card.AddHandler(DragDrop.DropEvent, delegate(object sender, DragEventArgs e) { DropOnCard(item, e); });

            // Inside a book: a document that strays from the gabarit gets a
            // warning tint and the fix in its context menu.
            var book = _folder == null ? null : _folder.EnclosingBook();
            if (book != null && book.Book != null && item.Kind == ItemKind.Text
                && _project != null)
            {
                // « Appliquer le gabarit du livre » vit dans le menu commun de
                // la carte (14/09) ; l'alerte est l'icône du titre (22/09).
            }
            TileFrame.Dress(card); // « Ascension », lot 2 : la double bordure des tuiles
            CardLift.Attach(card); // soulèvement au survol (b35)
        }

        // ------------------------------------------------------- drag reorder

        private void OnCardMouseMove(object sender, PointerEventArgs e)
        {
            if (_dragCandidate == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            var position = e.GetPosition(this);
            if (Math.Abs(position.X - _dragStart.X) < 4.0 &&
                Math.Abs(position.Y - _dragStart.Y) < 4.0) return;
            var dragged = _dragCandidate;
            _dragCandidate = null;
            DragDrop.DoDragDrop(e, Ui.DataOf("MarabookCard", dragged.Id), DragDropEffects.Move);
        }

        /// <summary>Des fichiers du système survolent le tableau : Copie si la
        /// coquille les prend (Écrits, Recherche et leurs dossiers), sinon rien.</summary>
        private bool FilesOver(DragEventArgs e)
        {
            if (!e.Data.Contains(DataFormats.Files)) return false;
            e.DragEffects = AcceptsFiles ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            HideDropBar();
            return true;
        }

        private bool AcceptsFiles
        {
            get
            {
                if (_folder == null || FilesDropped == null) return false;
                var key = _folder.RootCategory().CategoryKey;
                return key == Project.KeyWritings || key == Project.KeyResearch;
            }
        }

        /// <summary>Le dépôt de fichiers du système dans « container » : vrai
        /// si l'événement portait des fichiers (traité, même refusé).</summary>
        private bool DropFiles(BinderItem container, DragEventArgs e)
        {
            if (!e.Data.Contains(DataFormats.Files)) return false;
            e.Handled = true;
            HideDropBar();
            if (!AcceptsFiles || container == null) return true;
            var paths = Ui.DroppedPaths(e.Data);
            if (paths == null) return true;
            var handler = FilesDropped;
            if (handler != null) handler(container, paths);
            return true;
        }

        private void OnBoardDragOver(object sender, DragEventArgs e)
        {
            if (FilesOver(e)) return;
            e.DragEffects = e.Data.Contains("MarabookCard") ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
            // Espace vide : le dépôt enverra la carte en fin de liste.
            if (e.DragEffects == DragDropEffects.Move)
            {
                var last = LastCard();
                if (last != null) ShowDropBar(last, true);
            }
        }

        private void DropOnCard(BinderItem target, DragEventArgs e)
        {
            // Des fichiers sur une carte : dans son conteneur (un livre ou un
            // dossier visé les reçoit lui-même).
            if (DropFiles(target.CanHaveChildren ? target : target.Parent, e)) return;
            HideDropBar();
            var dragged = FindChild((string)e.Data.Get("MarabookCard"));
            if (dragged == null || dragged == target
                || target.IsDescendantOf(dragged)) return;
            // Le dépôt insère AVANT la carte visée, dans SON parent — une carte
            // d'une partie se réordonne dans la partie, une carte externe y entre.
            var parent = target.Parent;
            var index = parent.Children.IndexOf(target);
            var oldIndex = dragged.Parent == parent ? parent.Children.IndexOf(dragged) : -1;
            if (oldIndex >= 0 && oldIndex < index) index--;
            if (oldIndex == index && dragged.Parent == parent) { e.Handled = true; return; }
            _history.Run(new MoveItemAction(dragged, parent, index));
            Rebuild();
            var handler = Changed;
            if (handler != null) handler();
            e.Handled = true;
        }

        private void OnBoardDrop(object sender, DragEventArgs e)
        {
            if (DropFiles(_folder, e)) return; // fichiers du système : dans le dossier affiché
            HideDropBar();
            var dragged = FindChild((string)e.Data.Get("MarabookCard"));
            if (dragged == null || _folder.IsDescendantOf(dragged)) return;
            // Espace vide : en fin de liste du tableau (une carte d'une partie
            // en SORT).
            var newIndex = dragged.Parent == _folder
                ? _folder.Children.Count - 1 : -1;
            if (dragged.Parent == _folder
                && _folder.Children.IndexOf(dragged) == newIndex) return;
            _history.Run(new MoveItemAction(dragged, _folder, newIndex));
            Rebuild();
            var handler = Changed;
            if (handler != null) handler();
            e.Handled = true;
        }

        /// <summary>Retrouve un élément par id parmi les DESCENDANTS du dossier
        /// affiché (les cartes des parties comprises).</summary>
        private BinderItem FindChild(string id)
        {
            if (_folder == null || id == null) return null;
            return FindIn(_folder, id);
        }

        private static BinderItem FindIn(BinderItem parent, string id)
        {
            foreach (var child in parent.Children)
            {
                if (child.Id == id) return child;
                var nested = FindIn(child, id);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
