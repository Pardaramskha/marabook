using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Platform.Storage;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;
using Profiles = Marabook.Settings.Profiles;

namespace Marabook.App
{
    /// <summary>L'éditeur d'écrits : le ruban, la barre de recherche, le
    /// panneau de correction et LA surface d'édition — les pages composées
    /// (ComposedView), qui écrivent directement dans le pivot. L'ancien
    /// RichTextBox (le « mode classique », gelé au batch 26) a été retiré le
    /// 13/09 : plus de Commit, le pivot est toujours le modèle vivant.
    /// L'annulation de texte est celle de la surface ; l'historique de la
    /// Pile est à part.</summary>
    public partial class EditorView : DockPanel
    {
        private StyleSheet _styles = StyleSheet.CreateDefault();
        private BinderItem _item;
        private Project _project; // image store; null until a project is loaded
        private PageSetup _pageSetup = new PageSetup();
        private bool _syncing;

        private ComposedView _composed;        // la surface d'édition (pages composées)
        private RulerView _rulerH, _rulerV;    // règles cm (Ctrl+R)
        private TextBox _trackingBox;          // champ d'approche (em/1000)
        // L'axe d'affichage (batch 26, lot B.2) : Pages / Brouillon / Calme —
        // même moteur, même pivot, seule la présentation change.
        private ToggleButton _pagesViewBtn, _draftViewBtn, _calmViewBtn;
        private bool _draftView;
        private double _zoom = 1.0;
        private bool _showMarks; // ¶ formatting marks

        public event Action<int> ZoomStepRequested; // +10 / -10 (percent)
        public event Action PageSetupChanged;       // edited from the Mise en page tab
        public event Action<int, int> PageInfoChanged; // caret page, page count

        /// <summary>Pages du livre précédant ce document (0 hors livre) :
        /// folio affiché et parité des marges miroir de la composition.</summary>
        public int FolioOffset;

        /// <summary>Les figures numérotées des écrits qui précèdent dans le livre (B3 bis, 05/12).</summary>
        public int FigureOffset;

        /// <summary>Décor en-tête/pied du document (fixé par la coquille à
        /// l'ouverture, recalculé après édition via le menu Gabarit).</summary>
        public PageDecor Decor;
        public event Action<bool> MarksToggled;     // ¶ button
        public event Action StylesRequested;        // « Gestion des styles » button

        private ComboBox _styleCombo, _sizeCombo;
        private FontPicker _fontCombo;          // le sélecteur de police partagé (0.50.0)
        private ToggleButton _smallCapsBtn;     // petites majuscules (0.50.0)
        private Popup _specialDrawer; // le tiroir des caractères spéciaux (0.50.0)
        private Button _specialButtonForProbe;
        /// <summary>Sonde (1/11) : le bouton et le tiroir des caractères spéciaux.</summary>
        internal Button SpecialButtonForProbe { get { return _specialButtonForProbe; } }
        internal Popup SpecialDrawerForProbe { get { return _specialDrawer; } }
        private bool _sizeArrowNav, _sizeDropDownChoice; // la taille : flèches sans ouvrir, choix dans la liste
        private string _lastAppliedFont;        // l'aperçu puis le choix définitif n'appliquent qu'une fois
        private ToggleButton _boldBtn, _italicBtn, _underBtn, _strikeBtn;
        private ToggleButton _alignLeft, _alignCenter, _alignRight, _alignJustify;
        private ToggleButton _bulletBtn, _numberBtn, _checkBtn;

        private Border _ribbonBar; // le ruban entier (masqué en mode calme)
        private bool _calm;

        /// <summary>Clic sur le bouton « Mode calme » du ruban.</summary>
        public event Action CalmRequested;
        public event Action LinkRequested;           // « Lien vers une fiche… » (onglet Insertion, b33)
        public event Action<bool> LexiconChanged;    // dictionnaire personnel modifié (portée projet = vrai)
        public event Action<BinderItem> PlanRequested; // « Plan » du ruban : ouvrir le plan de l'écrit (b35)
        /// <summary>Le plan dont une colonne est reliée à l'écrit, ou null — posé par la coquille.</summary>
        public Func<BinderItem, BinderItem> PlanLocator;
        private Button _planBtn;
        private Button _linkBtn; // « Lien vers une fiche » du ruban Insertion, masquable par le profil (1.1.0)

        private Border _searchBar;
        private TextBox _searchBox, _replaceBox;
        private CheckBox _caseCheck;
        private ToggleButton _wholeWordCheck; // le bouton « Mot » du rail, plus une case (29/11)
        private string _searchPrefill;        // la sélection posée dans le champ par Ctrl+F : pas de saut vers la première occurrence
        private PivotSearch.Match _searchCurrent; // résultat courant (composé)
        private TextBlock _searchInfo;

        private ToggleButton _annVisibleBtn; // « Visibles » de l'onglet Révision

        // ---- correction (batch 26) : le pilote, ses signalements, son panneau
        private readonly Correction.CheckerHost _checkHost = new Correction.CheckerHost();
        private DispatcherTimer _deferredTimer; // les réponses différées de la grammaire, une passe par battement (29/11)
        private const int DeferredPassMs = 400, ScrollRestMs = 250;
        private long _lastScrollTick;
        private int _deferredPasses;
        private Correction.SpellChecker _spellChecker; // null sans dictionnaire
        private readonly Correction.RepetitionChecker _repetitionChecker = new Correction.RepetitionChecker();
        // b45 : les verbes de dialogue (incises), et la racine des mots pour
        // les répétitions, les incises et le bilan (moteur d'orthographe).
        private readonly Correction.DialogueChecker _dialogueChecker = new Correction.DialogueChecker();
        private readonly Correction.FamiliarChecker _familiarChecker = new Correction.FamiliarChecker(); // le familier (1.0.5)
        private Func<string, string> _lemma;
        // La grammaire (batch 29) : le pont Grammalecte, PARESSEUX — le
        // processus Python ne démarre qu'au premier paragraphe vérifié, un
        // utilisateur qui n'active jamais la grammaire ne paie rien.
        private Correction.Grammalecte.GrammalecteBridge _grammarBridge;
        private Correction.Grammalecte.GrammarChecker _grammarChecker;
        // L'étage style morphologique et les synonymes (batch 44) : le MÊME
        // pont que la grammaire — adverbes en -ment, verbes ternes, et le
        // thésaurus servi à la demande (menu contextuel, panneau).
        private Correction.Grammalecte.StyleChecker _styleChecker;
        private Correction.Grammalecte.SynonymProvider _synonyms;
        // Les mots dont les synonymes viennent d'arriver, en attente de la
        // repeinture coalescée (sous _suggestGate).
        private readonly HashSet<string> _synonymArrivals = new HashSet<string>();
        private ToggleButton _corrDetailsBtn; // « Détails de correction » (b28)

        /// <summary>Le panneau des signalements vit À DROITE depuis le batch
        /// 28 (il remplace l'inspecteur quand il est ouvert) — la coquille
        /// l'héberge et écoute cette bascule.</summary>
        public event Action<bool> CorrectionPanelToggled; // vrai = demandé, faux = rendu
        public Control CorrectionPanel { get { return _corrBar; } }
        /// <summary>La case « Détails de correction » suit le panneau actif
        /// (batch 39) — posée par la coquille, jamais décidée ici.</summary>
        public bool CorrectionPanelChecked
        {
            set { if (_corrDetailsBtn != null) _corrDetailsBtn.IsChecked = value; }
        }
        /// <summary>Le nombre de signalements du pilote — la pastille du rail
        /// (batch 39) ; levé à chaque reconstruction de la liste.</summary>
        public event Action FindingsChanged;
        public int FindingCount { get { return _findings.Count; } }

        /// <summary>Les fautes d'orthographe seules (succès « Nettoyage en profondeur », 12/09).</summary>
        public int SpellingFindingCount
        {
            get
            {
                var count = 0;
                foreach (var finding in _findings)
                    if (finding.Category == Correction.FindingCategory.Spelling) count++;
                return count;
            }
        }
        private List<Correction.Finding> _findings = new List<Correction.Finding>();
        private DispatcherTimer _checkTimer;
        private bool _deferredRepaintQueued; // coalescence des lots différés

        // ---- suggestions en arrière-plan (batch 30) : Suggest() est LE coût
        // dominant du clic sur un chapitre (mesuré : 6,5 s de panneau pour
        // 150 signalements à froid). Plus JAMAIS pendant la construction du
        // panneau — une file, un seul ouvrier de fond qui chauffe le mémo du
        // moteur (immuable, sûr entre fils), une repeinture coalescée.
        // Tête de file = mots du panneau affiché ; queue = préchauffage de
        // l'ouverture. _suggestSeen ne se vide jamais : traité = au mémo.
        private readonly object _suggestGate = new object();
        private readonly List<string> _suggestQueue = new List<string>();
        private readonly HashSet<string> _suggestSeen = new HashSet<string>();
        private readonly HashSet<string> _suggestWanted = new HashSet<string>(); // les mots que le panneau AFFICHÉ attend (04/12)
        private bool _suggestWorkerRunning;
        private bool _suggestRepaintQueued;
        private Correction.Hunspell.SpellEngine _spellEngine; // null sans dico
        /// <summary>Le moteur d'orthographe de l'éditeur (null sans dictionnaire) — pour relire tout un livre (« S'offrir un monde », 26/11).</summary>
        internal Correction.Hunspell.SpellEngine SpellEngineForWorld { get { return _spellEngine; } }
        private Border _corrBar;
        private StackPanel _corrList;
        // Les catégories REPLIÉES du panneau (30/10, Rémi) : chaque papier se
        // replie au clic sur son titre, « Tout développer » / « Tout fermer »
        // en tête. Session seulement.
        private readonly HashSet<Correction.FindingCategory> _corrCollapsed = new HashSet<Correction.FindingCategory>();
        // Le relevé SURVOLÉ (30/10) : sa clé survit à la reconstruction de
        // la liste (arrivée des suggestions, état du pont…) — la fiche
        // refaite naît déjà éclairée, au lieu de clignoter sous la souris.
        private string _corrHoverKey;

        public event Action Edited; // any content or footnote change
        public event Action<string> LinkClicked; // Ctrl+click on a [[wiki link]]
        public event Action<LexiconEntry, bool> DefinitionRequested; // clic droit › « Afficher la définition » (18/09)
        public event Action<string> ConjugateRequested;              // clic droit › « Conjuguer… » (20/11)
        public event Action ReadAloudRequested;                      // clic droit › « Lire à voix haute » (21/11)
        /// <summary>Le pont Grammalecte de l'éditeur : le conjugueur s'en sert aussi.</summary>
        internal Correction.Grammalecte.GrammalecteBridge GrammarBridge { get { return _grammarBridge; } }

        public EditorView()
        {
            _draftView = Settings.AppSettings.DraftView; // avant le ruban
            BuildFormatBar();
            BuildSearchBar();
            BuildCorrectionBar();
            BuildPage();

            // Le pilote de correction (batch 26) : les vérificateurs actifs,
            // les ignorés globaux, et la cadence — un debounce de 600 ms,
            // jamais à chaque touche. La passe complète coûte 46 ms sur
            // 50 000 mots (mesure C5) : le fil UI suffit largement.
            // Options du correcteur (batch 33) : le style (répétitions) ne
            // s'allume plus qu'à la demande.
            _repetitionChecker.Radius = Settings.AppSettings.RepetitionRadius;
            if (Settings.AppSettings.StyleEnabled && Settings.AppSettings.StyleRepetitions)
                _checkHost.Add(_repetitionChecker);
            if (Settings.AppSettings.StyleEnabled && Settings.AppSettings.StyleDialogue)
                _checkHost.Add(_dialogueChecker);
            // L'orthographe (batch 27) : moteur Hunspell maison sur le
            // dictionnaire embarqué — absent du disque, le vérificateur se
            // retire sans bruit. Les suggestions sont servies À LA DEMANDE.
            var spellEngine = Correction.SpellDictionary.Default;
            _spellEngine = spellEngine;
            if (spellEngine != null)
            {
                _spellChecker = new Correction.SpellChecker(spellEngine);
                _spellChecker.GlobalWords = Settings.AppSettings.Lexicon;
                _spellChecker.Neologisms = Settings.AppSettings.NeologismsEnabled;
                if (Settings.AppSettings.SpellEnabled) _checkHost.Add(_spellChecker);
                if (Settings.AppSettings.FamiliarEnabled) _checkHost.Add(_familiarChecker);
                // Le critère composé lexical / grappe enclitique du
                // tokeniseur (batch 29, 0.1) : la MÊME connaissance que
                // l'orthographe — moteur ET mots appris (amendement A1 :
                // un « Vaux-le-Vicomte » enseigné garde son « -le »). Sans
                // dictionnaire, le prédicat reste nul : liste fermée.
                var checker = _spellChecker;
                Correction.FrenchTokenizer.KnownWord = delegate(string word)
                {
                    return spellEngine.Accepts(word) || checker.IsLearned(word);
                };
                // La racine des mots (b45) : la plus courte des entrées du
                // dictionnaire qui acceptent la forme — cheval pour chevaux.
                _lemma = delegate(string word)
                {
                    var stems = spellEngine.Stems(word);
                    return stems.Count > 0 ? stems[0] : null;
                };
                _repetitionChecker.Lemma = _lemma;
                _dialogueChecker.Lemma = _lemma;
            }
            // La grammaire (batch 29, lot B) : Grammalecte en sous-processus,
            // vérificateur DIFFÉRÉ — jamais un point de panne : pont absent
            // (Python ou grammalecte/ manquants), il se tait.
            _grammarBridge = new Correction.Grammalecte.GrammalecteBridge();
            _grammarChecker = new Correction.Grammalecte.GrammarChecker(_grammarBridge);
            _grammarChecker.UserOptions = Settings.AppSettings.EffectiveCorrection.EffectiveGrammarOptions();
            _grammarChecker.KeepHouseTypography = true; // 2.2.0 : le profil coupe la règle, après le cache
            _grammarChecker.GrammarEnabled = Settings.AppSettings.GrammarEnabled;
            _grammarChecker.TypographyEnabled = Settings.AppSettings.TypographyEnabled;
            if (Settings.AppSettings.GrammarEnabled || Settings.AppSettings.TypographyEnabled)
                _checkHost.Add(_grammarChecker);
            // Le style morphologique (batch 44) : même pont, même différé,
            // même silence si le pont manque.
            _styleChecker = new Correction.Grammalecte.StyleChecker(_grammarBridge);
            PushLexiconToGrammar();
            ApplyStyleSettings();
            if (Settings.AppSettings.StyleEnabled && _styleChecker.Wanted)
                _checkHost.Add(_styleChecker);
            // Les synonymes (batch 44) : demandés au clic, affichés quand ils
            // sont prêts — le menu ouvert se remplit, le panneau se repeint.
            _synonyms = Correction.Grammalecte.SynonymProvider.For(_grammarBridge);
            // Arrivées COALESCÉES (13/09) : cent répétitions au panneau font
            // cent demandes ; cent réponses rapprochées = UNE repeinture,
            // jamais cent reconstructions de 150 fiches. Les mots arrivés
            // sont gardés : seul le sous-menu qui attendait L'UN d'eux est
            // rafraîchi (revue du 13/09).
            _synonyms.Arrived += delegate(string word)
            {
                lock (_suggestGate) _synonymArrivals.Add(word);
                QueueCorrectionRepaint();
            };
            // Le sous-menu « Synonymes » : la demande part quand l'auteur
            // L'OUVRE (geste explicite — le pont peut démarrer pour lui).
            _composed.SynonymLookup = delegate(string word)
            {
                return _synonyms.Answer(word, 30, true);
            };
            // La typographie à la frappe (b45) : les règles retenues, ou rien.
            _composed.LiveTypography = Settings.AppSettings.TypographyLiveEnabled
                ? Settings.AppSettings.TypographyLive : null;
            _composed.AutoCapitalize = Settings.AppSettings.AutoCapitalize; // (24/10)
            _grammarBridge.StateChanged += delegate
            {
                // Pont redevenu prêt : les échecs de synonymes sont oubliés.
                if (_grammarBridge.State == Correction.Grammalecte.BridgeState.Ready)
                    _synonyms.Reset();
                Ui.Post(DispatcherPriority.Background, new Action(UpdateGrammarStatus));
            };
            _composed.FindingLearn += delegate(Correction.Finding finding, bool projectScope)
            {
                var _ = LearnFinding(finding, projectScope);
            };
            _composed.SuggestionProvider = delegate(Correction.Finding finding)
            {
                // Le menu contextuel montre au moment de montrer : les
                // suggestions d'orthographe se calculent ICI (batch 27) ;
                // les synonymes prêts sont listés, les autres attendent le
                // sous-menu « Synonymes » du même mot.
                if (finding.Suggests == Correction.SuggestionSource.Spelling && _spellChecker != null)
                    return Arranged(finding, _spellChecker.Suggestions(finding.Word));
                return SuggestionsFor(finding, 8, false);
            };
            _checkHost.GlobalIgnored = Settings.AppSettings.ProofIgnored;
            _checkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _checkTimer.Tick += delegate { _checkTimer.Stop(); RunCheck(); };
            // LES RÉPONSES DIFFÉRÉES, ESPACÉES (29/11/2026, Rémi : « soucis de performance en scrollant ») : la
            // grammaire d'un long écrit répond par lots pendant de longues secondes, et chaque lot relançait
            // une passe entière (signalements, panneau, bulles) — mesuré : 100 ms de gel par lot sur 250 pages,
            // autant de saccades sous la molette. Une passe toutes les 400 ms au plus, et jamais pendant que la
            // page défile : elle attend que la molette se pose.
            _deferredTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(DeferredPassMs) };
            _deferredTimer.Tick += delegate
            {
                if (Environment.TickCount64 - _lastScrollTick < ScrollRestMs) return; // au prochain battement
                _deferredTimer.Stop();
                _deferredRepaintQueued = false;
                _deferredPasses++;
                RunCheck(true);
            };
            // Le différé (batch 29, lot A) : l'événement arrive sur un thread
            // du pool — UN passage Dispatcher par LOT de réponses, coalescé
            // par le drapeau (dix réponses rapprochées = une repeinture).
            _checkHost.DeferredArrived += delegate
            {
                if (_deferredRepaintQueued) return;
                _deferredRepaintQueued = true;
                Ui.Post(DispatcherPriority.Background, new Action(delegate { if (!_deferredTimer.IsEnabled) _deferredTimer.Start(); }));
            };
        }

        public bool HasItem { get { return _item != null; } }

        /// <summary>La police montrée par le sélecteur (sondes).</summary>
        public string CurrentFontName { get { return _fontCombo == null ? null : _fontCombo.SelectedFontName; } }

        /// <summary>La surface composée (sondes).</summary>
        public ComposedView Composed { get { return _composed; } }

        /// <summary>True when THIS item is the one on screen — the shell's
        /// re-click guard must never trust visibility alone.</summary>
        public bool ShowsItem(Model.BinderItem item) { return _item == item; }
        /// <summary>Sonde : la surface ne se tape pas (une table des matières, 28/12).</summary>
        internal bool ReadOnlyForProbe { get { return _composed != null && _composed.ReadOnly; } }

        // ============================================================= Composition mode

        /// <summary>Vrai quand un écrit est attaché à la surface composée
        /// (faux sans écrit, ou le temps d'une recomposition ratée).</summary>
        public bool ComposedActive
        {
            get { return _composed != null && _composed.HasItem
                    && _composed.IsVisible; }
        }

        /// <summary>(Ré)attache l'écrit ouvert à la surface composée avec le
        /// réglage de page de l'AFFICHAGE choisi (Pages / Brouillon / Calme) —
        /// même moteur, même pivot, seule la présentation change.</summary>
        private void AttachComposed()
        {
            if (_item == null) return;
            try
            {
                _composed.SetZoom(_zoom);
                // Brouillon : même moteur, réglage de page dérivé — colonne
                // continue sans décor ni folio (voir DraftSetup).
                // Mode calme (13/09) : toujours la même feuille — A4 nue,
                // ni décor, ni folio, ni guides — quel que soit l'axe choisi.
                var plain = _draftView || _calm;
                _composed.FolioOffset = plain ? 0 : FolioOffset;
                _composed.FigureOffset = plain ? 0 : FigureOffset;
                _composed.Decor = plain ? null : Decor;
                _composed.Attach(_item, _styles.EffectiveFor(_item), // le séparateur du livre, s'il en a un (22/09)
                    _calm ? CalmSetup(_pageSetup) : _draftView ? DraftSetup(_pageSetup) : _pageSetup,
                    _project);
                SyncBaseline(_pageSetup); // le pas « auto » de CET écrit (06/12)
                _composed.IsVisible = true;
                _composed.SetFormattingMarks(_showMarks); // l'état du ¶ suit la surface
                _composed.FocusSurface();
                var perf = Perf.Begin();
                RebuildAnnotationsPanel();
                Perf.End("ouverture : annotations", perf);
                perf = Perf.Begin();
                // La surface composée s'ouvre vérifiée. Un LONG écrit (24/12) se MONTRE d'abord : sa passe de
                // correction (200 à 260 ms sur 250 pages) part juste après, quand la page est à l'écran — les
                // ondulés et le panneau arrivent un instant plus tard, la mise en page n'en dépend pas.
                if (_item.Document.Paragraphs.Count >= LongCheckParagraphs)
                {
                    var opened = _item;
                    _findings = new List<Correction.Finding>();
                    _composed.SetFindings(null);
                    Ui.Post(DispatcherPriority.Background, new Action(delegate { if (_item == opened && ComposedActive) RunCheck(); }));
                }
                else RunCheck();
                Perf.End("ouverture : correction", perf);
            }
            catch (Exception error)
            {
                MessageDialog.Show(Ui.OwnerOf(this),
                    "Composition impossible :\n" + error.Message,
                    "Marabook", MessageButtons.OK, MessageIcon.Warning);
                _composed.Detach();
                RunCheck(); // sans surface : panneau et ondulés s'éteignent
            }
        }

        /// <summary>Reflects the page setup in the « Mise en page » tab.</summary>
        private void SyncPageTab()
        {
            if (_marginsCombo == null) return;
            _syncingPage = true;
            try
            {
                if (_leadingCombo != null)
                {
                    var current = _item != null && _item.Document != null ? _item.Document.LineSpacing : 1;
                    var best = 0;
                    for (var i = 1; i < LeadingFactors.Length; i++)
                        if (Math.Abs(LeadingFactors[i] - current) < Math.Abs(LeadingFactors[best] - current)) best = i;
                    _leadingCombo.SelectedIndex = best;
                }
                var page = _pageSetup;
                _marginsCombo.SelectedIndex =
                    Near(page.MarginTopMm, 20) && Near(page.MarginBottomMm, 20)
                        && Near(page.MarginLeftMm, 30) && Near(page.MarginRightMm, 20) ? 0
                    : Near(page.MarginTopMm, 25) && Near(page.MarginBottomMm, 25)
                        && Near(page.MarginLeftMm, 25) && Near(page.MarginRightMm, 25) ? 1
                    : Near(page.MarginTopMm, 12.7) && Near(page.MarginLeftMm, 12.7) ? 2 : 3;
                _sizeComboPage.SelectedIndex =
                    Near(page.PageWidthMm, 210) && Near(page.PageHeightMm, 297) ? 0
                    : Near(page.PageWidthMm, 148) ? 1
                    : Near(page.PageWidthMm, 216) && Near(page.PageHeightMm, 279) ? 2
                    : Near(page.PageWidthMm, 140) ? 3 : 4;
                _columnsCombo.SelectedItem = page.ColumnCount;
                SyncGutter(page);
                SyncBaseline(page);
                _guidesBtn.IsChecked = page.ShowMarginGuides;
                _bleedBtn.IsChecked = page.ShowBleed;
                _lineNumbersBtn.IsChecked = page.LineNumbers;
                _folioBtn.IsChecked = page.FooterPageNumbers;
                // Un écrit DE LIVRE (29/10, Rémi) : marges, taille et folio
                // se règlent au niveau du livre (Gabarits & Format), l'en-tête
                // et le pied de page aussi — grisés ici. Le Hors-livre garde la main.
                var inBook = _item != null && _item.Kind == ItemKind.Text && !_item.IsInsideOutOfBook() && _item.EnclosingBook() != null;
                if (_pageGrid != null)
                {
                    _pageGrid.IsEnabled = !inBook;
                    _pageGrid.Opacity = inBook ? 0.55 : 1;
                    ToolTip.SetTip(_pageGrid, inBook ? "Réglés au niveau du livre (Gabarits & Format)" : null);
                }
                _folioBtn.IsEnabled = !inBook;
                // L'en-tête et le pied de page (26/12) : leur section de Prépresse seule est grisée — l'aperçu,
                // l'impression et l'export restent actifs.
                if (_decorSection != null)
                {
                    _decorSection.IsEnabled = !inBook;
                    _decorSection.Opacity = inBook ? 0.55 : 1;
                    ToolTip.SetTip(_decorSection, inBook ? "Réglés au niveau du livre (Gabarits & Format)" : null);
                }
            }
            finally
            {
                _syncingPage = false;
            }
        }

        private static bool Near(double a, double b)
        {
            return Math.Abs(a - b) < 0.05;
        }

        /// <summary>Recomputes the ruler bands from the on-screen page rects
        /// of the active surface. Cheap: geometry only.</summary>
        public void UpdateRulers()
        {
            if (_rulerH == null) return;
            // Jamais de règles en mode calme (13/09) : rien que la feuille.
            var show = Settings.AppSettings.ShowRulers && _item != null && !_calm;
            _rulerH.IsVisible = show ? true : false;
            _rulerV.IsVisible = show ? true : false;
            if (!show) return;
            var pages = new System.Collections.Generic.List<Rect>();
            try
            {
                if (ComposedActive) pages = _composed.PageRects(_rulerH);
            }
            catch { }
            _rulerH.Update(pages, _pageSetup.PageWidthMm, _pageSetup.PageHeightMm);
            _rulerV.Update(pages, _pageSetup.PageWidthMm, _pageSetup.PageHeightMm);
        }

        /// <summary>¶ state, pushed by the shell so both editors stay in sync.
        /// Redraws instantly — no debounce on an explicit toggle.</summary>
        public void SetFormattingMarks(bool visible)
        {
            _showMarks = visible;
            if (_marksBtn != null) _marksBtn.IsChecked = visible;
            if (_composed != null) _composed.SetFormattingMarks(visible);
        }

        private void BuildSearchBar()
        {
            _searchBar = new Border
            {
                Background = Chrome.BarBgLight,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(8, 5, 8, 5),
                IsVisible = false
            };
            SetDock(_searchBar, Dock.Top);
            // La croix de fermeture à droite (29/10, Rémi) : Échap y mène aussi.
            var dock = new DockPanel();
            var close = Buttons.Icon("x-bold", "Fermer (Échap)", Buttons.Compact, Buttons.Look.Calm);
            close.VerticalAlignment = VerticalAlignment.Center;
            close.Margin = new Thickness(8, 0, 0, 0);
            close.Click += delegate { HideSearch(); };
            DockPanel.SetDock(close, Dock.Right);
            dock.Children.Add(close);
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            dock.Children.Add(panel);

            panel.Children.Add(Label("Rechercher :"));
            _searchBox = new TextBox { Width = 160, Margin = new Thickness(4, 0, 10, 0) };
            _searchBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Shift) { FindPrevious(); e.Handled = true; }
                else if (e.Key == Key.Enter) { FindNext(); e.Handled = true; }
            };
            // Le compteur suit la frappe (hotfix 1.0.3-a) : « 12 occurrences »
            // avant de chercher, « 3/12 » dès qu'on navigue.
            _searchBox.TextChanged += delegate
            {
                if (!_searchBar.IsVisible) return;
                _searchCurrent = null;
                ShowSearchCount();
                // Une seconde après la dernière frappe (09/10) : la première
                // occurrence de l'écrit est sélectionnée, sans Entrée.
                _searchJump.Stop();
                // La sélection posée par Ctrl+F (29/11) : on est DÉJÀ sur une occurrence, la vue ne bouge pas.
                var prefilled = _searchPrefill != null && _searchPrefill == _searchBox.Text;
                _searchPrefill = null;
                if (!string.IsNullOrEmpty(_searchBox.Text) && !prefilled) _searchJump.Start();
            };
            _searchJump = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _searchJump.Tick += delegate { _searchJump.Stop(); JumpToFirstMatch(); };
            panel.Children.Add(Ui.WithClear(_searchBox, "Vider la recherche"));

            panel.Children.Add(Label("Remplacer :"));
            _replaceBox = new TextBox { Width = 160, Margin = new Thickness(4, 0, 10, 0) };
            panel.Children.Add(_replaceBox);

            _caseCheck = new CheckBox
            {
                Content = "Respecter la casse",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Chrome.SoftText,
                Margin = new Thickness(0, 0, 10, 0)
            };
            panel.Children.Add(_caseCheck);

            // « Mot entier » : le bouton à bascule du panneau Recherche du rail (29/11, Rémi), plus une case.
            _wholeWordCheck = new ToggleButton
            {
                Classes = { Marabook.App.Theme.Owned },
                Content = new TextBlock { Text = "Mot", FontSize = 11 },
                Padding = new Thickness(7, 1, 7, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                Focusable = false,
                Tag = "search-whole-word",
                [ToolTip.TipProperty] = "Mot entier"
            };
            // Le compte suit la bascule, comme il suit la frappe.
            _wholeWordCheck.IsCheckedChanged += delegate { if (_searchBar.IsVisible) { _searchCurrent = null; ShowSearchCount(); } };
            panel.Children.Add(_wholeWordCheck);

            var findPrevious = Buttons.Icon("previous", "Occurrence précédente", Buttons.Compact, Buttons.Look.Outline);
            findPrevious.Margin = new Thickness(0, 0, 2, 0);
            findPrevious.Click += delegate { FindPrevious(); };
            panel.Children.Add(findPrevious);
            var findNext = Buttons.Icon("next", "Occurrence suivante", Buttons.Compact, Buttons.Look.Outline);
            findNext.Margin = new Thickness(0, 0, 6, 0);
            findNext.Click += delegate { FindNext(); };
            panel.Children.Add(findNext);
            panel.Children.Add(SmallButton("Remplacer", ReplaceCurrent));
            panel.Children.Add(SmallButton("Tout remplacer", ReplaceAll));

            _searchInfo = new TextBlock
            {
                Foreground = Chrome.SoftText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            panel.Children.Add(_searchInfo);

            _searchBar.Child = dock;
            _searchBar.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { HideSearch(); e.Handled = true; }
            };
            Children.Add(_searchBar);
        }

        private TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.SoftText,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private Button SmallButton(string label, Action onClick)
        {
            return SmallButton(label, null, onClick);
        }

        /// <summary>ink : encre et filet du bouton (29/09 : « Ignorer » en
        /// orange, pour le distinguer des suggestions).</summary>
        private Button SmallButton(string label, IBrush ink, Action onClick)
        {
            // Compact, contour : dans un panneau, une suggestion doit se
            // lire comme cliquable (batch 40).
            var button = Buttons.Text(label, null, Buttons.Compact, Buttons.Look.Outline);
            button.Margin = new Thickness(0, 0, 6, 0);
            if (ink != null) { button.Foreground = ink; button.BorderBrush = ink; }
            button.Click += delegate { onClick(); };
            return button;
        }

        // ============================================================= insertion

        private string _lastNoteId; // dernière note visitée (précédent/suivant)

        /// <summary>Onglet « Insertion » (13/09) : la note en grand carré,
        /// la navigation entre notes superposée, le lien, le saut de page
        /// (venu de Mise en page) — chacun dans sa section.</summary>
        private Control BuildInsertTab()
        {
            var panel = TabPanel();
            var footnote = BigSquare("footnote", "Note de bas de page",
                Ui.WithKeys("Insère un appel de note au curseur", "insert-footnote") + " — la note "
                + "s'édite en place, au bas de la page : cliquez-la, ou son appel");
            footnote.Click += delegate { InsertFootnote(); };
            panel.Children.Add(footnote);
            panel.Children.Add(VerticalRuleTall());

            var previous = OneLine("previous", "Note précédente", "Note de bas de page précédente");
            previous.Click += delegate { NavigateNote(-1); };
            var next = OneLine("next", "Note suivante", "Note de bas de page suivante");
            next.Click += delegate { NavigateNote(1); };
            panel.Children.Add(Stacked(previous, next));
            panel.Children.Add(VerticalRuleTall());

            var link = OneLine("connection", "Lien vers une fiche",
                Ui.WithKeys("Insère un [[lien]] vers une fiche ou un écrit", "insert-link") + " : l'expression "
                + "sélectionnée reste le texte du lien — " + Ui.CommandKey + "+clic sur le lien pour l'ouvrir");
            link.Click += delegate
            {
                var handler = LinkRequested;
                if (handler != null) handler();
            };
            _linkBtn = link;
            link.IsVisible = Profiles.Enabled(Profiles.Sheets);
            // Afficher/Masquer les liens (18/09) : montrés, les marques
            // [[…]] apparaissent et le texte du lien est en évidence, un
            // clic l'ouvre ; masqués (défaut), le texte seul, Ctrl+clic.
            _linksBtn = OneLineToggle("apercu", "Afficher les liens",
                "Montrer les marques [[…]] des liens et leur texte en évidence — "
                + "un clic sur un lien l'ouvre ; masqués, seul " + Ui.CommandKey + "+clic l'ouvre");
            _linksBtn.IsChecked = Settings.AppSettings.ShowLinks;
            _linksBtn.Click += delegate { SetShowLinks(_linksBtn.IsChecked == true); };
            panel.Children.Add(Stacked(link, _linksBtn));
            panel.Children.Add(VerticalRuleTall());

            var pageBreak = OneLine("file-arrow-down-bold", "Saut de page",
                Ui.WithKeys("Commencer une nouvelle page au paragraphe du curseur", "page-break"));
            pageBreak.Click += delegate { InsertPageBreak(); };
            panel.Children.Add(pageBreak);
            panel.Children.Add(VerticalRuleTall());

            // LES BLOCS DE TEXTE (lot D, 05/12) : exergue, encadré, chapô — posés comme une image. Dans l'onglet
            // Insertion : c'est du texte qu'on insère — l'onglet Image reste aux images.
            var blocks = BigSquare("quotes", "Bloc de texte",
                "Pose un bloc de texte au curseur — un exergue, un encadré ou un chapô — qui se place comme une image : on le glisse, on tire sa largeur, "
                + "le texte courant le contourne. Son texte s'écrit dans le panneau de droite");
            blocks.Tag = "image-block-insert";
            var blocksMenu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = blocks };
            blocks.ContextMenu = blocksMenu;
            foreach (var kind in TextBlocks.Kinds)
            {
                var chosen = kind;
                var entry = new MenuItem { Header = TextBlocks.KindName(kind), Tag = "image-block-" + kind };
                entry.Click += delegate { InsertTextBlock(chosen); };
                blocksMenu.Items.Add(entry);
            }
            blocks.Click += delegate { Ui.ShowMenu(blocksMenu, blocks); };
            panel.Children.Add(blocks);
            return panel;
        }

        /// <summary>Précédent/suivant entre les notes, dans l'ordre des
        /// appels ; la note atteinte s'ouvre en place. Repart de la note
        /// ouverte ou de la dernière visitée ; boucle aux extrémités.</summary>
        public void NavigateNote(int direction)
        {
            if (_item == null) return;
            var order = PivotFootnoteOrder();
            if (order.Count == 0) return;
            var current = ComposedActive && _composed.EditingNoteId != null
                ? _composed.EditingNoteId : _lastNoteId;
            var index = current == null ? -1 : order.IndexOf(current);
            int target;
            if (index < 0) target = direction > 0 ? 0 : order.Count - 1;
            else target = (index + direction + order.Count) % order.Count;
            OpenNote(order[target]);
        }

        /// <summary>Ouvre une note pour édition, en place au bas de sa page.</summary>
        private void OpenNote(string id)
        {
            _lastNoteId = id;
            if (ComposedActive) _composed.EditNote(id);
        }

        // ============================================================= formatage

        /// <summary>Onglet « Formatage » (batch 34 ; 13/09 : deux grands
        /// carrés ; 29/10 : trois) : la PASSE TYPOGRAPHIQUE — les règles de
        /// Typonanny sur tout l'écrit ouvert, une fenêtre comparative
        /// avant/après en miroir, puis « Appliquer » (annulable) ; la passe
        /// des DIALOGUES (ouverture et fermeture selon la norme) ; et leurs
        /// options.</summary>
        private Control BuildFormatTab()
        {
            var panel = TabPanel();
            var typography = BigSquare("section", "Typographie",
                "Repasse typographique de tout l'écrit (apostrophes, « », insécables, …, tirets, "
                + "ligatures, ordinaux…) — comparatif avant/après, puis application");
            typography.Click += delegate { RunTypography(); };
            panel.Children.Add(typography);
            // Typographie et Dialogues dans la même section (29/10, Rémi).
            var dialogues = BigSquare("quotes", "Dialogues",
                "Repère les dialogues qui ne suivent pas la norme d'ouverture et de fermeture "
                + "des Options (guillemets « » ou tirets) et propose de les y ramener — "
                + "comparatif avant/après, puis application");
            dialogues.Click += delegate { RunDialogues(); };
            panel.Children.Add(dialogues);
            // « Trimmer » (04/12, Rémi) : toutes les lignes vides de l'écrit, d'un coup.
            var trimmer = BigSquare("scissors-bold", "Trimmer",
                "Supprime toutes les lignes vides de l'écrit — utile après un import Word, où l'espace après "
                + "un paragraphe devient souvent un saut de ligne. Annulable");
            trimmer.Tag = "ribbon-trimmer";
            trimmer.Click += delegate { RunTrimmer(); };
            panel.Children.Add(trimmer);
            panel.Children.Add(VerticalRuleTall());
            var options = BigSquare("gear-six-bold", "Options",
                "Préréglage (Imprimerie nationale, souple, minimal) et règles de la passe typographique");
            // Les réglages de frappe valent dès la validation (2.2.0) : avant, ils attendaient le prochain rafraîchissement du correcteur.
            options.Click += async delegate { if (await TypographyOptionsDialog.Ask(Ui.OwnerOf(this))) RefreshProofing(); };
            panel.Children.Add(options);
            // L'approche et les lignes lâches (29/10, Rémi) : déplacées ici
            // depuis Texte et Mise en page ; masquables par le profil
            // (« Options d'espacement »), filets compris.
            var spacing = Profiles.Enabled(Profiles.LooseLines);
            _trackingRule = VerticalRuleTall();
            _trackingRule.IsVisible = spacing;
            panel.Children.Add(_trackingRule);
            // Une seule section « espacement » : l'approche au-dessus, les
            // lignes lâches dessous (29/10, Rémi).
            var tracking = BuildTrackingPanel();
            tracking.Margin = new Thickness(0, 0, 4, 4);
            tracking.HorizontalAlignment = HorizontalAlignment.Left;
            var loose = BuildLooseLinesButton();
            loose.VerticalAlignment = VerticalAlignment.Top;
            loose.Margin = new Thickness(0, 0, 4, 0);
            var group = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            group.Children.Add(tracking);
            group.Children.Add(loose);
            _trackingPanel = group;
            _trackingPanel.IsVisible = spacing;
            panel.Children.Add(_trackingPanel);
            _formatTab = panel;
            return panel;
        }

        /// <summary>« Trimmer » (04/12) : les lignes vides de l'écrit ouvert s'en vont, en un cran d'annulation
        /// (et sous un instantané automatique, comme les passes). Rend le nombre de lignes retirées.</summary>
        public int RunTrimmer()
        {
            if (_item == null || !ComposedActive) return 0;
            int removed;
            var kept = Trimmer.Kept(_item.Document, out removed);
            if (removed <= 0)
            {
                if (!TrimmerQuietForProbe) MessageDialog.Show(Ui.OwnerOf(this), "Aucune ligne vide dans cet écrit.", "Trimmer", MessageButtons.OK, MessageIcon.Information);
                return 0;
            }
            if (_project != null && SnapshotStore.GuardBeforeTypography(_project, _item, Settings.AppSettings.SnapshotCap) != null)
            {
                var taken = SnapshotsChanged;
                if (taken != null) taken();
            }
            _composed.ReplaceParagraphs(kept);
            RunCheck();
            return removed;
        }

        /// <summary>Sonde : pas de fenêtre quand il n'y a rien à retirer.</summary>
        internal bool TrimmerQuietForProbe;

        /// <summary>La passe : sur le pivot entier (jamais une sélection),
        /// comparatif, application en un cran d'annulation.</summary>
        public async void RunTypography()
        {
            if (_item == null || !ComposedActive) return;
            var result = Correction.TypographyPass.Run(_item.Document, Settings.AppSettings.Typography);
            if (result.Changes.Count == 0)
            {
                var message = "Rien à corriger : la typographie de cet écrit est déjà en règle.";
                if (result.Summary.Warnings.Count > 0)
                    message += "\n\nSignalements :\n• " + string.Join("\n• ", result.Summary.Warnings.ToArray());
                MessageDialog.Show(Ui.OwnerOf(this), message, "Formatage",
                    MessageButtons.OK, MessageIcon.Information);
                return;
            }
            if (!await TypographyCompareWindow.Ask(Ui.OwnerOf(this), result, _item.Title)) return;
            // La ceinture (b38, lot C) : un instantané automatique AVANT de
            // réécrire le document entier — l'annulation est de session,
            // l'instantané survit à la fermeture.
            if (_project != null && SnapshotStore.GuardBeforeTypography(_project, _item, Settings.AppSettings.SnapshotCap) != null)
            {
                var taken = SnapshotsChanged;
                if (taken != null) taken();
            }
            _composed.ReplaceParagraphs(result.Paragraphs);
            RunCheck();
        }

        /// <summary>La passe des dialogues (1.1.0, 29/10) : les blocs de
        /// répliques qui ne suivent pas la norme d'ouverture et de fermeture
        /// des options de formatage (un écrit tout au cadratin alors que la
        /// norme est « guillemets ») — même comparatif, même instantané, même
        /// cran d'annulation que la passe typographique.</summary>
        public async void RunDialogues()
        {
            if (_item == null || !ComposedActive) return;
            var options = Settings.AppSettings.Typography;
            var result = Correction.DialoguePass.Run(_item.Document, options);
            if (result.Changes.Count == 0)
            {
                var message = result.Blocks == 0
                    ? "Aucun dialogue dans cet écrit (pas de réplique ouverte par un tiret ou un guillemet)."
                    : (result.Blocks == 1 ? "Le dialogue de cet écrit (" : "Les " + result.Blocks + " dialogues de cet écrit (")
                        + result.Lines + (result.Lines > 1 ? " répliques" : " réplique") + ") "
                        + (result.Blocks == 1 ? "suit" : "suivent") + " déjà la norme : " + Correction.DialoguePass.NormLabel(options) + ".";
                if (result.Summary.Warnings.Count > 0)
                    message += "\n\nSignalements :\n• " + string.Join("\n• ", result.Summary.Warnings.ToArray());
                MessageDialog.Show(Ui.OwnerOf(this), message, "Dialogues",
                    MessageButtons.OK, MessageIcon.Information);
                return;
            }
            result.Summary.Warnings.Insert(0, (result.Wrong == 1 ? "1 dialogue sur " : result.Wrong + " dialogues sur ")
                + result.Blocks + " ne " + (result.Wrong == 1 ? "suit" : "suivent") + " pas la norme « "
                + Correction.DialoguePass.NormLabel(options) + " » (Formatage › Options)");
            if (!await TypographyCompareWindow.Ask(Ui.OwnerOf(this), result, _item.Title, "Dialogues")) return;
            if (_project != null && SnapshotStore.GuardBeforeTypography(_project, _item, Settings.AppSettings.SnapshotCap) != null)
            {
                var taken = SnapshotsChanged;
                if (taken != null) taken();
            }
            _composed.ReplaceParagraphs(result.Paragraphs);
            RunCheck();
        }

        /// <summary>Un instantané automatique vient d'être pris ici (le
        /// projet a changé, le panneau Versions doit suivre).</summary>
        public event Action SnapshotsChanged;

        /// <summary>L'état du document tel qu'il a été ouvert, si la surface
        /// composée s'en souvient encore (sa pile locale) — sinon null.</summary>
        public TextDocument DocumentAtOpen()
        {
            return ComposedActive && _composed != null ? _composed.OldestUndoDocument() : null;
        }

        // ============================================================= révision

        /// <summary>Onglet « Révision » (13/09) : annoter en grand carré ;
        /// la navigation entre annotations superposée et la visibilité des
        /// notes dans la seconde section.</summary>
        private Control BuildRevisionTab()
        {
            var panel = TabPanel();
            var annotate = BigSquare("add-annotation", "Annoter la sélection",
                Ui.WithKeys("Ancre un commentaire de révision au passage sélectionné "
                + "(teinte or à l'écran, jamais imprimée)", "add-annotation"));
            annotate.Click += delegate { CreateAnnotation(); };
            panel.Children.Add(annotate);
            panel.Children.Add(VerticalRuleTall());

            var previous = OneLine("previous", "Annotation précédente", "Aller à l'annotation précédente");
            previous.Click += delegate { NavigateAnnotation(-1); };
            var next = OneLine("next", "Annotation suivante", "Aller à l'annotation suivante");
            next.Click += delegate { NavigateAnnotation(1); };
            panel.Children.Add(Stacked(previous, next));

            _annVisibleBtn = OneLineTextToggle("Afficher les notes",
                "Affiche ou masque les annotations (teintes et bulles) — "
                + "elles restent dans le projet");
            _annVisibleBtn.IsChecked = Settings.AppSettings.ShowAnnotations;
            _annVisibleBtn.Click += delegate
            {
                Settings.AppSettings.ShowAnnotations = _annVisibleBtn.IsChecked == true;
                Settings.AppSettings.Save();
                ApplyAnnotationVisibility();
            };
            // LES RELECTEURS (2.0.0, 02/12) : quand l'écrit porte des remarques rapatriées, ne montrer que
            // les bulles d'un relecteur — ou que les siennes. La liste n'apparaît que s'il y en a.
            _annAuthorCombo = new ComboBox
            {
                Tag = "annotation-author-filter",
                MinWidth = 150,
                MaxWidth = 190,
                FontSize = 11,
                IsVisible = false,
                [ToolTip.TipProperty] = "Les bulles de tous, les vôtres seules, ou celles d'un relecteur"
            };
            _annAuthorCombo.SelectionChanged += delegate
            {
                if (_syncingAnnAuthors) return;
                var index = _annAuthorCombo.SelectedIndex;
                _annotationAuthor = index <= 0 ? null : index == 1 ? "" : (index - 2 < _annAuthors.Count ? _annAuthors[index - 2] : null);
                RebuildAnnotationsPanel();
            };
            panel.Children.Add(Stacked(_annVisibleBtn, _annAuthorCombo));
            return panel;
        }

        private ComboBox _annAuthorCombo;
        private bool _syncingAnnAuthors;
        private readonly List<string> _annAuthors = new List<string>();
        private string _annotationAuthor; // null = toutes ; "" = les miennes ; sinon celles de ce relecteur

        internal ComboBox AnnotationAuthorFilterForProbe { get { return _annAuthorCombo; } }

        /// <summary>Les relecteurs qui ont des remarques dans l'écrit ouvert ; la liste du ruban suit.</summary>
        private void SyncAnnotationAuthors()
        {
            if (_annAuthorCombo == null) return;
            var authors = new List<string>();
            if (_item != null)
                foreach (var annotation in _item.Document.Annotations)
                    if (!string.IsNullOrEmpty(annotation.Author) && !authors.Contains(annotation.Author)) authors.Add(annotation.Author);
            authors.Sort(StringComparer.CurrentCultureIgnoreCase);
            var same = authors.Count == _annAuthors.Count;
            for (var i = 0; same && i < authors.Count; i++) same = authors[i] == _annAuthors[i];
            if (_annotationAuthor != null && _annotationAuthor.Length > 0 && !authors.Contains(_annotationAuthor)) { _annotationAuthor = null; same = false; }
            _annAuthorCombo.IsVisible = authors.Count > 0;
            if (same && _annAuthorCombo.ItemCount == authors.Count + 2) return;
            _syncingAnnAuthors = true;
            _annAuthors.Clear();
            _annAuthors.AddRange(authors);
            _annAuthorCombo.Items.Clear();
            _annAuthorCombo.Items.Add("Toutes les annotations");
            _annAuthorCombo.Items.Add("Les miennes");
            foreach (var author in authors) _annAuthorCombo.Items.Add(author);
            _annAuthorCombo.SelectedIndex = _annotationAuthor == null ? 0 : _annotationAuthor.Length == 0 ? 1 : authors.IndexOf(_annotationAuthor) + 2;
            _syncingAnnAuthors = false;
        }

        private bool AnnotationShown(Annotation annotation)
        {
            if (_annotationAuthor == null) return true;
            return (annotation.Author ?? "") == _annotationAuthor;
        }

        /// <summary>La couleur d'un relecteur dans la marge : toujours la même pour le même nom.</summary>
        internal static Color ReaderColor(string name)
        {
            var palette = new[] { "#3F7FBF", "#B5553C", "#3E9B6E", "#8A5BB5", "#B98A1E", "#2F9AA0", "#C2567E", "#6C7A2E" };
            var hash = 17;
            foreach (var c in (name ?? "").ToLowerInvariant()) hash = unchecked(hash * 31 + c);
            return Color.Parse(palette[(hash & 0x7FFFFFFF) % palette.Length]);
        }

        // ============================================================= correction (onglet)

        /// <summary>Onglet « Correction » (batch 33 ; 13/09 : grand carré et
        /// piles) : Vérifier en grand carré ; signalement précédent/suivant
        /// superposés ; Détails et Ne pas corriger superposés ; les Options
        /// du correcteur.</summary>
        private Control BuildCorrectionTab()
        {
            var panel = TabPanel();
            var proofToggle = BigSquareToggle("text-a-underline-bold", "Vérifier",
                "Vérification continue du texte — orthographe, grammaire, "
                + "typographie et style selon les réglages de correction");
            proofToggle.IsChecked = Settings.AppSettings.ProofEnabled;
            proofToggle.Click += delegate
            {
                Settings.AppSettings.ProofEnabled = proofToggle.IsChecked == true;
                Settings.AppSettings.Save();
                RunCheck();
            };
            panel.Children.Add(proofToggle);
            panel.Children.Add(VerticalRuleTall());

            var previousFinding = OneLine("previous", "Signalement précédent", "Signalement de correction précédent");
            previousFinding.Click += delegate { NavigateFinding(-1); };
            var nextFinding = OneLine("next", "Signalement suivant", "Signalement de correction suivant");
            nextFinding.Click += delegate { NavigateFinding(1); };
            panel.Children.Add(Stacked(previousFinding, nextFinding));
            panel.Children.Add(VerticalRuleTall());

            _corrDetailsBtn = OneLineToggle("file-magnifying-glass", "Détails de correction",
                "Le panneau des signalements, à droite — il remplace les "
                + "détails du chapitre tant qu'il est ouvert");
            _corrDetailsBtn.IsChecked = Settings.AppSettings.RightPanel == Settings.RightPanel.Correction;
            _corrDetailsBtn.Click += delegate
            {
                // La coquille décide (batch 39) ; elle resynchronise la case.
                var handler = CorrectionPanelToggled;
                if (handler != null) handler(_corrDetailsBtn.IsChecked == true);
            };
            var noProof = OneLine("text-t-slash-bold", "Ne pas corriger",
                "Soustrait le passage sélectionné aux correcteurs "
                + "(noms inventés, langues fictives, citations étrangères) "
                + "— re-cliquer pour l'y rendre");
            noProof.Click += delegate
            {
                if (ComposedActive && !_composed.ToggleNoProofSelection())
                    MessageDialog.Show(Ui.OwnerOf(this),
                        "Sélectionnez d'abord le passage à soustraire.",
                        "Révision", MessageButtons.OK, MessageIcon.Information);
            };
            panel.Children.Add(Stacked(_corrDetailsBtn, noProof));
            panel.Children.Add(VerticalRuleTall());

            // 2.2.0 : un seul endroit pour régler la correction — la page, plus de fenêtre.
            var options = OneLine("gear-six-bold", "Réglages de correction",
                "Ce que Marabook relève, et à quel niveau : faute, à vérifier, style — ouvre la page des réglages");
            options.Tag = "corr-ribbon-settings";
            options.Click += delegate { if (CorrectionSettingsRequested != null) CorrectionSettingsRequested(); };
            var report = OneLine("exam-bold", "Bilan de style",
                "Un compte rendu de l'écrit ouvert, en mots simples : longueur des phrases, "
                + "rythme, dialogue, variété des mots, tics, paragraphes à revoir");
            report.Click += delegate { ShowStyleReport(); };
            panel.Children.Add(Stacked(options, report));
            return panel;
        }

        /// <summary>Le bilan de style (b45) de l'écrit ouvert : les mesures
        /// du texte, les relevés de la dernière passe, l'inventaire des
        /// incises — puis la fenêtre qui raconte tout ça.</summary>
        private void ShowStyleReport()
        {
            if (_item == null) return;
            var report = Correction.StyleReport.Compute(_item.Document, _findings, _lemma,
                _dialogueChecker.Inventory(_item.Document));
            report.DeferredPending = _checkHost.PendingDeferred > 0;
            var handler = StyleReportReady; // au rail (09/10), plus une fenêtre
            if (handler != null) handler(_item.Title, report);
        }

        public event Action<string, Correction.StyleReport> StyleReportReady;
        internal void ShowStyleReportForProbe() { ShowStyleReport(); }
        internal void RunCheckForProbe() { RunCheck(); }
        internal void IgnoreHereForProbe(Correction.Finding finding) { IgnoreHere(finding); }
        internal void IgnoreInItemForProbe(Correction.Finding finding) { IgnoreInItem(finding); }
        internal void IgnoreInProjectForProbe(Correction.Finding finding) { IgnoreInProject(finding); }
        internal void IgnoreRuleForProbe(Correction.Finding finding) { IgnoreRule(finding); }
        internal Control CorrectionPanelForProbe { get { return _corrBar; } }
        internal Control FindingRowForProbe(Correction.Finding finding) { return BuildFindingRow(finding); }
        internal void DeleteAnnotationForProbe(Annotation annotation) { DeleteAnnotation(annotation); }
        /// <summary>Sonde (29/11) : une réponse différée qui arrive, comme du fil de la grammaire.</summary>
        internal void DeferredArrivedForProbe()
        {
            if (_deferredRepaintQueued) return;
            _deferredRepaintQueued = true;
            if (!_deferredTimer.IsEnabled) _deferredTimer.Start();
        }
        internal int DeferredPassesForProbe { get { return _deferredPasses; } }
        internal const int DeferredPassMsForProbe = DeferredPassMs;

        // ============================================================ correction

        /// <summary>Le panneau Correction, sur le modèle du panneau
        /// Annotations : liste des signalements, extrait cliquable,
        /// suggestions en un clic, filtres par catégorie. Composé seulement
        /// (le classique est gelé, batch 26).</summary>
        /// <summary>Le PANNEAU de correction — à DROITE depuis le batch 28
        /// (hébergé par la coquille à la place de l'inspecteur, bascule
        /// « Détails de correction » du ruban Révision) : pleine hauteur,
        /// filtres par catégorie empilés en tête, liste défilante.</summary>
        private void BuildCorrectionBar()
        {
            _corrBar = new Border
            {
                [!Border.BackgroundProperty] = Skin.SidePanelBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(12, 10, 12, 10)
            };
            var panel = new DockPanel();
            // L'en-tête (30/10, Rémi) : le titre, UN bouton « Options des
            // relevés » (la fenêtre des options du correcteur, où les
            // catégories se cochent) et un filet qui le sépare des relevés —
            // plus de bascules de catégorie en tête de colonne.
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(head, Dock.Top);
            head.Children.Add(new TextBlock
            {
                Text = "Correction",
                Foreground = Chrome.SoftText,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });
            var options = Buttons.IconText("gear-six-bold", "Réglages de correction",
                null,
                Buttons.Compact, Buttons.Look.Outline);
            options.Tag = "corr-options";
            options.HorizontalAlignment = HorizontalAlignment.Left;
            options.Click += delegate { if (CorrectionSettingsRequested != null) CorrectionSettingsRequested(); };
            // « Liste des ignorés » (01/12/2026, Rémi) : à côté des options, tout ce que le correcteur
            // tait pour cet écrit — et de quoi le réactiver. La rangée passe à la ligne dans un rail étroit.
            var ignoredList = Buttons.IconText("list-dashes-bold", "Liste des ignorés",
                "Ce que le correcteur ne signale plus — ici, dans cet écrit, dans le projet — et de quoi le réactiver",
                Buttons.Compact, Buttons.Look.Outline);
            ignoredList.Tag = "corr-ignored";
            ignoredList.Click += async delegate { await ShowIgnoredList(); };
            var headButtons = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            options.Margin = new Thickness(0, 0, 6, 4);
            ignoredList.Margin = new Thickness(0, 0, 0, 4);
            headButtons.Children.Add(options);
            headButtons.Children.Add(ignoredList);
            head.Children.Add(headButtons);
            head.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 6, 0, 0) });
            panel.Children.Add(head);
            _corrList = new StackPanel();
            panel.Children.Add(new ScrollViewer
            {
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                Content = _corrList
            });
            _corrBar.Child = panel;
            // Plus AUCUN panneau du bas : la coquille héberge _corrBar.
        }

        /// <summary>L'ordre des catégories partout au panneau : filtres et
        /// groupes.</summary>
        private static readonly Correction.FindingCategory[] CategoryOrder =
        {
            Correction.FindingCategory.Spelling, Correction.FindingCategory.Neologism, Correction.FindingCategory.Familiar,
            Correction.FindingCategory.Grammar, Correction.FindingCategory.Typography, Correction.FindingCategory.Style
        };

        /// <summary>La connaissance des vérificateurs a changé hors édition
        /// (dictionnaire personnel retouché dans les Préférences) : cache
        /// oublié, passe relancée.</summary>
        /// <summary>À la fermeture de l'application : annule le différé en
        /// vol et arrête le pont Grammalecte — sans JAMAIS attendre.</summary>
        public void ShutdownProofing()
        {
            _checkHost.CancelDeferred();
            if (_synonyms != null) _synonyms.Cancel();
            if (_grammarBridge != null) _grammarBridge.Dispose();
        }

        /// <summary>Les réglages de l'étage style (batch 44) → le vérificateur.</summary>
        private void ApplyStyleSettings()
        {
            if (_styleChecker == null) return;
            _styleChecker.AdverbsEnabled = Settings.AppSettings.StyleAdverbs;
            _styleChecker.DullVerbsEnabled = Settings.AppSettings.StyleDullVerbs;
            _styleChecker.DullVerbs = new List<string>(Settings.AppSettings.DullVerbs);
        }

        /// <summary>Vrai si le pont Grammalecte est déjà en service pour un
        /// vérificateur (grammaire, typographie, style morphologique) ou
        /// déjà prêt : alors le panneau peut demander des synonymes sans
        /// rien allumer. Sinon, seul le geste explicite de l'auteur (le
        /// sous-menu) démarre Python — l'invariant du pont paresseux.</summary>
        private bool SynonymsOffered
        {
            get
            {
                if (_grammarBridge == null || _synonyms == null) return false;
                return BridgeInUse
                    || _grammarBridge.State == Correction.Grammalecte.BridgeState.Ready;
            }
        }

        /// <summary>Le pont sert-il un vérificateur actif ?</summary>
        private bool BridgeInUse
        {
            get
            {
                return Settings.AppSettings.GrammarEnabled
                    || Settings.AppSettings.TypographyEnabled
                    || (Settings.AppSettings.StyleEnabled && _styleChecker != null && _styleChecker.Wanted);
            }
        }

        /// <summary>LE résolveur des suggestions d'un signalement (revue du
        /// 13/09) — panneau et menu contextuel l'appellent tous deux :
        /// - Spelling : le mémo du moteur SEULEMENT (le calcul coûte des
        ///   dizaines de ms, il se fait dans l'ouvrier de fond) ;
        /// - Synonyms : le mémo du thésaurus, une demande si le pont est en
        ///   service (requestMissing) — la rangée se remplit à l'arrivée ;
        /// - Inline : ce que le vérificateur a posé (grammaire, typographie).</summary>
        /// <summary>« Ajouter au dictionnaire » (batch 27, lot D) — depuis le
        /// menu contextuel ou le panneau des relevés (30/10) : le mot entre
        /// avec sa NATURE (dialogue à la manière d'Antidote, batch 33), au
        /// projet (true) ou partout ; le correcteur acceptera ses formes.</summary>
        private async Task LearnFinding(Correction.Finding finding, bool projectScope)
        {
            if (_spellChecker == null || finding.Word.Length == 0) return;
            var entry = await LexiconEntryDialog.AskForWord(Ui.OwnerOf(this), finding.Word, projectScope, null,
                Model.RelationKinds.GenderOfName(_project, finding.Word)); // le genre de la fiche de ce nom (1.1.1)
            if (entry == null) return;
            var list = projectScope
                ? _spellChecker.ProjectWords : _spellChecker.GlobalWords;
            var existing = Model.LexiconEntry.Find(list, entry.Word);
            if (existing != null) list.Remove(existing);
            list.Add(entry);
            if (projectScope) NotifyEdited(); // la liste vit dans le .plot
            else Settings.AppSettings.Save();
            var lexiconHandler = LexiconChanged;
            if (lexiconHandler != null) lexiconHandler(projectScope);
            // La connaissance a changé, pas le texte : le cache des
            // vérificateurs locaux doit oublier ses verdicts — et les
            // clés pliées des appris aussi (batch 29, 0.3).
            _spellChecker.InvalidateLearned();
            PushLexiconToGrammar();
            _checkHost.InvalidateCache();
            RunCheck();
        }

        /// <summary>Le mot d'un signalement a l'air d'un NOM PROPRE (30/10) :
        /// une majuscule initiale suivie de minuscules, ailleurs qu'en tête
        /// de phrase — le panneau propose alors « Ajouter au dictionnaire ».</summary>
        private bool LooksLikeProperNoun(Correction.Finding finding)
        {
            if (finding.Category != Correction.FindingCategory.Spelling
                && finding.Category != Correction.FindingCategory.Neologism) return false;
            var word = finding.Word;
            if (word.Length < 2 || !char.IsUpper(word[0])) return false;
            var lower = false;
            for (var i = 1; i < word.Length; i++)
                if (char.IsLower(word[i])) { lower = true; break; }
            if (!lower) return false; // un sigle, pas un nom
            if (_item == null || finding.ParagraphIndex < 0
                || finding.ParagraphIndex >= _item.Document.Paragraphs.Count) return true;
            var text = PivotEdit.FlatText(_item.Document.Paragraphs[finding.ParagraphIndex]);
            var at = Math.Min(finding.Start, text.Length) - 1;
            while (at >= 0 && (char.IsWhiteSpace(text[at]) || text[at] == '«' || text[at] == '"' || text[at] == '—' || text[at] == '-')) at--;
            if (at < 0) return false; // en tête de paragraphe : la majuscule ne dit rien
            var before = text[at];
            return before != '.' && before != '!' && before != '?' && before != '…' && before != ':';
        }

        /// <summary>Les suggestions du moteur, rangées pour CE mot à CET endroit (01/12/2026) : voir SuggestionOrder.</summary>
        private List<string> Arranged(Correction.Finding finding, List<string> suggestions)
        {
            var mid = false;
            if (_item != null && _item.Document != null && finding.ParagraphIndex >= 0 && finding.ParagraphIndex < _item.Document.Paragraphs.Count)
                mid = Correction.SuggestionOrder.MidSentence(PivotEdit.FlatText(_item.Document.Paragraphs[finding.ParagraphIndex]), finding.Start);
            return Correction.SuggestionOrder.Arrange(finding.Word, suggestions, mid);
        }

        private List<string> SuggestionsFor(Correction.Finding finding, int cap, bool requestMissing)
        {
            switch (finding.Suggests)
            {
                case Correction.SuggestionSource.Spelling:
                    if (_spellChecker == null) return new List<string>();
                    var cached = _spellChecker.CachedSuggestions(finding.Word);
                    if (cached != null) return Arranged(finding, cached);
                    if (requestMissing) QueueSuggestion(finding.Word, true);
                    return new List<string>();
                case Correction.SuggestionSource.Synonyms:
                    if (_synonyms == null || finding.Word.Length == 0) return new List<string>();
                    var answer = _synonyms.Answer(finding.Word, cap, requestMissing && SynonymsOffered);
                    return answer.Words ?? new List<string>();
                default:
                    return finding.Suggestions;
            }
        }

        /// <summary>UNE repeinture coalescée du panneau pour tous les
        /// producteurs de fond (suggestions d'orthographe, synonymes) : dix
        /// arrivées rapprochées, une reconstruction ; les sous-menus de
        /// synonymes ouverts sont rafraîchis pour LEURS mots.</summary>
        private void QueueCorrectionRepaint()
        {
            lock (_suggestGate)
            {
                if (_suggestRepaintQueued) return;
                _suggestRepaintQueued = true;
            }
            Ui.Post(DispatcherPriority.Background, new Action(delegate
                {
                    List<string> arrivals;
                    lock (_suggestGate)
                    {
                        _suggestRepaintQueued = false;
                        arrivals = new List<string>(_synonymArrivals);
                        _synonymArrivals.Clear();
                    }
                    foreach (var word in arrivals) _composed.RefreshSynonyms(word);
                    // Les signalements n'ont pas bougé : seules les rangées
                    // de boutons se remplissent — reconstruction directe.
                    RebuildCorrectionPanel();
                }));
        }

        /// <summary>L'état du pont (initialisation, prêt, indisponible) vit
        /// dans le panneau Correction — pas de modal, pas de sablier (lot D).</summary>
        private void UpdateGrammarStatus()
        {
            RebuildCorrectionPanel();
        }

        /// <summary>Le dictionnaire personnel (projet + global) part au pont
        /// Grammalecte (1.0.3) : il accorde autour des prénoms genrés et des
        /// noms inventés. À appeler AVANT d'invalider le cache, pour que la
        /// première revérification l'emporte.</summary>
        private void PushLexiconToGrammar()
        {
            if (_grammarBridge == null) return;
            var projectWords = _spellChecker != null ? _spellChecker.ProjectWords
                : _project != null ? _project.Lexicon : null;
            _grammarBridge.SetLexicon(Correction.Grammalecte.PersonalLexicon.Build(projectWords, Settings.AppSettings.Lexicon));
        }

        /// <summary>Ouvrir la page des réglages de correction (2.2.0) : la coquille s'en charge.</summary>
        public Action CorrectionSettingsRequested;

        public void RefreshProofing()
        {
            // 2.2.0, lot 1 : LE profil en vigueur — celui du projet s'il a le sien, sinon celui de l'application.
            var profile = Settings.AppSettings.EffectiveCorrection;
            _checkHost.Profile = profile;
            if (_grammarChecker != null) _grammarChecker.UserOptions = profile.EffectiveGrammarOptions();
            if (_spellChecker != null) _spellChecker.InvalidateLearned();
            PushLexiconToGrammar();
            // Les interrupteurs des Options du correcteur (batch 33) : chaque
            // vérificateur entre ou sort du pilote ; la grammaire et la
            // typographie partagent Grammalecte (le vol est annulé quand il sort).
            if (_spellChecker != null)
            {
                _spellChecker.Neologisms = Settings.AppSettings.NeologismsEnabled;
                SetCheckerPresent(_spellChecker, Settings.AppSettings.SpellEnabled);
                SetCheckerPresent(_familiarChecker, Settings.AppSettings.FamiliarEnabled);
            }
            _repetitionChecker.Radius = Settings.AppSettings.RepetitionRadius;
            SetCheckerPresent(_repetitionChecker,
                Settings.AppSettings.StyleEnabled && Settings.AppSettings.StyleRepetitions);
            SetCheckerPresent(_dialogueChecker,
                Settings.AppSettings.StyleEnabled && Settings.AppSettings.StyleDialogue);
            _composed.LiveTypography = Settings.AppSettings.TypographyLiveEnabled
                ? Settings.AppSettings.TypographyLive : null;
            _composed.AutoCapitalize = Settings.AppSettings.AutoCapitalize; // (24/10)
            if (_styleChecker != null)
            {
                ApplyStyleSettings();
                SetCheckerPresent(_styleChecker,
                    Settings.AppSettings.StyleEnabled && _styleChecker.Wanted);
            }
            if (_grammarChecker != null)
            {
                _grammarChecker.GrammarEnabled = Settings.AppSettings.GrammarEnabled;
                _grammarChecker.TypographyEnabled = Settings.AppSettings.TypographyEnabled;
                SetCheckerPresent(_grammarChecker,
                    Settings.AppSettings.GrammarEnabled || Settings.AppSettings.TypographyEnabled);
            }
            // Les options ont pu changer sans que le texte change : le cache
            // oublie tout ET le différé en vol change de génération (les
            // réponses parties sous les anciennes options sont jetées).
            _checkHost.InvalidateCache();
            RunCheck();
        }

        /// <summary>Un vérificateur entre ou sort du pilote ; un DIFFÉRÉ qui
        /// sort voit son vol annulé (ses réponses n'ont plus de preneur).</summary>
        private void SetCheckerPresent(Correction.IChecker checker, bool wanted)
        {
            var present = _checkHost.Checkers.Contains(checker);
            if (wanted && !present) _checkHost.Add(checker);
            else if (!wanted && present)
            {
                _checkHost.Checkers.Remove(checker);
                if (checker is Correction.IDeferredChecker) _checkHost.CancelDeferred();
            }
        }

        private void ScheduleCheck()
        {
            if (_checkTimer == null || _item == null || !ComposedActive) return;
            _checkTimer.Stop();
            _checkTimer.Start();
        }

        /// <summary>La passe de correction complète : pilote → ondulés →
        /// panneau. Synchrone sur le fil UI, coût mesuré 46 ms / 50 000 mots
        /// (C5) — bien en deçà du debounce de 600 ms qui l'appelle.</summary>
        private void RunCheck() { RunCheck(false); }

        /// <summary>Au-delà de ce nombre de paragraphes, la passe d'ouverture attend que l'écrit soit montré (24/12).</summary>
        internal const int LongCheckParagraphs = 600;

        private void RunCheck(bool deferred)
        {
            if (_checkTimer != null) _checkTimer.Stop();
            if (_item == null || !ComposedActive
                || !Settings.AppSettings.ProofEnabled)
            {
                _findings = new List<Correction.Finding>();
                if (_composed != null && _composed.HasItem) _composed.SetFindings(null);
                RebuildCorrectionPanel();
                return;
            }
            var perf = Perf.Begin();
            _findings = _checkHost.Run(_item.Document, _styles);
            _composed.SetFindings(_findings);
            RebuildCorrectionPanel();
            Perf.End("correction : passe", perf);
            // Une réponse différée (29/11) ne déplace aucune ligne : les bulles restent où elles sont.
            if (deferred) return;
            // Les bulles suivent la recomposition (leurs lignes ont pu bouger
            // sous la frappe) — même debounce, jamais pendant la saisie en
            // bulle (garde anti-vol de focus).
            RebuildAnnotationsPanel();
        }

        /// <summary>L'état du différé, VISIBLE MAIS DISCRET (batch 29,
        /// lot D) : une ligne en tête du panneau Correction — jamais un
        /// modal, jamais un sablier. Dit ce qui est encore en cours, avoue
        /// l'initialisation du premier lancement, et rend l'indisponibilité
        /// lisible sans boîte d'erreur. Nul quand il n'y a rien à dire.</summary>
        private Control BuildGrammarStatusLine()
        {
            if (!Settings.AppSettings.ProofEnabled || !ComposedActive)
                return null;
            string text = null;
            // Le pont sert la grammaire, la typographie (règles de
            // Grammalecte), le style morphologique et les synonymes : la
            // ligne d'état parle au nom de ce qui l'attend (revue du 13/09).
            var parts = new List<string>();
            if (Settings.AppSettings.GrammarEnabled) parts.Add("Grammaire");
            if (Settings.AppSettings.TypographyEnabled) parts.Add("Typographie");
            if (Settings.AppSettings.StyleEnabled && _styleChecker != null && _styleChecker.Wanted)
                parts.Add("Style");
            if (_synonyms != null && _synonyms.PendingCount > 0) parts.Add("Synonymes");
            if (parts.Count > 0 && _grammarBridge != null)
            {
                var state = _grammarBridge.State;
                var who = parts.Count == 1 ? parts[0]
                    : string.Join(", ", parts.GetRange(0, parts.Count - 1).ToArray())
                        + " et " + parts[parts.Count - 1].ToLowerInvariant();
                if (state == Correction.Grammalecte.BridgeState.Starting)
                    text = who + " : Grammalecte s'initialise (une seconde, "
                        + "au premier besoin seulement)…";
                else if (_checkHost.PendingDeferred > 0 || (_synonyms != null && _synonyms.PendingCount > 0))
                    text = who + " : analyse en cours…";
                else if (state == Correction.Grammalecte.BridgeState.Unavailable)
                    text = who + " : Grammalecte indisponible ("
                        + _grammarBridge.StateDetail
                        + ") — l'orthographe et les répétitions continuent.";
            }
            // Les suggestions d'orthographe se préparent en fond (batch 30) —
            // même registre que le différé : visible mais discret.
            if (text == null && PendingSuggestions > 0)
                text = "Orthographe : suggestions en préparation…";
            if (text == null) return null;
            return new TextBlock
            {
                Text = text,
                Foreground = Chrome.SoftText,
                FontSize = 11,
                FontStyle = FontStyle.Italic,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 4)
            };
        }

        /// <summary>Met un mot en file pour le calcul de ses suggestions en
        /// arrière-plan (batch 30). front : les mots du panneau AFFICHÉ
        /// passent devant le préchauffage de l'ouverture — l'utilisateur
        /// regarde ce chapitre-là.</summary>
        private void QueueSuggestion(string word, bool front)
        {
            if (_spellEngine == null || string.IsNullOrEmpty(word)) return;
            var start = false;
            lock (_suggestGate)
            {
                if (front) _suggestWanted.Add(word); // le panneau l'attend : son arrivée le repeindra
                if (_suggestSeen.Add(word))
                {
                    if (front) _suggestQueue.Insert(0, word);
                    else _suggestQueue.Add(word);
                }
                else if (front)
                {
                    // Déjà en file (préchauffage) : la demande d'affichage
                    // le fait passer en tête. Déjà traité : Remove est nul.
                    if (_suggestQueue.Remove(word)) _suggestQueue.Insert(0, word);
                }
                if (!_suggestWorkerRunning && _suggestQueue.Count > 0)
                    start = _suggestWorkerRunning = true;
            }
            if (start)
            {
                // Un fil À PART, sous la priorité normale (04/12, Rémi : « le chargement des suggestions au
                // lancement ralentit pas mal ») : le préchauffage d'un projet entier, c'est des centaines de
                // mots à quelques dizaines de ms chacun — il ne doit disputer le processeur ni au fil
                // d'interface, ni au rendu, ni occuper un fil de la réserve commune.
                var worker = new System.Threading.Thread(SuggestWorker)
                {
                    IsBackground = true,
                    Priority = System.Threading.ThreadPriority.BelowNormal,
                    Name = "suggestions"
                };
                worker.Start();
            }
        }

        /// <summary>L'ouvrier de fond : dépile et chauffe le mémo du moteur
        /// (immuable, verrouillé côté mémo). Le panneau n'est repeint que
        /// pour un mot qu'il ATTEND (demandé en tête de file), et une fois
        /// la file vide — sa ligne d'état s'éteint. Avant le 04/12, chaque mot
        /// du préchauffage reconstruisait le panneau Correction sur le fil
        /// d'interface, qu'il y figure ou non : des centaines de
        /// reconstructions pour rien dans les secondes qui suivent
        /// l'ouverture d'un projet.</summary>
        private void SuggestWorker()
        {
            while (true)
            {
                string word;
                lock (_suggestGate)
                {
                    if (_suggestQueue.Count == 0)
                    {
                        _suggestWorkerRunning = false;
                        _suggestWanted.Clear();
                        break;
                    }
                    word = _suggestQueue[0];
                    _suggestQueue.RemoveAt(0);
                }
                try { _spellEngine.Suggest(word); }
                catch { } // un mot pathologique se tait, la file continue
                bool wanted;
                lock (_suggestGate) wanted = _suggestWanted.Remove(word);
                if (wanted) QueueCorrectionRepaint();
            }
            QueueCorrectionRepaint(); // la file est vide : « suggestions en préparation… » s'efface
        }

        /// <summary>Le correcteur travaille (0.50.0, l'anneau d'activité de
        /// la fenêtre) : Grammalecte s'initialise ou analyse en différé, des
        /// synonymes ou des suggestions d'orthographe se préparent — le même
        /// prédicat que la ligne d'état du panneau Correction.</summary>
        public bool IsProofingBusy
        {
            get
            {
                if (_grammarBridge != null && _grammarBridge.State == Correction.Grammalecte.BridgeState.Starting) return true;
                if (_checkHost != null && _checkHost.PendingDeferred > 0) return true;
                if (_synonyms != null && _synonyms.PendingCount > 0) return true;
                return PendingSuggestions > 0;
            }
        }

        /// <summary>Mots encore en attente de suggestions — l'état « en
        /// préparation » du panneau et de l'indicateur d'ouverture.</summary>
        public int PendingSuggestions
        {
            get
            {
                lock (_suggestGate)
                    return _suggestQueue.Count + (_suggestWorkerRunning ? 1 : 0);
            }
        }

        /// <summary>Préchauffage d'ouverture (batch 30), UN paragraphe : la
        /// passe locale synchrone remplit le cache du pilote (clés par
        /// contenu — le clic sur le chapitre trouvera tout prêt), et les
        /// mots signalés partent en QUEUE de file de suggestions.</summary>
        public void WarmParagraph(TextDocument document, int index)
        {
            foreach (var finding in _checkHost.WarmParagraph(document, index, _styles))
                if (finding.CheckerId == "spelling" && finding.Word.Length > 0)
                    QueueSuggestion(finding.Word, false);
        }

        private void RebuildCorrectionPanel()
        {
            var changed = FindingsChanged;
            if (changed != null) changed();
            if (_corrList == null) return;
            var hovered = _corrHoverKey; // vider la liste peut lever PointerExited sur la fiche survolée
            _corrList.Children.Clear();
            _corrHoverKey = hovered;
            var status = BuildGrammarStatusLine();
            if (status != null) _corrList.Children.Add(status);
            // Plus de filtre d'affichage (30/10) : ce que le correcteur ne
            // relève pas se règle aux options, et n'arrive jamais ici.
            var visible = new List<Correction.Finding>(_findings);
            // La VISIBILITÉ du panneau appartient à la coquille (batch 28) ;
            // ici on ne gère que son CONTENU — vide inclus.
            if (visible.Count == 0)
            {
                _corrList.Children.Add(new TextBlock
                {
                    Text = !Settings.AppSettings.ProofEnabled
                        ? "La vérification est désactivée (bouton « Vérifier », onglet Révision)."
                        : "Aucun signalement — tout est propre.",
                    Foreground = Chrome.SoftText,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                return;
            }
            // Groupé PAR TYPE (13/09) : orthographe, grammaire, typographie,
            // style — un en-tête avec le compte, puis les fiches dans l'ordre
            // du texte. Jamais de troncature SILENCIEUSE : la queue est
            // annoncée.
            const int cap = 150;
            var shown = 0;
            // « Tout développer » / « Tout fermer » (30/10) au-dessus du
            // premier papier.
            var quick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 4) };
            var expandAll = SmallButton("Tout développer", delegate { _corrCollapsed.Clear(); RebuildCorrectionPanel(); });
            expandAll.Tag = "corr-expand-all";
            TightenButton(expandAll);
            var collapseAll = SmallButton("Tout fermer", delegate
            {
                foreach (var category in CategoryOrder) _corrCollapsed.Add(category);
                RebuildCorrectionPanel();
            });
            collapseAll.Tag = "corr-collapse-all";
            TightenButton(collapseAll);
            quick.Children.Add(expandAll);
            quick.Children.Add(collapseAll);
            _corrList.Children.Add(quick);
            foreach (var category in CategoryOrder)
            {
                var group = new List<Correction.Finding>();
                foreach (var finding in visible)
                    if (finding.Category == category) group.Add(finding);
                if (group.Count == 0) continue;
                // L'en-tête existe TOUJOURS (revue du 13/09) : une catégorie
                // coupée par le plafond dit « 150 sur 160 », une catégorie
                // entière au-delà dit qu'elle est là sans être montrée —
                // jamais de relevés invisibles sans en-tête.
                var room = Math.Max(0, Math.Min(group.Count, cap - shown));
                // Chaque catégorie dans un PAPIER à bords arrondis (30/10,
                // Rémi), replié au clic sur son titre.
                var body = new StackPanel { IsVisible = !_corrCollapsed.Contains(category), Margin = new Thickness(0, 2, 0, 0) };
                for (var i = 0; i < room; i++)
                {
                    body.Children.Add(BuildFindingRow(group[i]));
                    shown++;
                }
                var paper = new StackPanel();
                paper.Children.Add(CategoryHeader(category, room, group.Count, body));
                paper.Children.Add(body);
                _corrList.Children.Add(new Border
                {
                    Background = Chrome.CardBg,
                    BorderBrush = Chrome.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(4, 3, 4, 3),
                    Margin = new Thickness(0, 0, 0, 6),
                    Child = paper,
                    Tag = "corr-paper"
                });
            }
            if (visible.Count > cap)
                _corrList.Children.Add(new TextBlock
                {
                    Text = "… et " + (visible.Count - cap) + " autres signalements"
                        + " — naviguer avec ◀ ▶ (Révision), la liste suit les corrections",
                    Foreground = Chrome.SoftText,
                    FontSize = 11,
                    Margin = new Thickness(14, 4, 0, 2)
                });
        }

        /// <summary>L'en-tête d'un groupe du panneau (13/09) : pastille de
        /// la catégorie, libellé, compte — « (n) », « (n sur N) » si le
        /// plafond a coupé, « (N, au-delà des fiches affichées) » si rien
        /// du groupe n'est montré.</summary>
        private Control CategoryHeader(Correction.FindingCategory category, int shown, int count, StackPanel body)
        {
            var label = ComposedRenderer.CategoryLabel(category);
            var row = new DockPanel { Margin = new Thickness(4, 3, 4, 3), Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent, Tag = "corr-head" };
            var chevron = new TextBlock
            {
                Text = _corrCollapsed.Contains(category) ? "▸" : "▾",
                Foreground = Chrome.FaintText,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            DockPanel.SetDock(chevron, Dock.Right);
            row.Children.Add(chevron);
            row.Children.Add(ComposedRenderer.FindingDot(ComposedRenderer.FindingPen(category), 8));
            row.Children.Add(new TextBlock
            {
                Text = label + (shown == count ? " (" + count + ")"
                    : shown == 0 ? " (" + count + ", au-delà des fiches affichées)"
                    : " (" + shown + " sur " + count + ")"),
                Foreground = Chrome.SoftText,
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) return;
                if (_corrCollapsed.Contains(category)) _corrCollapsed.Remove(category);
                else _corrCollapsed.Add(category);
                body.IsVisible = !_corrCollapsed.Contains(category);
                chevron.Text = body.IsVisible ? "▾" : "▸";
                e.Handled = true;
            };
            return row;
        }

        /// <summary>Un bouton du panneau resserré en hauteur (30/10, Rémi) :
        /// les suggestions et les actions tiennent sur une ligne basse.</summary>
        private static void TightenButton(Button button)
        {
            button.Height = 22;
            button.MinHeight = 22;
            button.Padding = new Thickness(7, 0, 7, 0);
            button.FontSize = 11;
            button.Margin = new Thickness(0, 0, 4, 3);
        }

        /// <summary>Le fond d'un relevé survolé (30/10) : pas l'accent, la
        /// teinte du papier foncée en clair, éclaircie en sombre.</summary>
        private static IBrush FindingHoverBrush()
        {
            var card = Chrome.CardBg.Color;
            return new SolidColorBrush(Chrome.Blend(card, Chrome.Dark ? Colors.White : Colors.Black, 0.07));
        }

        /// <summary>Le passage couvert par un signalement SANS Word (la
        /// grammaire vise une plage, pas un mot) — extrait du document
        /// vivant, borné à 40 caractères.</summary>
        /// <summary>Le texte plat du paragraphe d’un signalement — l’ancre d’un « Ignorer ici » enregistré.</summary>
        private string ParagraphTextOf(Correction.Finding finding)
        {
            if (_item == null || finding.ParagraphIndex < 0 || finding.ParagraphIndex >= _item.Document.Paragraphs.Count) return null;
            return PivotEdit.FlatText(_item.Document.Paragraphs[finding.ParagraphIndex]);
        }

        private string ExcerptOf(Correction.Finding finding)
        {
            if (_item == null || finding.ParagraphIndex < 0
                || finding.ParagraphIndex >= _item.Document.Paragraphs.Count)
                return "…";
            var text = PivotEdit.FlatText(
                _item.Document.Paragraphs[finding.ParagraphIndex]);
            if (finding.Start < 0 || finding.Length <= 0
                || finding.End > text.Length)
                return "…";
            return text.Substring(finding.Start, Math.Min(finding.Length, 40));
        }

        /// <summary>Une fiche de signalement du panneau de droite (batch 28) :
        /// pastille + mot cliquable, message enroulé, puis suggestions et
        /// « Ignorer » — la colonne est étroite, tout s'empile.</summary>
        private Control BuildFindingRow(Correction.Finding finding)
        {
            // La fiche (30/10, Rémi) : une zone arrondie qui s'éclaire au
            // survol et mène au passage d'un clic n'importe où (les boutons
            // exceptés) ; à gauche, la puce et un trait vertical de sa couleur
            // sur toute la hauteur ; à droite, le mot, le message, les
            // suggestions tout de suite dessous, puis les actions.
            var pen = ComposedRenderer.FindingPen(finding);
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Margin = new Thickness(0)
            };
            var gutter = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(0, 2, 8, 0) };
            var dot = ComposedRenderer.FindingDot(pen, 8);
            dot.Margin = new Thickness(0);
            dot.VerticalAlignment = VerticalAlignment.Top;
            gutter.Children.Add(dot);
            var line = new Border
            {
                Width = 2,
                Background = pen.Brush,
                CornerRadius = new CornerRadius(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(0, 3, 0, 1),
                Opacity = 0.75
            };
            Grid.SetRow(line, 1);
            gutter.Children.Add(line);
            grid.Children.Add(gutter);

            var content = new StackPanel();
            Grid.SetColumn(content, 1);
            content.Children.Add(new TextBlock
            {
                Text = "« " + (finding.Word.Length > 0
                    ? finding.Word : ExcerptOf(finding)) + " »",
                Foreground = Chrome.Ink,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            content.Children.Add(new TextBlock
            {
                Text = finding.Message,
                Foreground = Chrome.SoftText,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 3),
                // Le détail long du signalement (Finding.Detail) se lit au
                // survol — le panneau reste court.
                [ToolTip.TipProperty] = string.IsNullOrEmpty(finding.Detail) ? null : finding.Detail
            });

            // Suggestions PRÊTES seulement (batch 30) : le calcul se fait en
            // fond, la rangée se remplit à la repeinture coalescée. Les
            // synonymes prennent la casse du mot remplacé ; les autres
            // suggestions s'appliquent TELLES QUELLES (un mot appris
            // « d'Artagnan » garde sa casse — revue du 13/09).
            var suggestions = SuggestionsFor(finding, 3, true);
            var synonyms = finding.Suggests == Correction.SuggestionSource.Synonyms;
            if (suggestions.Count > 0)
            {
                var row = new WrapPanel();
                for (var i = 0; i < suggestions.Count && i < 3; i++)
                {
                    var findingRef = finding;
                    var replacement = synonyms
                        ? Correction.Typography.KeepCase(finding.Word, suggestions[i]) : suggestions[i];
                    var apply = SmallButton(replacement,
                        delegate { _composed.ApplySuggestion(findingRef, replacement); });
                    TightenButton(apply);
                    // Une correction qui ne se voit pas (une espace à poser, un caractère à ôter —
                    // 30/11, Rémi) : UNE COCHE qui corrige sur-le-champ, pas un bouton vide.
                    var unseen = Ui.UnseenSuggestion(replacement);
                    if (unseen != null)
                    {
                        apply.Content = Icons.Check(12, Chrome.Ink);
                        apply.MinWidth = 30;
                        apply.Tag = "corr-fix";
                        ToolTip.SetTip(apply, "Corriger : " + unseen);
                    }
                    else ToolTip.SetTip(apply, "Remplacer par « " + replacement + " »");
                    row.Children.Add(apply);
                }
                content.Children.Add(row);
            }

            // Les actions (30/10, Rémi) : « Ajouter au dictionnaire » quand le
            // mot a l'air d'un nom propre, « Ignorer » = cette occurrence
            // seulement (session), « Ignorer partout » = le mot (ou la règle)
            // dans tout CET écrit, inscrit au .plot — ni le projet, ni
            // l'application.
            var actions = new WrapPanel();
            var actionRef = finding;
            if (LooksLikeProperNoun(finding))
            {
                var learn = SmallButton("Ajouter au dictionnaire", delegate { var _ = LearnFinding(actionRef, true); });
                TightenButton(learn);
                learn.Tag = "corr-learn";
                ToolTip.SetTip(learn, "« " + finding.Word + " » a l'air d'un nom propre : l'apprendre au dictionnaire du projet, avec sa nature");
                actions.Children.Add(learn);
            }
            var ignore = SmallButton("Ignorer", Chrome.Warn, delegate { IgnoreHere(actionRef); });
            TightenButton(ignore);
            ignore.Tag = "corr-ignore";
            ToolTip.SetTip(ignore, "Taire ce signalement, ici seulement");
            actions.Children.Add(ignore);
            var itemKey = Correction.CheckerHost.ItemKey(finding);
            if (itemKey != null)
            {
                var everywhere = SmallButton("Ignorer partout", Chrome.Warn, delegate { IgnoreInItem(actionRef); });
                TightenButton(everywhere);
                everywhere.Tag = "corr-ignore-item";
                ToolTip.SetTip(everywhere, itemKey.StartsWith(Correction.CheckerHost.RulePrefix, StringComparison.Ordinal)
                    ? "Ne plus relever cette règle dans cet écrit (pas dans les autres)"
                    : "Ne plus relever « " + finding.Word + " » dans cet écrit (pas dans les autres)");
                actions.Children.Add(everywhere);
            }
            content.Children.Add(actions);
            grid.Children.Add(content);

            var card = new Border
            {
                Child = grid,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 4, 4, 2),
                Margin = new Thickness(0, 0, 0, 2),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Tag = "corr-finding"
            };
            var hover = FindingHoverBrush();
            var hoverKey = finding.RuleId + "|" + finding.ParagraphIndex + "|" + finding.Start + "|" + finding.Word;
            if (_corrHoverKey == hoverKey) card.Background = hover; // reconstruite sous la souris : déjà éclairée
            card.PointerEntered += delegate { _corrHoverKey = hoverKey; card.Background = hover; };
            card.PointerExited += delegate
            {
                if (_corrHoverKey == hoverKey) _corrHoverKey = null;
                card.Background = Brushes.Transparent;
            };
            var goRef = finding;
            card.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                // Un bouton a déjà pris le clic (e.Handled) : on n'arrive pas ici.
                if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
                _composed.GoToFinding(goRef);
                e.Handled = true;
            };
            return card;
        }

        /// <summary>Signalement suivant/précédent depuis le caret composé —
        /// boucle en bout de course, comme la navigation d'annotations.</summary>
        private void NavigateFinding(int direction)
        {
            if (_findings.Count == 0 || !ComposedActive) return;
            int paragraph, offset;
            _composed.CaretLocation(out paragraph, out offset);
            Correction.Finding target = null;
            if (direction > 0)
            {
                foreach (var finding in _findings)
                    if (finding.ParagraphIndex > paragraph
                        || (finding.ParagraphIndex == paragraph && finding.Start > offset))
                    { target = finding; break; }
                if (target == null) target = _findings[0];
            }
            else
            {
                for (var i = _findings.Count - 1; i >= 0; i--)
                {
                    var finding = _findings[i];
                    if (finding.ParagraphIndex < paragraph
                        || (finding.ParagraphIndex == paragraph && finding.End < offset))
                    { target = finding; break; }
                }
                if (target == null) target = _findings[_findings.Count - 1];
            }
            _composed.GoToFinding(target);
        }

        /// <summary>Ids d'annotations dans l'ordre du texte (le pivot est
        /// toujours vivant).</summary>
        private List<string> AnnotationOrderLive()
        {
            return _item == null ? new List<string>() : _item.Document.AnnotationOrder(false);
        }

        /// <summary>Le passage annoté tel qu'affiché (extrait de la bulle).</summary>
        private string AnnotatedTextLive(string id)
        {
            return _item.Document.AnnotatedText(id);
        }

        /// <summary>Annoter la sélection : ancre un commentaire neuf au passage
        /// et ouvre son champ dans le panneau.</summary>
        public void CreateAnnotation()
        {
            if (_item == null) return;
            // Annoter en mode masqué réaffiche les annotations (façon Word) :
            // on veut voir naître la bulle qu'on crée.
            if (!Settings.AppSettings.ShowAnnotations)
            {
                Settings.AppSettings.ShowAnnotations = true;
                Settings.AppSettings.Save();
                if (_annVisibleBtn != null) _annVisibleBtn.IsChecked = true;
                ApplyAnnotationVisibility();
            }
            var annotation = new Annotation
            {
                Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            };
            var anchored = ComposedActive && _composed.AnnotateSelection(annotation.Id);
            if (!anchored)
            {
                MessageDialog.Show(Ui.OwnerOf(this),
                    "Sélectionnez d'abord le passage à annoter — ou cliquez une image.",
                    "Révision", MessageButtons.OK, MessageIcon.Information);
                return;
            }
            _item.Document.Annotations.Add(annotation);
            NotifyEdited();
            RebuildAnnotationsPanel();
            FocusAnnotation(annotation.Id);
        }

        /// <summary>Navigation ruban : va à l'annotation suivante/précédente
        /// après celle du caret (ou la première/dernière).</summary>
        private void NavigateAnnotation(int direction)
        {
            var order = AnnotationOrderLive();
            if (order.Count == 0) return;
            var current = ComposedActive ? _composed.AnnotationAtCaret() : null;
            var index = current == null ? -1 : order.IndexOf(current);
            index = index < 0
                ? (direction > 0 ? 0 : order.Count - 1)
                : (index + direction + order.Count) % order.Count;
            GoToAnnotation(order[index]);
        }

        /// <summary>Remplace une plage plate dans la surface composée (une
        /// occurrence du document ouvert, b37) — un cran d'annulation LOCAL,
        /// comme une frappe. Rend faux si le composé n'est pas la surface.</summary>
        public bool ReplaceRange(int paragraph, int start, int length, string text)
        {
            if (_item == null || !ComposedActive) return false;
            _composed.ReplaceRange(paragraph, start, length, text);
            return true;
        }

        /// <summary>Sélectionne une plage plate du pivot dans la surface
        /// composée (une occurrence de la recherche projet, b37).</summary>
        public void GoToRange(int paragraph, int start, int end)
        {
            if (_item == null || !ComposedActive) return;
            _composed.SelectRange(paragraph, start, end);
        }

        /// <summary>Sélectionne le passage d'une annotation et l'amène à l'écran.</summary>
        public void GoToAnnotation(string id)
        {
            if (!ComposedActive) return;
            _composed.GoToAnnotation(id);
            _composed.FocusSurface();
        }

        /// <summary>Résout/rouvre : la teinte s'éteint ou revient, l'ancre reste.</summary>
        private void ToggleAnnotationResolved(Annotation annotation)
        {
            if (ComposedActive) _composed.PushUndoPoint(false); // Ctrl+Z rend l'état d'avant (21/11)
            annotation.Resolved = !annotation.Resolved;
            if (ComposedActive) _composed.RefreshAnnotation(annotation.Id);
            NotifyEdited();
            _forceBubbleRebuild = true;   // la bulle a le clavier (son bouton) : elle se rebâtit quand même, « Rouvrir » à la place
            _focusBubbleRequested = true; // …et le rend à son champ, pour se replier quand on la quitte
            RebuildAnnotationsPanel();
        }

        /// <summary>Supprime l'annotation : commentaire ET ancres.</summary>
        private void DeleteAnnotation(Annotation annotation)
        {
            if (_activeBubbleId == annotation.Id) _activeBubbleId = null;
            // Les ancres d'abord : leur cran d'annulation garde encore le commentaire (21/11),
            // Ctrl+Z rend donc l'annotation entière, pas ses seules ancres.
            if (ComposedActive) _composed.ClearAnnotation(annotation.Id);
            _item.Document.Annotations.Remove(annotation);
            NotifyEdited();
            _forceBubbleRebuild = true;
            RebuildAnnotationsPanel();
        }

        /// <summary>Applique le réglage « annotations visibles » : recomposition
        /// (la teinte vient du moteur) et bulles.</summary>
        private void ApplyAnnotationVisibility()
        {
            if (_item == null || !ComposedActive) return;
            _composed.RefreshComposition();
            RebuildAnnotationsPanel();
        }

        /// <summary>Reprogramme les bulles d'annotation (le panneau du bas a
        /// disparu au B.4 : l'édition vit dans les bulles).</summary>
        public void RebuildAnnotationsPanel()
        {
            SyncAnnotationAuthors();
            // Les annotations s'éditent dans leurs bulles, à droite des pages.
            // Cette méthode — appelée par tous les chemins historiques —
            // reprogramme les bulles après le layout (la géométrie des pages
            // doit être posée).
            Ui.Post(DispatcherPriority.Loaded, new Action(RebuildAnnotationBubbles));
        }

        // -------------------------------------------------- bulles façon Word

        // Bulle « dépliée » : son commentaire s'édite sur place, avec les
        // commandes Résoudre/Supprimer — les autres n'affichent qu'un aperçu.
        private string _activeBubbleId;
        private bool _focusBubbleRequested; // création : champ prêt à la frappe
        private TextBox _activeBubbleEditor;

        private bool _forceBubbleRebuild; // Résoudre / Supprimer : la bulle se rebâtit même si elle a le clavier (29/11)

        private void RebuildAnnotationBubbles()
        {
            var force = _forceBubbleRebuild;
            _forceBubbleRebuild = false;
            RebuildAnnotationBubbles(force);
        }

        /// <summary>Reconstruit les bulles de commentaire à droite des pages.
        /// Chaque bulle est posée à la hauteur de son passage, empilée sans
        /// chevauchement, reliée à la page par un filet or. force : passe
        /// outre la garde anti-vol de focus (dépliage/repli volontaire).</summary>
        private void RebuildAnnotationBubbles(bool force)
        {
            var perf = Perf.Begin();
            try { RebuildAnnotationBubblesCore(force); }
            finally { Perf.End("annotations : bulles", perf); }
            PlaceAnnotateFloat(); // la couche vient d'être vidée : le bouton « Annoter » y revient (02/12)
            Ui.Post(DispatcherPriority.Loaded, new Action(UpdateRulers)); // la colonne a pu changer de largeur
        }

        private void RebuildAnnotationBubblesCore(bool force)
        {
            if (_composed == null) return;
            var layer = _composed.AnnotationBubbleLayer;
            // Ne pas voler le focus d'une bulle en cours de frappe — ni la rebâtir sous un bouton qu'on
            // est en train de cliquer (29/11) : une passe de correction tombée entre la pression et le
            // relâchement remplaçait « Résoudre » par un jumeau, et le clic se perdait.
            if (!force)
                foreach (var child in layer.Children)
                {
                    var host = child as Border;
                    if (host != null && Ui.FocusWithin(host)) return;
                }
            layer.Children.Clear();
            layer.Width = FloatRoom(); // la place du bouton « Annoter », à demeure : la colonne ne bouge pas quand il paraît (02/12)
            _activeBubbleEditor = null;
            if (_item == null || _calm || !ComposedActive
                || !Settings.AppSettings.ShowAnnotations) return;
            var order = AnnotationOrderLive();
            if (order.Count == 0) return;

            const double bubbleWidth = 190;
            var gold = new SolidColorBrush(Color.FromRgb(0xC9, 0xA2, 0x27));
            var pageRight = _composed.PagesRightX();
            if (pageRight <= 0) return;

            var anchors = _composed.AnnotationAnchorYs(); // toutes les ancres en une traversée (29/11)
            var lastBottom = 0.0;
            foreach (var id in order)
            {
                var annotation = _item.Document.FindAnnotation(id);
                if (annotation == null) continue;
                if (!AnnotationShown(annotation)) continue; // le filtre par relecteur (02/12)
                double y; // en colonne
                if (!anchors.TryGetValue(id, out y) || y < 0) continue;
                y = Math.Max(y, lastBottom + 6);

                var bubble = BuildAnnotationBubble(annotation, gold, bubbleWidth, layer);
                Canvas.SetLeft(bubble, pageRight + 16);
                Canvas.SetTop(bubble, y);
                // Filet de liaison, du bord de page à la bulle.
                var link = new Line
                {
                    StartPoint = new Point(pageRight - 2, y + 12),
                    EndPoint = new Point(pageRight + 16, y + 12),
                    Stroke = gold,
                    StrokeThickness = 1,
                    Opacity = annotation.Resolved ? 0.4 : 0.8
                };
                layer.Children.Add(link);
                layer.Children.Add(bubble);

                bubble.Measure(new Size(bubbleWidth, double.PositiveInfinity));
                lastBottom = y + Math.Max(34, bubble.DesiredSize.Height);
            }
            // La surface s'élargit pour que les bulles comptent dans l'étendue
            // de défilement.
            layer.Width = pageRight + 16 + bubbleWidth + 12;

            // Élargir la couche décale les pages (colonnes centrées) : les
            // règles doivent suivre APRÈS la passe de mise en page — sinon
            // elles mentent jusqu'au prochain défilement (b43).
            Ui.Post(DispatcherPriority.Loaded, new Action(UpdateRulers));

            // Après création : le champ de la bulle neuve est prêt à la frappe.
            if (_focusBubbleRequested && _activeBubbleEditor != null)
            {
                _focusBubbleRequested = false;
                var editor = _activeBubbleEditor;
                Ui.Post(DispatcherPriority.Input, new Action(delegate
                {
                    editor.Focus();
                    editor.CaretIndex = (editor.Text ?? "").Length;
                }));
            }
        }

        /// <summary>Une bulle façon Word. Repliée : extrait + aperçu du
        /// commentaire. Dépliée (clic, ou création) : champ d'édition et
        /// commandes Résoudre/Supprimer sur place ; elle se replie quand le
        /// focus la quitte. layer : la couche de la colonne composée.</summary>
        private Border BuildAnnotationBubble(Annotation annotation, IBrush gold,
            double width, Canvas layer)
        {
            var active = annotation.Id == _activeBubbleId;
            var panel = new StackPanel();
            // Une remarque de relecture (2.0.0, 02/12) : qui l'a écrite — chaque relecteur sa couleur —
            // et sa nature ; le liseré de la bulle prend la couleur du relecteur.
            var fromReader = !string.IsNullOrEmpty(annotation.Author);
            if (fromReader || ReviewKinds.Known(annotation.Kind))
            {
                var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2), Tag = "annotation-origin" };
                if (fromReader)
                {
                    var readerBrush = new SolidColorBrush(ReaderColor(annotation.Author));
                    gold = readerBrush;
                    who.Children.Add(new TextBlock { Text = annotation.Author, Foreground = readerBrush, FontSize = 10, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 110 });
                }
                if (ReviewKinds.Known(annotation.Kind))
                    who.Children.Add(new TextBlock { Text = (fromReader ? "  ·  " : "") + ReviewKinds.Label(annotation.Kind), Foreground = Chrome.SoftText, FontSize = 10 });
                panel.Children.Add(who);
            }
            var excerptText = AnnotatedTextLive(annotation.Id).Trim();
            if (excerptText.Length > 36) excerptText = excerptText.Substring(0, 36) + "…";
            var excerpt = new TextBlock
            {
                Text = "« " + excerptText + " »",
                Foreground = Chrome.SoftText,
                FontStyle = FontStyle.Italic,
                FontSize = 10,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Cursor = new Cursor(StandardCursorType.Hand),
                [ToolTip.TipProperty] = "Aller au passage"
            };
            excerpt.PointerPressed += delegate { GoToAnnotation(annotation.Id); };
            panel.Children.Add(excerpt);

            if (active)
            {
                var comment = new TextBox
                {
                    Text = annotation.Text,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    AcceptsReturn = true,
                    MinHeight = 36,
                    Margin = new Thickness(0, 4, 0, 0),
                    [ToolTip.TipProperty] = "Le commentaire de révision"
                };
                comment.TextChanged += delegate
                {
                    if (annotation.Text == (comment.Text ?? "")) return; // la pose du texte à l'ouverture de la bulle
                    if (ComposedActive) _composed.PushUndoPoint(true); // les frappes rapprochées : un seul cran (21/11)
                    annotation.Text = comment.Text;
                    NotifyEdited();
                };
                panel.Children.Add(comment);
                _activeBubbleEditor = comment;

                var buttons = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 5, 0, 0)
                };
                var resolve = SmallButton(annotation.Resolved ? "Rouvrir" : "Résoudre",
                    delegate { ToggleAnnotationResolved(annotation); });
                resolve.FontSize = 10;
                // LE CLAVIER RESTE DANS LA BULLE (29/11/2026, Rémi : « on ne peut plus résoudre ou supprimer les
                // annotations ») : ces boutons ne prenaient pas le clavier (Buttons.Dress), la pression de la
                // souris l'envoyait donc à la page — la bulle, le croyant parti, se repliait AVANT le
                // relâchement, et le clic tombait dans le vide. Eux le prennent : il ne quitte pas la bulle.
                resolve.Focusable = true;
                ToolTip.SetTip(resolve, annotation.Resolved ? "Réactiver l'annotation" : "Marquer comme traitée");
                buttons.Children.Add(resolve);
                var remove = SmallButton("Supprimer",
                    delegate { DeleteAnnotation(annotation); });
                remove.FontSize = 10;
                remove.Focusable = true;
                ToolTip.SetTip(remove, "Supprimer le commentaire");
                buttons.Children.Add(remove);
                panel.Children.Add(buttons);
            }
            else if ((annotation.Text ?? "").Trim().Length > 0)
                panel.Children.Add(new TextBlock
                {
                    Text = (annotation.Text ?? "").Trim(),
                    Foreground = Chrome.Ink,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 58,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            else
                panel.Children.Add(new TextBlock
                {
                    Text = "(cliquer pour commenter)",
                    Foreground = Chrome.SoftText,
                    FontStyle = FontStyle.Italic,
                    FontSize = 10,
                    Margin = new Thickness(0, 3, 0, 0)
                });

            var bubble = new Border
            {
                Width = width,
                Background = Chrome.BarBgLight,
                BorderBrush = gold, // liseré or, épais côté page (façon Word)
                BorderThickness = new Thickness(3, 1, 1, 1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 5, 8, 6),
                Opacity = annotation.Resolved ? (active ? 0.75 : 0.5) : 1.0,
                Cursor = active ? null : new Cursor(StandardCursorType.Hand),
                Child = panel,
                Tag = annotation.Id
            };
            bubble.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (_activeBubbleId == annotation.Id) return;
                _activeBubbleId = annotation.Id;
                _focusBubbleRequested = true;
                RebuildAnnotationBubbles(true);
                e.Handled = true;
            };
            // Le départ du clavier (LostFocus remonte de l'éditeur de la bulle) :
            // vérifié après coup, quand le nouveau foyer est posé.
            bubble.LostFocus += delegate
            {
                Ui.Post(DispatcherPriority.Background, new Action(delegate
                {
                    if (Ui.FocusWithin(bubble) || _activeBubbleId != annotation.Id)
                        return;
                    // Une bulle détachée par une reconstruction n'est pas un vrai
                    // départ de focus — seule la bulle encore affichée se replie.
                    if (!layer.Children.Contains(bubble)) return;
                    _activeBubbleId = null;
                    RebuildAnnotationBubbles(true);
                }));
            };
            return bubble;
        }

        /// <summary>Ouvre le champ de commentaire d'une annotation après sa
        /// création — les bulles viennent d'être programmées
        /// (RebuildAnnotationsPanel) : celle-ci naîtra dépliée, champ
        /// focalisé, sur l'une ou l'autre surface (B.4).</summary>
        private void FocusAnnotation(string id)
        {
            _activeBubbleId = id;
            _focusBubbleRequested = true;
        }

        private void BuildPage()
        {
            _composed = new ComposedView { IsVisible = false };
            _composed.Edited += delegate { NotifyEdited(); };
            _composed.StylesRestored += delegate(StyleSheet sheet) { var h = StylesRestored; if (h != null) h(sheet); };
            _composed.LooseLinesRequested += delegate { if (Profiles.Enabled(Profiles.LooseLines)) ApplyLooseLines(!Marabook.Settings.AppSettings.ShowLooseLines); };
            _composed.MarksRequested += delegate
            {
                // Le raccourci « Caractères d'impression » (22/09) : même
                // chemin que le clic sur le bouton du ruban.
                if (_marksBtn == null) return;
                _marksBtn.IsChecked = !(_marksBtn.IsChecked == true);
                var handler = MarksToggled;
                if (handler != null) handler(_marksBtn.IsChecked == true);
            };
            _composed.NoteEditingStarted += delegate(string id) { _lastNoteId = id; };
            _composed.FindingIgnoreHere += IgnoreHere;
            _composed.FindingIgnoreProject += IgnoreInProject;
            _composed.FindingIgnoreRule += IgnoreRule;
            // « Conjuguer » ne se propose que sur un verbe (30/11) : le dictionnaire le sait.
            _composed.VerbLookup = delegate(string word)
            {
                var engine = Correction.SpellDictionary.Default;
                return engine == null || engine.IsVerbForm(word);
            };
            _composed.HistoryStepped += delegate(bool undone, string label, string detail)
            {
                var handler = HistoryStepped;
                if (handler != null) handler(undone, label, detail);
            };
            _composed.LinkClicked += delegate(string title)
            {
                var handler = LinkClicked;
                if (handler != null) handler(title);
            };
            _composed.LinkEditRequested += delegate
            {
                var handler = LinkEditRequested;
                if (handler != null) handler();
            };
            _composed.LinksChanged += delegate
            {
                var handler = LinksChanged;
                if (handler != null) handler();
            };
            _composed.ConjugateRequested += delegate(string word) { var handler = ConjugateRequested; if (handler != null) handler(word); };
            _composed.ReadAloudRequested += delegate { var handler = ReadAloudRequested; if (handler != null) handler(); };
            _composed.DefinitionRequested += delegate(LexiconEntry entry, bool projectScope)
            {
                var handler = DefinitionRequested;
                if (handler != null) handler(entry, projectScope);
            };
            _composed.PageInfoChanged += delegate(int page, int total)
            {
                var handler = PageInfoChanged;
                if (handler != null && _item != null) handler(page, total);
            };
            _composed.SelectionStateChanged += delegate
            {
                PlaceAnnotateFloat(); // le raccourci d'annotation suit la sélection (02/12)
                SyncTrackingBox();
                SyncToolbarComposed();
                SyncImageTab(); // l'onglet Image suit l'image sélectionnée (0.50.0)
                // L'image sélectionnée a bougé ou changé de taille (glisser,
                // poignée, flèche, alignement) : le rail suit en direct.
                if (_composed.SelectedImage != null)
                {
                    var changed = ImageChanged;
                    if (changed != null) changed();
                }
            };
            _composed.ImageSelectionChanged += delegate
            {
                SyncImageTab();
                FollowImageSelection(); // l'onglet Image s'ouvre avec l'image
                var handler = ImageSelectionChanged;
                if (handler != null) handler();
            };
            _composed.ImageAnnotateRequested += CreateAnnotation; // menu contextuel de l'image
            _composed.ImageReplaceRequested += ReplaceSelectedImage;
            _composed.ImageActivated += delegate { var activated = ImageActivated; if (activated != null) activated(); };
            _composed.ImageSlotActivated += ReplaceSelectedImage; // un emplacement vide : le double-clic choisit son image (lot D)
            _composed.ImageSaveRequested += delegate
            {
                var handler = ImageSaveRequested;
                if (handler != null) handler();
            };

            var centerHost = new Grid();
            centerHost.Children.Add(_composed);
            // Règles cm (Ctrl+R) : bandes fixes au bord du viewport, nourries
            // des rectangles de pages à l'écran ; la verticale repart à zéro
            // à chaque page.
            // ClipToBounds (13/09) : une règle dessine au-delà de sa bande
            // quand on défile (ses graduations suivaient la page jusque sur
            // le ruban) — WPF ne rogne pas OnRender de lui-même.
            _rulerV = new RulerView(true)
            {
                Width = RulerView.Thickness,
                HorizontalAlignment = HorizontalAlignment.Left,
                IsVisible = false,
                ClipToBounds = true
            };
            _rulerH = new RulerView(false)
            {
                Height = RulerView.Thickness,
                VerticalAlignment = VerticalAlignment.Top,
                IsVisible = false,
                ClipToBounds = true
            };
            centerHost.Children.Add(_rulerV);
            centerHost.Children.Add(_rulerH);
            BuildFloating(centerHost); // « Retour en haut » et « Annoter » (02/12)
            _composed.ScrollChanged += delegate { _lastScrollTick = Environment.TickCount64; UpdateRulers(); SyncTopFloat(); };
            _composed.PanShiftChanged += delegate { UpdateRulers(); SyncCentreFloat(); }; // la page tirée dans le vide (11/12)
            Children.Add(centerHost); // last child fills the remaining space

            AddHandler(PointerWheelChangedEvent, delegate(object sender, PointerWheelEventArgs e)
            {
                if (!Ui.HasCommand(e.KeyModifiers)) return;
                e.Handled = true;
                var handler = ZoomStepRequested;
                if (handler != null) handler(e.Delta.Y > 0 ? 10 : -10);
            }, RoutingStrategies.Tunnel);
        }

        /// <summary>Zoom factor of the page surface (1.0 = 100 %).</summary>
        public void SetZoom(double factor)
        {
            Ui.Post(DispatcherPriority.Loaded, new Action(UpdateRulers));
            _zoom = Math.Max(0.5, Math.Min(3.0, factor));
            if (_composed != null) _composed.SetZoom(_zoom);
        }

        // ============================================================= page setup

        /// <summary>Applies the project's page setup to the editing surface:
        /// paper size, real margins, optional margin guides, hyphenation.</summary>
        /// <summary>La page de l'écrit qu'on S'APPRÊTE à charger (24/12) : retenue, sans recomposer celui qui
        /// est encore attaché — LoadItem, appelé juste après, compose le nouveau avec elle.</summary>
        public void SetPageSetupForLoad(PageSetup setup)
        {
            if (setup != null) _pageSetup = setup;
        }

        public void ApplyPageSetup(PageSetup setup)
        {
            if (setup != null) _pageSetup = setup;
            SyncPageTab();
            if (ComposedActive) _composed.RefreshComposition();
            SyncBaseline(_pageSetup); // le pas « auto » se relit sur la composition neuve
        }

        /// <summary>Toggles a manual page break above the caret's paragraph.</summary>
        public void InsertPageBreak()
        {
            if (_item == null || !ComposedActive) return;
            _composed.TogglePageBreak();
        }

        // ============================================================= item lifecycle

        public void SetStyleSheet(StyleSheet styles)
        {
            _styles = styles;
            RefreshStyleCombo();
        }

        /// <summary>Le combo des styles pour l'écrit ouvert (22/09) : les
        /// globaux, ceux de son livre, les siens — jamais les séparateurs —
        /// chacun dans sa police, avec l'icône de sa portée.</summary>
        private void RefreshStyleCombo()
        {
            if (_styles == null || _styleCombo == null) return;
            _syncing = true;
            _styleCombo.Items.Clear();
            foreach (var style in _styles.VisibleFor(_item))
            {
                // Le nom seul, dans la police de l'interface (29/09) : l'aperçu
                // dans la police du style rendait la liste illisible.
                var label = new TextBlock
                {
                    Text = style.Name,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var icon = StylesPanel.ScopeIcon(style, 10);
                if (icon != null) row.Children.Add(icon);
                row.Children.Add(label);
                _styleCombo.Items.Add(new ComboBoxItem { Content = row, Tag = style.Id });
            }
            _syncing = false;
        }

        /// <summary>Le libellé d'une entrée du combo des styles.</summary>
        private static TextBlock StyleLabelOf(ComboBoxItem entry)
        {
            var row = entry == null ? null : entry.Content as StackPanel;
            if (row == null) return null;
            foreach (var child in row.Children)
            {
                var label = child as TextBlock;
                if (label != null) return label;
            }
            return null;
        }

        /// <summary>Binds the editor to the open project (image store).</summary>
        public void SetProject(Project project)
        {
            _project = project;
            // Le profil de correction du projet (2.2.0) : null = celui de l'application.
            Settings.AppSettings.ProjectCorrection = project != null ? project.ProofProfile : null;
            _checkHost.Profile = Settings.AppSettings.EffectiveCorrection;
            // « Ignorer dans ce projet » vit et se sauve avec le projet.
            _checkHost.ProjectIgnored = project != null
                ? project.ProofIgnored : new List<string>();
            // Fermer ou changer de projet n'attend jamais le différé (lot A).
            _checkHost.CancelDeferred();
            // « Ignorer cette règle » vit et se sauve avec le projet (v10).
            _checkHost.IgnoredRules = project != null
                ? project.IgnoredRules : new List<string>();
            // Le dictionnaire personnel du projet aussi — et le cache des
            // verdicts repart de zéro (autre projet, autre connaissance).
            if (_spellChecker != null)
            {
                _spellChecker.ProjectWords = project != null
                    ? project.Lexicon : new List<Model.LexiconEntry>();
                _spellChecker.InvalidateLearned();
            }
            PushLexiconToGrammar();
            _checkHost.InvalidateCache();
        }

        /// <summary>Le bouton « Plan » suit l'écrit ouvert (batch 35).</summary>
        public void RefreshPlanButton()
        {
            if (_planBtn == null) return;
            var plan = _item == null || PlanLocator == null || !Profiles.Enabled(Profiles.Plans) ? null : PlanLocator(_item);
            _planBtn.IsVisible = plan != null ? true : false;
            if (plan != null) ToolTip.SetTip(_planBtn, "Ouvrir le plan « " + plan.Title + " » (une colonne raconte cet écrit)");
        }

        public void LoadItem(BinderItem item)
        {
            // Changer d'écrit annule le différé en vol : les indices de
            // paragraphes de l'ancien document n'ont plus de sens (lot A).
            _checkHost.CancelDeferred();
            _item = item;
            _checkHost.Owner = item; // les « Ignorer ici » de la session ne débordent plus d'un écrit à l'autre (2.2.0)
            // « Ignorer partout » vit avec CET écrit (v44, 30/10).
            _checkHost.ItemIgnored = item != null ? item.ProofIgnored : new List<string>();
            // Les « ignorés ici » enregistrés (01/12) ; ceux dont le paragraphe a été récrit depuis n’ont plus rien à taire.
            if (item != null && item.Document != null) ProofSpot.Prune(item.ProofHere, item.Document);
            _checkHost.ItemHere = item != null ? item.ProofHere : new List<ProofSpot>();
            RefreshStyleCombo(); // les styles de CET écrit (portées, 22/09)
            SyncPageTab();
            HideSearch();
            AttachComposed();
            // Une table des matières se LIT et se copie (28/12) : elle se règle au rail — ce qu'on y
            // tapait était effacé à la fabrication suivante.
            if (_composed != null) _composed.ReadOnly = ExtraPages.IsTocPage(item);
            // Les combos du ruban (style, police, taille) reflètent le caret
            // dès l'ouverture.
            SyncToolbarComposed();
            Ui.Post(DispatcherPriority.Loaded, new Action(UpdateRulers));
            Ui.Post(DispatcherPriority.Background, new Action(SyncTopFloat));
        }

        /// <summary>Re-renders the current item (after the style sheet changed).</summary>
        public void Reload()
        {
            if (_item == null || !ComposedActive) return;
            _composed.FolioOffset = FolioOffset;
            _composed.FigureOffset = FigureOffset;
            _composed.Decor = Decor;
            _composed.Attach(_item, _styles.EffectiveFor(_item), _pageSetup, _project); // recompose, avec le séparateur du livre (28/09)
            SyncBaseline(_pageSetup); // le pas « auto » suit les styles (06/12)
        }

        /// <summary>Detaches the editor from its item (selection moved to a
        /// folder, or the item was undone out of existence).</summary>
        public void Clear()
        {
            _item = null;
            _checkHost.ItemIgnored = new List<string>();
            _checkHost.ItemHere = new List<ProofSpot>();
            if (_composed != null)
            {
                _composed.Detach();
                _composed.IsVisible = false;
            }
            if (_checkTimer != null) _checkTimer.Stop();
            _findings = new List<Correction.Finding>();
            RebuildCorrectionPanel();
            SyncPageTab();
            RebuildAnnotationsPanel();
            HideSearch();
            SyncTopFloat();
        }

        public void FocusEditor()
        {
            if (ComposedActive) _composed.FocusSurface();
        }

        // ============================================================ ignorer, et le défaire (30/11)

        /// <summary>Un Ctrl+Z ou un Ctrl+Y de l'écrit a rendu autre chose que
        /// du texte (30/11) : (défait ?, nature, détail) — la fenêtre notifie.</summary>
        public event Action<bool, string, string> HistoryStepped;

        /// <summary>UN « IGNORER » QUI S'ANNULE (30/11, Rémi) : le geste prend
        /// un cran dans la pile de l'écrit — Ctrl+Z le défait (le signalement
        /// revient), Ctrl+Y le refait, et la fenêtre le dit. persisted : la
        /// liste touchée vit dans le .plot, le projet est donc modifié.</summary>
        private void IgnoreUndoable(string label, string undone, string redone, bool persisted, Action apply, Action revert)
        {
            if (ComposedActive)
                _composed.PushSideUndo(label, undone, redone, delegate(bool undo)
                {
                    if (undo) revert(); else apply();
                    if (persisted) NotifyEdited();
                    RunCheck();
                });
            apply();
            if (persisted) NotifyEdited();
            RunCheck(); // filtré après cache : aucune invalidation
        }

        private static string Quoted(Correction.Finding finding, string excerpt)
        {
            var text = finding.Word.Length > 0 ? finding.Word : excerpt;
            return "« " + text + " »";
        }

        /// <summary>« Ignorer » / « Ignorer ici » : ce signalement précis, ENREGISTRÉ avec l’écrit (01/12/2026, Rémi).</summary>
        private void IgnoreHere(Correction.Finding finding)
        {
            var excerpt = ExcerptOf(finding);
            var owner = _item; // la « Liste des ignorés » le rangera sous cet écrit
            var what = Quoted(finding, excerpt);
            IgnoreUndoable("Signalement ignoré", what + " est de nouveau signalé.", what + " n'est plus signalé ici.", true,
                delegate { _checkHost.IgnoreHere(finding, owner, excerpt, ParagraphTextOf(finding)); },
                delegate { _checkHost.UnignoreHere(finding); });
        }

        /// <summary>« Ignorer … dans ce projet » : le mot, dans tout le projet.</summary>
        private void IgnoreInProject(Correction.Finding finding)
        {
            var word = finding.Word;
            IgnoreUndoable("Mot ignoré dans le projet", "« " + word + " » est de nouveau signalé dans le projet.", "« " + word + " » n'est plus signalé dans le projet.", true,
                delegate { _checkHost.IgnoreInProject(word); },
                delegate { _checkHost.UnignoreInProject(word); });
        }

        /// <summary>« Ignorer cette règle » : la règle, dans tout le projet.</summary>
        private void IgnoreRule(Correction.Finding finding)
        {
            var rule = finding.RuleId;
            var message = finding.Message.Length > 90 ? finding.Message.Substring(0, 90) + "…" : finding.Message;
            IgnoreUndoable("Règle ignorée", "La règle est de nouveau signalée : " + message, "La règle n'est plus signalée : " + message, true,
                delegate { _checkHost.IgnoreRule(rule); },
                delegate { _checkHost.UnignoreRule(rule); });
        }

        /// <summary>« Ignorer partout » : le mot (ou la règle) dans CET écrit.</summary>
        private void IgnoreInItem(Correction.Finding finding)
        {
            var key = Correction.CheckerHost.ItemKey(finding);
            if (key == null) return;
            var isRule = key.StartsWith(Correction.CheckerHost.RulePrefix, StringComparison.Ordinal);
            var what = isRule ? "La règle" : "« " + key + " »";
            IgnoreUndoable(isRule ? "Règle ignorée dans cet écrit" : "Mot ignoré dans cet écrit",
                what + (isRule ? " est de nouveau signalée dans cet écrit." : " est de nouveau signalé dans cet écrit."),
                what + (isRule ? " n'est plus signalée dans cet écrit." : " n'est plus signalé dans cet écrit."), true,
                delegate { _checkHost.IgnoreInItem(finding); },
                delegate { _checkHost.UnignoreInItem(key); });
        }

        // ============================================================ la liste des ignorés (01/12/2026)

        private Task ShowIgnoredList()
        {
            return IgnoredListDialog.Show(Ui.OwnerOf(this), _item == null ? null : _item.Title, IgnoredEntries);
        }

        /// <summary>Le nom d'une règle ignorée : les trois indices de style ont le leur, une règle de
        /// grammaire n'a que son identifiant.</summary>
        private static string RuleName(string ruleId)
        {
            if (ruleId == Correction.Grammalecte.StyleChecker.AdverbRule) return "Adverbes en -ment";
            if (ruleId == Correction.Grammalecte.StyleChecker.DullVerbRule) return "Verbes ternes";
            if (ruleId == Correction.DialogueChecker.Rule) return "Verbes de dialogue";
            if (ruleId == "spelling") return "Orthographe";
            return "Règle « " + ruleId + " »";
        }

        /// <summary>Après une réactivation : la liste touchée s'enregistre (le .plot, ou les réglages) et la passe rejoue.</summary>
        private void AfterRestore(bool project, bool settings)
        {
            if (project) NotifyEdited();
            if (settings) Settings.AppSettings.Save();
            RunCheck(); // filtré après cache : aucune invalidation
        }

        /// <summary>Tout ce qui est ignoré pour l'écrit ouvert, par portée — les lignes de la fenêtre.</summary>
        internal List<IgnoredListDialog.Entry> IgnoredEntries()
        {
            var entries = new List<IgnoredListDialog.Entry>();
            var host = _checkHost;
            // — Ici : les signalements tus un à un dans cet écrit, enregistrés avec lui.
            foreach (var spot in new List<ProofSpot>(host.ItemHere))
            {
                var spotRef = spot;
                var shown = spot.Word.Length > 0 ? spot.Word : spot.Excerpt;
                var at = _item != null ? spot.ParagraphIn(_item.Document) : -1;
                entries.Add(new IgnoredListDialog.Entry
                {
                    Scope = IgnoredListDialog.ScopeHere,
                    Label = "« " + shown + " »" + (at >= 0 ? " — paragraphe " + (at + 1) : ""),
                    Detail = spot.Message,
                    Restore = delegate { host.UnignoreSpot(spotRef); AfterRestore(true, false); }
                });
            }
            // — Dans tout l'écrit : des mots, des règles (« règle:id »).
            foreach (var key in new List<string>(host.ItemIgnored))
            {
                var keyRef = key;
                var isRule = key.StartsWith(Correction.CheckerHost.RulePrefix, StringComparison.Ordinal);
                entries.Add(new IgnoredListDialog.Entry
                {
                    Scope = IgnoredListDialog.ScopeItem,
                    Label = isRule ? RuleName(key.Substring(Correction.CheckerHost.RulePrefix.Length)) : "« " + key + " »",
                    Detail = isRule ? "Une règle" : "Un mot",
                    Restore = delegate { host.UnignoreInItem(keyRef); AfterRestore(true, false); }
                });
            }
            // — Dans tout le projet : des mots, puis des règles.
            foreach (var word in new List<string>(host.ProjectIgnored))
            {
                var wordRef = word;
                entries.Add(new IgnoredListDialog.Entry
                {
                    Scope = IgnoredListDialog.ScopeProject,
                    Label = "« " + word + " »",
                    Detail = "Un mot",
                    Restore = delegate { host.UnignoreInProject(wordRef); AfterRestore(true, false); }
                });
            }
            foreach (var rule in new List<string>(host.IgnoredRules))
            {
                var ruleRef = rule;
                entries.Add(new IgnoredListDialog.Entry
                {
                    Scope = IgnoredListDialog.ScopeProject,
                    Label = RuleName(rule),
                    Detail = "Une règle",
                    Restore = delegate { host.UnignoreRule(ruleRef); AfterRestore(true, false); }
                });
            }
            // — Dans tous les projets.
            foreach (var word in new List<string>(host.GlobalIgnored))
            {
                var wordRef = word;
                entries.Add(new IgnoredListDialog.Entry
                {
                    Scope = IgnoredListDialog.ScopeEverywhere,
                    Label = "« " + word + " »",
                    Detail = "Un mot",
                    Restore = delegate { host.UnignoreEverywhere(wordRef); AfterRestore(false, true); }
                });
            }
            return entries;
        }

        /// <summary>Text undo/redo, claimed by the composed surface when it
        /// holds the item. Lets the window's Ctrl+Z / Ctrl+Y route to the
        /// text first and to the Binder history otherwise.</summary>
        /// <summary>Ce que TryUndo et TryRedo feraient, sans le faire (l'état du menu Édition, 24/12).</summary>
        public bool CanUndo { get { return _item != null && ComposedActive && !_composed.ReadOnly && _composed.CanUndo; } }
        public bool CanRedo { get { return _item != null && ComposedActive && !_composed.ReadOnly && _composed.CanRedo; } }

        public bool TryUndo()
        {
            if (_item == null || !ComposedActive || !_composed.Undo()) return false;
            AfterHistoryStep();
            return true;
        }

        public bool TryRedo()
        {
            if (_item == null || !ComposedActive || !_composed.Redo()) return false;
            AfterHistoryStep();
            return true;
        }

        /// <summary>Un Ctrl+Z ou un Ctrl+Y a pu rendre ou reprendre une
        /// annotation (21/11) : les bulles sont refaites sur celles du document.</summary>
        private void AfterHistoryStep()
        {
            if (_activeBubbleId != null && _item.Document.FindAnnotation(_activeBubbleId) == null) _activeBubbleId = null;
            RebuildAnnotationsPanel();
        }

        /// <summary>Un Ctrl+Z (ou Ctrl+Y) a rendu une feuille de styles : la
        /// fenêtre la repose sur le projet et recharge (28/09).</summary>
        public event Action<StyleSheet> StylesRestored;

        /// <summary>Un point d'annulation avant un changement de la feuille de
        /// styles (28/09), sur la pile de l'écrit ouvert — rien sans écrit.</summary>
        public void PushStylesUndo(StyleSheet before)
        {
            if (_item != null && ComposedActive) _composed.PushStylesUndo(before);
        }

        public string PlainText()
        {
            return _item == null ? "" : _item.Document.ToPlainText();
        }

        /// <summary>Les statistiques de l'écrit ouvert depuis sa composition
        /// (22/09) : incrémentales — un paragraphe modifié se recompte, les
        /// autres gardent leur compte. Null si rien n'est composé.</summary>
        public Correction.TextStats CompositionStats()
        {
            if (_item == null || !ComposedActive) return null;
            var composition = _composed.CurrentComposition;
            return composition == null ? null : composition.Stats();
        }

        /// <summary>Le nombre de pages de l'écrit ouvert tel qu'il s'imprime
        /// (22/09) : celui de la composition à l'écran, sauf en Brouillon ou
        /// en mode calme (une autre feuille) — null alors.</summary>
        public int? PrintPageCount
        {
            get
            {
                if (_item == null || !ComposedActive || _draftView || _calm) return null;
                var composition = _composed.CurrentComposition;
                return composition == null ? (int?)null : composition.Pages.Count;
            }
        }

        private void NotifyEdited()
        {
            var handler = Edited;
            if (handler != null) handler();
            ScheduleCheck(); // la correction suit l'édition, au debounce
        }

        // ============================================================= formatting

        private void OnStyleComboChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncing || _item == null) return;
            var chosen = _styleCombo.SelectedItem as ComboBoxItem;
            if (chosen == null) return;
            var style = _styles.Find((string)chosen.Tag);
            if (!ComposedActive) return;
            _composed.ApplyStyle(style.Id);
            _composed.FocusSurface();
        }

        /// <summary>Une police choisie au sélecteur (0.50.0) : appliquée à la
        /// sélection (ou au format d'insertion) une seule fois par nom —
        /// l'aperçu des flèches puis le choix définitif ne font qu'un cran
        /// d'annulation ; le clavier ne repart au texte qu'au choix définitif.</summary>
        private void OnFontChosen(string name, bool preview)
        {
            if (_syncing || _item == null || !ComposedActive) return;
            name = (name ?? "").Trim();
            if (name.Length == 0) return;
            if (name != _lastAppliedFont)
            {
                _lastAppliedFont = name;
                _composed.ApplyFont(name);
            }
            if (!preview) _composed.FocusSurface();
        }

        /// <summary>Taille personnalisée tapée dans la combo éditable (pt).</summary>
        private void ApplyTypedSize(string text)
        {
            if (_item == null) return;
            double sizePt;
            if (!double.TryParse((text ?? "").Trim().Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out sizePt)) return;
            sizePt = Math.Max(4, Math.Min(200, sizePt));
            if (!ComposedActive) return;
            _composed.ApplySizePx(sizePt * 4.0 / 3.0);
            _composed.FocusSurface();
        }

        /// <summary>La taille (0.50.0) : la liste ouverte ou les flèches
        /// appliquent ; l'autocomplétion de la frappe ne fait rien, Entrée
        /// décide (ApplyTypedSize).</summary>
        private void OnSizeComboChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncing || _item == null || _sizeCombo.SelectedItem == null || !ComposedActive) return;
            if (_sizeArrowNav)
            {
                _sizeArrowNav = false; // aperçu : le clavier reste dans le champ
                _composed.ApplySizePx((int)_sizeCombo.SelectedItem * 4.0 / 3.0); // pt -> px
                return;
            }
            if (_sizeCombo.IsDropDownOpen) { _sizeDropDownChoice = true; return; } // tranché à la fermeture
        }

        /// <summary>Inserts a horizontal rule on its own paragraph, below the
        /// caret's one; the caret lands on a fresh paragraph after it.</summary>
        public void InsertRule()
        {
            if (_item == null || !ComposedActive) return;
            _composed.InsertElementAtCaret(new TextRun { IsRule = true });
        }

        /// <summary>Insère le séparateur de scène (22/09) : un paragraphe
        /// portant le STYLE « separator » (celui du livre s'il en a un, sinon
        /// le global) et son contenu, puis un paragraphe de suite dans le
        /// style d'avant. Rien n'est posé en écart local : changer le style
        /// change tous les séparateurs déjà insérés.</summary>
        public void InsertSeparator()
        {
            if (_item == null || !ComposedActive) return;
            var separator = _styles.SeparatorFor(_item);
            var text = separator.Content ?? "***";
            int before, beforeOffset;
            _composed.GetCaret(out before, out beforeOffset);
            var origin = before < _item.Document.Paragraphs.Count ? _item.Document.Paragraphs[before] : null;
            var previous = origin != null ? origin.StyleId : "body";
            if (previous == StyleSheet.SeparatorId) previous = "body";
            // Les écarts locaux du paragraphe coupé (alignement, décalage)
            // reviennent sur sa suite — ApplyStyle les efface (revue 22/09).
            var align = origin == null ? null : origin.AlignOverride;
            var indent = origin == null ? null : origin.Indent;
            var firstIndent = origin == null ? null : origin.FirstIndent;

            _composed.InsertParagraphBreak();
            _composed.ApplyStyle(StyleSheet.SeparatorId);
            _composed.TypeText(text);
            _composed.InsertParagraphBreak();
            _composed.ApplyStyle(previous);
            _composed.RestoreOverrides(align, indent, firstIndent);
            _composed.FocusSurface();
        }

        /// <summary>Inserts an image at the caret; bytes go to the project
        /// image store (saved inside the .plot).</summary>
        public async void InsertImage()
        {
            if (_item == null || _project == null) return;
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Insérer une image",
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Images") { Patterns = Exchange.ImportedImages.Patterns() } }
            });
            var fileName = picked == null || picked.Count == 0 ? null : picked[0].TryGetLocalPath();
            if (fileName == null || _item == null || _project == null) return;
            try
            {
                var info = new System.IO.FileInfo(fileName);
                if (info.Length > Exchange.ImportedImages.MaxBytes)
                    throw new InvalidOperationException("image de plus de 150 Mo — réduisez-la d'abord.");
                var bytes = System.IO.File.ReadAllBytes(fileName);
                if (ImageImport.UnreadableAdvice(bytes) != null) throw new InvalidOperationException(ImageImport.UnreadableAdvice(bytes));
                // L'image d'un écrit entre FIDÈLE : à sa pleine définition (lot A des images, 05/12).
                var edited = await ImageEditDialog.Show(Ui.OwnerOf(this), bytes, System.IO.Path.GetExtension(fileName), true);
                if (edited == null || _item == null || _project == null) return;
                var id = _project.AddImage(edited.Bytes, edited.Extension, edited.Original, edited.OriginalExtension);
                // Le lien à son fichier (lot E, 07/12), si l'auteur le veut — sauf recadrée ou pivotée à l'entrée : le fichier n'est plus l'image.
                if (ReferenceEquals(edited.Bytes, bytes)) MainWindow.NoteImageSource(_project, id, fileName);
                if (!ComposedActive) return;
                // L'image naît attachée à sa ligne, centrée, réduite à la
                // colonne, et sélectionnée (0.50.0) : poignées et onglet Image.
                _composed.InsertImageAtCaret(new TextRun
                {
                    ImageId = id,
                    Image = new ImageLayout { Name = System.IO.Path.GetFileName(fileName) }
                });
                _composed.FocusSurface();
            }
            catch (Exception error)
            {
                MessageDialog.Show(Ui.OwnerOf(this),
                    "Impossible d'insérer l'image :\n" + error.Message,
                    "Marabook", MessageButtons.OK, MessageIcon.Warning);
            }
        }

        private List<string> PivotFootnoteOrder()
        {
            var ordered = new List<string>();
            foreach (var paragraph in _item.Document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.FootnoteId != null) ordered.Add(run.FootnoteId);
            return ordered;
        }

        // ============================================================= find & replace

        /// <summary>Ctrl+F. La recherche vit sur le PIVOT (batch 26, lot B.3) :
        /// elle ne force plus JAMAIS la sortie du mode composé — la barre
        /// s'ouvre au-dessus de la surface active, quelle qu'elle soit.</summary>
        public void ShowSearch()
        {
            if (_item == null) return;
            _searchBar.IsVisible = true;
            _searchInfo.Text = "";
            _searchCurrent = null;
            // LE MOT SÉLECTIONNÉ PASSE DANS LE CHAMP (29/11/2026, Rémi) : Ctrl+F sur un mot surligné le
            // cherche tout de suite — Entrée mène à l'occurrence suivante. Une sélection de plusieurs
            // paragraphes n'est pas une recherche : le champ garde ce qu'il avait.
            var selected = ComposedActive ? _composed.SelectedPlainText() : null;
            if (!string.IsNullOrWhiteSpace(selected) && selected != _searchBox.Text)
            {
                _searchPrefill = selected;
                _searchBox.Text = selected;
            }
            if (!string.IsNullOrEmpty(_searchBox.Text)) ShowSearchCount();
            _searchBox.Focus();
            _searchBox.SelectAll();
        }

        public void HideSearch()
        {
            if (_searchBar.IsVisible == false) return;
            if (_searchJump != null) _searchJump.Stop();
            _searchBar.IsVisible = false;
            _searchCurrent = null;
            if (ComposedActive) _composed.FocusSurface();
        }

        private StringComparison Comparison()
        {
            return _caseCheck.IsChecked == true
                ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase;
        }

        private DispatcherTimer _searchJump; // Ctrl+F : vers la première occurrence, une seconde après la frappe (09/10)

        private void FindNext()
        {
            _searchJump.Stop();
            TryFindNextComposed(true);
        }

        /// <summary>La PREMIÈRE occurrence de l'écrit, depuis son début
        /// (09/10) — déclenchée une seconde après la dernière frappe dans la
        /// barre, le clavier reste dans la zone de recherche.</summary>
        private void JumpToFirstMatch()
        {
            if (!_searchBar.IsVisible) return;
            var needle = _searchBox.Text;
            if (string.IsNullOrEmpty(needle) || _item == null || !ComposedActive) return;
            var matches = PivotSearch.FindAll(_item.Document, needle,
                _caseCheck.IsChecked == true, _wholeWordCheck.IsChecked == true);
            if (matches.Count == 0) { _searchCurrent = null; _searchInfo.Text = "Aucun résultat"; return; }
            SelectMatch(matches, 0, null);
            if (!_searchBox.IsFocused) _searchBox.Focus();
        }

        /// <summary>Sonde (29/10) : la barre Ctrl+F est montrée ; les entrées du
        /// combo des styles qui portent leur vignette de portée.</summary>
        internal bool SearchBarShownForProbe { get { return _searchBar != null && _searchBar.IsVisible; } }
        /// <summary>Tutoriel (29/10) : le ruban entier (onglets et contenu), à mettre en valeur.</summary>
        internal Control RibbonBarForTutorial { get { return _ribbonBar; } }
        internal int StyleComboScopeIconsForProbe
        {
            get
            {
                var count = 0;
                if (_styleCombo == null) return 0;
                foreach (var item in _styleCombo.Items)
                {
                    var entry = item as ComboBoxItem;
                    var row = entry == null ? null : entry.Content as StackPanel;
                    var icon = row == null || row.Children.Count == 0 ? null : row.Children[0] as Control;
                    if (icon != null && (icon.Tag as string ?? "").StartsWith("scope-")) count++;
                }
                return count;
            }
        }
        internal int StyleComboEntriesForProbe { get { return _styleCombo == null ? 0 : _styleCombo.Items.Count; } }

        /// <summary>Sonde (09/10) : tape dans la barre et attend le saut.</summary>
        internal void TypeSearchForProbe(string needle)
        {
            if (!_searchBar.IsVisible) ShowSearch();
            _searchBox.Text = needle;
        }
        internal string SearchInfoForProbe { get { return _searchInfo.Text; } }
        internal string SearchTextForProbe { get { return _searchBox.Text; } }

        /// <summary>Sonde (hotfix 1.0.3-a) : cherche depuis la barre et rend
        /// le texte du compteur.</summary>
        internal string SearchForProbe(string needle, bool previous)
        {
            if (!_searchBar.IsVisible) ShowSearch();
            if (_searchBox.Text != needle) _searchBox.Text = needle;
            if (previous) FindPrevious(); else FindNext();
            return _searchInfo.Text;
        }

        /// <summary>« Occurrence précédente » (hotfix 1.0.3-a) : la dernière
        /// avant le début de la sélection (ou le caret), reprise à la fin.</summary>
        private void FindPrevious()
        {
            _searchJump.Stop();
            var needle = _searchBox.Text;
            if (string.IsNullOrEmpty(needle) || _item == null || !ComposedActive) return;
            var matches = PivotSearch.FindAll(_item.Document, needle,
                _caseCheck.IsChecked == true, _wholeWordCheck.IsChecked == true);
            if (matches.Count == 0)
            {
                _searchCurrent = null;
                _searchInfo.Text = "Aucun résultat";
                return;
            }
            int paragraph, offset, pb, ob;
            if (!_composed.SelectionBounds(out paragraph, out offset, out pb, out ob))
                _composed.CaretLocation(out paragraph, out offset);
            var index = -1;
            for (var i = matches.Count - 1; i >= 0; i--)
            {
                var match = matches[i];
                if (match.ParagraphIndex < paragraph
                    || (match.ParagraphIndex == paragraph && match.Start < offset))
                { index = i; break; }
            }
            var wrapped = index < 0;
            if (wrapped) index = matches.Count - 1;
            SelectMatch(matches, index, wrapped ? "Reprise à la fin" : null);
        }

        /// <summary>Sélectionne l'occurrence et affiche « X/total » (hotfix
        /// 1.0.3-a), précédé d'une mention de reprise s'il y a lieu.</summary>
        private void SelectMatch(List<PivotSearch.Match> matches, int index, string notice)
        {
            var match = matches[index];
            _searchCurrent = match;
            _searchInfo.Text = (notice != null ? notice + " — " : "") + (index + 1) + "/" + matches.Count;
            _composed.SelectRange(match.ParagraphIndex, match.Start, match.Start + match.Length);
        }

        /// <summary>Le nombre d'occurrences de la requête, sans bouger.</summary>
        private void ShowSearchCount()
        {
            var needle = _searchBox.Text;
            if (string.IsNullOrEmpty(needle) || _item == null || !ComposedActive) { _searchInfo.Text = ""; return; }
            var count = PivotSearch.FindAll(_item.Document, needle,
                _caseCheck.IsChecked == true, _wholeWordCheck.IsChecked == true).Count;
            _searchInfo.Text = count == 0 ? "Aucun résultat" : count == 1 ? "1 occurrence" : count + " occurrences";
        }

        /// <summary>La recherche pivot : PivotSearch trouve, la vue sélectionne.</summary>
        private bool TryFindNextComposed(bool wrap)
        {
            var needle = _searchBox.Text;
            if (string.IsNullOrEmpty(needle) || _item == null || !ComposedActive) return false;
            var matches = PivotSearch.FindAll(_item.Document, needle,
                _caseCheck.IsChecked == true, _wholeWordCheck.IsChecked == true);
            if (matches.Count == 0)
            {
                _searchCurrent = null;
                _searchInfo.Text = "Aucun résultat";
                return false;
            }
            int paragraph, offset;
            _composed.CaretLocation(out paragraph, out offset);
            var index = -1;
            for (var i = 0; i < matches.Count; i++)
                if (matches[i].ParagraphIndex > paragraph
                    || (matches[i].ParagraphIndex == paragraph && matches[i].Start >= offset))
                { index = i; break; }
            var wrapped = index < 0;
            if (wrapped)
            {
                if (!wrap) { _searchInfo.Text = "Aucun résultat"; return false; }
                index = 0;
            }
            SelectMatch(matches, index, wrapped ? "Reprise au début" : null);
            return true;
        }

        private void ReplaceCurrent()
        {
            var needle = _searchBox.Text;
            if (string.IsNullOrEmpty(needle) || !ComposedActive) return;
            // Le résultat courant est vérifié contre le texte VIVANT
            // avant remplacement (le document a pu bouger).
            if (_searchCurrent != null && _item != null
                && _searchCurrent.ParagraphIndex < _item.Document.Paragraphs.Count)
            {
                var text = PivotEdit.FlatText(
                    _item.Document.Paragraphs[_searchCurrent.ParagraphIndex]);
                if (_searchCurrent.Start + _searchCurrent.Length <= text.Length
                    && string.Equals(text.Substring(_searchCurrent.Start,
                        _searchCurrent.Length), needle, Comparison()))
                    _composed.ReplaceRange(_searchCurrent.ParagraphIndex,
                        _searchCurrent.Start, _searchCurrent.Length,
                        _replaceBox.Text);
                _searchCurrent = null;
            }
            TryFindNextComposed(true);
        }

        private void ReplaceAll()
        {
            var needle = _searchBox.Text;
            if (string.IsNullOrEmpty(needle) || _item == null || !ComposedActive) return;
            var matches = PivotSearch.FindAll(_item.Document, needle,
                _caseCheck.IsChecked == true, _wholeWordCheck.IsChecked == true);
            var replaced = _composed.ReplaceAll(matches, _replaceBox.Text);
            _searchCurrent = null;
            _searchInfo.Text = replaced == 0 ? "Aucun résultat"
                : replaced == 1 ? "1 remplacement" : replaced + " remplacements";
        }

        // ============================================================= wiki links

        public event Action LinkEditRequested; // « Modifier le lien… » (07/10) : la coquille ouvre le dialogue
        public event Action LinksChanged;      // un lien posé, réécrit ou retiré (07/10)

        /// <summary>Ce que la voix lira (21/11) : la sélection, sinon la suite de l'écrit depuis le curseur.</summary>
        public string TextToRead()
        {
            return _item == null ? "" : ComposedActive ? _composed.TextToRead() : _item.Document.ToPlainText();
        }

        /// <summary>L'expression sélectionnée (un seul paragraphe), sinon null.</summary>
        public string SelectedPlainText()
        {
            return _item == null || !ComposedActive ? null : _composed.SelectedPlainText();
        }

        // La sélection relevée à l'ouverture du dialogue du lien (07/10) : le
        // dialogue est modal, la surface peut perdre sa sélection entre-temps
        // — la plage est rejouée à l'application.
        private int _linkParagraph = -1, _linkStart, _linkEnd;

        /// <summary>Relève, avant le dialogue, la plage de l'expression
        /// sélectionnée (un seul paragraphe) ; rien sans sélection.</summary>
        public void CaptureLinkContext()
        {
            _linkParagraph = -1;
            if (_item == null || !ComposedActive) return;
            int pa, oa, pb, ob;
            if (_composed.SelectionBounds(out pa, out oa, out pb, out ob) && pa == pb && ob > oa)
            {
                _linkParagraph = pa;
                _linkStart = oa;
                _linkEnd = ob;
            }
        }

        /// <summary>Le [[lien]] sous le caret, à modifier (07/10), sinon null.</summary>
        public Link LinkAtCaret()
        {
            if (_item == null || !ComposedActive) return null;
            int paragraph;
            return _composed.LinkAtCaret(out paragraph);
        }

        /// <summary>Pose un [[lien]] (refonte 07/10) : cible ET texte affiché
        /// choisis dans le dialogue — le lien sous le caret est réécrit, sinon
        /// la notation remplace l'expression sélectionnée. Poser un lien les montre.</summary>
        public void ApplyWikiLink(string target, string text)
        {
            if (_item == null || string.IsNullOrEmpty(target) || !ComposedActive) return;
            if (_linkParagraph >= 0 && LinkAtCaret() == null)
                _composed.ApplyWikiLinkAt(_linkParagraph, _linkStart, _linkEnd, target, text);
            else
                _composed.ApplyWikiLink(target, text);
            _linkParagraph = -1;
            if (!Settings.AppSettings.ShowLinks) SetShowLinks(true);
            _composed.FocusSurface();
        }

        /// <summary>Recompose la surface (07/10) : après un remplacement de
        /// police, les faces changent sans que le document bouge.</summary>
        public void RecomposeAll()
        {
            if (_item != null && ComposedActive) _composed.RefreshComposition();
        }

        /// <summary>L'ancienne forme (18/09) : la sélection devient le texte du lien.</summary>
        public void InsertWikiLink(string title) { ApplyWikiLink(title, SelectedPlainText()); }

        private ToggleButton _linksBtn;

        /// <summary>Afficher/Masquer les liens (18/09) : réglage de session,
        /// bouton du ruban, recomposition de la surface.</summary>
        public void SetShowLinks(bool shown)
        {
            Settings.AppSettings.ShowLinks = shown;
            if (_linksBtn != null) _linksBtn.IsChecked = shown;
            if (ComposedActive) _composed.RefreshComposition();
        }

        public bool ShowLinks { get { return Settings.AppSettings.ShowLinks; } }

        // ============================================================= footnotes

        public void InsertFootnote()
        {
            if (_item == null || !ComposedActive) return;
            _composed.InsertFootnoteAtCaret();
            if (_item.Document.Footnotes.Count > 0)
                OpenNote(_item.Document.Footnotes[_item.Document.Footnotes.Count - 1].Id);
        }

    }
}
