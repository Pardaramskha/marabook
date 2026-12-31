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

using Marabook.History;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>LA PAGE LIVRE (22/09) : six onglets (« Statistiques » le 27/11). « Textes » (icône
    /// document) : le corkboard des écrits et les boutons d'ajout de pages ;
    /// « Édition » (icône livre) : métadonnées, couverture, présentation —
    /// l'ancien panneau Métadonnées et l'ancien panneau Édition du rail
    /// fondus, sans accordéon ; « Gabarits &amp; Format » (icône gabarit) :
    /// le format d'impression (format des pages, marges, fond perdu) et les
    /// gabarits de pages, « Nouveau gabarit » en bouton principal, et le
    /// calculateur d'impression (29/12 : tranche, couverture à plat, poids) ;
    /// « Styles » (icône style de caractère) : l'outil de gestion des styles
    /// à la portée du livre et le séparateur de texte du livre ;
    /// « Statistiques » (27/11) : mots, signes et pages de chaque texte, en
    /// liste ou en graphique ; « Publication » : Publier et la check-list
    /// (les tailles sont en tête de « Statistiques » depuis le 29/12).</summary>
    public class BookView : Grid
    {
        private readonly TabControl _tabs;
        private readonly CorkboardView _texts, _templates;
        private readonly BookEditionTab _edition;
        private readonly BookFormatPanel _format;
        private readonly BookPublicationTab _publication;
        // « Correction » et « Maquette prépresse » (31/12/2026, Rémi) : la correction du livre entier sans
        // passer par un texte, et le contrôle avant impression sorti de Publication.
        private readonly CorrectionPage _correction;
        private readonly BookPrepressTab _prepress;
        private readonly TabItem _correctionTab, _prepressTab;
        private readonly BookStatsTab _stats;
        private PrintCalculatorPanel _calculator; // le calculateur d'impression de « Gabarits & Format » (29/12)
        internal PrintCalculatorPanel CalculatorForProbe { get { return _calculator; } }
        private readonly StackPanel _stylesHost;
        private readonly TabItem _stylesTab, _statsTab, _publicationTab, _formatTab;
        private StylesPanel _stylesPanel; // le panneau de l'onglet Styles (sonde du profil)
        private BinderItem _item;
        private Project _project;
        private HistoryManager _history;
        private static int _lastTab; // l'onglet où l'on était, d'un livre à l'autre

        public event Action<BinderItem> Navigate;
        public event Action Changed;              // corkboard, métadonnées, format édités
        public event Action<BinderItem> ExportRequested;      // relais corkboard
        public event Action<BinderItem, int> SceneEditRequested; // le Tableau (21/11)
        public event Action<BinderItem, int> SceneOpenRequested;
        public void RefreshOutliner() { _texts.RefreshOutliner(); }
        internal CorkboardView TextsForProbe { get { return _texts; } }
        public event Action<BinderItem> DeleteRequested;
        public event Action<BinderItem> RenameRequested;      // (b43)
        public event Action<BinderItem, string[]> FilesDropped; // fichiers du système sur le tableau des textes (29/09)
        public event Action<BinderItem> CardSelected; // clic simple sur une tuile : le Général la montre (29/09)
        public event Action<List<BinderItem>> SelectionChanged; // la sélection multiple (1.0.3)
        public event Action<List<BinderItem>> DeleteManyRequested;
        public event Action<BinderItem, bool> CardImageRequested; // image de tuile / couverture : (élément, retirer)
        public event Action<List<BinderItem>> ApplyTemplateRequested;
        public event Action<List<BinderItem>> ChapteringRequested; // « Chapitrage & Pagination… » (02/12)
        public event Action<BinderItem> NewTemplateRequested;    // book
        public event Action<BinderItem> ExportTemplateRequested; // gabarit
        public event Action<BinderItem> ImportTemplateRequested; // book
        public event Action<BinderItem> CopyTemplateRequested;   // gabarit
        public event Action<BinderItem> DuplicateTemplateRequested; // gabarit (30/09)
        public event Action<BinderItem, string> NewDocumentRequested; // livre, sorte extra
        public event Action<BinderItem> PublishRequested;        // « Publier… »
        public event Action<BinderItem> EpubRequested;           // « Créer un EPUB… » (22/09)
        public event Action StylesChanged;                       // l'onglet Styles a édité la feuille
        public event Action<BinderItem, int> OpenParagraphRequested; // le contrôle avant impression : « Y aller » (2.2.0)
        /// <summary>La mise en pages d'un écrit pour le contrôle avant impression (2.2.0, lot 9).</summary>
        public Func<BinderItem, Marabook.Print.Composition> ComposeText
        {
            get { return _prepress.ComposeText; }
            set { _prepress.ComposeText = value; }
        }
        /// <summary>La page Correction de ce livre : la coquille la branche comme celle des Outils.</summary>
        public CorrectionPage Correction { get { return _correction; } }
        /// <summary>Les écrits que la correction du livre lit : ceux de ce livre, dans l'ordre de la Pile.</summary>
        public List<BinderItem> CorrectionTexts()
        {
            var texts = new List<BinderItem>();
            if (_project == null || _item == null) return texts;
            foreach (var item in _project.TextsIn(_item))
                if (item.Kind == ItemKind.Text && item.Document != null && !item.IsDescendantOf(_project.Trash) && !ProofScope.IsExcluded(item)) texts.Add(item);
            return texts;
        }
        /// <summary>Les écrits de ce livre exclus de ses relevés (clic droit › « Exclure des relevés de correction »).</summary>
        public int CorrectionExcluded()
        {
            return _project == null || _item == null ? 0 : ProofScope.ExcludedCount(_item, _project.TextsIn(_item));
        }

        public BookView()
        {
            Focusable = true; // reçoit le focus logique quand la vue s'affiche
            Skin.Ground(this); // Chrome.WindowBg, ou transparent sur le fond d'un skin (21/11)

            _tabs = new TabControl { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0) };

            _texts = new CorkboardView { BookTemplates = false };
            Wire(_texts);
            _tabs.Items.Add(Tab("document", "Textes", _texts));

            _edition = new BookEditionTab();
            _edition.Changed += delegate { RaiseChanged(); };
            _edition.Typed += delegate { var handler = EditionTyped; if (handler != null) handler(); };
            _edition.CoverRequested += delegate(BinderItem book, bool remove)
            { var h = CardImageRequested; if (h != null) h(book, remove); };
            _tabs.Items.Add(Tab("book-bold", "Édition", Scrolled(_edition)));

            var formatTab = new DockPanel();
            _format = new BookFormatPanel { Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0) };
            _format.Changed += delegate
            {
                if (_calculator != null && _item != null) _calculator.Load(_item, PageCounter); // le format ou le fond perdu : la couverture à plat suit
                _texts.Refresh(); // les icônes d'alerte des tuiles
                RaiseChanged();
            };
            var formatSection = new StackPanel();
            formatSection.Children.Add(BookPanelParts.Caption("Format d'impression", 0));
            formatSection.Children.Add(_format);
            // Contenu & Fichiers (18/10, 1.0.6) : l'avertissement d'enchaînement
            // des pages — un chapitre ou le livre qui finit sur une page impaire.
            formatSection.Children.Add(BookPanelParts.Caption("Contenu & Fichiers", 16));
            _flowWarnings = new CheckBox
            {
                Content = "Avertir des enchaînements de pages",
                Foreground = Chrome.Ink,
                IsChecked = true,
                Tag = "flow-warnings" // sonde
            };
            ToolTip.SetTip(_flowWarnings, "Signale un chapitre, ou le livre entier, qui finit sur une page impaire (un verso blanc suivra) : pastille dans la Pile et sur la tuile, « Unifier » au clic droit.");
            _flowWarnings.IsCheckedChanged += delegate
            {
                if (_syncingFlow || _item == null || _item.Book == null) return;
                var on = _flowWarnings.IsChecked == true;
                if (_item.Book.FlowWarnings == on) return;
                _item.Book.FlowWarnings = on;
                _texts.Refresh(); // les pastilles des tuiles
                RefreshCountingTab();
                RaiseChanged(); // la Pile et le fichier
            };
            formatSection.Children.Add(_flowWarnings);
            formatSection.Children.Add(new TextBlock
            {
                Text = "Un chapitre qui finit sur une page impaire laisse un verso blanc ; un livre qui finit sur une page impaire a un nombre de pages impair. « Unifier » (clic droit sur le chapitre signalé) ajoute la page blanche à sa fin.",
                Foreground = Chrome.SoftText,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            // LE CALCULATEUR D'IMPRESSION (29/12, Rémi), cerclé du bleu des outils : la tranche, la
            // couverture à plat, le poids — d'après le papier et la reliure.
            _calculator = new PrintCalculatorPanel { Margin = new Thickness(0, 16, 0, 0), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
            formatSection.Children.Add(_calculator);
            formatSection.Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 0);
            _format.Margin = new Thickness(0);
            // Le format, le calculateur puis les gabarits défilent ENSEMBLE (29/12) : l'onglet a grandi,
            // le tableau des gabarits garde au moins de quoi montrer ses tuiles.
            _templates = new CorkboardView { BookTexts = false, TemplateActionsElsewhere = true, MinHeight = 320 };
            Wire(_templates);
            var formatColumn = new StackPanel();
            formatColumn.Children.Add(formatSection);
            formatColumn.Children.Add(_templates);
            formatTab.Children.Add(Scrolled(formatColumn));
            _formatTab = Tab("blueprint-bold", "Gabarits & Format", formatTab);
            _tabs.Items.Add(_formatTab);

            _stylesHost = new StackPanel { Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 24) };
            _stylesTab = Tab("text-a-underline-bold", "Styles", Scrolled(_stylesHost));
            _tabs.Items.Add(_stylesTab);

            // « Statistiques » (27/11, 2.0.0), entre Styles et Publication :
            // mots, signes et pages de chaque texte, en liste ou en graphique.
            _stats = new BookStatsTab();
            _stats.Changed += RaiseChanged; // un texte écarté du graphique : le fichier
            _statsTab = Tab("calculator-fill", "Statistiques", Scrolled(_stats));
            _tabs.Items.Add(_statsTab);

            // « Correction » : la page des Outils, posée ici et bornée à ce livre. Elle ne lit le livre
            // qu'à l'affichage de l'onglet.
            _correction = new CorrectionPage(null, true);
            _correction.Texts = CorrectionTexts;
            _correction.ExcludedCount = CorrectionExcluded;
            _correctionTab = Tab("check-square-bold", "Correction", _correction);
            _tabs.Items.Add(_correctionTab);

            _prepress = new BookPrepressTab();
            _prepress.OpenParagraphRequested += delegate(BinderItem text, int paragraph)
            { var h = OpenParagraphRequested; if (h != null) h(text, paragraph); };
            _prepress.PrintDismissedChanged += delegate { var h = Changed; if (h != null) h(); };
            _prepressTab = Tab("printer-bold", BookPrepressTab.Label, Scrolled(_prepress));
            _tabs.Items.Add(_prepressTab);

            _publication = new BookPublicationTab();
            _publication.PublishRequested += delegate(BinderItem book)
            { var h = PublishRequested; if (h != null) h(book); };
            _publication.EpubRequested += delegate(BinderItem book)
            { var h = EpubRequested; if (h != null) h(book); };
            _publicationTab = Tab("book-open-text-bold", "Publication", Scrolled(_publication));
            _tabs.Items.Add(_publicationTab);

            _tabs.SelectionChanged += delegate(object sender, SelectionChangedEventArgs e)
            {
                if (!ReferenceEquals(e.Source, _tabs)) return;
                _lastTab = _tabs.SelectedIndex;
                RefreshCountingTab();
                ShowBanner();
            };
            BuildBanners();
            var frame = new DockPanel();
            DockPanel.SetDock(_bannerHost, Dock.Top);
            frame.Children.Add(_bannerHost);
            frame.Children.Add(_tabs);
            Children.Add(frame);
        }

        // ============================================================ le bandeau (01/12/2026)

        // LE BANDEAU DU LIVRE RESTE EN HAUT (01/12/2026, Rémi) : au-dessus des onglets, jamais glissé entre
        // deux sections d’un onglet. Ses actions suivent l’onglet : « Textes » garde les siennes (filtres,
        // Curation, « Nouveau ▾ ») ; « Gabarits & Format » : « Nouveau gabarit… », « Importer… » ;
        // « Publication » : « Publier… », « Créer un EPUB… » ; les autres onglets : le titre seul.
        private readonly Grid _bannerHost = new Grid();
        private ViewBanner _textsBanner, _formatBanner, _publicationBanner, _plainBanner;

        private void BuildBanners()
        {
            _textsBanner = _texts.TakeBanner();
            _templates.TakeBanner(); // le tableau des gabarits n’a plus de bandeau à lui
            _plainBanner = new ViewBanner();

            _formatBanner = new ViewBanner();
            var create = Buttons.IconText("plus-bold", "Nouveau gabarit…", null, Buttons.Bar, Buttons.Look.Primary);
            create.Tag = "book-new-template";
            create.Click += delegate { var h = NewTemplateRequested; if (h != null && _item != null) h(_item); };
            var import = Buttons.IconText("file-arrow-down-bold", "Importer…", "(.marag ou .usgab)", Buttons.Bar, Buttons.Look.Outline);
            import.Tag = "book-import-template";
            import.Click += delegate { var h = ImportTemplateRequested; if (h != null && _item != null) h(_item); };
            var formatActions = new StackPanel { Orientation = Orientation.Horizontal };
            formatActions.Children.Add(create);
            formatActions.Children.Add(import);
            ViewBanner.Adopt(formatActions); // le principal en dernier, contre le bord droit
            _formatBanner.Actions.Children.Add(formatActions);

            _publicationBanner = new ViewBanner();
            ViewBanner.Adopt(_publication.Actions);
            _publicationBanner.Actions.Children.Add(_publication.Actions);

            foreach (var banner in new[] { _textsBanner, _formatBanner, _publicationBanner, _plainBanner })
                _bannerHost.Children.Add(banner);
            ShowBanner();
        }

        /// <summary>Le bandeau de l’onglet montré ; un seul à la fois, tous de même hauteur.</summary>
        private void ShowBanner()
        {
            if (_plainBanner == null) return;
            var selected = _tabs.SelectedItem;
            var shown = _tabs.SelectedIndex <= 0 ? _textsBanner
                : selected == _formatTab ? _formatBanner
                : selected == _publicationTab ? _publicationBanner
                : _plainBanner;
            foreach (var banner in new[] { _textsBanner, _formatBanner, _publicationBanner, _plainBanner })
                banner.IsVisible = ReferenceEquals(banner, shown);
        }

        /// <summary>Sonde : le bandeau montré, et où il se tient.</summary>
        internal ViewBanner BannerForProbe
        {
            get
            {
                foreach (var child in _bannerHost.Children)
                {
                    var banner = child as ViewBanner;
                    if (banner != null && banner.IsVisible) return banner;
                }
                return null;
            }
        }
        internal Control TabsForProbe { get { return _tabs; } }

        /// <summary>Les onglets qui COMPTENT (pages, signes) ne se refont qu'à
        /// l'écran : Statistiques et Publication.</summary>
        private void RefreshCountingTab()
        {
            if (_tabs.SelectedItem == _publicationTab) _publication.Refresh();
            else if (_tabs.SelectedItem == _correctionTab) { if (_item != null) _correction.Load(_project, _item); }
            else if (_tabs.SelectedItem == _statsTab) _stats.Refresh();
            else if (_tabs.SelectedItem == _formatTab) _calculator.RefreshPages(); // le nombre de pages du livre, pour le calculateur
        }

        /// <summary>Un onglet du livre : l'en-tête (icône + libellé) suit la
        /// sélection — BLANC sur la pastille d'accent quand il est actif
        /// (22/09), encre sinon. Icons.Label fige sa couleur, le déclencheur
        /// du thème ne peut pas l'atteindre : l'en-tête est refait.</summary>
        private static TabItem Tab(string icon, string label, Control content)
        {
            var item = new TabItem
            {
                Header = Icons.Label(icon, label, 13, Chrome.Ink),
                Content = content,
                Tag = label // le tutoriel choisit un onglet par son libellé (29/10)
            };
            Action sync = delegate
            {
                item.Header = Icons.Label(icon, label, 13, item.IsSelected ? Skin.ChosenTabInk() : Chrome.Ink);
            };
            item.PropertyChanged += delegate(object sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == TabItem.IsSelectedProperty) sync(); };
            item.Loaded += delegate { sync(); };
            return item;
        }

        private static ScrollViewer Scrolled(Control content)
        {
            return new ScrollViewer
            {
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                [ScrollViewer.HorizontalScrollBarVisibilityProperty] = ScrollBarVisibility.Disabled,
                Content = content
            };
        }

        /// <summary>Les deux corkboards (textes, gabarits) relaient les mêmes événements.</summary>
        private void Wire(CorkboardView corkboard)
        {
            corkboard.Navigate += delegate(BinderItem item)
            {
                var handler = Navigate;
                if (handler != null) handler(item);
            };
            corkboard.Changed += delegate
            {
                // Le gabarit appliqué depuis une carte : l'alerte de Gabarit &
                // Format et la check-list de Publication suivent (30/09).
                _format.RefreshAlert();
                RefreshCountingTab();
                RaiseChanged();
            };
            corkboard.ExportRequested += delegate(BinderItem item)
            { var h = ExportRequested; if (h != null) h(item); };
            corkboard.SceneEditRequested += delegate(BinderItem item, int scene)
            { var h = SceneEditRequested; if (h != null) h(item, scene); };
            corkboard.SceneOpenRequested += delegate(BinderItem item, int paragraph)
            { var h = SceneOpenRequested; if (h != null) h(item, paragraph); };
            corkboard.DeleteRequested += delegate(BinderItem item)
            { var h = DeleteRequested; if (h != null) h(item); };
            corkboard.RenameRequested += delegate(BinderItem item)
            { var h = RenameRequested; if (h != null) h(item); };
            corkboard.CardImageRequested += delegate(BinderItem item, bool remove)
            { var h = CardImageRequested; if (h != null) h(item, remove); };
            corkboard.ApplyTemplateRequested += delegate(List<BinderItem> items)
            { var h = ApplyTemplateRequested; if (h != null) h(items); };
            corkboard.ChapteringRequested += delegate(List<BinderItem> items)
            { var h = ChapteringRequested; if (h != null) h(items); };
            corkboard.NewTemplateRequested += delegate(BinderItem book)
            { var h = NewTemplateRequested; if (h != null) h(book); };
            corkboard.ImportTemplateRequested += delegate(BinderItem book)
            { var h = ImportTemplateRequested; if (h != null) h(book); };
            corkboard.ExportTemplateRequested += delegate(BinderItem gabarit)
            { var h = ExportTemplateRequested; if (h != null) h(gabarit); };
            corkboard.CopyTemplateRequested += delegate(BinderItem gabarit)
            { var h = CopyTemplateRequested; if (h != null) h(gabarit); };
            corkboard.DuplicateTemplateRequested += delegate(BinderItem gabarit)
            { var h = DuplicateTemplateRequested; if (h != null) h(gabarit); };
            corkboard.NewDocumentRequested += delegate(BinderItem book, string kind)
            { var h = NewDocumentRequested; if (h != null) h(book, kind); };
            corkboard.CardSelected += delegate(BinderItem item)
            { var h = CardSelected; if (h != null) h(item); };
            corkboard.SelectionChanged += delegate(List<BinderItem> items)
            { var h = SelectionChanged; if (h != null) h(items); };
            corkboard.DeleteManyRequested += delegate(List<BinderItem> items)
            { var h = DeleteManyRequested; if (h != null) h(items); };
            // Fichiers du système (29/09) : le tableau des TEXTES seulement —
            // sur celui des gabarits, un document n'aurait pas de sens.
            if (corkboard.BookTexts)
                corkboard.FilesDropped += delegate(BinderItem container, string[] paths)
                { var h = FilesDropped; if (h != null) h(container, paths); };
        }

        // ============================================================ lifecycle

        public void Load(BinderItem book, HistoryManager history, Project project)
        {
            var sameBook = ReferenceEquals(_item, book);
            _item = book;
            _project = project;
            _history = history;
            if (book.Book == null)
            {
                book.Book = new BookInfo();
                Defaults.Seed(book.Book); // éditeur et collection par défaut (Préférences › Auteur)
            }
            _texts.Load(book, history, project);
            _templates.Load(book, history, project);
            // Les formulaires ne se resynchronisent JAMAIS pendant la frappe
            // (le curseur sauterait) : au changement de livre seulement.
            if (!sameBook)
            {
                _edition.Load(book, project);
                _format.Load(book, project);
            }
            else _format.Sync();
            _publication.Load(book, project, PageCounter);
            _prepress.Load(book, project);
            _stats.Load(book, project, PageCounter);
            _calculator.Load(book, PageCounter);
            _syncingFlow = true;
            _flowWarnings.IsChecked = book.Book.FlowWarnings;
            _syncingFlow = false;
            BuildStylesTab();
            foreach (var banner in new[] { _formatBanner, _publicationBanner, _plainBanner }) banner.SetItem(book);
            if (_tabs.SelectedIndex != _lastTab && _lastTab >= 0 && _lastTab < _tabs.Items.Count)
                _tabs.SelectedIndex = _lastTab;
            ApplyProfile();
            RefreshCountingTab();
        }

        // Sonde (1.1.0) : ce que le profil cache dans le livre.
        internal bool FormatTabShownForProbe { get { return _formatTab.IsVisible; } }
        internal bool EditionDetailsShownForProbe { get { return _edition.DetailsShownForProbe; } }
        internal bool ExtraPageButtonsShownForProbe { get { return _texts.ExtraPageButtonsShownForProbe; } }
        internal int StylesFacetCountForProbe { get { return _stylesPanel == null ? -1 : _stylesPanel.FacetCountForProbe; } }

        /// <summary>Le profil (1.1.0) : « Gabarits & Format » se cache (l'onglet
        /// reste dans la liste, les index des sondes et de _lastTab ne bougent
        /// pas), l'onglet Édition replie ses détails, la check-list se refait.</summary>
        public void ApplyProfile()
        {
            var format = Profiles.Enabled(Profiles.BookFormat);
            _formatTab.IsVisible = format;
            if (!format && _tabs.SelectedItem == _formatTab) _tabs.SelectedIndex = 0;
            ShowBanner();
            _edition.ApplyProfile();
            if (_item != null)
            {
                _texts.Refresh(); // les boutons de pages extra, les alertes de gabarit
                BuildStylesTab(); // les facettes PAO
                RefreshCountingTab();
            }
        }

        public void Clear()
        {
            _item = null;
            _texts.Clear();
            _templates.Clear();
            _edition.Clear();
            _format.Clear();
            _publication.Clear();
            _prepress.Clear();
            _correction.Stop();
            _stats.Clear();
            _calculator.Clear();
        }

        public bool ShowsItem(BinderItem item) { return _item == item; }

        /// <summary>Le menu de la Pile pour les tuiles du livre (14/09) — les
        /// épingles y manquaient : le livre a son propre corkboard.</summary>
        public Func<BinderItem, ContextMenu> MenuProvider
        {
            set { _texts.MenuProvider = value; _templates.MenuProvider = value; }
        }

        /// <summary>Le menu d'une sélection multiple (1.0.3), de la coquille.</summary>
        public Func<List<BinderItem>, ContextMenu> BatchMenuProvider
        {
            set { _texts.BatchMenuProvider = value; _templates.BatchMenuProvider = value; }
        }

        public void ClearSelection() { _texts.ClearSelection(); _templates.ClearSelection(); }

        /// <summary>Les cartes cochées du tableau montré (Textes ou Gabarits).</summary>
        public List<BinderItem> SelectedItems()
        {
            if (_texts.IsEffectivelyVisible) return _texts.SelectedItems();
            if (_templates.IsEffectivelyVisible) return _templates.SelectedItems();
            return new List<BinderItem>();
        }

        /// <summary>Le tableau des textes du livre (sonde).</summary>
        internal CorkboardView TextsBoard { get { return _texts; } }

        private CheckBox _flowWarnings;
        private bool _syncingFlow;

        /// <summary>L'enchaînement des pages (18/10) : relais vers les tuiles.</summary>
        public Func<BinderItem, int> ChapterOddEnd
        {
            get { return _texts.ChapterOddEnd; }
            set { _texts.ChapterOddEnd = value; _templates.ChapterOddEnd = value; }
        }

        /// <summary>La limite dépassée d'un écrit (1.1.0) : relais vers les tuiles.</summary>
        public Func<BinderItem, bool> LimitExceeded
        {
            set { _texts.LimitExceeded = value; }
        }

        /// <summary>Sonde : la case « Avertir des enchaînements de pages ».</summary>
        internal CheckBox FlowWarningsBoxForProbe { get { return _flowWarnings; } }
        internal BookPublicationTab PublicationForProbe { get { return _publication; } }
        internal BookPrepressTab PrepressForProbe { get { return _prepress; } }
        internal BookStatsTab StatsForProbe { get { return _stats; } }

        /// <summary>Relais du compteur de pages vers le corkboard du livre
        /// (tri « Pages » des filtres, batch 28) et la check-list.</summary>
        public Func<BinderItem, int> PageCounter
        {
            get { return _texts.PageCounter; }
            set { _texts.PageCounter = value; _templates.PageCounter = value; }
        }

        /// <summary>Redessine les cartes du livre (état/couleur édités dans
        /// l'inspecteur pendant que la vue est affichée) et la couverture.</summary>
        public void RefreshCards()
        {
            _texts.Refresh();
            _templates.Refresh();
            _edition.RefreshCover();
            _format.Sync();
        }

        /// <summary>L'onglet courant (les sondes) : 0 Textes … 4 Statistiques, 5 Correction, 6 Maquette prépresse, 7 Publication.</summary>
        /// <summary>Tutoriel (29/10) : l'onglet par son libellé (« Textes »,
        /// « Édition », « Gabarits & Format », « Styles », « Statistiques », « Correction », « Maquette prépresse », « Publication »).</summary>
        internal bool SelectTabForTutorial(string label)
        {
            foreach (var item in _tabs.Items)
            {
                var tab = item as TabItem;
                if (tab != null && (tab.Tag as string) == label) { _tabs.SelectedItem = tab; return true; }
            }
            return false;
        }

        internal Control TextsActionsForTutorial { get { return _texts.BookActionsForTutorial; } }

        public int SelectedTab
        {
            get { return _tabs.SelectedIndex; }
            set { _tabs.SelectedIndex = value; }
        }

        // ============================================================ styles (22/09)

        /// <summary>La feuille du projet a été remplacée (dialogue des styles,
        /// Préférences) : l'onglet Styles repart de la nouvelle — sinon il
        /// éditerait une feuille orpheline (revue 22/09).</summary>
        public void RefreshStyles()
        {
            BuildStylesTab();
        }

        /// <summary>L'onglet Styles : l'outil de gestion des styles sur la
        /// feuille du projet, à la portée de ce livre (les globaux et les
        /// siens), puis le séparateur de texte — le global, ou celui du livre
        /// s'il le remplace. Rebâti à chaque chargement : la feuille du projet
        /// peut avoir été remplacée par le dialogue des styles.</summary>
        private void BuildStylesTab()
        {
            _stylesHost.Children.Clear();
            if (_item == null || _project == null) return;
            var sheet = _project.Styles;
            _stylesHost.Children.Add(BookPanelParts.Caption("Styles de paragraphe", 0));
            _stylesHost.Children.Add(new TextBlock
            {
                Text = "Les styles globaux (Préférences) et ceux de ce livre ; un style neuf naît à la portée du livre, « Portée » en bas le change.",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
            var panel = new StylesPanel(sheet, StyleScopeContext.ForBook(_project, _item)) { Height = 400 };
            panel.Changed += delegate { RaiseStylesChanged(); };
            _stylesHost.Children.Add(panel);
            _stylesPanel = panel;

            _stylesHost.Children.Add(BookPanelParts.Caption("Séparateur de texte", 18));
            var separator = sheet.SeparatorFor(_item);
            var own = separator.Scope == ParagraphStyle.ScopeBook;
            var replace = new CheckBox
            {
                Content = "Ce livre remplace le séparateur global par le sien",
                IsChecked = own,
                Margin = new Thickness(0, 2, 0, 8)
            };
            var editor = new SeparatorEditor(separator) { IsEnabled = own };
            editor.Changed += delegate { RaiseStylesChanged(); };
            replace.Click += delegate
            {
                if (replace.IsChecked == true)
                {
                    var copy = sheet.SeparatorFor(null).Clone();
                    copy.Id = Guid.NewGuid().ToString("N");
                    copy.Name = "Séparateur — " + _item.Title;
                    copy.Scope = ParagraphStyle.ScopeBook;
                    copy.OwnerId = _item.Id;
                    sheet.Styles.Add(copy);
                    editor.Load(copy);
                    editor.IsEnabled = true;
                }
                else
                {
                    var mine = sheet.SeparatorFor(_item);
                    if (mine.Scope == ParagraphStyle.ScopeBook) sheet.Styles.Remove(mine);
                    editor.Load(sheet.SeparatorFor(_item));
                    editor.IsEnabled = false;
                }
                RaiseStylesChanged();
            };
            _stylesHost.Children.Add(replace);
            _stylesHost.Children.Add(new TextBlock
            {
                Text = own ? "Les séparateurs déjà insérés dans ce livre suivent ce format."
                    : "Le séparateur global (Préférences › Styles globaux) — en lecture, tant que ce livre ne le remplace pas.",
                Foreground = Chrome.SoftText,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
            _stylesHost.Children.Add(editor);
        }

        private void RaiseStylesChanged()
        {
            var handler = StylesChanged;
            if (handler != null) handler();
        }

        /// <summary>Une frappe dans l'onglet Édition (28/12) : voir BookEditionTab.Typed.</summary>
        public event Action EditionTyped;
        internal BookEditionTab EditionForProbe { get { return _edition; } }

        private void RaiseChanged()
        {
            var handler = Changed;
            if (handler != null) handler();
        }
    }
}
