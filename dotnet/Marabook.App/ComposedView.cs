using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>The home-grown editing engine's view: the document composed by
    /// the 4b motor — real justification ranges, French hyphenation, keeps —
    /// page by page, and EDITABLE: caret, click and drag selection, typing
    /// (dead keys included), Enter/Backspace/Delete, clipboard, character
    /// formatting, its own undo/redo on the pivot. « Écrire dans un livre déjà
    /// mis en page. » Black on white: print fidelity.</summary>
    public partial class ComposedView : ScrollViewer
    {
        /// <summary>Le gabarit du ScrollViewer (présentateur, barres) se
        /// cherche par type : sans cette clé, la classe dérivée n'a ni
        /// fenêtre ni étendue — Offset restait à zéro, la molette et les
        /// barres étaient mortes (27/09).</summary>
        protected override Type StyleKeyOverride { get { return typeof(ScrollViewer); } }

        private const double PageGapPx = 18;

        /// <summary>Le pas « auto » de la grille de lignes pour cet écrit, en px ; 0 sans écrit.</summary>
        internal double AutoGridStepPx { get { return _engine == null || _item == null ? 0 : _engine.AutoGridStepPx(); } }

        /// <summary>Le fond perdu montré autour des pages (06/12), en px : celui
        /// du livre de l'écrit, 3 mm hors livre ; 0 quand il n'est pas affiché.</summary>
        internal double BleedPx
        {
            get
            {
                if (_setup == null || !_setup.ShowBleed || _calmLook || !ComposedRenderer.ShowPrintMarks) return 0;
                var book = _item == null || _item.IsOutOfBook ? null : _item.EnclosingBook();
                var mm = book != null && book.Book != null ? book.Book.BleedMm : 3;
                return Math.Max(0, Math.Min(20, mm)) * PageSetup.PxPerMm;
            }
        }

        /// <summary>L'écart entre deux pages : élargi quand le fond perdu se montre, pour que deux cadres ne se chevauchent pas.</summary>
        private double PageGap
        {
            get { var bleed = BleedPx; return bleed > 0 ? Math.Max(PageGapPx, 2 * bleed + 8) : PageGapPx; }
        }

        private readonly Grid _column;      // pages + overlay, centered
        private readonly StackPanel _pages;

        /// <summary>L'apparence du mode calme (13/09) : une VRAIE ombre portée
        /// sous chaque page (un DropShadowEffect sur un cadre vide SOUS la
        /// page — jamais sur la page, dont le texte deviendrait flou), et de
        /// l'air entre le haut de la fenêtre et la première page.</summary>
        public bool CalmLook
        {
            get { return _calmLook; }
            set
            {
                if (_calmLook == value) return;
                _calmLook = value;
                ApplyLook();
            }
        }
        private bool _calmLook;

        private void ApplyLook()
        {
            if (_column == null) return;
            _column.Margin = new Thickness(24, _calmLook ? 64 : 20, 24, 20);
            foreach (Control child in _pages.Children)
            {
                var slot = child as PageSlot;
                if (slot == null) continue;
                slot.Shadow.IsVisible = _calmLook ? true : false;
                slot.Page.InvalidateVisual();
            }
        }

        /// <summary>Une page à l'écran : son ombre (cadre vide, effet) et sa
        /// surface (PageElement) dans la même cellule — la grille les tient
        /// à la même taille.</summary>
        private sealed class PageSlot : Grid
        {
            public readonly Border Shadow;
            public readonly PageElement Page;

            public PageSlot(ComposedView owner, int index)
            {
                Shadow = new Border
                {
                    Background = Chrome.PaperBg,
                    IsVisible = owner._calmLook ? true : false,
                    IsHitTestVisible = false,
                    BoxShadow = new BoxShadows(new BoxShadow { OffsetX = 0, OffsetY = 4, Blur = 22, Color = Color.FromArgb(0x4D, 0, 0, 0) })
                };
                Page = new PageElement(owner, index);
                Children.Add(Shadow);
                Children.Add(Page);
            }
        }

        private PageElement PageAt(int index)
        {
            return ((PageSlot)_pages.Children[index]).Page;
        }
        private LayoutTransformControl _zoomHost; // le zoom : une transformation de disposition (Avalonia n'en a pas sur Control)
        private readonly Canvas _overlay;   // caret + selection
        private readonly Canvas _bubbleLayer; // bulles d'annotation Word,
                                              // peuplées par EditorView (B.4)
        private readonly Rectangle _caretBar;
        private readonly DispatcherTimer _blink;

        // Notes de bas de page éditées EN PLACE (batch 33) par le compositeur
        // maison (27/09/2026) : voir ComposedView.Notes.cs.
        private double _zoom = 1.0;

        private BinderItem _item;
        private StyleSheet _styles;
        private PageSetup _setup;
        private Project _project;
        private CompositionEngine _engine;

        private int _caretParagraph, _caretOffset;
        private int _anchorParagraph = -1, _anchorOffset; // -1 = no selection
        private double _caretDesiredX = -1; // column memory for up/down
        private bool _mouseSelecting;
        // L'auto-sélecteur de mot (0.50.0) : le point EXACT du clic qui a
        // ouvert le glisser (l'ancre effective peut sauter au bord du mot),
        // et « mots entiers » quand le glisser suit un double-clic.
        private int _dragOriginParagraph = -1, _dragOriginOffset;
        private bool _dragWholeWords;
        // Le GLISSER-DÉPOSER de la sélection (1.0.3, règle de Word) : un clic
        // DANS la sélection n'y touche pas ; tiré au-delà du seuil, il emporte
        // le texte et un caret de dépôt (accent) suit la souris ; relâché sans
        // bouger, le caret se pose au clic.
        private bool _textDragPending, _textDragging;
        private Point _textDragStart;
        private int _dropParagraph = -1, _dropOffset;
        private Rectangle _dropCaret;
        // Le FORMAT D'INSERTION (0.50.0) : ce que prend le prochain caractère
        // tapé quand un format a été choisi SANS sélection (police, taille,
        // gras…), ou qu'un paragraphe vient d'être créé ou vidé — le format
        // du point d'insertion de Word. Il ne vaut qu'à la position où il a
        // été posé : le caret bouge, il tombe.
        private TextRun _pendingFormat;
        private int _pendingParagraph, _pendingOffset;

        // Undo: pivot snapshots; typing bursts coalesce.
        private sealed class Snapshot
        {
            public TextDocument Document;
            public int Paragraph, Offset;
            // Une correction automatique (b45) : ce qu'elle a remplacé, en
            // positions du texte d'AVANT — un Ctrl+Z dessus devient un refus.
            public int AutoParagraph;
            public List<KeyValuePair<int, string>> AutoBlocks;
            // La feuille de styles d'AVANT un changement de style (28/09) :
            // posée par la fenêtre (dialogue, onglet Styles du livre,
            // Préférences) ; un Ctrl+Z dessus rend la feuille au projet.
            public StyleSheet Styles;
            // Le défilement à garder au retour (29/09) : un signet
            // veuve/orpheline cliqué loin du caret — l'annuler ne doit pas
            // ramener la vue au caret. -1 = le caret fait loi.
            public double ScrollY = -1;
            // Un geste qui ne touche pas au document (30/11) : un signalement, une règle ou un mot
            // ignoré. Side(true) le défait, Side(false) le refait ; SideLabel le nomme.
            public Action<bool> Side;
            public string SideLabel, SideUndone, SideRedone;
        }

        /// <summary>Une correction automatique REFUSÉE par Ctrl+Z (b45) : à
        /// cet endroit, ce texte-là ne sera plus corrigé — jusqu'à ce que
        /// l'auteur l'efface et le retape (le refus tombe quand les
        /// caractères sont effacés).</summary>
        private sealed class TypoVeto
        {
            public int Paragraph;
            public int Start;
            public string Text = "";
            public int Group; // une correction = un groupe (les deux guillemets d'une paire)
        }
        private readonly List<TypoVeto> _typoVetoes = new List<TypoVeto>();
        private int _vetoGroups;

        private bool IsVetoed(int paragraph, int start, string deleted)
        {
            foreach (var veto in _typoVetoes)
                if (veto.Paragraph == paragraph && veto.Text == deleted && Math.Abs(veto.Start - start) <= 1)
                    return true;
            return false;
        }

        /// <summary>Le texte d'un paragraphe a bougé : les refus qui suivent
        /// la position glissent avec lui (insertion : delta > 0 ; suppression
        /// : delta < 0), ceux dont les caractères sont effacés tombent.</summary>
        private void ShiftVetoes(int paragraph, int position, int delta)
        {
            for (var i = _typoVetoes.Count - 1; i >= 0; i--)
            {
                var veto = _typoVetoes[i];
                if (veto.Paragraph != paragraph) continue;
                var length = Math.Max(1, (veto.Text ?? "").Length);
                if (delta < 0 && veto.Start < position - delta && veto.Start + length > position)
                {
                    // effacé : le refus tombe, avec tout son groupe (la paire)
                    var group = veto.Group;
                    _typoVetoes.RemoveAll(delegate(TypoVeto other) { return other.Group == group; });
                    i = Math.Min(i, _typoVetoes.Count);
                    continue;
                }
                if (veto.Start >= position) veto.Start += delta;
            }
        }

        /// <summary>Un changement de structure (fusion, coupure, restauration
        /// d'une passe) : les positions ne veulent plus rien dire.</summary>
        private void ClearVetoes()
        {
            _typoVetoes.Clear();
        }
        // Les piles d'annulation vivent PAR ÉCRIT (28/09) : elles survivent
        // au passage d'un écrit à l'autre et aux rechargements (feuille de
        // styles modifiée → Attach), et Ctrl+Z ne touche que l'écrit ouvert.
        // Oubliées quand le projet change.
        private sealed class UndoStacks
        {
            public readonly List<Snapshot> Undo = new List<Snapshot>();
            public readonly List<Snapshot> Redo = new List<Snapshot>();
        }
        private readonly Dictionary<string, UndoStacks> _stacksByItem = new Dictionary<string, UndoStacks>();
        private Project _stacksProject;
        private List<Snapshot> _undo = new List<Snapshot>();
        private List<Snapshot> _redo = new List<Snapshot>();
        private DateTime _lastTyping = DateTime.MinValue;
        private bool _lastWasTyping;

        public event Action Edited;
        /// <summary>UN SEUL CARET À L'ÉCRAN (vue scindée, 21/11, Rémi) : quand
        /// deux écrits sont ouverts côte à côte, celui qui n'a pas le clavier
        /// tait son caret — on voit d'un coup d'œil lequel on édite. Rend vrai
        /// pour le taire ; null = jamais (un seul écrit à l'écran).</summary>
        public Func<bool> CaretHidden;
        internal bool CaretShownForProbe { get { return _caretBar.IsVisible; } }
        /// <summary>Sonde (29/11) : le milieu du caret, dans la fenêtre — où cliquer pour viser un mot.</summary>
        internal Point? CaretPointForProbe()
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return null;
            return _overlay.TranslatePoint(new Point(Canvas.GetLeft(_caretBar) + 3, Canvas.GetTop(_caretBar) + _caretBar.Height / 2), top);
        }
        /// <summary>Le caret se remet à jour tout de suite (le clavier vient de changer de côté).</summary>
        public void RefreshCaretNow()
        {
            if (_item == null) return;
            _caretBar.IsVisible = !CaretSilenced();
        }

        /// <summary>LE CARET D'UNE FENÊTRE QUI N'EST PLUS DEVANT (29/11/2026, Rémi) : passé sur une autre
        /// application ou un autre écran, le trait qui clignote dans Marabook attirait l'œil pour rien — il
        /// s'éteint tant que la fenêtre n'a pas la main, et revient avec elle. Comme partout ailleurs.</summary>
        private Window _caretWindow;
        internal bool? WindowActiveForProbe; // la sonde sans écran n'a pas de fenêtre au premier plan

        private bool WindowInactive()
        {
            if (WindowActiveForProbe.HasValue) return !WindowActiveForProbe.Value;
            return _caretWindow != null && !_caretWindow.IsActive;
        }

        /// <summary>Le caret se tait : une image a la main, l'autre moitié de la vue scindée a le clavier,
        /// ou la fenêtre n'est plus devant.</summary>
        private bool CaretSilenced()
        {
            return _selectedImage != null || (CaretHidden != null && CaretHidden()) || WindowInactive();
        }

        private void OnCaretWindowActivity(object sender, EventArgs e) { RefreshCaretNow(); }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            ImageCache.Ready -= OnImagesReady;
            ImageCache.Ready += OnImagesReady; // chargement différé des images (05/12)
            _caretWindow = TopLevel.GetTopLevel(this) as Window;
            if (_caretWindow == null) return;
            _caretWindow.Activated += OnCaretWindowActivity;
            _caretWindow.Deactivated += OnCaretWindowActivity;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            ImageCache.Ready -= OnImagesReady;
            if (_caretWindow != null)
            {
                _caretWindow.Activated -= OnCaretWindowActivity;
                _caretWindow.Deactivated -= OnCaretWindowActivity;
                _caretWindow = null;
            }
            base.OnDetachedFromVisualTree(e);
        }
        public event Action<string> LinkClicked;
        public event Action<LexiconEntry, bool> DefinitionRequested; // « Afficher la définition » (18/09), portée projet
        public event Action<string> ConjugateRequested;              // « Conjuguer… » (20/11)
        public event Action ReadAloudRequested;                      // « Lire à voix haute » (21/11)
        public event Action<int, int> PageInfoChanged;
        public event Action SelectionStateChanged; // caret/sélection ont bougé
        public event Action<string> NoteEditingStarted; // id de la note ouverte en place

        /// <summary>Pages du livre précédant ce document (0 hors livre) —
        /// folio affiché, parité des marges miroir. Pris en compte à l'Attach
        /// et au RefreshComposition.</summary>
        public int FolioOffset;

        /// <summary>Les figures numérotées des écrits qui précèdent dans le livre (B3 bis, 05/12).</summary>
        public int FigureOffset;

        /// <summary>Décor en-tête/pied du document (menu Gabarit, gabarit de
        /// pages appliqué). Pris en compte à l'Attach et au Refresh.</summary>
        public PageDecor Decor;

        public ComposedView()
        {
            Skin.GlowGround(this); // ground : le fond derrière les pages (b40) — ou le fond d'un skin (21/11), sa lueur sous « Ascension » (25/11)
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Focusable = true;
            // À gauche, pas étiré (17/09) : les slots gardent la largeur du
            // papier même quand la couche des bulles élargit la colonne.
            _pages = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            // La géométrie suit la disposition des pages (hotfix 1.0.3-a) :
            // quand elles bougent, le caret et la sélection sont reposés.
            _pages.LayoutUpdated += delegate { PagesLaidOut(); };
            // Les pages hors écran ne se dessinent pas (22/09) : celles qui
            // entrent dans la fenêtre au défilement se redessinent alors.
            ScrollChanged += delegate { RefreshStalePages(); };
            _overlay = new Canvas { IsHitTestVisible = false };
            _bubbleLayer = new Canvas
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            _caretBar = new Rectangle
            {
                Width = 1.4,
                Fill = Brushes.Black,
                IsVisible = false
            };
            _overlay.Children.Add(_caretBar);
            _dropCaret = new Rectangle { Width = 2, Fill = Chrome.Accent, IsVisible = false };
            _overlay.Children.Add(_dropCaret);
            // L'ancre de l'infobulle d'un marqueur de veuve ou d'orpheline (25/11) : le marqueur est
            // PEINT par la page, il n'a pas de contrôle à lui — ce carré invisible se pose sur celui
            // que la souris survole, et porte la bulle, à sa gauche.
            _widowAnchor = new Border { Width = 14, Height = 14, IsVisible = false };
            ToolTip.SetTip(_widowAnchor, WidowMarkTip);
            ToolTip.SetPlacement(_widowAnchor, PlacementMode.Left);
            ToolTip.SetHorizontalOffset(_widowAnchor, -2);
            ToolTip.SetVerticalOffset(_widowAnchor, 0);
            _overlay.Children.Add(_widowAnchor);
            PointerExited += delegate { HideWidowTip(); };
            InitIme(); // les touches mortes sur mac (15/10, 1.0.6)
            InitReader(); // le lecteur d'écran, s'il est demandé (22/11)
            _column = new Grid
            {
                Margin = new Thickness(24, 20, 24, 20),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _column.Children.Add(_pages);
            _column.Children.Add(_overlay);
            _column.Children.Add(_bubbleLayer); // bulles portées (batch 26)
            _zoomHost = new LayoutTransformControl { Child = _column };
            Content = _zoomHost;

            _blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
            _blink.Tick += delegate
            {
                // Une image sélectionnée (0.50.0) : pas de caret qui clignote,
                // c'est elle qui a la main (ses poignées le disent).
                if (_selectedImage != null) { _caretBar.IsVisible = false; return; }
                if (CaretSilenced()) { _caretBar.IsVisible = false; return; } // l'autre moitié a le clavier, ou la fenêtre n'est plus devant (29/11)
                // Accessibilité (22/11) : un curseur qui ne clignote pas reste allumé.
                _caretBar.IsVisible = _item != null && (Marabook.Settings.AppSettings.SteadyCaret || !_caretBar.IsVisible);
            };

            PointerPressed += OnMouseDown;
            PointerPressed += OnMouseRightDown;
            PointerMoved += OnMouseMoveDrag;
            PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                if (ImageMouseUp(e)) { e.Handled = true; return; }
                if (_textDragPending || _textDragging)
                {
                    TextDragReleaseAt(e.GetPosition(_pages));
                    e.Pointer.Capture(null);
                    e.Handled = true;
                    return;
                }
                _mouseSelecting = false;
                _dragOriginParagraph = -1;
                _dragWholeWords = false;
                e.Pointer.Capture(null);
                // A click without drag leaves no anchor behind — otherwise the
                // next keystroke would read as a one-character selection and
                // the one after would delete it.
                if (_anchorParagraph == _caretParagraph && _anchorOffset == _caretOffset)
                    ClearSelection();
                if (_noteAnchor == _noteCaret) _noteAnchor = -1; // même règle dans la note
            };
            TextInput += OnTextInput;
            KeyDown += OnKeyDown;
            // La capture perdue sans relâchement (Alt+Tab, dialogue, toast) :
            // le glisser de la sélection s'oublie, sinon la souris resterait
            // muette (1.0.3).
            PointerCaptureLost += delegate { CancelTextDrag(); };
            InitImageDrop(); // un fichier image glissé depuis l'Explorateur (0.50.0)
            InitPan(); // le clic molette déplace la page (06/12)
        }

        public bool HasItem { get { return _item != null; } }

        // Lecture seule (batch 38) : l'ERGONOMIE de la vue de comparaison —
        // frappe, touches d'édition, menu contextuel, annulation ignorés. La
        // SÛRETÉ, elle, est structurelle : le document comparé est synthétique
        // et son porteur n'appartient à aucun projet (CompareWindow).
        public bool ReadOnly;

        /// <summary>LE MODE RELECTURE (2.0.0) : en lecture seule, ce que l'hôte ajoute au menu
        /// contextuel (« Annoter… » et ses natures) — la surface n'offre d'elle-même que la copie.</summary>
        public Action<ContextMenu> ReadOnlyMenu;

        /// <summary>Le paragraphe du caret — le marque-page du mode relecture.</summary>
        public int CaretParagraphIndex { get { return _caretParagraph; } }

        /// <summary>Ordonnée, dans la colonne, de la première ligne composée d'un paragraphe — ou -1.</summary>
        public double ParagraphAnchorY(int paragraphIndex)
        {
            var composition = _engine == null ? null : _engine.Current;
            if (_item == null || composition == null || paragraphIndex < 0) return -1;
            for (var pageIndex = 0; pageIndex < composition.Pages.Count; pageIndex++)
                foreach (var placed in composition.Pages[pageIndex].Lines)
                    if (placed.ParagraphIndex == paragraphIndex) return PageTop(pageIndex) + placed.Y;
            return -1;
        }

        /// <summary>Le premier paragraphe dont une ligne est à l'écran (là où l'on lit, sans caret) — ou -1.</summary>
        public int FirstVisibleParagraph()
        {
            var composition = _engine == null ? null : _engine.Current;
            if (_item == null || composition == null) return -1;
            var top = Offset.Y / Math.Max(0.1, _zoom);
            for (var pageIndex = 0; pageIndex < composition.Pages.Count; pageIndex++)
            {
                var pageTop = PageTop(pageIndex);
                foreach (var placed in composition.Pages[pageIndex].Lines)
                    if (pageTop + placed.Y + 4 >= top) return placed.ParagraphIndex;
            }
            return -1;
        }

        private static bool IsNavigationKey(KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Left: case Key.Right: case Key.Up: case Key.Down:
                case Key.Home: case Key.End: case Key.PageUp: case Key.PageDown:
                case Key.Escape: case Key.Tab:
                    return true;
                case Key.A: case Key.C:
                    return Ui.HasCommand(e.KeyModifiers);
                default:
                    return false;
            }
        }

        /// <summary>On-screen page rectangles (zoom applied), for the rulers.
        /// Mesuré sur la composition (le papier dessiné), jamais sur le slot :
        /// la couche des bulles d'annotation élargit la colonne, donc les
        /// slots, et la règle s'étirait au-delà de la feuille (17/09).</summary>
        public List<Rect> PageRects(Control reference)
        {
            var result = new List<Rect>();
            var composition = _engine == null ? null : _engine.Current;
            if (composition == null) return result;
            foreach (Control child in _pages.Children)
            {
                var element = child as Control;
                if (element == null || element.Bounds.Width < 1) continue;
                try
                {
                    var p0 = element.TranslatePoint(new Point(0, 0), reference);
                    var p1 = element.TranslatePoint(
                        new Point(composition.PageWidthPx, composition.PageHeightPx), reference);
                    if (!p0.HasValue || !p1.HasValue) continue;
                    result.Add(new Rect(p0.Value, p1.Value));
                }
                catch { }
            }
            return result;
        }
        public bool CanUndo { get { return _undo.Count > 0; } }
        /// <summary>Sonde : pose le curseur, sans sélection.</summary>
        internal void PlaceCaretForProbe(int paragraph, int offset) { _caretParagraph = paragraph; _caretOffset = offset; ClearSelection(); ClampCaret(); UpdateCaretVisual(); }
        internal void SetSelectionForProbe(int anchorParagraph, int anchorOffset, int paragraph, int offset) { _anchorParagraph = anchorParagraph; _anchorOffset = anchorOffset; _caretParagraph = paragraph; _caretOffset = offset; UpdateCaretVisual(); }
        internal void ClearSelectionForProbe() { ClearSelection(); UpdateCaretVisual(); }
        // Lot D (05/12) : le pointage et les flèches d'une colonne à l'autre.
        internal bool HitTestForProbe(Point point, out int paragraph, out int offset) { return HitTestAt(point, out paragraph, out offset); }
        internal void MoveVerticalForProbe(int direction) { MoveVertical(direction); UpdateCaretVisual(); }
        internal int CaretOffsetForProbe { get { return _caretOffset; } }
        public bool CanRedo { get { return _redo.Count > 0; } }

        // ============================================================ lifecycle

        public void Attach(BinderItem item, StyleSheet styles, PageSetup setup, Project project)
        {
            // A freshly created BinderItem carries a ZERO-paragraph document
            // (only FromPlainText seeds one). The classic surface used to
            // repair it through its flush — skipped when the composed editor
            // is already active — and LineOf would index an empty list (the
            // « Composition impossible » crash on adding a document).
            if (item.Document.Paragraphs.Count == 0)
                item.Document.Paragraphs.Add(new TextParagraph());
            if (_topTimer != null) { _topTimer.Stop(); _topTimer = null; }
            RememberView(); // l'écrit qu'on quitte — ou celui-ci même, rechargé — garde sa place (02/12)
            if (_item != item) ResetPan(); // un autre écrit : la page revient du vide (11/12)
            _item = item;
            _styles = styles;
            _setup = setup;
            _project = project;
            // appendNotes: footnotes sit at the bottom of their page, like on
            // paper — the composed surface is print-exact.
            _engine = new CompositionEngine(item.Document, styles, setup, project, true,
                new AvaloniaFontEngine());
            _engine.FolioOffset = FolioOffset;
            _engine.FigureOffset = FigureOffset;
            _engine.DefaultDecor = Decor;
            var perf = Perf.Begin();
            _engine.ComposeAll();
            Perf.End("ouverture : composition", perf);
            CloseNoteEditor(false);
            DeselectImage(false);
            // La pile de CET écrit (28/09) — vidée seulement quand le projet
            // change ; un rechargement (styles) ou un aller-retour entre
            // écrits la retrouve intacte.
            if (_stacksProject != project) { _stacksByItem.Clear(); _stacksProject = project; }
            UndoStacks stacks;
            var key = item.Id ?? "";
            if (!_stacksByItem.TryGetValue(key, out stacks)) { stacks = new UndoStacks(); _stacksByItem[key] = stacks; }
            _undo = stacks.Undo;
            _redo = stacks.Redo;
            _lastWasTyping = false;
            // La place où l'on avait laissé l'écrit (02/12) : le caret tout de suite, la vue une fois les pages posées.
            var remembered = !ReadOnly && item.View != null && item.View.Length == 5;
            _caretParagraph = remembered ? Math.Max(0, Math.Min(item.View[0], item.Document.Paragraphs.Count - 1)) : 0;
            _caretOffset = remembered ? Math.Max(0, item.View[1]) : 0;
            ClearSelection();
            perf = Perf.Begin();
            RebuildPages();
            Perf.End("ouverture : pages", perf);
            if (remembered) ClampCaret();
            _blink.Start();
            _keepScroll = remembered;
            try { UpdateCaretVisual(); }
            finally { _keepScroll = false; }
            RaisePageInfo();
            if (remembered)
            {
                var caretParagraph = _caretParagraph;
                var caretOffset = _caretOffset;
                Ui.Post(DispatcherPriority.Background, new Action(delegate { ApplyRememberedView(item, caretParagraph, caretOffset); }));
            }
            else if (Viewport.Height > 0) Offset = new Vector(Offset.X, 0); // un écrit jamais quitté s'ouvre en haut
        }

        public void Detach()
        {
            if (_topTimer != null) { _topTimer.Stop(); _topTimer = null; }
            RememberView(); // 02/12
            ResetPan();
            CloseNoteEditor(false);
            DeselectImage(false);
            _item = null;
            _engine = null;
            ClearVetoes();
            _blink.Stop();
            _pages.Children.Clear();
            ClearOverlay();
            _caretBar.IsVisible = false;
        }

        public void SetZoom(double factor)
        {
            var next = Math.Max(0.5, Math.Min(3.0, factor));
            if (Math.Abs(next - _zoom) < 0.0001 && _zoomHost.LayoutTransform != null == (Math.Abs(next - 1.0) >= 0.001))
                return;
            // Ancrage (batch 34) : le point de contenu au CENTRE de la vue
            // reste au centre après le changement d'échelle — sinon le
            // défilement, exprimé en pixels, glissait vers une autre page.
            // La marge de la colonne n'est pas mise à l'échelle par un
            // LayoutTransform : elle est retranchée avant, rajoutée après.
            var oldZoom = _zoom;
            var anchorY = Viewport.Height / 2;
            var anchorX = Viewport.Width / 2;
            var contentY = (Offset.Y + anchorY - _column.Margin.Top) / oldZoom;
            var contentX = (Offset.X + anchorX - _column.Margin.Left) / oldZoom;
            _zoom = next;
            _zoomHost.LayoutTransform = Math.Abs(_zoom - 1.0) < 0.001
                ? null : new ScaleTransform(_zoom, _zoom);
            if (_item == null || Viewport.Height <= 0) return;
            UpdateLayout();
            Offset = new Vector(Offset.X, Math.Max(0, contentY * _zoom + _column.Margin.Top - anchorY));
            Offset = new Vector(Math.Max(0, contentX * _zoom + _column.Margin.Left - anchorX), Offset.Y);
        }

        /// <summary>A footnote's text changed outside the engine (the notes
        /// panel): recompose the page-bottom notes only.</summary>
        public void RefreshNotes()
        {
            if (_engine == null) return;
            var firstChanged = _engine.RefreshNotes();
            if (firstChanged == int.MaxValue) return;
            RefreshPages(firstChanged);
            UpdateCaretVisual();
            RaisePageInfo();
        }

        /// <summary>Page setup or styles changed from outside.</summary>
        public void RefreshComposition()
        {
            if (_engine == null) return;
            _engine.FolioOffset = FolioOffset;
            _engine.FigureOffset = FigureOffset;
            _engine.DefaultDecor = Decor;
            _engine.ComposeAll();
            RebuildPages();
            ClampCaret();
            ClampNoteCaret();
            UpdateCaretVisual();
            RaisePageInfo();
        }

        // ============================================================ pages

        private void RebuildPages()
        {
            var composition = _engine.Current;
            while (_pages.Children.Count > composition.Pages.Count)
                _pages.Children.RemoveAt(_pages.Children.Count - 1);
            while (_pages.Children.Count < composition.Pages.Count)
                _pages.Children.Add(new PageSlot(this, _pages.Children.Count));
            // PIÈGE (batch 33) : les éléments de page survivants sont RÉUTILISÉS
            // (Attach ne détache pas) — InvalidateVisual seul redessinait la
            // nouvelle géométrie (Brouillon : 600 mm) dans une boîte MESURÉE à
            // l'ancienne (A4) : pages superposées, étendue de défilement
            // fausse. La mesure est invalidée à chaque reconstruction, et la
            // marge (l'écart entre pages) réaffirmée d'après l'index.
            for (var k = 0; k < _pages.Children.Count; k++)
            {
                var slot = (PageSlot)_pages.Children[k];
                slot.Margin = new Thickness(0, k == 0 ? 0 : PageGap, 0, 0);
                slot.Page.InvalidateMeasure();
                slot.Page.InvalidateVisual();
            }
        }

        // ============================================================ notes en place (b33)

        /// <summary>Les identifiants de notes dans l'ordre des APPELS (l'ordre
        /// de la liste Footnotes peut différer après couper/coller) — c'est
        /// l'index des NoteParagraphs de la composition.</summary>
        public List<string> MarkerOrder()
        {
            var order = new List<string>();
            if (_item == null) return order;
            foreach (var paragraph in _item.Document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.FootnoteId != null) order.Add(run.FootnoteId);
            return order;
        }

        /// <summary>L'appel de note (exposant) sous le clic : le curseur est
        /// tombé sur l'une des deux bornes de la marque ET le point est dans
        /// l'empreinte horizontale de la marque.</summary>
        private string MarkerAt(int paragraphIndex, int offset, Point point)
        {
            if (_item == null || paragraphIndex < 0 || paragraphIndex >= _item.Document.Paragraphs.Count)
                return null;
            var paragraph = _item.Document.Paragraphs[paragraphIndex];
            var pos = 0;
            foreach (var run in paragraph.Runs)
            {
                var length = PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                if (run.FootnoteId != null && (offset == pos || offset == pos + 1))
                {
                    // Empreinte horizontale de la marque sur sa ligne.
                    int pageIndex; double lineY;
                    var line = LineOf(paragraphIndex, pos, out pageIndex, out lineY);
                    if (line == null) return null;
                    var left = _engine.Current.LeftPxFor(pageIndex);
                    var x0 = CaretX(line, pos, left);
                    var x1 = CaretX(line, pos + 1, left);
                    if (x1 < x0) { var t = x0; x0 = x1; x1 = t; }
                    return point.X >= x0 - 2 && point.X <= x1 + 2 ? run.FootnoteId : null;
                }
                pos += length;
            }
            return null;
        }

        private void RaiseSelectionState()
        {
            var handler = SelectionStateChanged;
            if (handler != null) handler();
        }

        /// <summary>Rend le clavier à la surface — à la note ouverte s'il y en
        /// a une (un choix au ruban ne doit pas la refermer), sinon au texte.</summary>
        public void FocusSurface()
        {
            Focus(); // la note ouverte vit sur la surface elle-même (27/09)
        }

        /// <summary>Le presse-papiers d'Avalonia est asynchrone : l'écriture
        /// part sans attendre, la lecture s'attend (Paste est async).</summary>
        private void SetClipboardText(string text)
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null || top.Clipboard == null) return;
            try { var _ = top.Clipboard.SetTextAsync(text); } catch { }
        }

        private async System.Threading.Tasks.Task<string> ClipboardText()
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null || top.Clipboard == null) return null;
            try { return await top.Clipboard.GetTextAsync(); }
            catch { return null; }
        }

        /// <summary>Le texte plat ET le fragment mis en forme (28/09) : les
        /// autres applications lisent le texte, Marabook relit le fragment
        /// (JSON du .plot, en octets UTF-8 sous son propre format).</summary>
        private void SetClipboardFragment(string text, string json)
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null || top.Clipboard == null) return;
            try
            {
                var data = new DataObject();
                data.Set(DataFormats.Text, text);
                data.Set(TextFragment.ClipboardFormat, Encoding.UTF8.GetBytes(json));
                var _ = top.Clipboard.SetDataObjectAsync(data);
            }
            catch { SetClipboardText(text); }
        }

        /// <summary>Le JSON du fragment s'il y en a un dans le presse-papiers,
        /// sinon null (texte venu d'ailleurs, ou copie sans mise en forme).</summary>
        private async System.Threading.Tasks.Task<string> ClipboardFragment()
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null || top.Clipboard == null) return null;
            try
            {
                var data = await top.Clipboard.GetDataAsync(TextFragment.ClipboardFormat);
                var bytes = data as byte[];
                if (bytes != null) return Encoding.UTF8.GetString(bytes);
                return data as string;
            }
            catch { return null; }
        }

        /// <summary>Le clavier est-il dans ce sous-arbre (l'équivalent de
        /// IsKeyboardFocusWithin) ?</summary>
        private bool FocusWithin(Visual host)
        {
            var top = TopLevel.GetTopLevel(this);
            var focused = top == null || top.FocusManager == null ? null : top.FocusManager.GetFocusedElement() as Visual;
            while (focused != null)
            {
                if (ReferenceEquals(focused, host)) return true;
                focused = focused.GetVisualParent();
            }
            return false;
        }

        private static bool IsInside(Visual source, Visual ancestor)
        {
            while (source != null)
            {
                if (source == ancestor) return true;
                source = source is Visual ? ((Visual)source).GetVisualParent()
                    : null;
            }
            return false;
        }

        private void RefreshPages(int firstChanged)
        {
            var composition = _engine.Current;
            if (_pages.Children.Count != composition.Pages.Count) { RebuildPages(); return; }
            if (firstChanged == int.MaxValue) return;
            for (var k = firstChanged; k < _pages.Children.Count; k++)
                PageAt(k).InvalidateVisual();
        }

        internal Composition CurrentComposition
        {
            get { return _engine == null ? null : _engine.Current; }
        }

        /// <summary>Le haut d'une page dans la colonne — celui de la page
        /// DISPOSÉE (hotfix 1.0.3-a). La hauteur d'une page A4 n'est pas
        /// entière (297 mm = 1 122,52 px) et l'arrondi de disposition
        /// d'Avalonia pose chaque page au pixel (1 123 px à 100 %) : la formule
        /// « index × (hauteur + écart) » dérivait d'un demi-pixel par page, et
        /// vers la centième page le caret et la sélection étaient deux lignes
        /// au-dessus du texte. Une page pas encore posée (elle vient de naître)
        /// prolonge la dernière page disposée du pas observé.</summary>
        private double PageTop(int pageIndex)
        {
            var laidOut = LaidOutPageTop(pageIndex);
            if (laidOut >= 0) return laidOut;
            var stride = _engine.Current.PageHeightPx + PageGap;
            var j = Math.Min(pageIndex, _pages.Children.Count) - 1;
            while (j >= 0 && LaidOutPageTop(j) < 0) j--;
            if (j < 0) return pageIndex * stride;
            var step = j >= 1 ? LaidOutPageTop(j) - LaidOutPageTop(j - 1) : stride;
            return LaidOutPageTop(j) + (pageIndex - j) * step;
        }

        /// <summary>La page sous une ordonnée de la colonne, d'après les pages
        /// disposées (hotfix 1.0.3-a) ; l'écart sous une page lui revient,
        /// comme avant.</summary>
        private int PageIndexAt(double y)
        {
            var last = _engine.Current.Pages.Count - 1;
            var index = 0;
            for (var k = 1; k <= last; k++)
            {
                if (y >= PageTop(k)) index = k;
                else break;
            }
            return index;
        }

        private double _laidOutLastTop = -1;

        /// <summary>Les pages viennent d'être disposées (hotfix 1.0.3-a) : si
        /// la dernière a bougé (page ajoutée ou retirée, format changé), le
        /// caret et la sélection — dessinés d'après la disposition — sont
        /// reposés.</summary>
        private void PagesLaidOut()
        {
            var count = _pages.Children.Count;
            var lastTop = count == 0 ? -1 : LaidOutPageTop(count - 1);
            if (lastTop == _laidOutLastTop) return;
            _laidOutLastTop = lastTop;
            if (_engine != null && _item != null) UpdateCaretVisual();
        }

        /// <summary>Le haut DISPOSÉ d'une page : là où Avalonia l'a posée dans la
        /// colonne (hotfix 1.0.3-a), -1 tant qu'elle n'est pas disposée.</summary>
        private double LaidOutPageTop(int pageIndex)
        {
            if (pageIndex < 0 || pageIndex >= _pages.Children.Count) return -1;
            var slot = (Control)_pages.Children[pageIndex];
            return slot.Bounds.Height > 0 ? slot.Bounds.Y : -1;
        }

        /// <summary>Sonde (hotfix 1.0.3-a) : l'écart, en px, entre le haut du
        /// caret dessiné et le haut DISPOSÉ de sa ligne (la page telle
        /// qu'Avalonia l'a posée + l'ordonnée de la ligne dans la page). Zéro
        /// quand la géométrie suit la disposition ; -1 sans caret visible.</summary>
        internal double CaretDriftPx()
        {
            if (_engine == null || _item == null) return -1;
            int pageIndex; double lineY;
            var line = LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
            var top = LaidOutPageTop(pageIndex);
            if (line == null || top < 0) return -1;
            return Math.Abs(Canvas.GetTop(_caretBar) - 1 - (top + lineY));
        }

        /// <summary>Sonde (hotfix 1.0.3-a) : le même écart pour le rectangle de
        /// sélection de la ligne du caret — le plus proche des rectangles de
        /// l'overlay ; -1 sans sélection dessinée.</summary>
        internal double SelectionDriftPx()
        {
            if (_engine == null || _item == null || !HasSelection()) return -1;
            int pageIndex; double lineY;
            var line = LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
            var top = LaidOutPageTop(pageIndex);
            if (line == null || top < 0) return -1;
            var expected = top + lineY;
            var best = -1.0;
            foreach (var child in _overlay.Children)
            {
                if (ReferenceEquals(child, _caretBar) || ReferenceEquals(child, _dropCaret) || !(child is Rectangle)) continue;
                var gap = Math.Abs(Canvas.GetTop(child) - expected);
                if (best < 0 || gap < best) best = gap;
            }
            return best;
        }

        // ============================================================ rendu paresseux (22/09)

        /// <summary>La page est-elle dans la fenêtre, à une page près ? Mesuré
        /// sur 280 pages : chaque frappe au milieu du document redessinait
        /// les 190 pages suivantes (1,7 s), la passe de correction toutes
        /// (3 s) — pour des pages que personne ne voit. Une page loin de la
        /// fenêtre ne dessine que son papier et se note PÉRIMÉE ; le
        /// défilement la redessine quand elle approche.</summary>
        private bool IsPageNear(Control page)
        {
            try
            {
                if (page.Bounds.Height <= 0) return true;
                var p0 = page.TranslatePoint(new Point(0, 0), this);
                var p1 = page.TranslatePoint(new Point(0, page.Bounds.Height), this);
                if (!p0.HasValue || !p1.HasValue) return true;
                var top = p0.Value.Y;
                var bottom = p1.Value.Y;
                var margin = Math.Max(Viewport.Height, bottom - top);
                return bottom >= -margin && top <= Viewport.Height + margin;
            }
            catch { return true; }
        }

        private void RefreshStalePages()
        {
            for (var k = 0; k < _pages.Children.Count; k++)
            {
                var page = ((PageSlot)_pages.Children[k]).Page;
                if (page.Stale && IsPageNear(page)) page.InvalidateVisual();
            }
        }

        private sealed class PageElement : Control
        {
            private static readonly IBrush PageShadow = FrozenShadow();
            private static readonly Pen BleedPen = new Pen(new SolidColorBrush(Color.FromRgb(0xE0, 0x2B, 0x2B)), 1);
            private readonly ComposedView _owner;
            private readonly int _index;
            public bool Stale; // dessinée en papier nu, loin de la fenêtre (22/09)

            private static IBrush FrozenShadow()
            {
                var brush = new SolidColorBrush(Color.FromArgb(0x2A, 0x10, 0x12, 0x1A));
                return brush;
            }

            public PageElement(ComposedView owner, int index)
            {
                _owner = owner;
                _index = index;
                ;
                Cursor = new Cursor(StandardCursorType.Ibeam); // writing surface: text cursor
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                var composition = _owner.CurrentComposition;
                return composition == null ? new Size(0, 0)
                    : new Size(composition.PageWidthPx, composition.PageHeightPx);
            }

            public override void Render(DrawingContext dc)
            {
                var composition = _owner.CurrentComposition;
                if (composition == null || _index >= composition.Pages.Count) return;
                // La page est la surface « paper » (batch 40) : elle suit le
                // thème et l'option « papier blanc en mode sombre », et une
                // ombre portée légère la décolle du fond (ground).
                var w = composition.PageWidthPx;
                var h = composition.PageHeightPx;
                // Mode calme (13/09) : l'ombre vient du cadre à effet dessous,
                // pas de ce rectangle décalé.
                if (!_owner._calmLook) dc.DrawRectangle(PageShadow, null, new Rect(2, 4, w, h));
                dc.DrawRectangle(Chrome.PaperBg, new Pen(Chrome.Border, 1),
                    new Rect(0.5, 0.5, w - 1, h - 1));
                // Le fond perdu (06/12) : son cadre rouge, hors de la page.
                var bleed = _owner.BleedPx;
                if (bleed > 0)
                    dc.DrawRectangle(null, BleedPen, new Rect(-bleed + 0.5, -bleed + 0.5, w + 2 * bleed - 1, h + 2 * bleed - 1));
                if (!_owner.IsPageNear(this)) { Stale = true; return; } // rendu paresseux (22/09)
                Stale = false;
                ComposedRenderer.ScreenBleedPx = bleed;
                try { ComposedRenderer.DrawPage(dc, composition, _index, true); } // la note ouverte se dessine comme les autres (27/09)
                finally { ComposedRenderer.ScreenBleedPx = 0; }
            }
        }

        // ============================================================ geometry

        private ComposedLine LineOf(int paragraphIndex, int offset,
            out int pageIndex, out double lineY)
        {
            pageIndex = 0;
            lineY = 0;
            var composition = _engine.Current;
            if (paragraphIndex < 0 || paragraphIndex >= composition.Paragraphs.Count)
                return null;
            // Les lignes POSÉES du paragraphe (0.50.0) : celles du paragraphe
            // composé pleine colonne, ou celles composées pour leur page
            // autour des images — la première dont la fin dépasse l'offset,
            // sinon la dernière.
            ComposedLine last = null;
            var lastPage = 0;
            var lastY = 0.0;
            for (var k = 0; k < composition.Pages.Count; k++)
                foreach (var placed in composition.Pages[k].Lines)
                {
                    if (placed.ParagraphIndex != paragraphIndex) continue;
                    if (offset < placed.Line.End)
                    {
                        pageIndex = k;
                        lineY = placed.Y;
                        return placed.Line;
                    }
                    last = placed.Line;
                    lastPage = k;
                    lastY = placed.Y;
                }
            if (last != null)
            {
                pageIndex = lastPage;
                lineY = lastY;
                return last;
            }
            var layout = composition.Paragraphs[paragraphIndex];
            return layout.Lines.Count > 0 ? layout.Lines[layout.Lines.Count - 1] : null;
        }

        /// <summary>left = LeftPxFor(page de la ligne) — mirrored margins make
        /// the text column shift with the folio parity.</summary>
        private double CaretX(ComposedLine line, int offset, double left)
        {
            // Géométrie partagée avec l'ondulé des signalements (batch 26).
            return ComposedRenderer.OffsetX(line, offset, left);
        }

        private int OffsetFromX(ComposedLine line, double xPage, double left)
        {
            var offset = line.Start;
            var lastEnd = line.Start;
            foreach (var piece in line.Pieces)
            {
                if (piece.SourceStart < 0 || piece.SourceLength <= 0) continue;
                var pieceLeft = left + piece.Origin.X;
                for (var c = 0; c < piece.SourceLength; c++)
                {
                    var charLeft = pieceLeft + (c == 0 ? 0 : piece.CharRights[c - 1]);
                    var charRight = pieceLeft + piece.CharRights[Math.Min(c, piece.CharRights.Length - 1)];
                    if (xPage < (charLeft + charRight) / 2)
                        return piece.SourceStart + c;
                }
                lastEnd = piece.SourceStart + piece.SourceLength;
            }
            offset = Math.Max(offset, lastEnd);
            // Clicking past the end of a wrapped line: stay on this line's end.
            return line.EndsParagraph ? Math.Min(offset, line.End)
                : Math.Max(line.Start, Math.Min(offset, line.End > line.Start ? line.End - 0 : line.End));
        }

        // ============================================================ caret & selection visuals

        private void ClearOverlay()
        {
            for (var i = _overlay.Children.Count - 1; i >= 0; i--)
                if (!ReferenceEquals(_overlay.Children[i], _caretBar) && !ReferenceEquals(_overlay.Children[i], _dropCaret)
                    && !ReferenceEquals(_overlay.Children[i], _widowAnchor)
                    && !ReferenceEquals(_overlay.Children[i], _preeditBlock))
                    _overlay.Children.RemoveAt(i);
        }

        private void UpdateCaretVisual()
        {
            UpdateCaretVisualCore();
            NotifyImeCaret(); // la fenêtre des candidats suit le curseur (21/11)
        }

        private void UpdateCaretVisualCore()
        {
            ClearOverlay();
            if (_item == null || _engine == null || _engine.Current.Paragraphs.Count == 0)
            {
                _caretBar.IsVisible = false;
                return;
            }
            if (NoteEditing)
            {
                // Le caret est à la note ouverte (27/09) : sa sélection, son
                // trait d'accent, sa barre — le texte n'en montre pas.
                UpdateNoteCaretVisual();
                RaisePageInfo();
                var noteStateHandler = SelectionStateChanged;
                if (noteStateHandler != null) noteStateHandler();
                return;
            }
            DrawSelectionOverlay();
            DrawImageOverlay(); // cadre, poignées et grille de l'image sélectionnée (0.50.0)

            int pageIndex;
            double lineY;
            var line = LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
            if (line == null) { _caretBar.IsVisible = false; return; }
            var x = CaretX(line, _caretOffset, _engine.Current.LeftPxFor(pageIndex));
            var y = PageTop(pageIndex) + lineY;
            x += PlacePreedit(x, y, line); // le texte en composition (touche morte) devant le caret
            _caretBar.Width = Accessibility.CaretWidth; // épais si demandé (22/11)
            Canvas.SetLeft(_caretBar, x);
            Canvas.SetTop(_caretBar, y + 1);
            _caretBar.Height = Math.Max(8, line.Height - 2);
            _caretBar.IsVisible = !CaretSilenced();

            EnsureCaretVisible(y, line.Height);
            RaisePageInfo();
            var stateHandler = SelectionStateChanged;
            if (stateHandler != null) stateHandler();
        }

        private bool _keepScroll; // un rafraîchissement qui ne doit pas déplacer la vue

        private void EnsureCaretVisible(double y, double height)
        {
            if (_keepScroll) return;
            // Pas encore posée (fenêtre nulle) : rien à ramener — sinon la
            // formule descendait la vue de la hauteur du caret + 60 px avant
            // la première disposition (page ouverte déjà défilée, 27/09).
            if (Viewport.Height <= 0) return;
            var topContent = (_column.Margin.Top + y) * _zoom;
            var bottomContent = (_column.Margin.Top + y + height) * _zoom;
            if (topContent < Offset.Y + 8)
                Offset = new Vector(Offset.X, Math.Max(0, topContent - 60));
            else if (bottomContent > Offset.Y + Viewport.Height - 8)
                Offset = new Vector(Offset.X, bottomContent - Viewport.Height + 60);
        }

        private void DrawSelectionOverlay()
        {
            if (!HasSelection()) return;
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            var brush = new SolidColorBrush(Chrome.Accent.Color) { Opacity = 0.45 };
            var composition = _engine.Current;

            for (var k = 0; k < composition.Pages.Count; k++)
            {
                foreach (var placed in composition.Pages[k].Lines)
                {
                    if (placed.ParagraphIndex < pa || placed.ParagraphIndex > pb) continue;
                    var line = placed.Line;
                    var from = placed.ParagraphIndex == pa ? Math.Max(line.Start, oa) : line.Start;
                    var to = placed.ParagraphIndex == pb ? Math.Min(line.End, ob) : line.End;
                    if (from > to) continue;
                    if (from == to && !(placed.ParagraphIndex < pb && line.EndsParagraph)) continue;
                    var pageLeft = composition.LeftPxFor(k);
                    var x1 = CaretX(line, from, pageLeft);
                    var x2 = CaretX(line, to, pageLeft);
                    if (placed.ParagraphIndex < pb && line.EndsParagraph) x2 += 6; // pilcrow
                    if (x2 - x1 < 2) x2 = x1 + 2;
                    var rect = new Rectangle
                    {
                        Width = x2 - x1,
                        Height = Math.Max(2, line.Height - 1),
                        Fill = brush
                    };
                    Canvas.SetLeft(rect, x1);
                    Canvas.SetTop(rect, PageTop(k) + placed.Y);
                    _overlay.Children.Insert(0, rect);
                }
            }
        }

        // ------------------------------------------------------- projecteur

        // Le PROJECTEUR (29/09) : une plage éclairée le temps d'un survol —
        // l'occurrence précédente d'une répétition quand on survole son
        // signalement dans le menu contextuel. Des rectangles de l'overlay,
        // retirés à la fin du survol ; rien dans le modèle ni la composition.
        private readonly List<Control> _spotlightRects = new List<Control>();

        public void SetSpotlight(int paragraph, int start, int length, IBrush brush)
        {
            ClearSpotlight();
            if (_engine == null || _engine.Current == null || paragraph < 0 || length <= 0) return;
            var composition = _engine.Current;
            var end = start + length;
            double firstTop = -1, firstHeight = 0;
            for (var k = 0; k < composition.Pages.Count; k++)
            {
                foreach (var placed in composition.Pages[k].Lines)
                {
                    if (placed.ParagraphIndex != paragraph) continue;
                    var line = placed.Line;
                    var from = Math.Max(line.Start, start);
                    var to = Math.Min(line.End, end);
                    if (from >= to) continue;
                    var pageLeft = composition.LeftPxFor(k);
                    var x1 = CaretX(line, from, pageLeft);
                    var x2 = CaretX(line, to, pageLeft);
                    if (x2 - x1 < 2) x2 = x1 + 2;
                    var rect = new Rectangle
                    {
                        Width = x2 - x1 + 2,
                        Height = Math.Max(2, line.Height - 1),
                        Fill = brush,
                        RadiusX = 2,
                        RadiusY = 2,
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(rect, x1 - 1);
                    Canvas.SetTop(rect, PageTop(k) + placed.Y);
                    _overlay.Children.Insert(0, rect);
                    _spotlightRects.Add(rect);
                    if (firstTop < 0) { firstTop = PageTop(k) + placed.Y; firstHeight = line.Height; }
                }
            }
            // Hors de la fenêtre : on l'amène, sinon le survol ne montre rien.
            if (firstTop >= 0) EnsureCaretVisible(firstTop, firstHeight);
        }

        public void ClearSpotlight()
        {
            foreach (var rect in _spotlightRects) _overlay.Children.Remove(rect);
            _spotlightRects.Clear();
        }

        private void RaisePageInfo()
        {
            var handler = PageInfoChanged;
            if (handler == null || _engine == null) return;
            int pageIndex;
            double lineY;
            LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
            // Book documents report their REAL folio in the book.
            var offset = _engine.Current.FolioOffset;
            handler(pageIndex + 1 + offset,
                Math.Max(1, _engine.Current.Pages.Count) + offset);
        }

        // ============================================================ selection model

        internal bool HasSelectionForProbe { get { return HasSelection(); } }

        private bool HasSelection()
        {
            return _anchorParagraph >= 0
                && (_anchorParagraph != _caretParagraph || _anchorOffset != _caretOffset);
        }

        private void ClearSelection()
        {
            _anchorParagraph = -1;
        }

        private void OrderedSelection(out int pa, out int oa, out int pb, out int ob)
        {
            if (_anchorParagraph < _caretParagraph
                || (_anchorParagraph == _caretParagraph && _anchorOffset <= _caretOffset))
            { pa = _anchorParagraph; oa = _anchorOffset; pb = _caretParagraph; ob = _caretOffset; }
            else
            { pa = _caretParagraph; oa = _caretOffset; pb = _anchorParagraph; ob = _anchorOffset; }
        }

        // ============================================================ mouse

        private void OnMouseDown(object sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; // le clic droit a son gestionnaire
            if (_item == null) return;
            // Les clics destinés aux BARRES DE DÉFILEMENT ne sont pas à nous :
            // le Preview les intercepterait et rendrait le scroll inaccessible.
            var source = e.Source as Visual;
            while (source != null)
            {
                if (source is ScrollBar) return;
                source = source is Visual ? ((Visual)source).GetVisualParent()
                    : null;
            }
            // Les bulles d'annotation vivent dans la même colonne (batch 26) :
            // leurs clics ne sont pas à nous non plus (batch 34 — la bulle
            // se refermait avant d'avoir reçu le focus).
            if (IsInside(e.Source as Visual, _bubbleLayer)) return;
            Focus();
            // Clic sur une note au bas de la page : on l'édite en place, le
            // caret sous le clic (27/09 : la note s'édite sur la page même) ;
            // Maj étend la sélection, le double-clic prend le mot, le glisser
            // sélectionne.
            string noteId;
            int noteOffset;
            var pagePoint = e.GetPosition(_pages);
            if (NoteHit(pagePoint, out noteId, out noteOffset))
            {
                var extend = (e.KeyModifiers & KeyModifiers.Shift) != 0 && _editingNoteId == noteId;
                if (_editingNoteId != noteId) EditNoteAt(noteId, noteOffset);
                else NotePlaceCaret(noteOffset, extend);
                if (e.ClickCount == 2) NoteSelectWordAt(noteOffset);
                _mouseSelecting = true;
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
            // Un clic sur la page hors de la note referme la note ouverte
            // (correctif 0.50.0 : c'est LE geste de sortie, avec Entrée/Échap).
            if (NoteEditing) CloseNoteEditor(false);
            if (ToggleWidowMarkAt(e)) { e.Handled = true; return; }
            // Une image sous le clic (0.50.0) : elle se sélectionne et se
            // déplace ; un clic ailleurs sur la surface la désélectionne —
            // le ruban, lui, ne la lâche jamais.
            if (ImageMouseDown(e)) { e.Handled = true; return; }
            DeselectImage(true);
            int paragraph, offset;
            if (!HitTestPosition(e, out paragraph, out offset)) return;
            // Clic sur l'appel de note (l'exposant) : même chose.
            if (e.ClickCount == 1 && (e.KeyModifiers & KeyModifiers.Shift) == 0)
            {
                var marker = MarkerAt(paragraph, offset, e.GetPosition(_pages));
                if (marker != null) { EditNote(marker); e.Handled = true; return; }
            }

            // Les liens (18/09) : montrés, un simple clic les suit ; masqués,
            // Ctrl+clic comme toujours.
            if (Ui.HasCommand(e.KeyModifiers) || Settings.AppSettings.ShowLinks)
            {
                var title = WikiLinkAt(paragraph, offset);
                if (title != null)
                {
                    var handler = LinkClicked;
                    if (handler != null) handler(title);
                    e.Handled = true;
                    return;
                }
            }
            // Marques masquées : un clic dedans se pose au bord visible.
            if (!Settings.AppSettings.ShowLinks)
                offset = Links.SnapOutOfHidden(PivotEdit.FlatText(_item.Document.Paragraphs[paragraph]), offset);

            // Un simple clic DANS la sélection : le glisser-déposer de la
            // sélection (1.0.3) prend la main, la sélection reste intacte.
            if (e.ClickCount == 1 && (e.KeyModifiers & KeyModifiers.Shift) == 0 && TextDragPressAt(pagePoint, paragraph, offset))
            {
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }

            if (e.ClickCount == 2)
            {
                SelectWordAt(paragraph, offset);
                // Glisser depuis un double-clic : la sélection s'étend par
                // mots entiers (auto-sélecteur, 0.50.0).
                _dragOriginParagraph = paragraph;
                _dragOriginOffset = offset;
                _dragWholeWords = true;
                _mouseSelecting = true;
                e.Pointer.Capture(this);
                e.Handled = true;
                UpdateCaretVisual();
                return;
            }

            if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
            {
                if (_anchorParagraph < 0) { _anchorParagraph = _caretParagraph; _anchorOffset = _caretOffset; }
            }
            else
            {
                _anchorParagraph = paragraph;
                _anchorOffset = offset;
            }
            _dragOriginParagraph = _anchorParagraph;
            _dragOriginOffset = _anchorOffset;
            _dragWholeWords = false;
            _caretParagraph = paragraph;
            _caretOffset = offset;
            _caretDesiredX = -1;
            _mouseSelecting = true;
            e.Pointer.Capture(this);
            UpdateCaretVisual();
            e.Handled = true;
        }

        /// <summary>Click on a widow/orphan margin marker: toggles the
        /// paragraph's « autoriser l'aberration » flag and repaginates. The
        /// mark stays (orange = correction active, gris = débrayée).</summary>
        internal const string WidowMarkTip = "Marqueur de veuve ou d'orpheline corrigée. Cliquez pour annuler et inviter le mal chez vous.";
        private Border _widowAnchor;

        /// <summary>Le marqueur de veuve ou d'orpheline sous un point de la colonne des pages, ou
        /// null ; <paramref name="box"/> est son carré peint, dans le repère de la colonne.</summary>
        private WidowMark? WidowMarkAt(Point point, out int pageIndex, out Rect box)
        {
            box = default(Rect);
            pageIndex = -1;
            if (!ComposedRenderer.ShowWidowMarks) return null; // invisibles : inertes
            var composition = _engine == null ? null : _engine.Current;
            if (composition == null || composition.Pages.Count == 0) return null;
            pageIndex = PageIndexAt(point.Y);
            if (pageIndex < 0 || pageIndex >= composition.Pages.Count) return null;
            var top = PageTop(pageIndex);
            var left = composition.LeftPxFor(pageIndex);
            foreach (var mark in composition.Pages[pageIndex].WidowMarks)
            {
                var rect = new Rect(Math.Max(2, left - 22) - 2, mark.Y - 2, 18, 18);
                if (!rect.Contains(new Point(point.X, point.Y - top))) continue;
                box = new Rect(Math.Max(2, left - 22), top + mark.Y, 14, 14);
                return mark;
            }
            return null;
        }

        /// <summary>La main et l'infobulle sur un marqueur survolé (25/11, Rémi) : on voit qu'il se
        /// clique, et ce que le clic défait. Vrai si la souris est sur un marqueur.</summary>
        private bool HoverWidowMark(Point point)
        {
            int pageIndex;
            Rect box;
            if (WidowMarkAt(point, out pageIndex, out box) == null) { HideWidowTip(); return false; }
            if (!_widowAnchor.IsVisible || Math.Abs(Canvas.GetLeft(_widowAnchor) - box.X) > 0.5 || Math.Abs(Canvas.GetTop(_widowAnchor) - box.Y) > 0.5)
            {
                ToolTip.SetIsOpen(_widowAnchor, false);
                Canvas.SetLeft(_widowAnchor, box.X);
                Canvas.SetTop(_widowAnchor, box.Y);
                _widowAnchor.IsVisible = true;
            }
            if (!ToolTip.GetIsOpen(_widowAnchor)) Ui.Post(DispatcherPriority.Background, delegate { if (_widowAnchor.IsVisible) ToolTip.SetIsOpen(_widowAnchor, true); });
            return true;
        }

        private void HideWidowTip()
        {
            if (_widowAnchor == null || !_widowAnchor.IsVisible) return;
            ToolTip.SetIsOpen(_widowAnchor, false);
            _widowAnchor.IsVisible = false;
        }

        internal bool WidowTipShownForProbe { get { return _widowAnchor != null && _widowAnchor.IsVisible; } }
        internal bool HoverWidowMarkForProbe(Point point) { return HoverWidowMark(point); }

        private bool ToggleWidowMarkAt(PointerPressedEventArgs e)
        {
            int pageIndex;
            Rect markBox;
            var found = WidowMarkAt(e.GetPosition(_pages), out pageIndex, out markBox);
            if (found == null) return false;
            var mark = found.Value;
            HideWidowTip();
            var paragraph = _item.Document.Paragraphs[mark.ParagraphIndex];
            // Un point d'annulation (29/09) : Ctrl+Z rend le signet, sans
            // bouger la vue — avant, il défaisait la dernière frappe et
            // ramenait le caret, souvent des pages plus loin.
            if (!ReadOnly)
            {
                PushUndo(false);
                _undo[_undo.Count - 1].ScrollY = Offset.Y;
            }
            paragraph.AllowWidows = !paragraph.AllowWidows;
            var firstChanged = _engine.Repaginate();
            // La vue reste où elle est (12/09) : UpdateCaretVisual ramenait
            // le caret — souvent encore en tête du document — dans la
            // fenêtre, donc tout en haut, à chaque clic sur un signet.
            var offset = Offset.Y;
            RefreshPages(Math.Min(firstChanged, pageIndex));
            _keepScroll = true;
            try { UpdateCaretVisual(); }
            finally { _keepScroll = false; }
            Offset = new Vector(Offset.X, offset);
            RaisePageInfo();
            var handler = Edited;
            if (handler != null) handler(); // persisté : le projet est sale
            return true;
        }

        /// <summary>Clic droit sur un mot : réglage fin de la césure — retire
        /// le mot des coupes du compositeur (exception de projet), ou l'y
        /// autorise de nouveau.</summary>
        private void OnMouseRightDown(object sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed) return;
            if (_item == null) return;
            var source = e.Source as Visual;
            while (source != null)
            {
                if (source is ScrollBar) return;
                source = source is Visual ? ((Visual)source).GetVisualParent()
                    : null;
            }
            // Clic droit sur une image (0.50.0) : son menu — alignements,
            // habillage, placement, annoter, enregistrer, supprimer.
            if (ImageContextMenu(e)) { e.Handled = true; return; }
            if (_project == null) return;
            var menu = new ContextMenu
            {
                Placement = PlacementMode.Pointer
            };
            // — Couper, copier, copier sans mise en forme, coller (hotfix
            // 1.0.3-a) : toujours là, grisés quand ils n'ont pas d'objet ; en
            // lecture seule, seule la copie reste.
            var hasSelection = HasSelection() && !NoteEditing;
            var cut = new MenuItem { Header = "Couper", InputGesture = new KeyGesture(Key.X, KeyModifiers.Control), IsEnabled = hasSelection && !ReadOnly };
            cut.Click += delegate { Cut(true); };
            var copy = new MenuItem { Header = "Copier", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control), IsEnabled = hasSelection };
            copy.Click += delegate { Copy(true); };
            var copyPlain = new MenuItem { Header = "Copier sans mise en forme", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control | KeyModifiers.Alt), IsEnabled = hasSelection };
            copyPlain.Click += delegate { Copy(false); };
            var paste = new MenuItem { Header = "Coller", InputGesture = new KeyGesture(Key.V, KeyModifiers.Control), IsEnabled = !ReadOnly };
            paste.Click += delegate { Paste(); };
            menu.Items.Add(cut);
            menu.Items.Add(copy);
            menu.Items.Add(copyPlain);
            menu.Items.Add(paste);
            if (ReadOnly)
            {
                if (ReadOnlyMenu != null) ReadOnlyMenu(menu);
                e.Handled = true;
                Ui.ShowMenu(menu, this);
                return;
            }
            int paragraph, offset;
            if (!HitTestPosition(e, out paragraph, out offset)) { Ui.ShowMenu(menu, this); return; }
            // — Le [[lien]] sous le clic (07/10) : l'ouvrir, le modifier
            //   (cible et texte, par le dialogue de la coquille), le retirer.
            var linkHere = Links.At(PivotEdit.FlatText(_item.Document.Paragraphs[paragraph]), offset);
            if (linkHere != null)
            {
                menu.Items.Add(new Separator());
                var targetRef = linkHere.Target;
                var open = new MenuItem { Header = "Ouvrir « " + targetRef + " »" };
                open.Click += delegate { var h = LinkClicked; if (h != null) h(targetRef); };
                menu.Items.Add(open);
                var pRef = paragraph;
                var oRef = offset;
                var editLink = new MenuItem { Header = "Modifier le lien…" };
                editLink.Click += delegate { PlaceCaret(pRef, oRef, false); var h = LinkEditRequested; if (h != null) h(); };
                menu.Items.Add(editLink);
                var linkRef = linkHere;
                var remove = new MenuItem { Header = "Retirer le lien" };
                remove.Click += delegate { ReplaceRange(pRef, linkRef.Start, linkRef.End - linkRef.Start, linkRef.Text); RaiseLinksChanged(); };
                menu.Items.Add(remove);
            }
            var word = WordAt(paragraph, offset);
            // PLUSIEURS MOTS SÉLECTIONNÉS (30/11, Rémi) : un clic droit dans la sélection ne propose plus
            // ce qui ne vaut que pour UN mot — synonymes, conjugueur, Wiktionnaire, césure. Un mot
            // composé (« arc-en-ciel », « aujourd'hui ») reste un mot : le Wiktionnaire le cherche entier.
            string compound;
            var severalWords = SelectionSpansWords(paragraph, offset, out compound);
            var findings = FindingsAt(paragraph, offset);
            if ((word == null || word.Length < 2) && findings.Count == 0) { Ui.ShowMenu(menu, this); return; }
            menu.Items.Add(new Separator());
            var editItems = menu.Items.Count;

            // — Les signalements de correction sous le pointeur, en tête.
            var spellingItems = 0; // ce qui est déjà posé en tête du menu
            foreach (var finding in findings)
            {
                var findingRef = finding;
                var section = new List<Control>();
                // La phrase qui explique revient à la ligne (29/11, Rémi : « une qui faisait la largeur de
                // mon écran ») : le menu garde une largeur de menu.
                var header = Ui.MenuNote(finding.Message, ComposedRenderer.FindingPen(finding).Brush);
                // Une répétition (29/09) : survoler le signalement éclaire
                // l'occurrence précédente dans le texte (projecteur) — le
                // clic ne fait rien. Actif, sinon la souris ne l'atteint pas.
                if (finding.RelatedParagraph >= 0 && finding.RelatedLength > 0)
                {
                    header.IsEnabled = true;
                    header.StaysOpenOnClick = true;
                    var pen = ComposedRenderer.FindingPen(finding);
                    var solid = pen.Brush as ISolidColorBrush;
                    var glow = solid != null ? new SolidColorBrush(solid.Color) { Opacity = 0.35 } : (IBrush)Chrome.AccentTint;
                    header.PointerEntered += delegate
                    { SetSpotlight(findingRef.RelatedParagraph, findingRef.RelatedStart, findingRef.RelatedLength, glow); };
                    header.PointerExited += delegate { ClearSpotlight(); };
                    header.Click += delegate(object sender, Avalonia.Interactivity.RoutedEventArgs args) { args.Handled = true; };
                    menu.Closed += delegate { ClearSpotlight(); };
                }
                section.Add(header);
                // Suggestions À LA DEMANDE (batch 27) : le calcul n'a pas eu
                // lieu pendant la passe, il a lieu ici, au moment de montrer.
                var provider = SuggestionProvider;
                var suggestions = provider != null
                    ? provider(finding) : finding.Suggestions;
                foreach (var suggestion in suggestions)
                {
                    var suggestionRef = suggestion;
                    var apply = new MenuItem
                    {
                        Header = suggestion,
                        FontWeight = FontWeight.SemiBold
                    };
                    // Une correction qui ne se voit pas (une espace, une suppression — 30/11) : une coche
                    // et ce qu'elle fait, plutôt qu'une ligne vide.
                    var unseen = Ui.UnseenSuggestion(suggestion);
                    if (unseen != null)
                    {
                        apply.Header = "Corriger : " + unseen;
                        apply.Icon = Icons.Check(12, Chrome.Ink);
                        apply.Tag = "menu-fix";
                    }
                    apply.Click += delegate { ApplySuggestion(findingRef, suggestionRef); };
                    section.Add(apply);
                }
                var here = new MenuItem
                {
                    Header = "Ignorer ici"
                };
                here.Click += delegate
                {
                    var handler = FindingIgnoreHere;
                    if (handler != null) handler(findingRef);
                };
                section.Add(here);
                // « Ignorer cette règle » (batch 29) : réservé au
                // grammatical — un RuleId d'orthographe (« spelling ») ou de
                // répétition couvrirait TOUT le vérificateur.
                var ruleLabel = RuleLabel(findingRef);
                if (ruleLabel != null)
                {
                    var rule = new MenuItem
                    {
                        Header = ruleLabel
                    };
                    rule.Click += delegate
                    {
                        var handler = FindingIgnoreRule;
                        if (handler != null) handler(findingRef);
                    };
                    section.Add(rule);
                }
                // Un indice de style morphologique (adverbe, verbe terne) ne
                // propose pas d'ignorer LE MOT dans le projet : cela
                // éteindrait aussi son orthographe et ses répétitions.
                if (findingRef.Word.Length > 0 && findingRef.CheckerId != "style")
                {
                    var inProject = new MenuItem
                    {
                        Header = "Ignorer « " + findingRef.Word + " » dans ce projet"
                    };
                    inProject.Click += delegate
                    {
                        var handler = FindingIgnoreProject;
                        if (handler != null) handler(findingRef);
                    };
                    section.Add(inProject);
                }
                // « Ajouter au dictionnaire » ENSEIGNE un mot (dictionnaires
                // personnels du lot D) — rien à voir avec « ignorer », qui
                // TAIT un signalement. Deux portées, comme les ignorés.
                if (findingRef.CheckerId == "spelling" && findingRef.Word.Length > 0)
                {
                    var learn = new MenuItem
                    {
                        Header = "Ajouter « " + findingRef.Word + " » au dictionnaire"
                    };
                    var inProject = new MenuItem
                    {
                        Header = "De ce projet"
                    };
                    inProject.Click += delegate
                    {
                        var handler = FindingLearn;
                        if (handler != null) handler(findingRef, true);
                    };
                    learn.Items.Add(inProject);
                    var everywhere = new MenuItem
                    {
                        Header = "De tous les projets"
                    };
                    everywhere.Click += delegate
                    {
                        var handler = FindingLearn;
                        if (handler != null) handler(findingRef, false);
                    };
                    learn.Items.Add(everywhere);
                    section.Add(learn);
                }
                section.Add(new Separator());
                // L'ORTHOGRAPHE D'ABORD (29/11/2026, Rémi, en pleine correction) : sur un mot mal écrit, on
                // vient chercher la bonne graphie — ses propositions passent AVANT Couper / Copier / Coller.
                // Les autres signalements (grammaire, typographie, style, répétition) restent après l'édition.
                if (findingRef.CheckerId == "spelling")
                {
                    foreach (var entry in section) menu.Items.Insert(spellingItems++, entry);
                    editItems += section.Count;
                }
                else foreach (var entry in section) menu.Items.Add(entry);
            }

            // — Les synonymes du mot (batch 44) : un sous-menu qui ne demande
            // rien tant qu'on ne l'OUVRE pas (revue du 13/09 : un clic droit
            // ne doit pas démarrer Python), puis se remplit quand le pont
            // répond — jamais d'attente sur le fil UI.
            int wordStart, wordLength;
            string wordText;
            if (!severalWords && word != null && word.Length >= 2 && SynonymLookup != null
                && WordRangeAt(paragraph, offset, out wordStart, out wordLength, out wordText))
            {
                var target = new SynonymTarget
                {
                    Menu = new MenuItem
                    {
                        Header = "Synonymes de « " + word + " »"
                    },
                    Word = word,
                    Paragraph = paragraph,
                    Start = wordStart,
                    Length = wordLength
                };
                // Un item de garde : sans enfant, le sous-menu n'aurait pas
                // de flèche et ne s'ouvrirait jamais.
                target.Menu.Items.Add(new MenuItem { Header = "Recherche…", IsEnabled = false });
                target.Menu.SubmenuOpened += delegate(object opened, Avalonia.Interactivity.RoutedEventArgs args)
                {
                    // L'évènement REMONTE (01/12/2026, Rémi : « les types clignotent et n'ouvrent rien ») :
                    // ouvrir le sous-menu d'une nature repassait ici, qui vidait et rebâtissait la liste —
                    // la nature survolée mourait avant de s'ouvrir. Seule l'ouverture de CE menu remplit.
                    if (!ReferenceEquals(args.Source, target.Menu)) return;
                    _openSynonyms = target;
                    FillSynonymMenu(target);
                };
                menu.Items.Add(target.Menu);
                menu.Closed += delegate
                {
                    if (_openSynonyms == target) _openSynonyms = null;
                };
            }

            // — La définition d'un mot du dictionnaire personnel (18/09) :
            // ouvre le panneau Lexique du rail. Le projet d'abord, puis le
            // dictionnaire de tous les projets ; les formes fléchies comptent.
            if (word != null && word.Length >= 2)
            {
                var projectScope = true;
                var entry = _project == null ? null : LexiconEntry.FindByForm(_project.Lexicon, word);
                if (entry == null)
                {
                    entry = LexiconEntry.FindByForm(Settings.AppSettings.Lexicon, word);
                    projectScope = false;
                }
                if (entry != null)
                {
                    var entryRef = entry;
                    var scopeRef = projectScope;
                    var define = new MenuItem
                    {
                        Header = "Afficher la définition de « " + entry.Word + " »"
                    };
                    define.Click += delegate
                    {
                        var handler = DefinitionRequested;
                        if (handler != null) handler(entryRef, scopeRef);
                    };
                    menu.Items.Add(define);
                }
            }

            // — Le conjugueur et le Wiktionnaire (20/11) : le premier dresse le tableau du verbe,
            //   le second ouvre la page du mot dans le navigateur — rien ne part sans ce clic.
            if (!severalWords && word != null && word.Length >= 2 && char.IsLetter(word[0]))
            {
                var wordRef = word;
                // « Conjuguer » sur un VERBE seulement (30/11) — sans dictionnaire chargé, on ne sait pas : il reste.
                var verbLookup = VerbLookup;
                if (verbLookup == null || verbLookup(word))
                {
                    var conjugate = new MenuItem { Header = "Conjuguer « " + word + " »…", Tag = "menu-conjugate" };
                    conjugate.Click += delegate { var handler = ConjugateRequested; if (handler != null) handler(wordRef); };
                    menu.Items.Add(conjugate);
                }
                var looked = compound ?? word;
                var url = Correction.Wiktionary.UrlFor(looked);
                if (url != null)
                {
                    var wiktionary = new MenuItem { Header = "Chercher « " + looked + " » sur le Wiktionnaire", Tag = "menu-wiktionary" };
                    ToolTip.SetTip(wiktionary, "Ouvre la page du mot dans votre navigateur : le mot part alors sur Internet");
                    wiktionary.Click += delegate
                    {
                        try { AppPlatform.OpenWithShell(url); }
                        catch { }
                    };
                    menu.Items.Add(wiktionary);
                }
            }

            // — La lecture à voix haute (21/11) : la sélection, ou la suite de l'écrit depuis le curseur.
            //   Éteinte d'office (30/11) : Préférences › Accessibilité la rallume ; le menu Édition la garde.
            if (Settings.AppSettings.ReadAloudInMenu)
            {
                var reading = ReadAloud.IsReading;
                var read = new MenuItem { Header = reading ? "Arrêter la lecture" : HasSelection() ? "Lire la sélection à voix haute" : "Lire à voix haute à partir d'ici", Tag = "menu-read-aloud" };
                read.Click += delegate { var handler = ReadAloudRequested; if (handler != null) handler(); };
                menu.Items.Add(read);
            }

            // — La césure du mot (batch 25).
            if (!severalWords && word != null && word.Length >= 2)
            {
                // Un filet (2.0.0, Rémi) : chercher un mot et régler sa césure ne sont pas le même geste.
                if (menu.Items.Count > 0 && !(menu.Items[menu.Items.Count - 1] is Separator)) menu.Items.Add(new Separator());
                var excepted = false;
                string chosen = null; // les coupes choisies à la main : « ma-ra-bout »
                foreach (var entry in _project.HyphenExceptions)
                {
                    if (string.Equals(entry, word, StringComparison.OrdinalIgnoreCase)) excepted = true;
                    else if (string.Equals(Print.FrenchHyphenator.ExceptionWord(entry), word, StringComparison.OrdinalIgnoreCase)) chosen = entry;
                }
                var wordRef = word;
                if (chosen == null)
                {
                    var toggle = new MenuItem
                    {
                        Header = excepted
                            ? "Autoriser la césure de « " + word + " »"
                            : "Ne plus couper « " + word + " »"
                    };
                    toggle.Click += delegate { ToggleHyphenException(wordRef); };
                    menu.Items.Add(toggle);
                }
                // Les coupes à la main (20/11) : le dictionnaire d'exceptions du projet.
                var chosenRef = chosen;
                var choose = new MenuItem { Header = chosen != null ? "Coupes de « " + chosen + " »…" : "Choisir où couper « " + word + " »…" };
                choose.Click += delegate { ChooseHyphenPoints(wordRef, chosenRef); };
                menu.Items.Add(choose);
                if (chosen != null)
                {
                    var automatic = new MenuItem { Header = "Revenir à la césure automatique de « " + word + " »" };
                    automatic.Click += delegate { SetHyphenPoints(wordRef, null); };
                    menu.Items.Add(automatic);
                }
            }
            // Pas de séparateur orphelin en queue (rien n'a suivi les signalements, ou l'édition).
            while (menu.Items.Count > 0 && menu.Items[menu.Items.Count - 1] is Separator) menu.Items.RemoveAt(menu.Items.Count - 1);
            Ui.ShowMenu(menu, this);
            e.Handled = true;
        }

        /// <summary>Le verbe se reconnaît au dictionnaire (30/11), posé par
        /// EditorView : vrai si ce mot peut être un verbe. Null : on ne sait pas.</summary>
        public Func<string, bool> VerbLookup;

        /// <summary>Le clic droit tombe-t-il dans une sélection de PLUSIEURS
        /// mots (30/11) ? Un seul mot composé — des lettres liées par des
        /// traits d'union ou des apostrophes, sans espace — n'en est pas
        /// plusieurs : il est rendu dans <paramref name="compound"/>.</summary>
        private bool SelectionSpansWords(int paragraph, int offset, out string compound)
        {
            compound = null;
            if (NoteEditing || !HasSelection()) return false;
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            if (paragraph < pa || paragraph > pb || (paragraph == pa && offset < oa) || (paragraph == pb && offset > ob)) return false;
            if (pa != pb)
            {
                // Sur plusieurs paragraphes : plusieurs mots dès que deux d'entre eux portent du texte.
                var filled = 0;
                for (var p = pa; p <= pb && filled < 2; p++)
                {
                    var text = PivotEdit.FlatText(_item.Document.Paragraphs[p]);
                    var from = p == pa ? Math.Min(oa, text.Length) : 0;
                    var to = p == pb ? Math.Min(ob, text.Length) : text.Length;
                    for (var i = from; i < to; i++) if (char.IsLetterOrDigit(text[i])) { filled++; break; }
                }
                return filled >= 2;
            }
            var selected = (SelectedPlainText() ?? "").Trim();
            var words = 0;
            var inWord = false;
            var linked = false;
            for (var i = 0; i < selected.Length; i++)
            {
                var c = selected[i];
                if (char.IsLetterOrDigit(c)) { if (!inWord) { words++; inWord = true; } continue; }
                // Un trait d'union ou une apostrophe ENTRE deux lettres lie le mot composé.
                var joins = (c == '-' || c == '‐' || c == '‑' || c == (char)39 || c == '’') && inWord && i + 1 < selected.Length && char.IsLetterOrDigit(selected[i + 1]);
                if (joins) { linked = true; continue; }
                inWord = false;
            }
            if (words == 1 && linked) compound = selected.Trim('.', ',', ';', ':', '!', '?', '«', '»', '"', '(', ')', '…', ' ', ' ', ' ');
            return words >= 2;
        }

        /// <summary>Le libellé de « ne plus signaler cette règle » — la
        /// grammaire (règle de Grammalecte) et les indices de style (b45),
        /// en mots simples ; null quand la règle ne se tait pas ainsi.</summary>
        private static string RuleLabel(Correction.Finding finding)
        {
            if (finding.RuleId.Length == 0) return null;
            switch (finding.RuleId)
            {
                case Correction.Grammalecte.StyleChecker.AdverbRule:
                    return "Ne plus signaler les adverbes en -ment (ce projet)";
                case Correction.Grammalecte.StyleChecker.DullVerbRule:
                    return "Ne plus signaler les verbes ternes (ce projet)";
                case Correction.DialogueChecker.Rule:
                    return "Ne plus signaler les verbes de dialogue (ce projet)";
            }
            return finding.CheckerId == "grammar" ? "Ignorer cette règle" : null;
        }

        /// <summary>Le mot (lettres/chiffres) sous l'offset, ou null.</summary>
        private string WordAt(int paragraphIndex, int offset)
        {
            int start, length;
            string word;
            return WordRangeAt(paragraphIndex, offset, out start, out length, out word) ? word : null;
        }

        /// <summary>La plage du mot sous l'offset et le mot lui-même (batch
        /// 44 : le remplacement par un synonyme a besoin de la position).</summary>
        private bool WordRangeAt(int paragraphIndex, int offset,
            out int start, out int length, out string word)
        {
            start = 0;
            length = 0;
            word = null;
            var text = PivotEdit.FlatText(_item.Document.Paragraphs[paragraphIndex]);
            int end;
            if (!PivotEdit.WordBounds(text, offset, out start, out end)) { start = 0; return false; }
            length = end - start;
            word = text.Substring(start, length);
            return true;
        }

        /// <summary>« Choisir où couper… » (20/11) : le mot avec ses coupes
        /// actuelles, à retoucher — un trait d'union par coupe permise.</summary>
        private async void ChooseHyphenPoints(string word, string chosen)
        {
            var owner = TopLevel.GetTopLevel(this) as Window;
            if (owner == null) return;
            var initial = chosen ?? Print.FrenchHyphenator.Mark(word, Print.FrenchHyphenator.BreakPoints(word, 2, 1, 1));
            var answer = await InputDialog.Ask(owner, "Coupes du mot", "Un trait d'union à chaque endroit où « " + word + " » peut se couper (aucun : il ne se coupera jamais) :", initial);
            if (answer == null) return;
            answer = answer.Trim().Replace("‐", "-").Replace("­", "-").Replace(" ", "");
            if (!string.Equals(Print.FrenchHyphenator.ExceptionWord(answer), word, StringComparison.OrdinalIgnoreCase))
            {
                await MessageDialog.Show(owner, "Seuls des traits d'union peuvent être ajoutés ou retirés : les lettres de « " + word + " » ne changent pas.", "Coupes du mot", MessageButtons.OK, MessageIcon.Information);
                return;
            }
            SetHyphenPoints(word, answer);
        }

        /// <summary>Pose l'exception d'un mot : ses coupes choisies
        /// (« ma-ra-bout »), le mot nu (jamais coupé), ou null (césure
        /// automatique). Sonde comprise.</summary>
        internal void SetHyphenPoints(string word, string entry)
        {
            for (var i = _project.HyphenExceptions.Count - 1; i >= 0; i--)
                if (string.Equals(Print.FrenchHyphenator.ExceptionWord(_project.HyphenExceptions[i]), word, StringComparison.OrdinalIgnoreCase))
                    _project.HyphenExceptions.RemoveAt(i);
            if (!string.IsNullOrEmpty(entry)) _project.HyphenExceptions.Add(entry);
            RefreshComposition();
            var handler = Edited;
            if (handler != null) handler(); // persisté : le projet est sale
        }

        private void ToggleHyphenException(string word)
        {
            var removed = false;
            for (var i = _project.HyphenExceptions.Count - 1; i >= 0; i--)
                if (string.Equals(_project.HyphenExceptions[i], word,
                    StringComparison.OrdinalIgnoreCase))
                {
                    _project.HyphenExceptions.RemoveAt(i);
                    removed = true;
                }
            if (!removed) _project.HyphenExceptions.Add(word);
            RefreshComposition();
            var handler = Edited;
            if (handler != null) handler(); // persisté : le projet est sale
        }

        private void OnMouseMoveDrag(object sender, PointerEventArgs e)
        {
            if (ImageMouseMove(e)) { e.Handled = true; return; }
            if (_textDragPending || _textDragging)
            {
                if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) TextDragTo(e.GetPosition(_pages), e.Source as PageElement);
                e.Handled = true;
                return;
            }
            if (!_mouseSelecting) UpdateHoverCursor(e);
            if (!_mouseSelecting || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (NoteEditing) { NoteDragTo(e.GetPosition(_pages)); return; } // le glisser est à la note (27/09)
            int paragraph, offset;
            if (!HitTestPosition(e, out paragraph, out offset)) return;
            if ((Settings.AppSettings.AutoSelectWord || _dragWholeWords) && _dragOriginParagraph >= 0
                && _dragOriginParagraph < _item.Document.Paragraphs.Count)
            {
                // L'auto-sélecteur de mot (0.50.0) : la règle pure vit dans
                // PivotEdit.SnapWordSelection ; ici on lui donne les textes
                // plats des deux paragraphes et on pose ce qu'elle rend.
                var paragraphs = _item.Document.Paragraphs;
                var anchorText = PivotEdit.FlatText(paragraphs[_dragOriginParagraph]);
                var caretText = paragraph == _dragOriginParagraph ? anchorText : PivotEdit.FlatText(paragraphs[paragraph]);
                int anchor, caret;
                PivotEdit.SnapWordSelection(anchorText, _dragOriginParagraph, _dragOriginOffset,
                    caretText, paragraph, offset, _dragWholeWords, out anchor, out caret);
                _anchorParagraph = _dragOriginParagraph;
                _anchorOffset = anchor;
                offset = caret;
            }
            _caretParagraph = paragraph;
            _caretOffset = offset;
            UpdateCaretVisual();
        }

        /// <summary>Le curseur de la page survolée (c'est elle qui porte le
        /// curseur d'écriture) : une poignée ou une image (0.50.0), la main
        /// sur un lien montré, le I ailleurs.</summary>
        private void UpdateHoverCursor(PointerEventArgs e)
        {
            var page = e.Source as PageElement;
            if (page == null || _item == null) return;
            if (HoverWidowMark(e.GetPosition(_pages))) { page.Cursor = new Cursor(StandardCursorType.Hand); return; }
            var imageCursor = ImageCursorAt(e.GetPosition(_pages));
            if (imageCursor != null) { page.Cursor = imageCursor; return; }
            int paragraph, offset;
            var hit = HitTestPosition(e, out paragraph, out offset);
            // La flèche sur la sélection : elle se tire (1.0.3).
            if (hit && TextDragAllowed() && InsideSelection(paragraph, offset)) { page.Cursor = new Cursor(StandardCursorType.Arrow); return; }
            var over = Settings.AppSettings.ShowLinks && hit && WikiLinkAt(paragraph, offset) != null;
            page.Cursor = over ? new Cursor(StandardCursorType.Hand) : new Cursor(StandardCursorType.Ibeam);
        }

        private bool HitTestPosition(PointerEventArgs e, out int paragraph, out int offset)
        {
            paragraph = 0;
            offset = 0;
            if (_engine == null || _engine.Current.Pages.Count == 0) return false;
            return HitTestAt(e.GetPosition(_pages), out paragraph, out offset);
        }

        /// <summary>Le paragraphe et l'offset plat sous un point de la colonne
        /// (coordonnées de _pages) — la souris, ou un dépôt de fichier.</summary>
        private bool HitTestAt(Point point, out int paragraph, out int offset)
        {
            paragraph = 0;
            offset = 0;
            if (_engine == null || _engine.Current.Pages.Count == 0) return false;
            var composition = _engine.Current;
            var pageIndex = PageIndexAt(point.Y);
            var yInPage = point.Y - PageTop(pageIndex);

            var page = composition.Pages[pageIndex];
            if (page.Lines.Count == 0)
            {
                // empty page: land at the nearest paragraph start
                paragraph = _caretParagraph;
                offset = _caretOffset;
                return true;
            }
            // La ligne sous le point : la première à sa hauteur — et, quand
            // plusieurs lignes partagent une ordonnée (de part et d'autre
            // d'une image, 0.50.0), celle dont la colonne contient l'abscisse.
            // Texte en COLONNES (lot D, 05/12) : seules comptent les lignes de
            // la colonne sous le point (chaque colonne repart du haut de la page).
            var lines = ColumnLinesAt(composition, pageIndex, point.X);
            var chosen = lines[lines.Count - 1];
            var found = false;
            for (var i = 0; i < lines.Count; i++)
            {
                var placed = lines[i];
                var line = placed.Line;
                if (yInPage < placed.Y) { chosen = placed; found = true; break; }
                chosen = placed;
                if (yInPage <= placed.Y + line.Height)
                {
                    found = true;
                    for (var j = i; j < lines.Count && Math.Abs(lines[j].Y - placed.Y) < 0.5; j++)
                        if (ContainsX(lines[j].Line, point.X, composition.LeftPxFor(pageIndex)))
                        { chosen = lines[j]; break; }
                    break;
                }
            }
            if (!found) chosen = lines[lines.Count - 1];
            paragraph = chosen.ParagraphIndex;
            offset = OffsetFromX(chosen.Line, point.X, composition.LeftPxFor(pageIndex));
            return true;
        }

        /// <summary>Les lignes de la page où chercher un point (lot D, 05/12) :
        /// toutes à une colonne ; dans un texte en colonnes, celles de la
        /// colonne sous l'abscisse — ou de la plus proche qui en porte.</summary>
        private static List<PlacedLine> ColumnLinesAt(Composition composition, int pageIndex, double x)
        {
            var page = composition.Pages[pageIndex];
            var setup = composition.Setup;
            if (setup.ColumnCount <= 1) return page.Lines;
            var wanted = setup.ColumnAt(x - composition.LeftPxFor(pageIndex));
            var best = -1;
            foreach (var placed in page.Lines)
                if (best < 0 || Math.Abs(placed.Column - wanted) < Math.Abs(best - wanted)) best = placed.Column;
            var lines = new List<PlacedLine>();
            foreach (var placed in page.Lines)
                if (placed.Column == best) lines.Add(placed);
            return lines.Count > 0 ? lines : page.Lines;
        }

        /// <summary>L'abscisse tombe-t-elle dans l'empreinte horizontale de
        /// la ligne (ses pièces), avec un peu de marge ?</summary>
        private static bool ContainsX(ComposedLine line, double x, double left)
        {
            var min = double.MaxValue;
            var max = double.MinValue;
            foreach (var piece in line.Pieces)
            {
                if (piece.SourceStart < 0 && !piece.IsSpace) continue;
                min = Math.Min(min, left + piece.Origin.X);
                max = Math.Max(max, left + piece.Origin.X + piece.VisualWidth());
            }
            return min <= max && x >= min - 8 && x <= max + 8;
        }

        public event Action LinkEditRequested; // « Modifier le lien… » du menu (07/10) : la coquille ouvre le dialogue
        public event Action LinksChanged;      // un lien posé, réécrit ou retiré (07/10) : le rail Général se rafraîchit

        private void RaiseLinksChanged()
        {
            var handler = LinksChanged;
            if (handler != null) handler();
        }

        /// <summary>Le [[lien]] sous le caret (marques comprises, le pas juste
        /// après « ]] » aussi), sinon null (07/10). Une sélection qui déborde
        /// du lien n'en désigne pas un : elle est l'expression d'un lien neuf.</summary>
        public Link LinkAtCaret(out int paragraphIndex)
        {
            paragraphIndex = _caretParagraph;
            if (_item == null || NoteEditing || _caretParagraph >= _item.Document.Paragraphs.Count) return null;
            var link = Links.At(PivotEdit.FlatText(_item.Document.Paragraphs[_caretParagraph]), _caretOffset);
            if (link != null && HasSelection())
            {
                int pa, oa, pb, ob;
                OrderedSelection(out pa, out oa, out pb, out ob);
                if (pa != pb || oa < link.Start || ob > link.End) link = null;
            }
            return link;
        }

        /// <summary>Pose un [[lien]] (07/10) : sous le caret, le lien existant
        /// est RÉÉCRIT (cible et texte) ; sinon la notation remplace la
        /// sélection, ou s'insère au caret.</summary>
        public void ApplyWikiLink(string target, string text)
        {
            if (_item == null || ReadOnly) return;
            int paragraph;
            var link = LinkAtCaret(out paragraph);
            var markup = Links.Markup(target, text);
            if (link != null) ReplaceRange(paragraph, link.Start, link.End - link.Start, markup);
            else TypeText(markup);
            RaiseLinksChanged();
        }

        /// <summary>Pose un [[lien]] sur une plage donnée (07/10) : la
        /// sélection relevée AVANT l'ouverture du dialogue, même si elle
        /// s'est perdue entre-temps.</summary>
        public void ApplyWikiLinkAt(int paragraphIndex, int start, int end, string target, string text)
        {
            if (_item == null || ReadOnly || paragraphIndex >= _item.Document.Paragraphs.Count) return;
            SelectRange(paragraphIndex, start, end);
            TypeText(Links.Markup(target, text));
            RaiseLinksChanged();
        }

        /// <summary>Retire le [[lien]] sous le caret : les mots restent (07/10).</summary>
        public bool RemoveLinkAtCaret()
        {
            if (_item == null || ReadOnly) return false;
            int paragraph;
            var link = LinkAtCaret(out paragraph);
            if (link == null) return false;
            ReplaceRange(paragraph, link.Start, link.End - link.Start, link.Text);
            RaiseLinksChanged();
            return true;
        }

        /// <summary>La cible du [[lien]] sous l'offset (marques comprises,
        /// « [[Cible|texte]] » rend Cible), sinon null.</summary>
        private string WikiLinkAt(int paragraphIndex, int offset)
        {
            var text = PivotEdit.FlatText(_item.Document.Paragraphs[paragraphIndex]);
            var link = Links.At(text, offset);
            return link == null || offset >= link.End ? null : link.Target;
        }

        /// <summary>Le texte de la sélection quand elle tient dans un seul
        /// paragraphe (l'expression qui portera un [[lien]]), sinon null.</summary>
        public string SelectedPlainText()
        {
            if (_item == null || !HasSelection()) return null;
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            if (pa != pb) return null;
            var text = PivotEdit.FlatText(_item.Document.Paragraphs[pa]);
            var from = Math.Min(oa, text.Length);
            var to = Math.Min(ob, text.Length);
            return text.Substring(from, Math.Max(0, to - from)).Replace("￼", "");
        }

        /// <summary>Ce que la voix lira (21/11) : la sélection, sur autant de
        /// paragraphes qu'elle en couvre ; sans sélection, tout ce qui suit le
        /// curseur jusqu'à la fin de l'écrit.</summary>
        public string TextToRead()
        {
            if (_item == null || _item.Document == null || _item.Document.Paragraphs.Count == 0) return "";
            var paragraphs = _item.Document.Paragraphs;
            int pa, oa, pb, ob;
            if (HasSelection()) OrderedSelection(out pa, out oa, out pb, out ob);
            else
            {
                pa = Math.Max(0, Math.Min(_caretParagraph, paragraphs.Count - 1));
                oa = Math.Max(0, _caretOffset);
                pb = paragraphs.Count - 1;
                ob = int.MaxValue;
            }
            var sb = new System.Text.StringBuilder();
            for (var p = pa; p <= pb && p < paragraphs.Count; p++)
            {
                var text = PivotEdit.FlatText(paragraphs[p]);
                var from = p == pa ? Math.Min(oa, text.Length) : 0;
                var to = p == pb ? Math.Min(ob, text.Length) : text.Length;
                if (to > from) sb.Append(text, from, to - from);
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public bool HasSelectionToRead { get { return _item != null && HasSelection(); } }

        private void SelectWordAt(int paragraphIndex, int offset)
        {
            var text = PivotEdit.FlatText(_item.Document.Paragraphs[paragraphIndex]);
            if (text.Length == 0) return;
            int start, end;
            if (!PivotEdit.WordBounds(text, offset, out start, out end))
            {
                // Hors de tout mot (ponctuation, espace) : le caractère seul,
                // comme avant.
                var i = Math.Min(offset, text.Length - 1);
                if (!char.IsLetterOrDigit(text[i]) && i > 0) i--;
                start = i;
                end = i;
            }
            _anchorParagraph = paragraphIndex;
            _anchorOffset = start;
            _caretParagraph = paragraphIndex;
            _caretOffset = end;
        }

        // ============================================================ input

        private void OnTextInput(object sender, TextInputEventArgs e)
        {
            if (ReadOnly) { e.Handled = true; return; }
            if (FocusWithin(_bubbleLayer)) return; // une bulle d'annotation tape pour elle (b34)
            if (_item == null || string.IsNullOrEmpty(e.Text)) return;
            var text = e.Text;
            if (text == "\r" || text == "\n" || text == "\t" || text == "\b"
                || (text.Length == 1 && char.IsControl(text[0]))) return;
            e.Handled = true;
            DeselectImage(false); // la frappe revient au texte (0.50.0)
            TypeText(text);
        }

        /// <summary>Public for tests and toolbar routing. La note ouverte
        /// reçoit la frappe (27/09) — le ruban (point médian, tiroir) aussi.</summary>
        public void TypeText(string text)
        {
            if (_item == null) return;
            if (NoteEditing) { NoteTypeText(text); return; }
            var perf = Perf.Begin();
            PushUndo(true);
            Perf.End("frappe : point d'annulation", perf);
            perf = Perf.Begin();
            DeleteSelectionIfAny();
            // Le format d'insertion (0.50.0) s'imprime dans le texte tapé, puis
            // tombe : les caractères suivants héritent du run ainsi créé.
            PivotEdit.InsertText(_item.Document.Paragraphs[_caretParagraph], _caretOffset, text, PendingFormat());
            _pendingFormat = null;
            ShiftVetoes(_caretParagraph, _caretOffset, text.Length);
            _caretOffset += text.Length;
            _caretDesiredX = -1;
            Perf.End("frappe : insertion", perf);
            perf = Perf.Begin();
            var live = ApplyLiveTypography(text.Length);
            Perf.End("frappe : typographie", perf);
            if (!live)
            {
                perf = Perf.Begin();
                var first = _engine.RecomposeParagraph(_caretParagraph);
                Perf.End("frappe : composition", perf);
                perf = Perf.Begin();
                AfterEdit(first);
                Perf.End("frappe : après (pages, curseur, abonnés)", perf);
            }
            perf = Perf.Begin();
            ApplyAutoCapital(); // la majuscule de début de phrase (24/10)
            Perf.End("frappe : majuscule", perf);
        }

        /// <summary>La majuscule automatique en début de phrase (24/10,
        /// 1.0.6), posée par EditorView depuis les réglages.</summary>
        public bool AutoCapitalize = true;

        /// <summary>Après une frappe : le mot en tête de phrase prend sa
        /// capitale (AutoCapital). Un cran d'annulation À PART, comme la
        /// typographie à la frappe : Ctrl+Z rend la minuscule et la REFUSE à
        /// cet endroit (veto) — l'incise « ! » dit-il » reste en bas de casse
        /// même en continuant d'écrire. Vrai si le paragraphe a été réécrit.</summary>
        private bool ApplyAutoCapital(bool beforeBreak = false)
        {
            if (!AutoCapitalize || ReadOnly || NoteEditing || _item == null) return false;
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            var flat = PivotEdit.FlatText(paragraph);
            char upper;
            // Entrée termine le mot comme un espace : la règle voit un
            // séparateur au caret (le texte réel n'en reçoit pas).
            var index = beforeBreak
                ? Correction.AutoCapital.Find(flat.Insert(Math.Min(_caretOffset, flat.Length), " "), _caretOffset + 1, out upper)
                : Correction.AutoCapital.Find(flat, _caretOffset, out upper);
            if (index < 0) return false;
            var lower = flat[index].ToString();
            if (IsVetoed(_caretParagraph, index, lower)) return false;
            var replaced = flat.Substring(0, index) + upper + flat.Substring(index + 1);
            var ops = CharDiff.Diff(flat, replaced);
            if (ops == null || ops.Count == 0) return false;
            PushUndo(false);
            var snapshot = _undo[_undo.Count - 1];
            snapshot.AutoParagraph = _caretParagraph;
            snapshot.AutoBlocks = new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(index, lower) };
            var replacement = Correction.TypographyPass.Redistribute(paragraph, ops);
            paragraph.Runs.Clear();
            paragraph.Runs.AddRange(replacement.Runs);
            AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
            return true;
        }

        /// <summary>La typographie à la frappe (b45), ou null = éteinte —
        /// posée par EditorView depuis les réglages.</summary>
        public Correction.TypographyOptions LiveTypography;

        /// <summary>Après une frappe : la passe sur le paragraphe courant,
        /// réduite aux corrections proches du curseur (TypographyLive), puis
        /// les runs reconstruits format par format (Redistribute). Un cran
        /// d'annulation À PART : Ctrl+Z défait la correction et garde la
        /// frappe. Vrai si le paragraphe a été réécrit (et redessiné).</summary>
        private bool ApplyLiveTypography(int typedLength)
        {
            var options = LiveTypography;
            if (options == null || ReadOnly) return false;
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            var flat = PivotEdit.FlatText(paragraph);
            if (flat.Length == 0) return false;
            // Les « » ouverts dans les paragraphes d'avant : une réplique
            // commencée plus haut est encore ouverte ici (guillemets courbes
            // pour ce qui s'y imbrique).
            var openQuotes = 0;
            for (var p = 0; p < _caretParagraph; p++)
                openQuotes = Correction.Typography.QuoteDepth(_item.Document.Paragraphs[p], openQuotes);
            // La réplique d'avant (30/09) : le signe de reprise plutôt que celui d'ouverture.
            var dialogueBefore = _caretParagraph > 0
                && Correction.Typography.IsDialogueLine(PivotEdit.FlatText(_item.Document.Paragraphs[_caretParagraph - 1]));
            int delta;
            List<KeyValuePair<int, string>> accepted;
            List<CharOp> kept;
            var paragraphIndex = _caretParagraph;
            var window = Correction.TypographyLive.WindowFor(flat, _caretOffset);
            if (window != null)
            {
                // UN TRÈS GROS PARAGRAPHE (21/11) : la passe ne relit que les quelques milliers de
                // signes d'avant le curseur — relire 490 000 signes à chaque frappe coûtait une
                // demi-seconde. Les guillemets ouverts avant la fenêtre sont comptés, pas relus.
                var from = window[0];
                var slice = flat.Substring(from, window[1] - from);
                var depth = Correction.Typography.QuoteDepth(flat.Substring(0, from), openQuotes);
                var cleanedSlice = Correction.Typography.Clean(slice, options,
                    Correction.TypographyLive.ShiftSpans(Correction.TypographyPass.NoProofSpans(paragraph), from, slice.Length), depth, from == 0 && dialogueBefore);
                if (cleanedSlice.Text == slice) return false;
                var sliceOps = CharDiff.Diff(slice, cleanedSlice.Text);
                if (sliceOps == null) return false;
                // Rien n'est retenu dans la marge de tête de la fenêtre : la passe y voit un début de texte qui n'en est pas un.
                var reach = from == 0 ? int.MaxValue : Math.Max(0, _caretOffset - from - Correction.TypographyLive.WindowMargin);
                var keptSlice = Correction.TypographyLive.Restrict(sliceOps, _caretOffset - from, typedLength, reach,
                    delegate(int start, string deleted) { return IsVetoed(paragraphIndex, start + from, deleted); },
                    out delta, out accepted);
                if (accepted.Count == 0) return false;
                for (var i = 0; i < accepted.Count; i++) accepted[i] = new KeyValuePair<int, string>(accepted[i].Key + from, accepted[i].Value);
                kept = keptSlice;
            }
            else
            {
                var cleaned = Correction.Typography.Clean(flat, options,
                    Correction.TypographyPass.NoProofSpans(paragraph), openQuotes, dialogueBefore);
                if (cleaned.Text == flat) return false;
                var ops = CharDiff.Diff(flat, cleaned.Text);
                if (ops == null) return false;
                // La fenêtre (13/09) : tout le paragraphe DERRIÈRE le curseur —
                // 80 caractères laissaient le guillemet ouvrant d'une citation
                // longue en droit, et l'orphelin bloquait ensuite le paragraphe.
                kept = Correction.TypographyLive.Restrict(ops, _caretOffset, typedLength, int.MaxValue,
                    delegate(int start, string deleted) { return IsVetoed(paragraphIndex, start, deleted); },
                    out delta, out accepted);
                if (accepted.Count == 0) return false;
            }
            PushUndo(false);
            // Le cran d'annulation porte ce que la correction remplace : un
            // Ctrl+Z dessus mémorise le refus.
            var snapshot = _undo[_undo.Count - 1];
            snapshot.AutoParagraph = _caretParagraph;
            snapshot.AutoBlocks = accepted;
            if (window != null)
            {
                // Seule la fenêtre est reconstruite ; les runs voisins de même format se ressoudent.
                var runs = Correction.TypographyPass.RedistributeWindow(paragraph, kept, window[0], window[1]);
                paragraph.Runs.Clear();
                paragraph.Runs.AddRange(runs);
                PivotEdit.MergeAdjacent(paragraph);
            }
            else
            {
                var replacement = Correction.TypographyPass.Redistribute(paragraph, kept);
                paragraph.Runs.Clear();
                paragraph.Runs.AddRange(replacement.Runs);
            }
            _caretOffset = Math.Max(0, Math.Min(PivotEdit.FlatLength(paragraph), _caretOffset + delta));
            AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
            return true;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && (_textDragPending || _textDragging)) { CancelTextDrag(); e.Handled = true; return; } // le glisser s'annule (1.0.3)
            if (ReadOnly && !IsNavigationKey(e)) { e.Handled = true; return; }
            if (FocusWithin(_bubbleLayer)) return; // le clavier est à la bulle (b34)
            if (NoteEditing)
            {
                // La note ouverte a le clavier (27/09) : ses déplacements, ses
                // effacements, Entrée/Échap pour sortir ; les raccourcis de la
                // fenêtre (Ctrl+S…) remontent.
                if (NoteKeyDown(e)) e.Handled = true;
                return;
            }
            if (_item == null) return;
            if (ImageKeyDown(e)) { e.Handled = true; return; } // l'image sélectionnée (0.50.0)
            // Les gestes de l'éditeur (22/09) : gras, italique, alignements,
            // listes, décalages, point médian, saut de page… — la table des
            // raccourcis (Préférences › Raccourcis › Éditeur) décide.
            var action = Settings.AppSettings.EditorActionFor(e.Key.ToString(), Geo.ToCore(e.KeyModifiers));
            if (action != null && RunEditorAction(action)) { e.Handled = true; return; }
            // Les macros de styles (1.0.5) : après les actions, un style qui
            // porte la combinaison s'applique au paragraphe.
            if (TryStyleShortcut(e.Key.ToString(), Geo.ToCore(e.KeyModifiers))) { e.Handled = true; return; }
            // Annuler / Rétablir suivent les Préférences (02/12) : Ctrl+Z et Ctrl+Y étaient câblés ici, et
            // survivaient à un raccourci changé — ou avalaient la combinaison donnée à une autre action.
            if (Ui.IsAction(e, "undo")) { Undo(); e.Handled = true; return; }
            if (Ui.IsAction(e, "redo")) { Redo(); e.Handled = true; return; }
            var ctrl = Ui.HasCommand(e.KeyModifiers);
            var shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            var alt = (e.KeyModifiers & KeyModifiers.Alt) != 0;
            var handled = true;
            switch (e.Key)
            {
                case Key.Left: MoveCaret(-1, false, shift, ctrl); break;
                case Key.Right: MoveCaret(1, false, shift, ctrl); break;
                case Key.Up: MoveCaret(-1, true, shift, false); break;
                case Key.Down: MoveCaret(1, true, shift, false); break;
                case Key.Home: MoveHomeEnd(true, shift, ctrl); break;
                case Key.End: MoveHomeEnd(false, shift, ctrl); break;
                case Key.PageUp: MovePage(-1, shift); break;
                case Key.PageDown: MovePage(1, shift); break;
                case Key.Back: Backspace(); break;
                case Key.Delete: ForwardDelete(); break;
                case Key.Return:
                    if (shift) InsertLineBreak();
                    else InsertParagraphBreak();
                    break;
                case Key.Escape:
                    // Échap ne fait que lâcher la sélection (13/09 — l'éditeur
                    // classique où il retombait n'existe plus) ; la coquille
                    // garde Échap pour sortir du calme.
                    ClearSelection();
                    handled = false; // laisse remonter (mode calme)
                    break;
                case Key.A: if (ctrl) SelectAll(); else handled = false; break;
                // Ctrl+C/X gardent la mise en forme, Ctrl+Alt+C/X (28/09) ne
                // portent que le texte ; Ctrl+V colle ce que porte le presse-papiers.
                case Key.C: if (ctrl) CopySelection(false, !alt); else handled = false; break;
                case Key.X: if (ctrl) CopySelection(true, !alt); else handled = false; break;
                case Key.V: if (ctrl) Paste(); else handled = false; break;
                default: handled = false; break;
            }
            if (handled) e.Handled = true;
        }

        /// <summary>Le ¶ demandé au clavier : l'éditeur qui héberge la surface
        /// bascule son bouton (et le réglage) — la surface ne le possède pas.</summary>
        public event Action MarksRequested;
        public event Action LooseLinesRequested; // Ctrl+L (09/10) : le ruban Mise en page bascule le bouton

        /// <summary>Exécute une action de la table des raccourcis de l'éditeur
        /// (public : la coquille et les sondes). Rend false si l'action n'est
        /// pas de son ressort.</summary>
        /// <summary>Un style visible de l'écrit porte-t-il ce geste ? Alors
        /// il s'applique (jamais sans modificateur Ctrl/⌘ ou Alt : une
        /// lettre nue reste une lettre).</summary>
        private bool TryStyleShortcut(string key, Settings.KeyModifiers modifiers)
        {
            if (_item == null || _styles == null || ReadOnly) return false;
            if ((modifiers & (Settings.KeyModifiers.Control | Settings.KeyModifiers.Alt)) == 0) return false;
            var style = Settings.StyleShortcuts.Find(_styles.VisibleFor(_item), key, modifiers);
            if (style == null) return false;
            ApplyStyle(style.Id);
            return true;
        }

        /// <summary>Sonde (1.0.5) : la macro de style pour cette touche.</summary>
        internal bool RunStyleShortcutForProbe(string key, Settings.KeyModifiers modifiers) { return TryStyleShortcut(key, modifiers); }

        public bool RunEditorAction(string id)
        {
            switch (id)
            {
                case "bold": ToggleBold(); return true;
                case "italic": ToggleItalic(); return true;
                case "underline": ToggleUnderline(); return true;
                case "strike": ToggleStrike(); return true;
                case "small-caps": ToggleSmallCaps(); return true;
                case "align-left": ApplyAlign("left"); return true;
                case "align-center": ApplyAlign("center"); return true;
                case "align-right": ApplyAlign("right"); return true;
                case "align-justify": ApplyAlign("justify"); return true;
                case "list-bullets": ApplyList("bullet"); return true;
                case "list-numbers": ApplyList("number"); return true;
                // Tab / Maj+Tab dans une liste (15/10, 1.0.6) : un cran plus
                // profond, un cran moins — hors liste, la touche suit son
                // cours ordinaire (faux = pas consommée).
                case "list-indent": return ChangeListLevel(1);
                case "list-outdent": return ChangeListLevel(-1);
                case "check-box": TypeText("☐ "); return true;
                case "indent-add": ApplyIndent(true); return true;
                case "indent-remove": ApplyIndent(false); return true;
                case "middle-dot": TypeText("·"); return true;
                case "page-break": TogglePageBreak(); return true;
                case "formatting-marks":
                    {
                        var handler = MarksRequested;
                        if (handler != null) handler();
                        return true;
                    }
                case "loose-lines":
                    {
                        var handler = LooseLinesRequested;
                        if (handler != null) handler();
                        return true;
                    }
            }
            return false;
        }

        /// <summary>Public for tests and the shell: place the caret.</summary>
        public void PlaceCaret(int paragraph, int offset, bool keepAnchor)
        {
            if (!keepAnchor) ClearSelection();
            else if (_anchorParagraph < 0)
            { _anchorParagraph = _caretParagraph; _anchorOffset = _caretOffset; }
            _caretParagraph = paragraph;
            _caretOffset = offset;
            ClampCaret();
            UpdateCaretVisual();
        }

        /// <summary>La VUE D'UN ONGLET retrouvée (1.1.0, 28/10) : le caret à
        /// sa place d'avant, sans qu'il rappelle la vue à lui, puis le
        /// défilement tel qu'on l'avait laissé (-1 = le caret fait loi).</summary>
        public void RestoreView(int paragraph, int offset, double scrollY)
        {
            if (_item == null) return;
            ClearSelection();
            _caretParagraph = Math.Max(0, paragraph);
            _caretOffset = Math.Max(0, offset);
            ClampCaret();
            if (scrollY >= 0)
            {
                _keepScroll = true;
                try { UpdateCaretVisual(); }
                finally { _keepScroll = false; }
                Offset = new Vector(Offset.X, Math.Max(0, Math.Min(scrollY, Math.Max(0, Extent.Height - Viewport.Height))));
            }
            else UpdateCaretVisual();
        }

        // ====================================================== la place retrouvée (02/12)

        private const int ViewAtTop = -100000; // le décalage qui dit « tout en haut » (le caret, lui, peut être ailleurs)

        /// <summary>RETIENT SUR L'ÉCRIT OÙ ON LE LAISSE (02/12, Rémi : « que l'on se retrouve au même
        /// endroit en le rouvrant ») : le caret, et la ligne en haut de la fenêtre — un paragraphe et
        /// une position, pas des pixels : la place survit au zoom, au passage Pages / Brouillon et à
        /// une fermeture de Marabook (BinderItem.View, écrit dans le .plot). Appelé en quittant
        /// l'écrit (Attach, Detach) et avant un enregistrement.</summary>
        public void RememberView()
        {
            if (_item == null || ReadOnly || _engine == null || _engine.Current == null) return;
            if (Viewport.Height <= 0) return; // jamais affichée : la place d'avant reste la bonne
            if (Offset.Y < 1 && _caretParagraph == 0 && _caretOffset == 0) { _item.View = null; return; }
            int topParagraph = 0, topOffset = 0, delta = ViewAtTop;
            if (Offset.Y >= 1)
            {
                var topY = Offset.Y / _zoom - _column.Margin.Top; // en colonne, à 100 %
                var composition = _engine.Current;
                var found = false;
                for (var p = 0; p < composition.Pages.Count && !found; p++)
                {
                    if (p + 1 < composition.Pages.Count && PageTop(p + 1) <= topY) continue; // la page est au-dessus
                    var pageTop = PageTop(p);
                    foreach (var placed in composition.Pages[p].Lines)
                    {
                        var y = pageTop + placed.Y;
                        if (y + placed.Line.Height <= topY) continue;
                        topParagraph = placed.ParagraphIndex;
                        topOffset = placed.Line.Start;
                        delta = (int)Math.Round(Math.Max(-5000, Math.Min(5000, topY - y)));
                        found = true;
                        break;
                    }
                }
                if (!found) return; // rien sous la fenêtre (géométrie pas posée) : on garde l'ancienne place
            }
            _item.View = new[] { _caretParagraph, _caretOffset, topParagraph, topOffset, delta };
        }

        /// <summary>Repose la vue retenue, une fois les pages disposées — sauf si quelqu'un a déjà mené
        /// le caret ailleurs depuis l'ouverture (un résultat de recherche, un onglet, un lien).</summary>
        private void ApplyRememberedView(BinderItem item, int caretParagraph, int caretOffset)
        {
            if (_item != item || _engine == null || _engine.Current == null) return;
            if (_caretParagraph != caretParagraph || _caretOffset != caretOffset || HasSelection()) return;
            var view = item.View;
            if (view == null || view.Length != 5 || Viewport.Height <= 0) return;
            double target = 0;
            if (view[4] != ViewAtTop)
            {
                var paragraph = Math.Max(0, Math.Min(view[2], item.Document.Paragraphs.Count - 1));
                var offset = Math.Max(0, Math.Min(view[3], PivotEdit.FlatLength(item.Document.Paragraphs[paragraph])));
                int pageIndex;
                double lineY;
                var line = LineOf(paragraph, offset, out pageIndex, out lineY);
                if (line == null) return;
                target = (_column.Margin.Top + PageTop(pageIndex) + lineY + view[4]) * _zoom;
            }
            Offset = new Vector(Offset.X, Math.Max(0, Math.Min(target, Math.Max(0, Extent.Height - Viewport.Height))));
        }

        /// <summary>La fenêtre est-elle descendue plus bas que la première page (02/12) ? Le bouton
        /// « Retour en haut » ne paraît qu'alors. En Brouillon — une seule colonne sans fin — la
        /// hauteur d'une feuille A4 tient lieu de première page.</summary>
        public bool BelowFirstPage
        {
            get
            {
                if (_item == null || _engine == null || _engine.Current == null) return false;
                return Offset.Y > (_column.Margin.Top + Math.Min(_engine.Current.PageHeightPx, 1123)) * _zoom;
            }
        }

        private DispatcherTimer _topTimer;

        /// <summary>RETOUR EN HAUT (02/12) : la vue remonte en douceur jusqu'au haut de la première page,
        /// et le caret s'y repose. Sans animation si les Préférences les coupent ; un coup de molette
        /// pendant la remontée la laisse tomber (c'est l'auteur qui conduit).</summary>
        public void ScrollToTop(bool animate)
        {
            if (_item == null) return;
            if (_topTimer != null) { _topTimer.Stop(); _topTimer = null; }
            SetPanShift(new Vector(_panShift.X, 0)); // le vide du haut ou du bas se referme (11/12)
            Action land = delegate
            {
                if (_item == null) return;
                ClearSelection();
                _caretParagraph = 0;
                _caretOffset = 0;
                ClampCaret();
                _keepScroll = true;
                try { UpdateCaretVisual(); }
                finally { _keepScroll = false; }
                Offset = new Vector(Offset.X, 0);
                FocusSurface();
            };
            if (!animate || !Marabook.Settings.AppSettings.Animations || Offset.Y < 4) { land(); return; }
            var from = Offset.Y;
            var expected = from;
            var started = DateTime.UtcNow;
            var item = _item;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            _topTimer = timer;
            timer.Tick += delegate
            {
                if (_topTimer != timer) { timer.Stop(); return; }
                if (_item != item || Math.Abs(Offset.Y - expected) > 3) { timer.Stop(); _topTimer = null; return; } // écrit changé, ou molette reprise
                var t = (DateTime.UtcNow - started).TotalMilliseconds / 420.0;
                if (t >= 1) { timer.Stop(); _topTimer = null; land(); return; }
                var eased = 1 - Math.Pow(1 - t, 3);
                Offset = new Vector(Offset.X, from * (1 - eased));
                expected = Offset.Y;
            };
            timer.Start();
        }

        /// <summary>La remontée animée est-elle en cours (sondes) ?</summary>
        internal bool ScrollingToTop { get { return _topTimer != null; } }

        /// <summary>La ligne du caret dans la colonne (02/12) — le bouton flottant « Annoter » s'y aligne.
        /// Faux sans écrit ou sans sélection de texte.</summary>
        public bool SelectionLine(out double y, out double height)
        {
            y = 0;
            height = 0;
            if (_item == null || _engine == null || _engine.Current == null || !HasSelection() || NoteEditing) return false;
            int pageIndex;
            double lineY;
            var line = LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
            if (line == null) return false;
            y = PageTop(pageIndex) + lineY;
            height = line.Height;
            return true;
        }

        public void BackspacePublic() { Backspace(); }
        public void DeletePublic() { ForwardDelete(); }

        // ============================================================ caret moves

        private void MoveCaret(int direction, bool vertical, bool extend, bool word)
        {
            if (!extend && HasSelection())
            {
                // Collapse to the selection edge in the move direction.
                int pa, oa, pb, ob;
                OrderedSelection(out pa, out oa, out pb, out ob);
                if (direction < 0) { _caretParagraph = pa; _caretOffset = oa; }
                else { _caretParagraph = pb; _caretOffset = ob; }
                ClearSelection();
                if (!vertical) { UpdateCaretVisual(); return; }
            }
            if (extend && _anchorParagraph < 0)
            {
                _anchorParagraph = _caretParagraph;
                _anchorOffset = _caretOffset;
            }
            if (!extend) ClearSelection();

            if (vertical) MoveVertical(direction);
            else if (word) MoveWord(direction);
            else MoveHorizontal(direction);
            UpdateCaretVisual();
        }

        private void MoveHorizontal(int direction)
        {
            _caretDesiredX = -1;
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            var length = PivotEdit.FlatLength(paragraph);
            var target = _caretOffset + direction;
            if (target < 0)
            {
                if (_caretParagraph > 0)
                {
                    _caretParagraph--;
                    _caretOffset = PivotEdit.FlatLength(_item.Document.Paragraphs[_caretParagraph]);
                }
            }
            else if (target > length)
            {
                if (_caretParagraph < _item.Document.Paragraphs.Count - 1)
                {
                    _caretParagraph++;
                    _caretOffset = 0;
                }
            }
            else
                _caretOffset = Settings.AppSettings.ShowLinks ? target
                    : Links.SkipHidden(PivotEdit.FlatText(paragraph), target, direction);
        }

        private void MoveWord(int direction)
        {
            _caretDesiredX = -1;
            var text = PivotEdit.FlatText(_item.Document.Paragraphs[_caretParagraph]);
            var i = _caretOffset;
            if (direction < 0)
            {
                if (i == 0) { MoveHorizontal(-1); return; }
                i--;
                while (i > 0 && !char.IsLetterOrDigit(text[i - 1])) i--;
                while (i > 0 && char.IsLetterOrDigit(text[i - 1])) i--;
            }
            else
            {
                if (i >= text.Length) { MoveHorizontal(1); return; }
                while (i < text.Length && char.IsLetterOrDigit(text[i])) i++;
                while (i < text.Length && !char.IsLetterOrDigit(text[i])) i++;
            }
            _caretOffset = i;
        }

        private void MoveVertical(int direction)
        {
            int pageIndex;
            double lineY;
            var line = LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
            if (line == null) return;
            var composition = _engine.Current;
            // Column memory is COLUMN-relative: with mirrored margins the
            // absolute x of the same column differs between recto and verso.
            // Texte en colonnes (lot D) : relative à la colonne de la ligne.
            var freshX = _caretDesiredX < 0;
            if (freshX)
                _caretDesiredX = CaretX(line, _caretOffset, composition.LeftPxFor(pageIndex))
                    - composition.LeftPxFor(pageIndex);

            // Find the placed line above/below in reading order.
            var flat = new List<PlacedLine>();
            var pageOf = new List<int>();
            for (var k = 0; k < composition.Pages.Count; k++)
                foreach (var placed in composition.Pages[k].Lines)
                { flat.Add(placed); pageOf.Add(k); }
            var current = -1;
            for (var i = 0; i < flat.Count; i++)
            {
                var candidate = flat[i].Line;
                if (flat[i].ParagraphIndex == _caretParagraph
                    && ReferenceEquals(candidate, line)) { current = i; break; }
            }
            if (current < 0) return;
            if (freshX) _caretDesiredX -= composition.Setup.ColumnXPx(flat[current].Column);
            // Des lignes de part et d'autre d'une image partagent une
            // ordonnée (0.50.0) : haut/bas sautent à l'ordonnée suivante.
            var next = current;
            do { next += direction; }
            while (next >= 0 && next < flat.Count && pageOf[next] == pageOf[current]
                && Math.Abs(flat[next].Y - flat[current].Y) < 0.5);
            if (next < 0 || next >= flat.Count) return;
            var targetPlaced = flat[next];
            var targetLine = targetPlaced.Line;
            _caretParagraph = targetPlaced.ParagraphIndex;
            var targetLeft = composition.LeftPxFor(pageOf[next]);
            _caretOffset = OffsetFromX(targetLine, targetLeft + composition.Setup.ColumnXPx(targetPlaced.Column) + _caretDesiredX, targetLeft);
        }

        private void MoveHomeEnd(bool home, bool extend, bool document)
        {
            if (extend && _anchorParagraph < 0)
            { _anchorParagraph = _caretParagraph; _anchorOffset = _caretOffset; }
            if (!extend) ClearSelection();
            _caretDesiredX = -1;
            if (document)
            {
                _caretParagraph = home ? 0 : _item.Document.Paragraphs.Count - 1;
                _caretOffset = home ? 0
                    : PivotEdit.FlatLength(_item.Document.Paragraphs[_caretParagraph]);
            }
            else
            {
                int pageIndex;
                double lineY;
                var line = LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
                if (line != null) _caretOffset = home ? line.Start : line.End;
                if (!home && line != null && !line.EndsParagraph && _caretOffset > line.Start)
                    _caretOffset = line.End; // caret sits at the wrap point
            }
            UpdateCaretVisual();
        }

        private void MovePage(int direction, bool extend)
        {
            if (extend && _anchorParagraph < 0)
            { _anchorParagraph = _caretParagraph; _anchorOffset = _caretOffset; }
            if (!extend) ClearSelection();
            for (var i = 0; i < 20; i++) MoveVertical(direction);
            UpdateCaretVisual();
        }

        public void SelectAll()
        {
            if (NoteEditing) { NoteSelectAll(); return; }
            _anchorParagraph = 0;
            _anchorOffset = 0;
            _caretParagraph = _item.Document.Paragraphs.Count - 1;
            _caretOffset = PivotEdit.FlatLength(_item.Document.Paragraphs[_caretParagraph]);
            UpdateCaretVisual();
        }

        private void ClampCaret()
        {
            if (_caretParagraph >= _item.Document.Paragraphs.Count)
                _caretParagraph = _item.Document.Paragraphs.Count - 1;
            if (_caretParagraph < 0) _caretParagraph = 0;
            var max = PivotEdit.FlatLength(_item.Document.Paragraphs[_caretParagraph]);
            if (_caretOffset > max) _caretOffset = max;
            if (_caretOffset < 0) _caretOffset = 0;
        }

        // ============================================================ edits

        /// <summary>Après une MISE EN FORME (style, gras, alignement, liste,
        /// décalage — 09/10) : la vue ne bouge pas. UpdateCaretVisual ramenait
        /// le caret, posé à la fin de la sélection, dans la fenêtre : Ctrl+A
        /// puis un style renvoyait à la fin de l'écrit (Rémi).</summary>
        private void AfterEditKeepingView(int firstChangedPage)
        {
            var offset = Offset.Y;
            _keepScroll = true;
            try { AfterEdit(firstChangedPage); }
            finally { _keepScroll = false; }
            Offset = new Vector(Offset.X, offset);
        }

        private void AfterEdit(int firstChangedPage)
        {
            var perf = Perf.Begin();
            PivotEdit.PurgeFootnotes(_item.Document);
            Perf.End("après : notes orphelines", perf);
            perf = Perf.Begin();
            RefreshPages(firstChangedPage);
            Perf.End("après : pages", perf);
            perf = Perf.Begin();
            UpdateCaretVisual();
            Perf.End("après : curseur", perf);
            perf = Perf.Begin();
            var handler = Edited;
            if (handler != null) handler();
            Perf.End("après : abonnés", perf);
        }

        private void PushUndo(bool typing)
        {
            var now = DateTime.Now;
            if (typing && _lastWasTyping && (now - _lastTyping).TotalMilliseconds < 900)
            {
                _lastTyping = now;
                return; // coalesce the burst
            }
            _lastWasTyping = typing;
            _lastTyping = now;
            _undo.Add(new Snapshot
            {
                Document = Capture(null),
                Paragraph = _caretParagraph,
                Offset = _caretOffset
            });
            if (_undo.Count > 100) _undo.RemoveAt(0);
            _redo.Clear();
        }

        /// <summary>L'état du document pour un point d'annulation (21/11) : une
        /// copie qui PARTAGE les paragraphes inchangés avec le point voisin
        /// (PivotEdit.CloneSharing) — le dernier de la pile, ou celui qu'on
        /// s'apprête à rendre.</summary>
        private TextDocument Capture(TextDocument neighbour)
        {
            if (neighbour == null) neighbour = _undo.Count > 0 ? _undo[_undo.Count - 1].Document : _redo.Count > 0 ? _redo[_redo.Count - 1].Document : null;
            int shared;
            var copy = PivotEdit.CloneSharing(_item.Document, neighbour, out shared);
            LastCaptureShared = shared;
            LastCaptureTotal = copy.Paragraphs.Count;
            return copy;
        }

        /// <summary>Sonde et mesures : combien de paragraphes le dernier point d'annulation a partagés, sur combien.</summary>
        internal int LastCaptureShared, LastCaptureTotal;
        internal int UndoDepthForProbe { get { return _undo.Count; } }

        /// <summary>Un cran d'annulation posé de l'extérieur (21/11) : un geste
        /// sur une annotation — la résoudre, écrire son commentaire. typing :
        /// les frappes rapprochées d'un commentaire ne font qu'un cran.</summary>
        public void PushUndoPoint(bool typing)
        {
            if (_item == null || ReadOnly) return;
            PushUndo(typing);
        }

        /// <summary>Un cran d'annulation pour un geste HORS du document (30/11,
        /// Rémi : « Ignorer », « Ignorer cette règle », « Ignorer partout »
        /// doivent s'annuler au Ctrl+Z) : il prend sa place dans la pile de
        /// l'écrit, entre les frappes — side(true) le défait, side(false) le
        /// refait. undone / redone : ce que la notification en dit.</summary>
        public void PushSideUndo(string label, string undone, string redone, Action<bool> side)
        {
            if (_item == null || ReadOnly || side == null) return;
            _lastWasTyping = false;
            _undo.Add(new Snapshot
            {
                Document = Capture(null),
                Paragraph = _caretParagraph,
                Offset = _caretOffset,
                ScrollY = Offset.Y, // la vue ne bouge pas : rien n'a changé dans le texte
                Side = side,
                SideLabel = label,
                SideUndone = undone,
                SideRedone = redone
            });
            if (_undo.Count > 100) _undo.RemoveAt(0);
            _redo.Clear();
        }

        /// <summary>Un Ctrl+Z ou un Ctrl+Y vient de rendre AUTRE CHOSE que du
        /// texte (30/11, Rémi) : une mise en forme, une annotation, une image,
        /// une feuille de styles, un signalement ignoré… — (défait ?, nature,
        /// détail). La fenêtre le dit par une notification, pour qu'on ne
        /// défasse pas à la chaîne sans savoir quoi.</summary>
        public event Action<bool, string, string> HistoryStepped;

        /// <summary>Sonde : la dernière nature annoncée, et combien l'ont été.</summary>
        internal string LastHistoryLabelForProbe;
        internal int HistoryNoticesForProbe;

        /// <summary>Ce qu'un cran va changer, à dire APRÈS l'avoir rendu.</summary>
        private sealed class StepNotice
        {
            public string Label, Detail;
            public int Paragraph = -1, Offset;
        }

        private StepNotice DescribeStep(Snapshot snapshot, bool undone)
        {
            var notice = new StepNotice();
            if (snapshot.Side != null)
            {
                notice.Label = snapshot.SideLabel;
                notice.Detail = undone ? snapshot.SideUndone : snapshot.SideRedone;
                return notice;
            }
            var change = PivotEdit.Compare(_item.Document, snapshot.Document);
            switch (change.Kind)
            {
                case DocumentChangeKind.Text:
                    notice.Paragraph = change.FirstParagraph;
                    notice.Offset = change.FirstOffset;
                    break;
                case DocumentChangeKind.Format: notice.Label = "Mise en forme du texte"; break;
                case DocumentChangeKind.ParagraphFormat: notice.Label = "Mise en forme du paragraphe"; break;
                case DocumentChangeKind.Annotation: notice.Label = "Annotation"; break;
                case DocumentChangeKind.Image: notice.Label = "Image"; break;
                case DocumentChangeKind.Footnote: notice.Label = "Note de bas de page"; break;
            }
            // La feuille de styles l'emporte : c'est elle que ce cran rend.
            if (snapshot.Styles != null && change.Kind != DocumentChangeKind.Text) notice.Label = "Feuille de styles";
            if (notice.Label != null && change.FirstParagraph >= 0)
            {
                notice.Paragraph = change.FirstParagraph;
                notice.Offset = change.FirstOffset;
            }
            return notice;
        }

        /// <summary>Après un cran : la notification s'il ne s'agit pas de
        /// texte ; et la vue ramenée au passage touché s'il est hors de
        /// l'écran (30/11, Rémi) — sauf quand le cran demande de ne pas
        /// bouger (signet veuve/orpheline, geste hors du document).</summary>
        private void AnnounceStep(StepNotice notice, Snapshot snapshot, bool undone)
        {
            if (notice.Paragraph >= 0 && snapshot.ScrollY < 0) EnsureParagraphVisible(notice.Paragraph, notice.Offset);
            if (notice.Label == null) return;
            LastHistoryLabelForProbe = (undone ? "Annulé : " : "Rétabli : ") + notice.Label;
            HistoryNoticesForProbe++;
            var handler = HistoryStepped;
            if (handler != null) handler(undone, notice.Label, notice.Detail);
        }

        /// <summary>Amène ce passage à l'écran s'il n'y est pas.</summary>
        private void EnsureParagraphVisible(int paragraph, int offset)
        {
            if (_item == null || paragraph < 0 || paragraph >= _item.Document.Paragraphs.Count) return;
            offset = Math.Max(0, Math.Min(offset, PivotEdit.FlatLength(_item.Document.Paragraphs[paragraph])));
            int pageIndex;
            double lineY;
            var line = LineOf(paragraph, offset, out pageIndex, out lineY);
            if (line == null) return;
            EnsureCaretVisible(PageTop(pageIndex) + lineY, line.Height);
        }

        /// <summary>La feuille de styles a été rendue par un Ctrl+Z (ou un
        /// Ctrl+Y) : la fenêtre la repose sur le projet et recharge.</summary>
        public event Action<StyleSheet> StylesRestored;

        /// <summary>Un point d'annulation AVANT un changement de la feuille de
        /// styles (28/09) : le document tel quel et la feuille d'avant (déjà
        /// clonée par l'appelant, la pile la garde). Ignoré sans écrit.</summary>
        public void PushStylesUndo(StyleSheet before)
        {
            if (_item == null || before == null) return;
            _lastWasTyping = false;
            _undo.Add(new Snapshot
            {
                Document = Capture(null),
                Paragraph = _caretParagraph,
                Offset = _caretOffset,
                Styles = before
            });
            if (_undo.Count > 100) _undo.RemoveAt(0);
            _redo.Clear();
        }

        /// <summary>Le plus ancien instantané local — l'état du document tel
        /// qu'ouvert, tant que la pile n'a pas débordé (la capture quotidienne
        /// fige l'état d'AVANT la première frappe, b38). Null sans frappe.</summary>
        public TextDocument OldestUndoDocument()
        {
            return _undo.Count > 0 ? _undo[0].Document : null;
        }

        public bool Undo()
        {
            if (ReadOnly || _undo.Count == 0) return false;
            var snapshot = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            var notice = DescribeStep(snapshot, true);
            _redo.Add(new Snapshot
            {
                Document = Capture(snapshot.Document),
                Paragraph = _caretParagraph,
                Offset = _caretOffset,
                Styles = snapshot.Styles != null && _project != null ? _project.Styles.Clone() : null,
                ScrollY = snapshot.ScrollY >= 0 ? Offset.Y : -1, // le Ctrl+Y d'un signet garde la vue aussi
                Side = snapshot.Side,
                SideLabel = snapshot.SideLabel,
                SideUndone = snapshot.SideUndone,
                SideRedone = snapshot.SideRedone
            });
            RestoreSnapshot(snapshot);
            if (snapshot.Side != null) snapshot.Side(true);
            AnnounceStep(notice, snapshot, true);
            // Ctrl+Z sur une correction automatique (b45) : l'auteur la
            // refuse — elle ne reviendra pas tant que ces caractères sont là.
            if (snapshot.AutoBlocks != null)
            {
                var group = ++_vetoGroups;
                foreach (var block in snapshot.AutoBlocks)
                    _typoVetoes.Add(new TypoVeto
                    {
                        Paragraph = snapshot.AutoParagraph,
                        Start = block.Key,
                        Text = block.Value,
                        Group = group
                    });
            }
            _lastWasTyping = false;
            return true;
        }

        public bool Redo()
        {
            if (ReadOnly || _redo.Count == 0) return false;
            var snapshot = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            var notice = DescribeStep(snapshot, false);
            _undo.Add(new Snapshot
            {
                Document = Capture(snapshot.Document),
                Paragraph = _caretParagraph,
                Offset = _caretOffset,
                Styles = snapshot.Styles != null && _project != null ? _project.Styles.Clone() : null,
                ScrollY = snapshot.ScrollY >= 0 ? Offset.Y : -1,
                Side = snapshot.Side,
                SideLabel = snapshot.SideLabel,
                SideUndone = snapshot.SideUndone,
                SideRedone = snapshot.SideRedone
            });
            RestoreSnapshot(snapshot);
            if (snapshot.Side != null) snapshot.Side(false);
            AnnounceStep(notice, snapshot, false);
            _lastWasTyping = false;
            return true;
        }

        private void RestoreSnapshot(Snapshot snapshot)
        {
            // Les paragraphes d'un point d'annulation sont partagés entre points (21/11) : ils sont
            // RECOPIÉS dans le document vivant. Les annotations reviennent avec le reste.
            // L'image sélectionnée le RESTE (lot B, 05/12) : ses runs sont remplacés, on la retrouve à sa
            // place — défaire un réglage du panneau « Image » ne fait plus lâcher l'image qu'on règle.
            int imageParagraph = -1, imageOffset = 0;
            var hadImage = _selectedImage != null && LocateRun(_selectedImage, out imageParagraph, out imageOffset);
            PivotEdit.RestoreFrom(_item.Document, snapshot.Document);
            if (_selectedImage != null)
            {
                _selectedImage = hadImage ? ImageRunAt(imageParagraph, imageOffset) : null;
                _imageDrag = null;
            }
            // La feuille de styles d'avant (28/09) : la fenêtre la repose sur
            // le projet et recharge l'éditeur (Attach garde la pile) ; le
            // caret et la composition sont refaits juste après.
            if (snapshot.Styles != null)
            {
                var restored = StylesRestored;
                if (restored != null) restored(snapshot.Styles.Clone());
            }
            _caretParagraph = snapshot.Paragraph;
            _caretOffset = snapshot.Offset;
            ClearSelection();
            _engine.ComposeAll();
            RebuildPages();
            ClampCaret();
            ClampNoteCaret(); // la note ouverte suit l'annulation, ou se referme si elle a disparu
            if (snapshot.ScrollY >= 0)
            {
                // Un signet veuve/orpheline défait (29/09) : la vue reste où
                // elle était, le caret ne la rappelle pas.
                _keepScroll = true;
                try { UpdateCaretVisual(); }
                finally { _keepScroll = false; }
                Offset = new Vector(Offset.X, snapshot.ScrollY);
            }
            else UpdateCaretVisual();
            if (hadImage) RaiseImageSelection(); // le panneau de l'image suit (ou se ferme si elle a disparu)
            var handler = Edited;
            if (handler != null) handler();
        }

        private bool DeleteSelectionIfAny()
        {
            if (!HasSelection())
            {
                ClearSelection(); // drop any collapsed anchor before editing
                return false;
            }
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            var document = _item.Document;
            // Taper par-dessus une sélection : le texte prend le format du
            // premier caractère sélectionné (règle de Word), gardé ici en
            // format d'insertion (0.50.0).
            var remembered = RunNear(document.Paragraphs[pa], oa);
            if (pa == pb)
            {
                PivotEdit.DeleteInParagraph(document.Paragraphs[pa], oa, ob);
                ShiftVetoes(pa, oa, oa - ob);
            }
            else
            {
                ClearVetoes();
                PivotEdit.DeleteInParagraph(document.Paragraphs[pa], oa,
                    PivotEdit.FlatLength(document.Paragraphs[pa]));
                PivotEdit.DeleteInParagraph(document.Paragraphs[pb], 0, ob);
                PivotEdit.MergeInto(document.Paragraphs[pa], document.Paragraphs[pb]);
                for (var i = pb; i > pa; i--)
                {
                    document.Paragraphs.RemoveAt(i);
                    _engine.Current.Paragraphs.RemoveAt(i);
                }
            }
            _caretParagraph = pa;
            _caretOffset = oa;
            ClearSelection();
            if (remembered != null) SetPendingFormat(PivotEdit.CloneFormat(remembered));
            _engine.RecomposeParagraph(pa);
            return true;
        }

        private void Backspace()
        {
            if (NoteEditing) { NoteBackspace(); return; } // la note ouverte (27/09)
            PushUndo(false);
            if (DeleteSelectionIfAny()) { AfterEdit(0); return; }
            var document = _item.Document;
            // En tête d'un article de liste (15/10) : la puce s'en va avant le
            // texte — comme dans Word.
            if (_caretOffset == 0 && LeaveListStep()) return;
            if (_caretOffset > 0)
            {
                var paragraph = document.Paragraphs[_caretParagraph];
                var remembered = RunNear(paragraph, _caretOffset - 1);
                PivotEdit.DeleteInParagraph(paragraph, _caretOffset - 1, _caretOffset);
                ShiftVetoes(_caretParagraph, _caretOffset - 1, -1);
                _caretOffset--;
                KeepFormatIfEmptied(paragraph, remembered);
                AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
            }
            else if (_caretParagraph > 0)
            {
                ClearVetoes();
                var previous = document.Paragraphs[_caretParagraph - 1];
                var newOffset = PivotEdit.FlatLength(previous);
                PivotEdit.MergeInto(previous, document.Paragraphs[_caretParagraph]);
                document.Paragraphs.RemoveAt(_caretParagraph);
                var merged = _caretParagraph - 1;
                _caretParagraph = merged;
                _caretOffset = newOffset;
                AfterEdit(_engine.ParagraphRemoved(merged + 1, merged));
            }
        }

        private void ForwardDelete()
        {
            if (NoteEditing) { NoteForwardDelete(); return; } // la note ouverte (27/09)
            PushUndo(false);
            if (DeleteSelectionIfAny()) { AfterEdit(0); return; }
            var document = _item.Document;
            var length = PivotEdit.FlatLength(document.Paragraphs[_caretParagraph]);
            if (_caretOffset < length)
            {
                var paragraph = document.Paragraphs[_caretParagraph];
                var remembered = RunNear(paragraph, _caretOffset);
                PivotEdit.DeleteInParagraph(paragraph, _caretOffset, _caretOffset + 1);
                ShiftVetoes(_caretParagraph, _caretOffset, -1);
                KeepFormatIfEmptied(paragraph, remembered);
                AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
            }
            else if (_caretParagraph < document.Paragraphs.Count - 1)
            {
                ClearVetoes();
                PivotEdit.MergeInto(document.Paragraphs[_caretParagraph],
                    document.Paragraphs[_caretParagraph + 1]);
                document.Paragraphs.RemoveAt(_caretParagraph + 1);
                AfterEdit(_engine.ParagraphRemoved(_caretParagraph + 1, _caretParagraph));
            }
        }

        public void InsertParagraphBreak()
        {
            if (NoteEditing) { CloseNoteEditor(true); return; } // Entrée dans la note : on sort (27/09)
            if (!HasSelection()) ApplyAutoCapital(true); // le mot que le retour termine (24/10)
            PushUndo(false);
            DeleteSelectionIfAny();
            ClearVetoes();
            var document = _item.Document;
            // Entrée sur un article VIDE (15/10) : pas d'article de plus, la
            // liste se referme (ou remonte d'un niveau) — comme dans Word.
            if (PivotEdit.FlatLength(document.Paragraphs[_caretParagraph]) == 0 && LeaveListStep()) return;
            // Le format au caret passe au nouveau paragraphe (0.50.0) : un
            // retour à la ligne en fin de paragraphe ne rendait aucun run au
            // suivant, et la frappe y retombait sur la police du style.
            var carry = ReferenceRun(document.Paragraphs[_caretParagraph]);
            var tail = PivotEdit.Split(document.Paragraphs[_caretParagraph], _caretOffset);
            document.Paragraphs.Insert(_caretParagraph + 1, tail);
            _caretParagraph++;
            _caretOffset = 0;
            if (carry != null && !HasTextRun(tail)) SetPendingFormat(PivotEdit.CloneFormat(carry));
            AfterEdit(_engine.ParagraphInserted(_caretParagraph));
        }

        private void InsertLineBreak()
        {
            PushUndo(false);
            DeleteSelectionIfAny();
            PivotEdit.InsertElement(_item.Document.Paragraphs[_caretParagraph], _caretOffset,
                new TextRun { IsLineBreak = true });
            _caretOffset++;
            AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
        }

        public void TogglePageBreak()
        {
            if (NoteEditing) return; // (28/09)
            PushUndo(false);
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            paragraph.PageBreakBefore = !paragraph.PageBreakBefore;
            AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
        }

        /// <summary>Paragraph alignment override for the selection (or the
        /// caret paragraph): null clears back to the style's alignment.</summary>
        public void ApplyAlign(string align)
        {
            if (NoteEditing) return; // une note n'est pas un paragraphe du texte (28/09)
            PushUndo(false);
            int pa, pb;
            if (HasSelection())
            {
                int oa, ob;
                OrderedSelection(out pa, out oa, out pb, out ob);
            }
            else { pa = _caretParagraph; pb = _caretParagraph; }
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var style = _styles.Find(paragraph.StyleId);
                paragraph.AlignOverride = align == style.Align ? null : align;
                _engine.RecomposeParagraph(p);
            }
            AfterEditKeepingView(0);
        }

        /// <summary>Un pas de décalage : 0,5 cm.</summary>
        public const double IndentStepPx = 5 * 96 / 25.4;

        /// <summary>Décalage, façon Word mais PAR LIGNES (17/09, 21/09) : il ne
        /// touche que les lignes de la sélection (ou celle du caret). Sur la
        /// première ligne seule, c'est l'alinéa qui bouge (recréer un alinéa) ;
        /// sur les suivantes seules, le bloc bouge et la première reste
        /// (retrait suspendu) ; sur les deux, tout le paragraphe. « Ajouter »
        /// pousse de 0,5 cm depuis la position effective (retrait du style et
        /// de la liste compris), « retirer » ramène au bord de la marge d'un
        /// coup — alinéa automatique et retrait de liste inclus. Un cran
        /// d'annulation.</summary>
        public void ApplyIndent(bool add)
        {
            if (NoteEditing) return; // (28/09)
            PushUndo(false);
            int pa, oa, pb, ob;
            if (HasSelection()) OrderedSelection(out pa, out oa, out pb, out ob);
            else { pa = pb = _caretParagraph; oa = ob = _caretOffset; }
            var document = _item.Document;
            // « Retirer » sur des paragraphes déjà tous à la marge, première
            // ligne comprise : on rend la main au style (le seul chemin de
            // retour hors annulation).
            var allFlush = !add;
            for (var p = pa; p <= pb && allFlush; p++)
                allFlush = document.Paragraphs[p].Indent == 0
                    && (document.Paragraphs[p].FirstIndent == null || document.Paragraphs[p].FirstIndent == 0);
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = document.Paragraphs[p];
                var style = _styles.Find(paragraph.StyleId);
                double left, first;
                paragraph.EffectiveIndents(style, out left, out first);
                bool coversFirst, coversRest;
                CoveredLines(p, p == pa ? oa : 0, p == pb ? ob : PivotEdit.FlatLength(paragraph), out coversFirst, out coversRest);
                if (allFlush)
                {
                    paragraph.Indent = null;
                    paragraph.FirstIndent = null;
                }
                else
                {
                    var step = add ? IndentStepPx : 0;
                    if (coversFirst) first = add ? first + step : 0;
                    if (coversRest) left = add ? left + step : 0;
                    paragraph.Indent = Math.Round(left * 100) / 100;
                    first = Math.Round(first * 100) / 100;
                    paragraph.FirstIndent = Math.Abs(first - paragraph.Indent.Value) < 0.01 ? (double?)null : first;
                }
                _engine.RecomposeParagraph(p);
            }
            AfterEditKeepingView(0);
        }

        /// <summary>Quelles lignes du paragraphe une plage d'offsets couvre :
        /// la première, et/ou les suivantes. Un paragraphe d'une seule ligne
        /// couvre les deux (c'est tout le paragraphe qui bouge).</summary>
        private void CoveredLines(int paragraphIndex, int from, int to, out bool first, out bool rest)
        {
            first = true;
            rest = true;
            var composition = _engine.Current;
            if (paragraphIndex < 0 || paragraphIndex >= composition.Paragraphs.Count) return;
            var lines = composition.Paragraphs[paragraphIndex].Lines;
            if (lines.Count <= 1) return;
            var startLine = LineIndexAt(lines, from);
            var endLine = LineIndexAt(lines, Math.Max(from, to));
            first = startLine == 0;
            rest = endLine >= 1;
        }

        private static int LineIndexAt(List<ComposedLine> lines, int offset)
        {
            for (var i = 0; i < lines.Count; i++)
                if (offset < lines[i].End || i == lines.Count - 1) return i;
            return lines.Count - 1;
        }

        // ============================================================ clipboard

        /// <summary>Copier / couper (28/09) : Ctrl+C et Ctrl+X emportent la
        /// mise en forme (police, taille, gras, couleur… et les styles des
        /// paragraphes), Ctrl+Alt+C et Ctrl+Alt+X ne portent que le texte.
        /// Les deux posent aussi le texte plat pour les autres applications.</summary>
        public void Copy(bool withFormat) { CopySelection(false, withFormat); }
        public void Cut(bool withFormat) { if (!ReadOnly) CopySelection(true, withFormat); }

        private void CopySelection(bool cut, bool withFormat)
        {
            if (!HasSelection() || _item == null) return;
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            // Le PAQUET (hotfix 1.0.3-a) : le texte mis en forme, mais aussi les
            // notes, les annotations et les octets des images sélectionnées.
            var package = TextFragment.Pack(_item.Document, _project, pa, oa, pb, ob);
            var fragment = package.Document;
            var text = fragment.ToPlainText().Replace("\n", Environment.NewLine);
            if (withFormat)
            {
                var json = PlotFile.SerializeFragment(package);
                // La copie de secours EN MÉMOIRE (01/10) : le format maison ne
                // revient pas du presse-papiers de macOS (la sonde CI l'a montré)
                // — Coller relit ce fragment quand le texte du presse-papiers
                // est encore celui de la dernière copie mise en forme.
                _lastCopiedText = text;
                _lastCopiedJson = json;
                SetClipboardFragment(text, json);
            }
            else
            {
                _lastCopiedText = null;
                _lastCopiedJson = null;
                SetClipboardText(text);
            }
            if (cut)
            {
                PushUndo(false);
                DeleteSelectionIfAny();
                AfterEdit(0);
            }
        }

        /// <summary>Coller (Ctrl+V) : ce que porte le presse-papiers — le
        /// fragment mis en forme de Marabook quand il y en a un, sinon le
        /// texte plat (venu d'ailleurs, ou copié sans mise en forme), sinon
        /// une IMAGE (lot A des images, 05/12) : copiée dans une autre
        /// application, capturée à l'écran, ou un fichier image copié.</summary>
        private async void Paste() { await PasteAsync(); }

        private static string _lastCopiedText, _lastCopiedJson; // la dernière copie mise en forme (secours mac, 01/10)

        public async System.Threading.Tasks.Task PasteAsync()
        {
            if (_item == null || ReadOnly) return;
            var json = await ClipboardFragment();
            if (json == null && _lastCopiedJson != null)
            {
                // Le format maison absent (macOS) : si le texte du presse-papiers
                // est celui de la dernière copie mise en forme, c'est elle.
                var current = await ClipboardText();
                if (current != null && current == _lastCopiedText) json = _lastCopiedJson;
            }
            if (json != null)
            {
                TextFragment.Package package = null;
                try { package = PlotFile.DeserializeFragment(json); } catch { package = null; }
                if (package != null && package.Document.Paragraphs.Count > 0) { PasteFragment(package); return; }
            }
            var text = await ClipboardText();
            if (string.IsNullOrEmpty(text))
            {
                // Pas de texte : une image, peut-être (le texte d'abord — un tableur
                // copie ses cellules en texte ET en image, et c'est le texte qu'on veut).
                if (_project != null) PasteImages(await ClipboardImages.Read(TopLevel.GetTopLevel(this)));
                return;
            }
            PushUndo(false);
            DeleteSelectionIfAny();
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var start = _caretParagraph;
            PivotEdit.InsertText(_item.Document.Paragraphs[_caretParagraph], _caretOffset, lines[0]);
            _caretOffset += lines[0].Length;
            for (var i = 1; i < lines.Length; i++)
            {
                var tail = PivotEdit.Split(_item.Document.Paragraphs[_caretParagraph], _caretOffset);
                _item.Document.Paragraphs.Insert(_caretParagraph + 1, tail);
                _caretParagraph++;
                _caretOffset = 0;
                if (lines[i].Length > 0)
                {
                    PivotEdit.InsertText(_item.Document.Paragraphs[_caretParagraph], 0, lines[i]);
                    _caretOffset = lines[i].Length;
                }
            }
            // Le compositeur apprend le bloc d'un coup (hotfix 1.0.3-a) : une
            // seule repagination au lieu d'une par ligne collée.
            var first = _engine.ParagraphsInserted(start + 1, lines.Length - 1);
            AfterEdit(Math.Min(first, 0));
        }

        /// <summary>Insère le fragment au caret (TextFragment.Insert) et
        /// apprend au compositeur chaque paragraphe ajouté.</summary>
        // ============================================================ glisser-déposer de la sélection (1.0.3)

        private bool TextDragAllowed()
        {
            return !ReadOnly && !NoteEditing && Settings.AppSettings.TextDragDrop && HasSelection();
        }

        /// <summary>Strictement à l'intérieur de la sélection (bornes exclues :
        /// un clic au bord pose le caret, comme Word).</summary>
        private bool InsideSelection(int paragraph, int offset)
        {
            if (!HasSelection()) return false;
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            var afterStart = paragraph > pa || (paragraph == pa && offset > oa);
            var beforeEnd = paragraph < pb || (paragraph == pb && offset < ob);
            return afterStart && beforeEnd;
        }

        /// <summary>Le clic qui peut ouvrir un glisser de la sélection : vrai
        /// s'il tombe dans la sélection (le geste attend alors le seuil).
        /// Point en coordonnées de _pages, position déjà testée.</summary>
        internal bool TextDragPressAt(Point point, int paragraph, int offset)
        {
            if (!TextDragAllowed() || !InsideSelection(paragraph, offset)) return false;
            _textDragPending = true;
            _textDragging = false;
            _textDragStart = point;
            _dropParagraph = -1;
            return true;
        }

        /// <summary>La souris bouge pendant le geste : au-delà du seuil le
        /// glisser commence ; le caret de dépôt suit la position survolée,
        /// caché quand elle tombe dans la sélection (rien à déplacer là).</summary>
        private void TextDragTo(Point point, PageElement page)
        {
            if (_textDragPending)
            {
                if (Math.Abs(point.X - _textDragStart.X) < 3 && Math.Abs(point.Y - _textDragStart.Y) < 3) return;
                _textDragPending = false;
                _textDragging = true;
            }
            if (!_textDragging) return;
            if (page != null) page.Cursor = new Cursor(StandardCursorType.DragMove);
            int paragraph, offset;
            if (!HitTestAt(point, out paragraph, out offset) || InsideSelection(paragraph, offset))
            {
                _dropParagraph = -1;
                _dropCaret.IsVisible = false;
                return;
            }
            _dropParagraph = paragraph;
            _dropOffset = offset;
            int pageIndex;
            double lineY;
            var line = LineOf(paragraph, offset, out pageIndex, out lineY);
            if (line == null) { _dropCaret.IsVisible = false; return; }
            var x = CaretX(line, offset, _engine.Current.LeftPxFor(pageIndex));
            var y = PageTop(pageIndex) + lineY;
            Canvas.SetLeft(_dropCaret, x - 0.5);
            Canvas.SetTop(_dropCaret, y + 1);
            _dropCaret.Height = Math.Max(8, line.Height - 2);
            _dropCaret.IsVisible = true;
            EnsureCaretVisible(y, line.Height); // la page défile quand on tire vers un bord
        }

        /// <summary>Le geste s'oublie sans rien déplacer (Échap, capture perdue).</summary>
        private void CancelTextDrag()
        {
            if (!_textDragPending && !_textDragging) return;
            _textDragPending = false;
            _textDragging = false;
            _dropParagraph = -1;
            _dropCaret.IsVisible = false;
        }

        /// <summary>Le bouton se relâche : déplacement si un glisser était en
        /// cours vers un point valide ; sinon (clic sans tirer) le caret se
        /// pose au clic et la sélection tombe.</summary>
        internal void TextDragReleaseAt(Point point)
        {
            var wasDragging = _textDragging;
            var wasPending = _textDragPending;
            _textDragPending = false;
            _textDragging = false;
            _dropCaret.IsVisible = false;
            if (wasDragging)
            {
                if (_dropParagraph >= 0) MoveSelectionTo(_dropParagraph, _dropOffset);
                _dropParagraph = -1;
                return;
            }
            if (!wasPending) return;
            int paragraph, offset;
            if (!HitTestAt(point, out paragraph, out offset)) return;
            ClearSelection();
            _caretParagraph = paragraph;
            _caretOffset = offset;
            _caretDesiredX = -1;
            UpdateCaretVisual();
        }

        /// <summary>Déplace la sélection (mise en forme, notes, images et
        /// ancres comprises) pour qu'elle commence au point donné, en UNE
        /// étape d'annulation ; le texte déplacé reste sélectionné. Rend faux
        /// si le point tombe dans la sélection ou s'il n'y a rien à déplacer.
        /// Exposé pour la sonde.</summary>
        internal bool MoveSelectionTo(int paragraph, int offset)
        {
            if (_item == null || ReadOnly || !HasSelection()) return false;
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            var document = _item.Document;
            if (paragraph < 0 || paragraph >= document.Paragraphs.Count) return false;
            offset = Math.Max(0, Math.Min(offset, PivotEdit.FlatLength(document.Paragraphs[paragraph])));
            var insideOrAtEdge = (paragraph > pa || (paragraph == pa && offset >= oa))
                && (paragraph < pb || (paragraph == pb && offset <= ob));
            if (insideOrAtEdge) return false;

            PushUndo(false);
            var package = TextFragment.Pack(document, _project, pa, oa, pb, ob); // notes, annotations, images compris
            // La cible se corrige de la suppression qui la précède : même
            // paragraphe que la fin, après elle → recule de la longueur ôtée
            // (la fin rejoint pa:oa) ; paragraphe au-delà → remonte des
            // paragraphes fondus.
            if (paragraph == pb && offset >= ob) { paragraph = pa; offset = oa + (offset - ob); }
            else if (paragraph > pb) paragraph -= pb - pa;
            DeleteSelectionIfAny();
            var startParagraph = paragraph;
            var startOffset = offset;
            var added = TextFragment.Insert(document, package, _project, ref paragraph, ref offset);
            var first = _engine.ParagraphsInserted(startParagraph + 1, added); // le bloc d'un coup (hotfix 1.0.3-a)
            _anchorParagraph = startParagraph;
            _anchorOffset = startOffset;
            _caretParagraph = paragraph;
            _caretOffset = offset;
            _caretDesiredX = -1;
            _pendingFormat = null;
            AfterEdit(Math.Min(first, 0));
            return true;
        }

        private void PasteFragment(TextFragment.Package package)
        {
            PushUndo(false);
            DeleteSelectionIfAny();
            var start = _caretParagraph;
            var paragraph = _caretParagraph;
            var offset = _caretOffset;
            // Notes, annotations et images adoptées avec le texte (hotfix 1.0.3-a).
            var added = TextFragment.Insert(_item.Document, package, _project, ref paragraph, ref offset);
            // Le bloc d'un coup (hotfix 1.0.3-a) : RecomposeParagraph(start)
            // avant d'apprendre les ajoutés levait « Index was out of range »
            // dès qu'un fragment avait plusieurs paragraphes.
            var first = _engine.ParagraphsInserted(start + 1, added);
            _caretParagraph = paragraph;
            _caretOffset = offset;
            AfterEdit(Math.Min(first, 0));
        }

        // ============================================================ formatting

        // ------------------------------------------------ format d'insertion

        /// <summary>Le format d'insertion s'il vaut encore (le caret n'a pas
        /// bougé depuis qu'il a été posé), sinon null — et il tombe.</summary>
        private TextRun PendingFormat()
        {
            if (_pendingFormat != null
                && (_pendingParagraph != _caretParagraph || _pendingOffset != _caretOffset))
                _pendingFormat = null;
            return _pendingFormat;
        }

        private void SetPendingFormat(TextRun format)
        {
            _pendingFormat = format;
            _pendingParagraph = _caretParagraph;
            _pendingOffset = _caretOffset;
        }

        /// <summary>Le run de référence au caret : le format d'insertion s'il y
        /// en a un, sinon le run juste avant le caret (règle du traitement de
        /// texte). Null dans un paragraphe vide sans format posé.</summary>
        private TextRun ReferenceRun(TextParagraph paragraph)
        {
            return PendingFormat() ?? RunAtCaret(paragraph);
        }

        /// <summary>Le run de texte qui touche un offset (celui qui le contient,
        /// sinon celui d'avant) — le format à retenir quand on vide un
        /// paragraphe.</summary>
        private static TextRun RunNear(TextParagraph paragraph, int offset)
        {
            int runIndex, inner;
            PivotEdit.Locate(paragraph, offset, out runIndex, out inner);
            if (runIndex < paragraph.Runs.Count && !PivotEdit.IsElement(paragraph.Runs[runIndex]))
                return paragraph.Runs[runIndex];
            if (offset > 0)
            {
                PivotEdit.Locate(paragraph, offset - 1, out runIndex, out inner);
                if (runIndex < paragraph.Runs.Count && !PivotEdit.IsElement(paragraph.Runs[runIndex]))
                    return paragraph.Runs[runIndex];
            }
            return null;
        }

        private static bool HasTextRun(TextParagraph paragraph)
        {
            foreach (var run in paragraph.Runs)
                if (!PivotEdit.IsElement(run)) return true;
            return false;
        }

        /// <summary>Un paragraphe qu'une suppression vient de vider garde le
        /// format de ce qu'il contenait (comme la marque de paragraphe de
        /// Word) : le prochain caractère tapé le reprend.</summary>
        private void KeepFormatIfEmptied(TextParagraph paragraph, TextRun remembered)
        {
            if (remembered == null || HasTextRun(paragraph)) return;
            SetPendingFormat(PivotEdit.CloneFormat(remembered));
        }

        /// <summary>L'état d'une bascule au point d'insertion (sans sélection).</summary>
        private bool CollapsedFlag(Func<TextRun, ParagraphStyle, bool> predicate)
        {
            if (NoteEditing) return NoteRangeHas(predicate); // la note : sa sélection, sinon toute la note (28/09)
            var paragraph = CaretParagraph;
            if (paragraph == null) return false;
            var style = _styles.Find(paragraph.StyleId);
            return predicate(ReferenceRun(paragraph) ?? new TextRun(), style);
        }

        private void ApplyToSelection(Action<TextRun> setter)
        {
            if (NoteEditing) { NoteApplyFormat(setter); return; } // la note ouverte se met en forme aussi (28/09)
            if (!HasSelection())
            {
                // Sans sélection (0.50.0) : le format devient celui du point
                // d'insertion — le prochain caractère tapé le prend, le ruban
                // le montre tout de suite. Avant, le choix était perdu et le
                // ruban revenait au style : « la police ne tient pas ».
                var paragraph = CaretParagraph;
                if (paragraph == null) return;
                var reference = ReferenceRun(paragraph);
                var pending = reference != null ? PivotEdit.CloneFormat(reference) : new TextRun();
                setter(pending);
                SetPendingFormat(pending);
                var stateHandler = SelectionStateChanged;
                if (stateHandler != null) stateHandler();
                return;
            }
            PushUndo(false);
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var from = p == pa ? oa : 0;
                var to = p == pb ? ob : PivotEdit.FlatLength(paragraph);
                PivotEdit.ApplyFormat(paragraph, from, to, setter);
                _engine.RecomposeParagraph(p);
            }
            AfterEditKeepingView(0);
        }

        private bool SelectionAll(Func<TextRun, ParagraphStyle, bool> predicate)
        {
            if (NoteEditing) return NoteRangeHas(predicate);
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            var any = false;
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var style = _styles.Find(paragraph.StyleId);
                var from = p == pa ? oa : 0;
                var to = p == pb ? ob : PivotEdit.FlatLength(paragraph);
                // Un paragraphe SANS TEXTE dans la sélection (ligne vide, tête du paragraphe suivant —
                // 30/11, Rémi : « recliquer sur l'italique ne le fait pas sauter ») ne dit rien : avant,
                // il valait « pas en italique », et la bascule remettait l'italique au lieu de l'ôter.
                if (!PivotEdit.RangeHasText(paragraph, from, to)) continue;
                any = true;
                if (!PivotEdit.RangeHas(paragraph, from, to, style, predicate)) return false;
            }
            return any;
        }

        // Les bascules valent aussi SANS sélection (0.50.0) : elles règlent
        // le format d'insertion, comme Ctrl+B avant de taper dans Word.
        public void ToggleBold()
        {
            Func<TextRun, ParagraphStyle, bool> isBold = delegate(TextRun run, ParagraphStyle style)
            { return run.Bold ?? style.Bold; };
            var allBold = HasSelection() ? SelectionAll(isBold) : CollapsedFlag(isBold);
            ApplyToSelection(delegate(TextRun run) { run.Bold = allBold ? (bool?)false : true; });
        }

        public void ToggleItalic()
        {
            Func<TextRun, ParagraphStyle, bool> isItalic = delegate(TextRun run, ParagraphStyle style)
            { return run.Italic ?? style.Italic; };
            var all = HasSelection() ? SelectionAll(isItalic) : CollapsedFlag(isItalic);
            ApplyToSelection(delegate(TextRun run) { run.Italic = all ? (bool?)false : true; });
        }

        public void ToggleUnderline()
        {
            Func<TextRun, ParagraphStyle, bool> isUnderlined = delegate(TextRun run, ParagraphStyle style)
            { return run.Underline == true; };
            var all = HasSelection() ? SelectionAll(isUnderlined) : CollapsedFlag(isUnderlined);
            ApplyToSelection(delegate(TextRun run) { run.Underline = all ? (bool?)null : true; });
        }

        /// <summary>Approche (millièmes de cadratin) ajoutée à la sélection —
        /// l'outil fin contre les veuves/orphelines tenaces.</summary>
        public void ApplyTracking(double delta)
        {
            ApplyToSelection(delegate(TextRun run)
            {
                var value = (run.Tracking ?? 0) + delta;
                run.Tracking = Math.Abs(value) < 0.01
                    ? (double?)null
                    : Math.Max(-100, Math.Min(400, value));
            });
        }

        /// <summary>Approche ABSOLUE sur la sélection (champ de valeur).</summary>
        public void SetTracking(double value)
        {
            var clamped = Math.Max(-100, Math.Min(400, value));
            ApplyToSelection(delegate(TextRun run)
            {
                run.Tracking = Math.Abs(clamped) < 0.01 ? (double?)null : clamped;
            });
        }

        /// <summary>Approche de la sélection (ou du run au caret) : valeur
        /// uniforme (0 = aucune), null = mixte.</summary>
        public double? SelectionTracking()
        {
            if (_item == null) return 0;
            int pa, oa, pb, ob;
            if (HasSelection()) OrderedSelection(out pa, out oa, out pb, out ob);
            else
            {
                pa = pb = _caretParagraph;
                oa = Math.Max(0, _caretOffset - 1);
                ob = _caretOffset;
            }
            double? found = null;
            var mixed = false;
            for (var p = pa; p <= pb && !mixed; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var offset = 0;
                foreach (var run in paragraph.Runs)
                {
                    var length = run.IsLineBreak || run.IsRule || run.ImageId != null
                        || run.FootnoteId != null ? 1 : (run.Text ?? "").Length;
                    var from = p == pa ? oa : 0;
                    var to = p == pb ? ob : int.MaxValue;
                    var overlaps = offset < to && offset + length > from;
                    offset += length;
                    if (!overlaps || run.FootnoteId != null || run.ImageId != null
                        || run.IsRule || run.IsLineBreak) continue;
                    var value = run.Tracking ?? 0;
                    if (!found.HasValue) found = value;
                    else if (Math.Abs(found.Value - value) > 0.01) { mixed = true; break; }
                }
            }
            return mixed ? (double?)null : (found ?? 0);
        }

        /// <summary>Petites majuscules (0.50.0) : bascule sur la sélection, le
        /// format d'insertion, ou la note ouverte — règle des bascules.</summary>
        public void ToggleSmallCaps()
        {
            Func<TextRun, ParagraphStyle, bool> isSmall = delegate(TextRun run, ParagraphStyle style)
            { return run.SmallCaps == true; };
            var all = HasSelection() ? SelectionAll(isSmall) : CollapsedFlag(isSmall);
            ApplyToSelection(delegate(TextRun run) { run.SmallCaps = all ? (bool?)null : true; });
        }

        /// <summary>L'état « petites majuscules » pour le ruban : vrai/faux si
        /// toute la sélection s'accorde, null si elle se mélange.</summary>
        public bool? SmallCapsState()
        {
            if (_item == null) return false;
            if (NoteEditing) return NoteRangeHas(delegate(TextRun run, ParagraphStyle style) { return run.SmallCaps == true; }); // (28/09)
            if (!HasSelection())
            {
                var paragraph = CaretParagraph;
                var reference = paragraph == null ? null : ReferenceRun(paragraph);
                return reference != null && reference.SmallCaps == true;
            }
            int pa, oa, pb, ob;
            OrderedSelection(out pa, out oa, out pb, out ob);
            bool? state = null;
            var seen = false;
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var from = p == pa ? oa : 0;
                var to = p == pb ? ob : PivotEdit.FlatLength(paragraph);
                var cursor = 0;
                foreach (var run in paragraph.Runs)
                {
                    var length = PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                    var overlaps = cursor + length > from && cursor < to;
                    cursor += length;
                    if (!overlaps || PivotEdit.IsElement(run)) continue;
                    var value = run.SmallCaps == true;
                    if (!seen) { seen = true; state = value; }
                    else if (state.HasValue && state.Value != value) return null;
                }
            }
            return state ?? false;
        }

        /// <summary>Insère un caractère spécial (tiroir du ruban, 0.50.0) : dans
        /// la note ouverte s'il y en a une, sinon au caret du texte.</summary>
        public void InsertSpecial(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            TypeText(text); // la note ouverte le reçoit par TypeText (27/09)
        }

        public void ToggleStrike()
        {
            Func<TextRun, ParagraphStyle, bool> isStruck = delegate(TextRun run, ParagraphStyle style)
            { return run.Strike == true; };
            var all = HasSelection() ? SelectionAll(isStruck) : CollapsedFlag(isStruck);
            ApplyToSelection(delegate(TextRun run) { run.Strike = all ? (bool?)null : true; });
        }

        public void ApplyFont(string family)
        {
            ApplyToSelection(delegate(TextRun run) { run.FontFamily = family; });
        }

        public void ApplyWeight(string weight) // null = Normal
        {
            ApplyToSelection(delegate(TextRun run)
            {
                run.Weight = weight;
                run.Bold = weight == null ? (bool?)false : null;
            });
        }

        public void ApplySizePx(double px)
        {
            ApplyToSelection(delegate(TextRun run) { run.FontSize = px; });
        }

        public void ApplyColor(string hex) // null = automatic
        {
            ApplyToSelection(delegate(TextRun run) { run.Color = hex; });
        }

        public void ApplyHighlight(string hex) // null = none
        {
            ApplyToSelection(delegate(TextRun run) { run.Highlight = hex; });
        }

        /// <summary>État effectif de la sélection (ou du caret) pour les
        /// bascules du ruban : gras/italique/souligné/barré, alignement et
        /// liste — la synchro qui manquait aux boutons en Composition.</summary>
        public void SelectionFlags(out bool bold, out bool italic, out bool underline,
            out bool strike, out string align, out string listKind)
        {
            bold = italic = underline = strike = false;
            align = "left";
            listKind = null;
            if (_item == null || _caretParagraph >= _item.Document.Paragraphs.Count) return;
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            var style = _styles.Find(paragraph.StyleId);
            align = paragraph.AlignOverride ?? style.Align ?? "left";
            listKind = paragraph.ListKind;
            if (HasSelection())
            {
                bold = SelectionAll(delegate(TextRun run, ParagraphStyle st)
                { return run.Bold ?? st.Bold; });
                italic = SelectionAll(delegate(TextRun run, ParagraphStyle st)
                { return run.Italic ?? st.Italic; });
                underline = SelectionAll(delegate(TextRun run, ParagraphStyle st)
                { return run.Underline == true; });
                strike = SelectionAll(delegate(TextRun run, ParagraphStyle st)
                { return run.Strike == true; });
                return;
            }
            // Sans sélection : le run sous le caret (ou juste avant — règle du
            // traitement de texte).
            var reference = RunAtCaret(paragraph);
            bold = reference != null ? (reference.Bold ?? style.Bold) : style.Bold;
            italic = reference != null ? (reference.Italic ?? style.Italic) : style.Italic;
            underline = reference != null && reference.Underline == true;
            strike = reference != null && reference.Strike == true;
        }

        /// <summary>L'état À TROIS VALEURS de la sélection pour le ruban
        /// (0.50.0) : chaque attribut vaut vrai/faux si tout le texte
        /// sélectionné s'accorde, null s'il se mélange — police et taille
        /// pareil (null = mixte, le combo se vide). Sans sélection : le run
        /// de référence au caret (format d'insertion compris), jamais mixte.</summary>
        public void SelectionFormatState(out bool? bold, out bool? italic, out bool? underline,
            out bool? strike, out string fontFamily, out double? sizePt, out bool mixedFont, out bool mixedSize)
        {
            bold = italic = underline = strike = false;
            fontFamily = null;
            sizePt = null;
            mixedFont = mixedSize = false;
            if (_item == null || _caretParagraph >= _item.Document.Paragraphs.Count) return;
            if (NoteEditing)
            {
                // La note ouverte : son style, sans options (27/09).
                NoteFormatState(out bold, out italic, out underline, out strike, out fontFamily, out sizePt);
                return;
            }
            int pa, oa, pb, ob;
            if (HasSelection()) OrderedSelection(out pa, out oa, out pb, out ob);
            else
            {
                var caretParagraph = _item.Document.Paragraphs[_caretParagraph];
                var style = _styles.Find(caretParagraph.StyleId);
                var reference = ReferenceRun(caretParagraph) ?? new TextRun();
                bold = reference.Bold ?? style.Bold;
                italic = reference.Italic ?? style.Italic;
                underline = reference.Underline == true;
                strike = reference.Strike == true;
                fontFamily = reference.FontFamily ?? style.FontFamily;
                sizePt = (reference.FontSize ?? style.FontSize) * 0.75;
                return;
            }
            var seen = false;
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var style = _styles.Find(paragraph.StyleId);
                var from = p == pa ? oa : 0;
                var to = p == pb ? ob : PivotEdit.FlatLength(paragraph);
                var cursor = 0;
                foreach (var run in paragraph.Runs)
                {
                    var length = PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                    var overlaps = cursor + length > from && cursor < to;
                    cursor += length;
                    if (!overlaps || PivotEdit.IsElement(run)) continue;
                    var runBold = run.Bold ?? style.Bold;
                    var runItalic = run.Italic ?? style.Italic;
                    var runUnderline = run.Underline == true;
                    var runStrike = run.Strike == true;
                    var runFont = run.FontFamily ?? style.FontFamily;
                    var runSize = (run.FontSize ?? style.FontSize) * 0.75;
                    if (!seen)
                    {
                        seen = true;
                        bold = runBold; italic = runItalic; underline = runUnderline; strike = runStrike;
                        fontFamily = runFont; sizePt = runSize;
                        continue;
                    }
                    if (bold.HasValue && bold.Value != runBold) bold = null;
                    if (italic.HasValue && italic.Value != runItalic) italic = null;
                    if (underline.HasValue && underline.Value != runUnderline) underline = null;
                    if (strike.HasValue && strike.Value != runStrike) strike = null;
                    if (!mixedFont && !string.Equals(fontFamily, runFont, StringComparison.OrdinalIgnoreCase)) { mixedFont = true; fontFamily = null; }
                    if (!mixedSize && sizePt.HasValue && Math.Abs(sizePt.Value - runSize) > 0.05) { mixedSize = true; sizePt = null; }
                }
            }
            if (!seen)
            {
                // Une sélection sans texte (éléments seuls) : le style du
                // paragraphe du caret.
                var style = _styles.Find(_item.Document.Paragraphs[_caretParagraph].StyleId);
                bold = style.Bold; italic = style.Italic;
                fontFamily = style.FontFamily;
                sizePt = style.FontSize * 0.75;
            }
        }

        private TextRun RunAtCaret(TextParagraph paragraph)
        {
            int runIndex, inner;
            PivotEdit.Locate(paragraph, _caretOffset, out runIndex, out inner);
            if (inner == 0 && _caretOffset > 0)
                PivotEdit.Locate(paragraph, _caretOffset - 1, out runIndex, out inner);
            if (runIndex >= paragraph.Runs.Count) return null;
            var run = paragraph.Runs[runIndex];
            return PivotEdit.IsElement(run) ? null : run;
        }

        // ============================================================= révision

        /// <summary>Ancre une annotation sur la sélection — ou sur l'image
        /// sélectionnée (0.50.0). Faux sans l'une ni l'autre.</summary>
        public bool AnnotateSelection(string id)
        {
            if (_selectedImage != null) return AnnotateSelectedImage(id);
            if (!HasSelection()) return false;
            ApplyToSelection(delegate(TextRun run) { run.AnnotationId = id; });
            return true;
        }

        /// <summary>« Ne pas corriger » : bascule NoProof sur la sélection —
        /// tout-marqué → démarque, sinon marque tout (règle des bascules).
        /// Rend faux sans sélection (le ruban informe l'utilisateur).</summary>
        public bool ToggleNoProofSelection()
        {
            if (!HasSelection()) return false;
            var all = SelectionAll(delegate(TextRun run, ParagraphStyle style)
            { return run.NoProof; });
            ApplyToSelection(delegate(TextRun run) { run.NoProof = !all; });
            return true;
        }

        // ============================================================ correction

        // Les signalements affichés (posés par EditorView après chaque passe
        // du pilote) — la composition porte l'index par paragraphe du rendu.
        private List<Correction.Finding> _findings;

        /// <summary>« Ignorer ici » / « Ignorer dans ce projet » choisis au
        /// menu contextuel — le pilote (EditorView) applique et relance.</summary>
        public event Action<Correction.Finding> FindingIgnoreHere;
        public event Action<Correction.Finding> FindingIgnoreProject;
        /// <summary>« Ignorer cette règle » — grammatical seulement (batch 29).</summary>
        public event Action<Correction.Finding> FindingIgnoreRule;

        /// <summary>« Ajouter au dictionnaire » (batch 27, lot D) —
        /// portée : true = projet, false = partout.</summary>
        public event Action<Correction.Finding, bool> FindingLearn;

        /// <summary>Les suggestions d'un signalement, calculées À LA DEMANDE
        /// (jamais pendant la passe — posé par EditorView, cache côté
        /// vérificateur). Null : les suggestions portées par le signalement
        /// font foi.</summary>
        public Func<Correction.Finding, List<string>> SuggestionProvider;

        /// <summary>Les synonymes d'un mot tel qu'écrit (batch 44), posé par
        /// EditorView : la réponse PRÊTE, en attente, ou une notice —
        /// RefreshSynonyms remplira le sous-menu ouvert à l'arrivée.</summary>
        public Func<string, Correction.Grammalecte.SynonymAnswer> SynonymLookup;

        /// <summary>Le sous-menu « Synonymes » et ce qu'il vise.</summary>
        private sealed class SynonymTarget
        {
            public MenuItem Menu;
            public string Word;
            public int Paragraph, Start, Length;
        }
        private SynonymTarget _openSynonyms; // le sous-menu ouvert, s'il y en a un

        /// <summary>Les synonymes de ce mot viennent d'arriver : le sous-menu
        /// ouvert qui les attendait se remplit (sur le fil UI) — un autre
        /// mot ne le touche pas.</summary>
        public void RefreshSynonyms(string word)
        {
            var target = _openSynonyms;
            if (target == null || target.Word != word) return;
            FillSynonymMenu(target);
        }

        private void FillSynonymMenu(SynonymTarget target)
        {
            var lookup = SynonymLookup;
            var answer = lookup != null ? lookup(target.Word) : null;
            target.Menu.Items.Clear();
            if (answer == null || answer.Pending)
            {
                target.Menu.Items.Add(new MenuItem { Header = "Recherche…", IsEnabled = false });
                return;
            }
            if (answer.Words.Count == 0)
            {
                target.Menu.Items.Add(new MenuItem
                {
                    Header = answer.Notice.Length > 0 ? answer.Notice : "Aucun synonyme connu",
                    IsEnabled = false
                });
                return;
            }
            // PLUSIEURS NATURES (30/11, Rémi : « répondant », le nom et le verbe) : un sous-menu par
            // nature. Une seule : la liste, comme avant.
            if (answer.Groups != null && answer.Groups.Count > 1)
            {
                foreach (var group in answer.Groups)
                {
                    var nature = new MenuItem { Header = group.Pos, Tag = "menu-synonym-nature" };
                    foreach (var candidate in group.Words) nature.Items.Add(SynonymItem(target, candidate));
                    target.Menu.Items.Add(nature);
                }
                return;
            }
            foreach (var candidate in answer.Words) target.Menu.Items.Add(SynonymItem(target, candidate));
        }

        private MenuItem SynonymItem(SynonymTarget target, string candidate)
        {
            var replacement = Correction.Typography.KeepCase(target.Word, candidate);
            var item = new MenuItem { Header = replacement, Tag = "menu-synonym" };
            item.Click += delegate
            {
                ReplaceRange(target.Paragraph, target.Start, target.Length, replacement);
            };
            return item;
        }

        /// <summary>Affiche ces signalements (ondulés). Liste triée par le
        /// pilote ; null ou vide = plus rien à l'écran.</summary>
        public void SetFindings(List<Correction.Finding> findings)
        {
            _findings = findings;
            var composition = _engine == null ? null : _engine.Current;
            if (composition == null) return;
            if (findings == null || findings.Count == 0)
                composition.ScreenFindings = null;
            else
            {
                var byParagraph = new Dictionary<int, List<Correction.Finding>>();
                foreach (var finding in findings)
                {
                    List<Correction.Finding> list;
                    if (!byParagraph.TryGetValue(finding.ParagraphIndex, out list))
                    {
                        list = new List<Correction.Finding>();
                        byParagraph[finding.ParagraphIndex] = list;
                    }
                    list.Add(finding);
                }
                composition.ScreenFindings = byParagraph;
            }
            for (var k = 0; k < _pages.Children.Count; k++) PageAt(k).InvalidateVisual();
        }

        /// <summary>Sélectionne une plage plate et l'amène à l'écran (même
        /// mécanique que GoToAnnotation) — signalements ET résultats de
        /// recherche passent par là.</summary>
        /// <summary>La sélection ordonnée (début puis fin), faux sans
        /// sélection — la barre de recherche s'en sert pour « occurrence
        /// précédente » (hotfix 1.0.3-a).</summary>
        public bool SelectionBounds(out int pa, out int oa, out int pb, out int ob)
        {
            pa = oa = pb = ob = 0;
            if (!HasSelection()) return false;
            OrderedSelection(out pa, out oa, out pb, out ob);
            return true;
        }

        public void SelectRange(int paragraphIndex, int start, int end)
        {
            if (_item == null
                || paragraphIndex >= _item.Document.Paragraphs.Count) return;
            var paragraph = _item.Document.Paragraphs[paragraphIndex];
            var flatLength = PivotEdit.FlatLength(paragraph);
            _anchorParagraph = paragraphIndex;
            _anchorOffset = Math.Min(start, flatLength);
            _caretParagraph = paragraphIndex;
            _caretOffset = Math.Min(end, flatLength);
            _caretDesiredX = -1;
            UpdateCaretVisual();
            Focus();
        }

        /// <summary>Sélectionne la plage d'un signalement.</summary>
        public void GoToFinding(Correction.Finding finding)
        {
            SelectRange(finding.ParagraphIndex, finding.Start, finding.End);
        }

        // ---------------------------------------------- bulles portées (B.4)

        /// <summary>La couche des bulles d'annotation, dans la colonne (elle
        /// suit le zoom et le défilement) — EditorView la peuple, la vue ne
        /// fait que fournir la géométrie.</summary>
        public Canvas AnnotationBubbleLayer { get { return _bubbleLayer; } }

        /// <summary>Le bord droit des pages dans la colonne (les bulles se
        /// posent au-delà), 0 sans composition.</summary>
        public double PagesRightX()
        {
            var composition = _engine == null ? null : _engine.Current;
            return composition == null ? 0 : composition.PageWidthPx;
        }

        /// <summary>Les ordonnées de TOUTES les annotations en une traversée (29/11/2026) : poser les
        /// bulles demandait AnnotationAnchorY une par une — chaque appel reparcourait les paragraphes
        /// puis toutes les lignes de toutes les pages (40 annotations sur 250 pages : 20 ms par pose).
        /// Mêmes valeurs qu'AnnotationAnchorY ; une annotation sans ancre n'y figure pas.</summary>
        public Dictionary<string, double> AnnotationAnchorYs()
        {
            var result = new Dictionary<string, double>(StringComparer.Ordinal);
            var composition = _engine == null ? null : _engine.Current;
            if (_item == null || composition == null) return result;
            // Le début de chaque annotation : son premier run, dans l'ordre du texte.
            var starts = new Dictionary<int, List<KeyValuePair<string, int>>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var p = 0; p < _item.Document.Paragraphs.Count; p++)
            {
                var cursor = 0;
                foreach (var run in _item.Document.Paragraphs[p].Runs)
                {
                    if (run.AnnotationId != null && seen.Add(run.AnnotationId))
                    {
                        // Une image annotée : la bulle à la hauteur de l'image — le chemin d'origine, rare.
                        if (run.ImageId != null) result[run.AnnotationId] = AnnotationAnchorY(run.AnnotationId);
                        else
                        {
                            List<KeyValuePair<string, int>> list;
                            if (!starts.TryGetValue(p, out list)) starts[p] = list = new List<KeyValuePair<string, int>>();
                            list.Add(new KeyValuePair<string, int>(run.AnnotationId, cursor));
                        }
                    }
                    cursor += PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                }
            }
            if (starts.Count == 0) return result;
            var first = new Dictionary<int, double>(); // la première ligne du paragraphe : le repli
            for (var pageIndex = 0; pageIndex < composition.Pages.Count; pageIndex++)
            {
                var pageTop = -1.0;
                foreach (var placed in composition.Pages[pageIndex].Lines)
                {
                    List<KeyValuePair<string, int>> list;
                    if (!starts.TryGetValue(placed.ParagraphIndex, out list)) continue;
                    if (pageTop < 0) pageTop = PageTop(pageIndex);
                    var line = placed.Line;
                    if (!first.ContainsKey(placed.ParagraphIndex)) first[placed.ParagraphIndex] = pageTop + placed.Y;
                    foreach (var pair in list)
                        if (!result.ContainsKey(pair.Key) && pair.Value >= line.Start && pair.Value < Math.Max(line.Start + 1, line.End))
                            result[pair.Key] = pageTop + placed.Y;
                }
            }
            foreach (var entry in starts)
                foreach (var pair in entry.Value)
                {
                    double y;
                    if (!result.ContainsKey(pair.Key) && first.TryGetValue(entry.Key, out y)) result[pair.Key] = y;
                }
            return result;
        }

        /// <summary>Ordonnée, dans la colonne, de la ligne composée qui porte
        /// le DÉBUT du passage d'une annotation — ou -1 (annotation orpheline,
        /// composition absente).</summary>
        public double AnnotationAnchorY(string id)
        {
            var composition = _engine == null ? null : _engine.Current;
            if (_item == null || composition == null) return -1;
            for (var p = 0; p < _item.Document.Paragraphs.Count; p++)
            {
                var cursor = 0;
                var start = -1;
                foreach (var run in _item.Document.Paragraphs[p].Runs)
                {
                    var length = PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                    if (run.AnnotationId == id) { start = cursor; break; }
                    cursor += length;
                }
                if (start < 0) continue;
                // Une image annotée (0.50.0) : la bulle à la hauteur de l'image.
                int imagePage;
                var placedImage = FindPlacedImage(RunAtFlat(_item.Document.Paragraphs[p], start), out imagePage);
                if (placedImage != null) return PageTop(imagePage) + placedImage.Rect.Y;
                double firstOfParagraph = -1;
                for (var pageIndex = 0; pageIndex < composition.Pages.Count; pageIndex++)
                    foreach (var placed in composition.Pages[pageIndex].Lines)
                    {
                        if (placed.ParagraphIndex != p) continue;
                        var line = placed.Line;
                        if (firstOfParagraph < 0)
                            firstOfParagraph = PageTop(pageIndex) + placed.Y;
                        if (start >= line.Start && start < Math.Max(line.Start + 1, line.End))
                            return PageTop(pageIndex) + placed.Y;
                    }
                return firstOfParagraph; // repli : la première ligne du paragraphe
            }
            return -1;
        }

        /// <summary>Remplace une plage plate par un texte — une édition
        /// normale (undo, recomposition, projet sale). Le remplacement de la
        /// recherche pivot passe par là.</summary>
        public void ReplaceRange(int paragraphIndex, int start, int length, string text)
        {
            if (ReadOnly || _item == null
                || paragraphIndex >= _item.Document.Paragraphs.Count) return;
            var paragraph = _item.Document.Paragraphs[paragraphIndex];
            if (start + length > PivotEdit.FlatLength(paragraph)) return; // périmé
            PushUndo(false);
            PivotEdit.ReplaceText(paragraph, start, start + length, text); // garde le format (b37)
            _engine.RecomposeParagraph(paragraphIndex);
            _caretParagraph = paragraphIndex;
            _caretOffset = start + (text == null ? 0 : text.Length);
            ClearSelection();
            AfterEdit(0);
        }

        /// <summary>La position du caret (navigation des signalements).</summary>
        public void CaretLocation(out int paragraph, out int offset)
        {
            paragraph = _caretParagraph;
            offset = _caretOffset;
        }

        /// <summary>Remplace la plage d'un signalement par une suggestion.
        /// Public : le panneau Correction (EditorView) applique en un clic.</summary>
        public void ApplySuggestion(Correction.Finding finding, string suggestion)
        {
            ReplaceRange(finding.ParagraphIndex, finding.Start, finding.Length, suggestion);
        }

        /// <summary>« Tout remplacer » de la recherche pivot : UNE étape
        /// d'annulation pour toute la passe, remplacements à REBOURS (les
        /// offsets des matchs précédents restent justes), recomposition des
        /// seuls paragraphes touchés.</summary>
        public int ReplaceAll(List<PivotSearch.Match> matches, string text)
        {
            if (_item == null || matches == null || matches.Count == 0) return 0;
            PushUndo(false);
            var count = 0;
            var touched = new HashSet<int>();
            for (var i = matches.Count - 1; i >= 0; i--)
            {
                var match = matches[i];
                if (match.ParagraphIndex >= _item.Document.Paragraphs.Count) continue;
                var paragraph = _item.Document.Paragraphs[match.ParagraphIndex];
                if (match.Start + match.Length > PivotEdit.FlatLength(paragraph)) continue;
                PivotEdit.ReplaceText(paragraph, match.Start, match.Start + match.Length, text); // garde le format (b37)
                touched.Add(match.ParagraphIndex);
                count++;
            }
            foreach (var index in touched)
                _engine.RecomposeParagraph(index);
            ClampCaret();
            ClearSelection();
            AfterEdit(0);
            return count;
        }

        /// <summary>Caractères d'impression (batch 35) : le drapeau du
        /// dessinateur, puis chaque page se redessine.</summary>
        public void SetFormattingMarks(bool visible)
        {
            ComposedRenderer.ShowMarks = visible;
            for (var k = 0; k < _pages.Children.Count; k++) PageAt(k).InvalidateVisual();
        }

        /// <summary>Lignes lâches (09/10) : le drapeau du dessinateur, puis
        /// chaque page se redessine.</summary>
        public void SetLooseLines(bool visible)
        {
            ComposedRenderer.ShowLooseLines = visible;
            RedrawPages();
        }

        /// <summary>Redessine les pages sans recomposer (les marqueurs de
        /// veuves et d'orphelines montrés ou cachés, 29/10).</summary>
        public void RedrawPages()
        {
            for (var k = 0; k < _pages.Children.Count; k++) PageAt(k).InvalidateVisual();
        }

        /// <summary>Remplace tous les paragraphes (la passe typographique,
        /// batch 34) : un cran d'annulation, recomposition intégrale.</summary>
        public void ReplaceParagraphs(List<TextParagraph> paragraphs)
        {
            if (ReadOnly || _item == null || paragraphs == null) return;
            PushUndo(false);
            _item.Document.Paragraphs.Clear();
            _item.Document.Paragraphs.AddRange(paragraphs);
            if (_item.Document.Paragraphs.Count == 0) _item.Document.Paragraphs.Add(new TextParagraph());
            _engine.ComposeAll();
            RebuildPages();
            ClampCaret();
            ClearSelection();
            AfterEdit(0);
        }

        /// <summary>Les signalements sous un offset donné (menu contextuel).</summary>
        private List<Correction.Finding> FindingsAt(int paragraph, int offset)
        {
            var result = new List<Correction.Finding>();
            if (_findings == null) return result;
            foreach (var finding in _findings)
                if (finding.ParagraphIndex == paragraph
                    && offset >= finding.Start && offset <= finding.End)
                    result.Add(finding);
            return result;
        }

        /// <summary>L'annotation portée par le caret (le run sous lui, sinon
        /// celui juste avant — règle du traitement de texte), ou null.</summary>
        public string AnnotationAtCaret()
        {
            if (_item == null || _caretParagraph >= _item.Document.Paragraphs.Count) return null;
            if (_selectedImage != null) return _selectedImage.AnnotationId; // l'image sélectionnée (0.50.0)
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            int runIndex, inner;
            PivotEdit.Locate(paragraph, _caretOffset, out runIndex, out inner);
            if (runIndex < paragraph.Runs.Count && paragraph.Runs[runIndex].AnnotationId != null)
                return paragraph.Runs[runIndex].AnnotationId;
            if (inner == 0 && _caretOffset > 0)
            {
                PivotEdit.Locate(paragraph, _caretOffset - 1, out runIndex, out inner);
                if (runIndex < paragraph.Runs.Count)
                    return paragraph.Runs[runIndex].AnnotationId;
            }
            return null;
        }

        /// <summary>Sélectionne le passage d'une annotation et l'amène à
        /// l'écran. Faux si l'ancre a disparu.</summary>
        public bool GoToAnnotation(string id)
        {
            if (_item == null) return false;
            for (var p = 0; p < _item.Document.Paragraphs.Count; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var cursor = 0;
                var start = -1;
                var end = -1;
                foreach (var run in paragraph.Runs)
                {
                    var length = PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                    if (run.AnnotationId == id)
                    {
                        // Une image annotée (0.50.0) : on la sélectionne, elle.
                        if (run.ImageId != null && start < 0 && SelectImageRun(run)) return true;
                        if (start < 0) start = cursor;
                        end = cursor + length;
                    }
                    cursor += length;
                }
                if (start < 0) continue;
                DeselectImage(false);
                _anchorParagraph = p;
                _anchorOffset = start;
                _caretParagraph = p;
                _caretOffset = end;
                _caretDesiredX = -1;
                UpdateCaretVisual();
                return true;
            }
            return false;
        }

        /// <summary>Efface l'ancre d'une annotation dans tout le document
        /// (suppression de l'annotation) et recompose les paragraphes touchés.</summary>
        public void ClearAnnotation(string id)
        {
            if (_item == null) return;
            PushUndo(false);
            for (var p = 0; p < _item.Document.Paragraphs.Count; p++)
            {
                var touched = false;
                foreach (var run in _item.Document.Paragraphs[p].Runs)
                    if (run.AnnotationId == id) { run.AnnotationId = null; touched = true; }
                if (touched) _engine.RecomposeParagraph(p);
            }
            // La vue reste où elle est (30/11, Rémi : « la page saute à la position du caret ») : la
            // bulle qu'on supprime est rarement à côté du curseur.
            AfterEditKeepingView(0);
        }

        /// <summary>Recompose les paragraphes porteurs d'une annotation (la
        /// teinte suit l'état résolu/actif).</summary>
        public void RefreshAnnotation(string id)
        {
            if (_item == null || _engine == null) return;
            for (var p = 0; p < _item.Document.Paragraphs.Count; p++)
                foreach (var run in _item.Document.Paragraphs[p].Runs)
                    if (run.AnnotationId == id)
                    {
                        _engine.RecomposeParagraph(p);
                        break;
                    }
            AfterEdit(0);
        }

        /// <summary>Applique un style aux paragraphes de la sélection — et
        /// EFFACE leurs écarts locaux (alignement, décalage, alinéa) : le
        /// style reprend la main, comme dans InDesign (22/09).</summary>
        public void ApplyStyle(string styleId)
        {
            if (NoteEditing) return; // une note a son style, le combo ne change pas le texte derrière elle
            PushUndo(false);
            int pa, pb;
            if (HasSelection())
            {
                int oa, ob;
                OrderedSelection(out pa, out oa, out pb, out ob);
            }
            else { pa = _caretParagraph; pb = _caretParagraph; }
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                paragraph.StyleId = styleId;
                paragraph.AlignOverride = null;
                paragraph.Indent = null;
                paragraph.FirstIndent = null;
                // Les écarts de CARACTÈRE que le style définit (police, taille,
                // graisse) tombent aussi (0.50.0) : le style reprend la main,
                // « Corps + » redevient « Corps ». Gras, italique, souligné,
                // couleur — l'emphase — restent.
                foreach (var run in paragraph.Runs)
                {
                    run.FontFamily = null;
                    run.FontSize = null;
                    run.Weight = null;
                }
                _engine.RecomposeParagraph(p);
            }
            _pendingFormat = null;
            AfterEditKeepingView(0);
        }

        /// <summary>Repose sur le paragraphe du caret les écarts locaux qu'un
        /// ApplyStyle vient d'effacer (la suite d'un paragraphe coupé par un
        /// séparateur, revue 22/09). Même cran d'annulation.</summary>
        public void RestoreOverrides(string align, double? indent, double? firstIndent)
        {
            if (_item == null || (align == null && !indent.HasValue && !firstIndent.HasValue)) return;
            if (_caretParagraph < 0 || _caretParagraph >= _item.Document.Paragraphs.Count) return;
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            paragraph.AlignOverride = align;
            paragraph.Indent = indent;
            paragraph.FirstIndent = firstIndent;
            _engine.RecomposeParagraph(_caretParagraph);
            AfterEdit(0);
        }

        /// <summary>Le paragraphe du caret (null hors document).</summary>
        public TextParagraph CaretParagraph
        {
            get
            {
                if (_item == null || _item.Document == null || _caretParagraph >= _item.Document.Paragraphs.Count) return null;
                return _item.Document.Paragraphs[_caretParagraph];
            }
        }

        /// <summary>Un paragraphe qui s'écarte de son style : alignement,
        /// décalage ou alinéa posés à la main — le « + » du ruban (22/09).</summary>
        public static bool HasOverrides(TextParagraph paragraph)
        {
            return paragraph != null && (paragraph.AlignOverride != null || paragraph.Indent.HasValue || paragraph.FirstIndent.HasValue);
        }

        /// <summary>Le « + » du ruban (0.50.0) : les écarts du paragraphe, ou
        /// une police, une taille ou une graisse posées à la main au point
        /// d'insertion (format d'insertion compris). Resélectionner le style
        /// efface tout ça.</summary>
        public bool CaretHasOverrides()
        {
            if (NoteEditing) return false; // la note suit son style, pas de « + »
            var paragraph = CaretParagraph;
            if (HasOverrides(paragraph)) return true;
            if (paragraph == null) return false;
            var reference = ReferenceRun(paragraph);
            return reference != null
                && (reference.FontFamily != null || reference.FontSize.HasValue || reference.Weight != null);
        }

        public void ApplyList(string kind) // "bullet" | "number" | null, toggles
        {
            if (NoteEditing) return; // (28/09)
            PushUndo(false);
            int pa, pb;
            if (HasSelection())
            {
                int oa, ob;
                OrderedSelection(out pa, out oa, out pb, out ob);
            }
            else { pa = _caretParagraph; pb = _caretParagraph; }
            var allAlready = true;
            for (var p = pa; p <= pb; p++)
                if (_item.Document.Paragraphs[p].ListKind != kind) allAlready = false;
            for (var p = pa; p <= pb; p++)
            {
                _item.Document.Paragraphs[p].ListKind = allAlready ? null : kind;
                if (allAlready) _item.Document.Paragraphs[p].ListLevel = 0; // la liste retirée oublie son niveau
                _engine.RecomposeParagraph(p);
            }
            AfterEditKeepingView(0);
        }

        /// <summary>Le NIVEAU des articles de liste au caret ou dans la
        /// sélection (15/10) : +1 = sous-puce (« ◦ », « a. »), −1 = remonte.
        /// Faux si aucun paragraphe visé n'est une liste, ou si rien ne peut
        /// bouger (premier niveau remonté, dernier niveau descendu).</summary>
        public bool ChangeListLevel(int delta)
        {
            if (NoteEditing || ReadOnly || _item == null) return false;
            int pa, pb;
            if (HasSelection())
            {
                int oa, ob;
                OrderedSelection(out pa, out oa, out pb, out ob);
            }
            else { pa = _caretParagraph; pb = _caretParagraph; }
            var movable = false;
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                if (paragraph.ListKind == null) continue;
                var next = Math.Max(0, Math.Min(TextParagraph.MaxListLevel, paragraph.ListLevel + delta));
                if (next != paragraph.ListLevel) movable = true;
            }
            if (!movable) return false;
            PushUndo(false);
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                if (paragraph.ListKind == null) continue;
                paragraph.ListLevel = Math.Max(0, Math.Min(TextParagraph.MaxListLevel, paragraph.ListLevel + delta));
                _engine.RecomposeParagraph(p);
            }
            AfterEditKeepingView(0);
            return true;
        }

        /// <summary>Retour arrière en tête d'un article, ou Entrée sur un
        /// article vide (15/10, règle de Word) : un niveau en moins, et au
        /// premier niveau la liste s'en va — le paragraphe reste, redevenu
        /// ordinaire. Faux si le caret n'est pas en tête d'une liste.</summary>
        private bool LeaveListStep()
        {
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            if (paragraph.ListKind == null) return false;
            if (paragraph.ListLevel > 0) paragraph.ListLevel--;
            else { paragraph.ListKind = null; paragraph.ListLevel = 0; }
            _caretOffset = 0;
            AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
            return true;
        }

        public void InsertElementAtCaret(TextRun element)
        {
            PushUndo(false);
            DeleteSelectionIfAny();
            PivotEdit.InsertElement(_item.Document.Paragraphs[_caretParagraph],
                _caretOffset, element);
            _caretOffset++;
            AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
        }

        public void InsertFootnoteAtCaret()
        {
            PushUndo(false);
            DeleteSelectionIfAny();
            var note = new Footnote();
            _item.Document.Footnotes.Add(note);
            PivotEdit.InsertElement(_item.Document.Paragraphs[_caretParagraph],
                _caretOffset, new TextRun { FootnoteId = note.Id });
            _caretOffset++;
            AfterEdit(_engine.RecomposeParagraph(_caretParagraph));
        }

        /// <summary>Caret paragraph and offset, exposed for the shell.</summary>
        public void GetCaret(out int paragraph, out int offset)
        {
            paragraph = _caretParagraph;
            offset = _caretOffset;
        }

        /// <summary>Font family at the caret (run override, else style).</summary>
        /// <summary>Style id, font family and size (pt) at the caret — feeds
        /// the ribbon combos in Composition mode.</summary>
        public void CaretFormat(out string styleId, out string fontFamily, out double sizePt)
        {
            styleId = "body";
            fontFamily = null;
            sizePt = 12;
            if (_item == null || _caretParagraph >= _item.Document.Paragraphs.Count) return;
            if (NoteEditing)
            {
                // La note ouverte : son style, la police et la taille de sa
                // sélection (correctif 0.50.0 — le ruban disait « Corps »).
                var noteStyle = _styles.FootnoteStyle();
                styleId = StyleSheet.FootnoteId;
                fontFamily = noteStyle.FontFamily;
                sizePt = noteStyle.FontSize * 0.75;
                return;
            }
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            var style = _styles.Find(paragraph.StyleId);
            styleId = style.Id;
            fontFamily = style.FontFamily;
            var sizePx = style.FontSize;
            // Le format d'insertion prime (0.50.0) : le ruban montre la police
            // qu'on vient de choisir, pas celle du caractère d'avant.
            var run = ReferenceRun(paragraph);
            if (run != null)
            {
                if (run.FontFamily != null) fontFamily = run.FontFamily;
                if (run.FontSize.HasValue) sizePx = run.FontSize.Value;
            }
            sizePt = sizePx * 0.75;
        }

        public string GetCaretFontFamily()
        {
            if (_item == null) return null;
            var paragraph = _item.Document.Paragraphs[_caretParagraph];
            var style = _styles.Find(paragraph.StyleId);
            var run = ReferenceRun(paragraph);
            return run != null && run.FontFamily != null ? run.FontFamily : style.FontFamily;
        }

        /// <summary>Weight of the selection (caret char when collapsed):
        /// null = Normal, a weight name, or "mixed".</summary>
        public string GetSelectionWeightName()
        {
            if (_item == null) return "mixed";
            int pa, oa, pb, ob;
            if (HasSelection()) OrderedSelection(out pa, out oa, out pb, out ob);
            else
            {
                var pending = PendingFormat();
                if (pending != null)
                {
                    var pendingStyle = _styles.Find(_item.Document.Paragraphs[_caretParagraph].StyleId);
                    return pending.Weight ?? ((pending.Bold ?? pendingStyle.Bold) ? "Bold" : null);
                }
                pa = _caretParagraph;
                pb = _caretParagraph;
                oa = Math.Max(0, _caretOffset - 1);
                ob = _caretOffset;
            }
            var found = "unset";
            for (var p = pa; p <= pb; p++)
            {
                var paragraph = _item.Document.Paragraphs[p];
                var style = _styles.Find(paragraph.StyleId);
                var from = p == pa ? oa : 0;
                var to = p == pb ? ob : PivotEdit.FlatLength(paragraph);
                var cursor = 0;
                foreach (var run in paragraph.Runs)
                {
                    var length = PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                    if (cursor + length > from && cursor < to && !PivotEdit.IsElement(run))
                    {
                        var name = run.Weight ?? ((run.Bold ?? style.Bold) ? "Bold" : null);
                        if (found == "unset") found = name;
                        else if (found != name) return "mixed";
                    }
                    cursor += length;
                }
            }
            return found == "unset" ? null : found;
        }
    }
}
