using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Print
{
    /// <summary>One positioned drawing piece of a composed line. Coordinates
    /// are line-relative: X across the text column, Y a baseline shift
    /// (superscripts). Each piece knows its source range in the paragraph's
    /// flat text, and the cumulative right edge of every character, so the
    /// editing caret can be placed to the pixel.
    ///
    /// Portage Avalonia (P0) : la pièce ne porte plus de GlyphRun ni de
    /// FormattedText WPF — une face (FaceInfo), des index de glyphes et leurs
    /// avances finales, ou le texte d'un repli mesuré par la plate-forme. Le
    /// rendu bâtit ses objets natifs à la demande et les gare dans NativeCache.</summary>
    public class ComposedPiece
    {
        public FaceInfo Face;         // la face (null : espace, filet, ancre)
        public double EmSize;         // le corps de la pièce (px)
        public string Text;           // le texte rendu (glyphes ou repli)
        public ushort[] GlyphIndices; // null = repli (texte hors police, ou sans moteur)
        public double[] Advances;     // avances FINALES px, approche, crénage et interlettrage inclus
        /// <summary>Le nombre de caractères du texte que chaque glyphe porte
        /// (20/11) : 2 ou 3 pour une ligature, 1 sinon. Null = un glyphe par
        /// caractère, comme avant le façonnage.</summary>
        public byte[] GlyphChars;
        public double FallbackWidth, FallbackHeight, FallbackBaseline; // la mesure du repli
        /// <summary>L'objet de dessin natif du rendu (GlyphRun, FormattedText…),
        /// posé par lui ; remis à null par le compositeur quand les avances
        /// changent (justification).</summary>
        public object NativeCache;
        /// <summary>Une copie de la pièce (lot D) : la même, à décaler dans sa colonne.</summary>
        public ComposedPiece Clone() { return (ComposedPiece)MemberwiseClone(); }
        public Pos Origin;           // line-relative (x, baseline shift)
        public double ScaleX = 1.0;  // glyph scaling (justification)
        public Ink Ink = Ink.Black;
        public InkRole InkRole;      // Faint / Accent : le rendu écran suit le thème en direct
        public Box Rect;             // rules, line-relative
        public bool IsRule;

        /// <summary>La pièce porte des glyphes adressables.</summary>
        public bool IsGlyphs { get { return GlyphIndices != null; } }
        /// <summary>La pièce est un texte rendu en repli par la plate-forme.</summary>
        public bool IsFallback { get { return GlyphIndices == null && Text != null && Face != null; } }
        /// <summary>Du texte dessiné (glyphes ou repli).</summary>
        public bool HasText { get { return IsGlyphs || IsFallback; } }
        // L'ANCRE d'une image (0.50.0) : une pièce sans largeur ni glyphe qui
        // occupe l'offset plat du run image — l'image elle-même est posée par
        // la pagination (ComposedPageLayout.Images), pas dans la ligne.
        public bool IsAnchor;
        public TextRun AnchorRun;
        public bool IsSpace;         // invisible, occupies width
        /// <summary>UNE TABULATION DE CONDUITE (2.1.0, 28/12) : cet espace pousse
        /// la suite de la ligne au bord droit ; Leader est le motif qui remplit
        /// l'écart (vide = un blanc), LeaderFace la face qui le dessine. Null
        /// pour un espace ordinaire.</summary>
        public string Leader;
        public FaceInfo LeaderFace;
        public double SpaceWidth;    // spaces only (justified width included)
        public double SpaceNatural;  // pre-trim width — the caret advances past
                                     // a trailing space even though alignment
                                     // ignores it (Word behavior)

        public int SourceStart = -1; // flat offset in the paragraph, -1 = decoration
        public int SourceLength;
        public double[] CharRights;  // cumulative right x, piece-relative, per source char

        // Text decorations, carried through to every renderer (screen, print,
        // PDF): underline/strike drawn over the text, highlight behind it.
        public bool Underline, Strike;
        public Ink? Highlight;       // null = pas de surlignage
        public HighlightRole HighlightRole;
        public double FontSizePx;    // decoration geometry (spaces included)

        /// <summary>Visual advance of the piece (justified, scaled).</summary>
        public double VisualWidth()
        {
            if (IsSpace) return SpaceWidth;
            if (GlyphIndices != null)
            {
                double width = 0;
                foreach (var advance in Advances) width += advance;
                return width * ScaleX;
            }
            if (IsFallback)
                return FallbackWidth * ScaleX;
            return Rect.Width;
        }
    }

    /// <summary>A composed line: pieces, metrics, and the flat range
    /// [Start, End) of the paragraph it covers.</summary>
    public class ComposedLine
    {
        public List<ComposedPiece> Pieces = new List<ComposedPiece>();
        public double Height;
        public double Ascent;
        public int Start, End;
        public bool EndsParagraph;
        public bool Hyphenated;
        public bool ForcedBreak; // Shift+Enter ended this line
        /// <summary>L'abscisse de DÉPART de la ligne depuis la marge gauche
        /// (15/10, 1.0.6) : alinéa, retrait de liste, centrage compris. Une
        /// ligne vide n'a aucune pièce — sans cela le caret d'un paragraphe
        /// vide tombait contre la marge, l'alinéa oublié.</summary>
        public double X;
        // Ligne LÂCHE (09/10) : justifiée au-delà des tolérances du style, le
        // déversoir d'urgence a gonflé ses espaces — LooseRatio = largeur
        // finale d'un espace / sa largeur naturelle (1,0 = juste). Loose dès
        // LooseSpaceRatio — des espaces au moins DOUBLÉS : à 1,5, un chapitre
        // de Rémi sortait un quart de ses lignes, le signal se noyait ; à 2,
        // ce sont les trous qui sautent aux yeux. L'écran la signale, jamais
        // le papier.
        public bool Loose;
        public double LooseRatio = 1.0;
        public const double LooseSpaceRatio = 2.0;

        /// <summary>La même ligne, décalée de <paramref name="x"/> (lot D,
        /// 05/12) : une ligne composée une fois, posée dans une colonne qui
        /// n'est pas la première. Les pièces sont copiées — celles de la ligne
        /// d'origine ne bougent pas.</summary>
        public ComposedLine Shifted(double x)
        {
            var copy = (ComposedLine)MemberwiseClone();
            copy.X = X + x;
            copy.Pieces = new List<ComposedPiece>(Pieces.Count);
            foreach (var piece in Pieces)
            {
                var twin = piece.Clone();
                twin.NativeCache = null;
                twin.Origin = new Pos(piece.Origin.X + x, piece.Origin.Y);
                if (piece.IsRule)
                    twin.Rect = new Box(piece.Rect.X + x, piece.Rect.Y, piece.Rect.Width, piece.Rect.Height);
                copy.Pieces.Add(twin);
            }
            return copy;
        }
    }

    /// <summary>A paragraph fully composed into lines (page-agnostic).</summary>
    public class ComposedParagraphLayout
    {
        public List<ComposedLine> Lines = new List<ComposedLine>();
        public ParagraphStyle Style;
        public double SpaceBefore, SpaceAfter;
        /// <summary>Le RETRAIT SUSPENDU d'une liste (15/10, 1.0.6) : l'abscisse
        /// où le texte commence après la puce ou le numéro sur la première
        /// ligne — les lignes suivantes s'y alignent, toutes listes
        /// confondues. Null hors liste.</summary>
        public double? ListHang;
        public bool PageBreakBefore;
        public bool StartOnRecto; // books: chapter opens on an odd folio
        public int FlatLength;
        // Les comptes du paragraphe (22/09), posés à la demande par
        // Composition.Stats et gardés tant que le paragraphe n'est pas
        // recomposé : les statistiques deviennent incrémentales.
        public int Words = -1, Sec, NoSpaces;

        /// <summary>Le paragraphe porte au moins une ancre d'image (0.50.0) :
        /// la pagination le compose ligne à ligne, autour des images.</summary>
        public bool HasAnchor;

        // Footnote markers of this paragraph: flat offset and global marker
        // index (document order) — pagination maps lines to their notes.
        public List<int> NoteOffsets;
        public List<int> NoteIndices;
    }

    /// <summary>One line placed on a page: which paragraph, which line, at
    /// which vertical position. Pieces are NOT copied — the renderer draws
    /// them through a translation, so repagination is cheap and pages can be
    /// compared for incremental redraws.</summary>
    public struct PlacedLine
    {
        public int ParagraphIndex;
        public int LineIndex;
        public double Y;
        /// <summary>La COLONNE de la page qui porte la ligne (lot D, 05/12) :
        /// 0 à une colonne. Les abscisses de la ligne la comprennent déjà.</summary>
        public int Column;
        /// <summary>La ligne elle-même (0.50.0) : celle du paragraphe composé
        /// pleine colonne, ou une ligne composée POUR CETTE PAGE autour des
        /// images (ComposedView, le rendu et le PDF lisent celle-ci, jamais
        /// Paragraphs[…].Lines[LineIndex]).</summary>
        public ComposedLine Line;
    }

    public class ComposedPageLayout
    {
        public List<PlacedLine> Lines = new List<PlacedLine>();

        /// <summary>Les images posées sur cette page (0.50.0), en coordonnées
        /// de page — celles dont l'ancre est tombée ici.</summary>
        public List<PlacedImage> Images = new List<PlacedImage>();

        /// <summary>Une page HORS-TEXTE (lot C, 05/12) : elle ne porte que son
        /// image — ni texte, ni en-tête, ni folio (elle compte dans la pagination).</summary>
        public bool IsPlate;

        // Bottom-of-page footnotes: which notes this page carries (marker
        // order), their placed lines (ParagraphIndex = index into
        // Composition.NoteParagraphs) and the separator rule position.
        public List<int> NoteIndices = new List<int>();
        public List<PlacedLine> NoteLines = new List<PlacedLine>();
        public double NotesRuleY = -1;

        // Widow/orphan corrections taken (or deliberately skipped) on this
        // page: the margin markers letting the writer toggle each one.
        public List<WidowMark> WidowMarks = new List<WidowMark>();
    }

    /// <summary>A widow/orphan decision point: pagination withheld lines here
    /// (Disabled=false), or would have but the paragraph allows the aberration
    /// (Disabled=true). Y is page-relative.</summary>
    public struct WidowMark
    {
        public int ParagraphIndex;
        public double Y;
        public bool Disabled;
    }

    public class Composition
    {
        public PageSetup Setup;
        public List<ComposedParagraphLayout> Paragraphs = new List<ComposedParagraphLayout>();
        public List<ComposedPageLayout> Pages = new List<ComposedPageLayout>();

        /// <summary>Signalements de correction à L'ÉCRAN, indexés par
        /// paragraphe (transitoire : posés par la vue Composition, jamais
        /// persistés — et jamais lus par l'aperçu, l'impression ni le PDF,
        /// qui passent par DrawPage(screenExtras=false) ou PdfWriter).</summary>
        public Dictionary<int, List<Correction.Finding>> ScreenFindings;

        /// <summary>One layout per footnote marker, in document order — placed
        /// at the bottom of the page carrying the marker.</summary>
        public List<ComposedParagraphLayout> NoteParagraphs = new List<ComposedParagraphLayout>();

        /// <summary>Le pas de la grille de lignes de base, en px (lot D,
        /// 05/12) ; 0 = pas de grille. Posé par la pagination.</summary>
        public double GridStepPx;

        /// <summary>De combien la ligne de base du corps est sous le haut de sa
        /// ligne : où la grille se dessine à l'écran (le texte y repose).</summary>
        public double GridBaselinePx;

        /// <summary>Folio of page index i = i + 1 + FolioOffset. Documents of
        /// a book carry the pages of the preceding documents here, so their
        /// pagination reads as the book's — and the margin mirroring follows
        /// the real folio parity.</summary>
        public int FolioOffset;

        /// <summary>Header/footer decor of the document (single docs); pages
        /// of a compiled book prefer the Decor riding on their paragraphs.</summary>
        public PageDecor DefaultDecor;

        /// <summary>The source pivot (composed paragraphs match its list 1:1).</summary>
        public TextDocument Source;

        /// <summary>Le moteur de polices qui a composé ces pages (P0) : le
        /// rendu et le PDF y reprennent faces, glyphes et fichiers.</summary>
        public IFontEngine Fonts;

        /// <summary>Les statistiques du document, paragraphe par paragraphe
        /// (22/09) : seuls les paragraphes recomposés depuis le dernier appel
        /// se recomptent — exactement les comptes de TextStats.Compute sur le
        /// texte plat entier. Null sans document.</summary>
        public Correction.TextStats Stats()
        {
            if (Source == null || Source.Paragraphs.Count != Paragraphs.Count) return null;
            int words = 0, sec = 0, noSpaces = 0;
            for (var i = 0; i < Paragraphs.Count; i++)
            {
                var layout = Paragraphs[i];
                if (layout == null) return null;
                if (layout.Words < 0)
                {
                    var single = Correction.TextStats.Compute(Source.Paragraphs[i].ToPlainText());
                    layout.Words = single.Words;
                    layout.Sec = single.Sec;
                    layout.NoSpaces = single.NoSpaces;
                }
                words += layout.Words;
                sec += layout.Sec;
                noSpaces += layout.NoSpaces;
            }
            return Correction.TextStats.From(words, sec, noSpaces);
        }

        /// <summary>UNE PAGE VIDE (2.1.0, 29/12, Rémi) : elle ne porte aucun texte — ni
        /// caractère visible, ni filet, ni image, ni note. Des lignes vides, des
        /// espaces, un saut de page ne sont pas du texte. Une page sans aucune ligne
        /// (verso d'imposition) est vide aussi.</summary>
        public bool IsEmptyPage(int pageIndex)
        {
            var page = Pages[pageIndex];
            if (page.Images.Count > 0 || page.NoteLines.Count > 0) return false;
            foreach (var placed in page.Lines)
            {
                if (placed.Line == null) continue;
                foreach (var piece in placed.Line.Pieces)
                {
                    if (piece.IsSpace || piece.IsAnchor) continue;
                    if (piece.IsRule) return false;
                    if (piece.Text != null) { if (piece.Text.Trim().Length > 0) return false; }
                    else if (piece.IsGlyphs) return false; // des glyphes sans leur texte : dans le doute, la page porte quelque chose
                }
            }
            return true;
        }

        /// <summary>The decor governing a page: its first paragraph's chapter
        /// decor (compiled books), else the document's.</summary>
        public PageDecor DecorOf(int pageIndex)
        {
            var page = Pages[pageIndex];
            if (page.Lines.Count > 0 && Source != null)
            {
                var paragraph = page.Lines[0].ParagraphIndex;
                if (paragraph < Source.Paragraphs.Count
                    && Source.Paragraphs[paragraph].Decor != null)
                    return Source.Paragraphs[paragraph].Decor;
            }
            return DefaultDecor;
        }

        public double PageWidthPx { get { return Setup.PageWidthMm * PageSetup.PxPerMm; } }
        public double PageHeightPx { get { return Setup.PageHeightMm * PageSetup.PxPerMm; } }
        public double LeftPx { get { return Setup.MarginLeftMm * PageSetup.PxPerMm; } }
        public double TopPx { get { return Setup.MarginTopMm * PageSetup.PxPerMm; } }
        public double BottomPx { get { return Setup.MarginBottomMm * PageSetup.PxPerMm; } }

        public int FolioOf(int pageIndex)
        {
            return pageIndex + 1 + FolioOffset;
        }

        /// <summary>LE NUMÉRO IMPRIMÉ d'une page (chapitrage du 02/12) — à part
        /// de FolioOf, qui reste le rang PHYSIQUE (recto / verso, marges en
        /// miroir). Les pages d'un écrit « hors pagination » ne font pas
        /// avancer la numérotation : elles rendent 0 (pas de numéro), et
        /// celles d'après reprennent où le compte s'était arrêté. Une page
        /// blanche (verso d'ouverture) suit le sort de la page d'avant.</summary>
        public int PrintedFolioOf(int pageIndex)
        {
            if (!MixedPagination()) return DefaultDecor != null && DefaultDecor.OffPagination ? 0 : FolioOf(pageIndex);
            var skipped = 0;
            var off = false;
            for (var i = 0; i <= pageIndex && i < Pages.Count; i++)
            {
                if (Pages[i].Lines.Count > 0) { var decor = DecorOf(i); off = decor != null && decor.OffPagination; }
                if (off) skipped++;
            }
            return off ? 0 : FolioOf(pageIndex) - skipped;
        }

        /// <summary>Le total que lit le jeton {pages} : les pages comptées.</summary>
        public int PrintedPages
        {
            get
            {
                var total = Pages.Count + FolioOffset;
                if (!MixedPagination()) return total;
                var off = false;
                for (var i = 0; i < Pages.Count; i++)
                {
                    if (Pages[i].Lines.Count > 0) { var decor = DecorOf(i); off = decor != null && decor.OffPagination; }
                    if (off) total--;
                }
                return total;
            }
        }

        private TextDocument _mixedFor;
        private bool _mixed;

        /// <summary>Un livre compilé dont un écrit au moins est hors pagination
        /// (les décors voyagent sur les paragraphes) — cherché une fois par source.</summary>
        private bool MixedPagination()
        {
            if (Source == null) return false;
            if (ReferenceEquals(_mixedFor, Source)) return _mixed;
            _mixedFor = Source;
            _mixed = false;
            foreach (var paragraph in Source.Paragraphs)
                if (paragraph.Decor != null && paragraph.Decor.OffPagination) { _mixed = true; break; }
            return _mixed;
        }

        /// <summary>Mirrored margins, spread-style (InDesign) : le petit fond
        /// (MarginLeft) borde la reliure — à gauche sur les rectos (folios
        /// impairs), à droite sur les versos.</summary>
        public double LeftPxFor(int pageIndex)
        {
            var mm = FolioOf(pageIndex) % 2 == 1 ? Setup.MarginLeftMm : Setup.MarginRightMm;
            return mm * PageSetup.PxPerMm;
        }
    }

    /// <summary>The 4b composition engine — the InDesign-style motor behind the
    /// in-app editable Composition mode, the page preview and printing. Breaks
    /// lines itself (greedy fit + French hyphenation), justifies within the
    /// word/letter/glyph ranges, honors keeps with widow/orphan control, and
    /// recomposes incrementally (one paragraph at a time) so typing stays
    /// fluid on long chapters.</summary>
    public partial class CompositionEngine
    {
        private readonly TextDocument _document;
        private readonly StyleSheet _styles;
        private readonly Project _project;
        private readonly PageSetup _setup;
        private readonly bool _appendNotes;
        private readonly IGlyphMetrics _metrics;
        private readonly IFontEngine _fonts; // _metrics vu comme moteur (faces, glyphes)

        // Per-paragraph numbering context (list numbers, footnote numbers):
        // recomposition compares them to catch renumbering ripples.
        private List<int> _listNumbers = new List<int>();
        private List<int> _noteBases = new List<int>();

        public Composition Current { get; private set; }

        /// <summary>Pages of the book that precede this document (0 outside a
        /// book). Applied at ComposeAll.</summary>
        public int FolioOffset;

        /// <summary>Header/footer decor of the document. Applied at ComposeAll.</summary>
        public PageDecor DefaultDecor;

        /// <summary>Les figures numérotées des écrits qui précèdent dans le
        /// livre (B3 bis, 05/12) : la première d'ici porte le numéro suivant.</summary>
        public int FigureOffset;

        /// <summary>metrics : la seule route du moteur vers les largeurs de
        /// caractères (batch 24) — WpfFontEngine dans l'app, StubGlyphMetrics
        /// dans les tests console (enveloppé en FallbackFontEngine : sans
        /// glyphes, chaque pièce est un repli mesuré par le stub).</summary>
        public CompositionEngine(TextDocument document, StyleSheet styles,
            PageSetup setup, Project project, bool appendNotes, IGlyphMetrics metrics)
        {
            _document = document;
            _styles = styles;
            _setup = setup;
            _project = project;
            _appendNotes = appendNotes;
            _metrics = metrics;
            _fonts = FallbackFontEngine.Wrap(metrics);
            _shaper = _fonts as IFontShaper;
        }

        /// <summary>Les tables typographiques des faces (crénage, ligatures,
        /// petites capitales) quand le moteur de polices sait les lire ; null
        /// dans les tests console, où la composition reste nue.</summary>
        private readonly IFontShaper _shaper;

        // Le façonnage d'une pièce (20/11), en drapeaux.
        internal const int ShapeLigatures = 1, ShapeKerning = 2, ShapeSmallCaps = 4;

        // Exceptions de césure du projet (mots à ne jamais couper) — figées à
        // chaque ComposeAll, comparaison insensible à la casse.
        private HashSet<string> _hyphenExceptions;

        /// <summary>Les coupes CHOISIES à la main (20/11) : une exception
        /// écrite avec ses traits (« ma-ra-bout ») ne se coupe que là.</summary>
        private Dictionary<string, List<int>> _hyphenExplicit;

        private bool IsHyphenException(string word)
        {
            return _hyphenExceptions != null && _hyphenExceptions.Contains(word);
        }

        /// <summary>Les points de coupe d'un mot : ceux choisis à la main,
        /// aucun pour un mot à ne pas couper, sinon ceux du français.</summary>
        private List<int> BreaksFor(string word, ParagraphStyle style)
        {
            List<int> chosen;
            if (_hyphenExplicit != null && _hyphenExplicit.TryGetValue(word, out chosen)) return chosen;
            if (IsHyphenException(word)) return null;
            return FrenchHyphenator.BreakPoints(word, style.HyphenMinWordLength, style.HyphenMinBefore, style.HyphenMinAfter);
        }

        /// <summary>Full composition of every paragraph plus pagination.</summary>
        public void ComposeAll()
        {
            _hyphenExceptions = null;
            _hyphenExplicit = null;
            if (_project != null)
                foreach (var entry in _project.HyphenExceptions)
                {
                    var points = FrenchHyphenator.ExplicitPoints(entry);
                    if (points == null)
                    {
                        if (_hyphenExceptions == null) _hyphenExceptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        _hyphenExceptions.Add(entry ?? "");
                    }
                    else
                    {
                        if (_hyphenExplicit == null) _hyphenExplicit = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                        _hyphenExplicit[FrenchHyphenator.ExceptionWord(entry)] = points;
                    }
                }
            Current = new Composition
            {
                Setup = _setup,
                FolioOffset = FolioOffset,
                DefaultDecor = DefaultDecor,
                Source = _document,
                Fonts = _fonts
            };
            RefreshContexts();
            Current.Paragraphs.Clear();
            for (var i = 0; i < _document.Paragraphs.Count; i++)
                Current.Paragraphs.Add(ComposeParagraph(_document.Paragraphs[i],
                    _listNumbers[i], _noteBases[i]));
            _noteKeys.Clear(); // styles may have changed: rebuild every note
            RefreshNoteLayouts();
            Repaginate();
        }

        /// <summary>Recompose after an in-place edit of paragraph
        /// <paramref name="index"/>; ripples through paragraphs whose list or
        /// footnote numbering shifted. Returns the first page whose content
        /// changed. The pagination diff alone is NOT enough: same line at the
        /// same Y with new pieces (typical mid-line typing) must still redraw,
        /// so the edited paragraph's own page always counts as changed.</summary>
        public int RecomposeParagraph(int index)
        {
            var oldList = _listNumbers;
            var oldNotes = _noteBases;
            var firstLine = 0; // la première ligne refaite du paragraphe édité (0 = tout)
            var perf = Perf.Begin();
            RefreshContexts();
            Perf.End("composition : contextes", perf);
            perf = Perf.Begin();
            for (var i = 0; i < _document.Paragraphs.Count; i++)
            {
                var changed = i == index
                    || i >= oldList.Count
                    || _listNumbers[i] != oldList[i]
                    || _noteBases[i] != oldNotes[i];
                if (!changed) continue;
                // Le paragraphe édité, s'il est très gros : seules les lignes touchées sont refaites (21/11).
                var partial = i == index && i < Current.Paragraphs.Count ? ComposeIncremental(Current.Paragraphs[i], _document.Paragraphs[i]) : null;
                if (partial != null) { Current.Paragraphs[i] = partial; firstLine = LastIncrementalLine; }
                else
                    Current.Paragraphs[i] = ComposeParagraph(_document.Paragraphs[i],
                        _listNumbers[i], _noteBases[i]);
            }
            Perf.End("composition : paragraphe", perf);
            perf = Perf.Begin();
            var noteChanges = RefreshNoteLayouts();
            Perf.End("composition : notes", perf);
            perf = Perf.Begin();
            var first = Math.Min(Repaginate(), firstLine > 0 ? FirstPageOfLine(index, firstLine) : FirstPageOf(index));
            Perf.End("composition : pagination", perf);
            return Math.Min(first, NotesFirstChangedPage(noteChanges));
        }

        /// <summary>La première page qui porte la ligne <paramref name="line"/>
        /// (ou une suivante) de ce paragraphe : là où le dessin doit reprendre
        /// quand le début du paragraphe n'a pas bougé.</summary>
        public int FirstPageOfLine(int paragraphIndex, int line)
        {
            for (var k = 0; k < Current.Pages.Count; k++)
                foreach (var placed in Current.Pages[k].Lines)
                    if (placed.ParagraphIndex == paragraphIndex && placed.LineIndex >= line) return k;
            return FirstPageOf(paragraphIndex);
        }

        /// <summary>First page carrying a line of this paragraph.</summary>
        public int FirstPageOf(int paragraphIndex)
        {
            for (var k = 0; k < Current.Pages.Count; k++)
                foreach (var placed in Current.Pages[k].Lines)
                    if (placed.ParagraphIndex == paragraphIndex) return k;
            return 0;
        }

        /// <summary>Un BLOC de <paramref name="count"/> paragraphes insérés d'un
        /// coup dans le document à partir de <paramref name="index"/> (collage
        /// d'un fragment, dépôt d'une sélection, texte plat de plusieurs
        /// lignes — hotfix 1.0.3-a). Le paragraphe juste avant le bloc a changé
        /// lui aussi (il a reçu le premier morceau) ; les paragraphes qui
        /// suivent ne sont recomposés que si leur numéro de liste ou leur base
        /// de notes a glissé. Rend la première page dont le contenu a changé.
        /// Avant : RecomposeParagraph du paragraphe d'accueil parcourait le
        /// document AGRANDI avec l'ancienne liste des paragraphes composés →
        /// « Index was out of range » à tout collage de plusieurs paragraphes.</summary>
        public int ParagraphsInserted(int index, int count)
        {
            if (count <= 0) return RecomposeParagraph(Math.Max(0, index - 1));
            var oldList = _listNumbers;
            var oldNotes = _noteBases;
            for (var i = 0; i < count; i++)
                Current.Paragraphs.Insert(index + i, null); // placeholders, filled below
            RefreshContexts();
            for (var i = 0; i < _document.Paragraphs.Count; i++)
            {
                var fresh = i >= index - 1 && i < index + count;
                var before = i < index ? i : i - count; // l'index d'AVANT l'insertion
                var changed = fresh
                    || before >= oldList.Count
                    || _listNumbers[i] != oldList[before]
                    || _noteBases[i] != oldNotes[before];
                if (changed)
                    Current.Paragraphs[i] = ComposeParagraph(_document.Paragraphs[i],
                        _listNumbers[i], _noteBases[i]);
            }
            var noteChanges = RefreshNoteLayouts();
            var first = Math.Min(Repaginate(), FirstPageOf(Math.Max(0, index - 1)));
            return Math.Min(first, NotesFirstChangedPage(noteChanges));
        }

        public int ParagraphInserted(int index)
        {
            Current.Paragraphs.Insert(index, null); // placeholder, filled below
            RefreshContexts();
            Current.Paragraphs[index] = ComposeParagraph(_document.Paragraphs[index],
                _listNumbers[index], _noteBases[index]);
            // The split sibling changed too.
            if (index > 0)
                Current.Paragraphs[index - 1] = ComposeParagraph(_document.Paragraphs[index - 1],
                    _listNumbers[index - 1], _noteBases[index - 1]);
            var noteChanges = RefreshNoteLayouts();
            var first = Math.Min(Repaginate(), FirstPageOf(Math.Max(0, index - 1)));
            return Math.Min(first, NotesFirstChangedPage(noteChanges));
        }

        public int ParagraphRemoved(int index, int mergedInto)
        {
            Current.Paragraphs.RemoveAt(index);
            RefreshContexts();
            if (mergedInto >= 0 && mergedInto < Current.Paragraphs.Count)
                Current.Paragraphs[mergedInto] = ComposeParagraph(_document.Paragraphs[mergedInto],
                    _listNumbers[mergedInto], _noteBases[mergedInto]);
            var noteChanges = RefreshNoteLayouts();
            var first = Math.Min(Repaginate(),
                FirstPageOf(Math.Max(0, Math.Min(mergedInto, Current.Paragraphs.Count - 1))));
            return Math.Min(first, NotesFirstChangedPage(noteChanges));
        }

        /// <summary>Footnote text edited outside the engine (the notes panel):
        /// recompose the affected note layouts and repaginate. Returns the
        /// first changed page, int.MaxValue when nothing moved.</summary>
        public int RefreshNotes()
        {
            if (Current == null) return int.MaxValue;
            var noteChanges = RefreshNoteLayouts();
            if (noteChanges.Count == 0) return int.MaxValue;
            return Math.Min(Repaginate(), NotesFirstChangedPage(noteChanges));
        }

        private void RefreshContexts()
        {
            _listNumbers = new List<int>();
            _noteBases = new List<int>();
            var noteBase = 0;
            // Les numéros par niveau (15/10) : la règle est au modèle.
            _listNumbers = TextParagraph.ListNumbers(_document.Paragraphs);
            foreach (var paragraph in _document.Paragraphs)
            {
                _noteBases.Add(noteBase);
                foreach (var run in paragraph.Runs)
                    if (run.FootnoteId != null) noteBase++;
            }
        }

        // ============================================================ footnotes

        // Reserved heights at the bottom of a page carrying notes.
        internal const double NotesRuleGap = 14; // separator rule + padding, once
        internal const double NoteGap = 2;       // between notes

        // Cache key per note layout: "number|text" — a note recomposes only
        // when its displayed number or its text changed.
        private List<string> _noteKeys = new List<string>();

        /// <summary>The notes in MARKER order (a note can live at a different
        /// index in Footnotes than its marker rank after cut/paste); a marker
        /// without a note yields an empty one.</summary>
        private List<Footnote> NotesInMarkerOrder()
        {
            var notes = new List<Footnote>();
            foreach (var paragraph in _document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.FootnoteId != null)
                        notes.Add(_document.FindFootnote(run.FootnoteId) ?? new Footnote());
            return notes;
        }

        /// <summary>Recompose the note layouts whose number or text changed.
        /// Returns the set of changed note indices (marker order).</summary>
        private HashSet<int> RefreshNoteLayouts()
        {
            var changed = new HashSet<int>();
            if (!_appendNotes)
            {
                if (Current.NoteParagraphs.Count > 0)
                {
                    Current.NoteParagraphs.Clear();
                    _noteKeys.Clear();
                    changed.Add(0);
                }
                return changed;
            }
            var notes = NotesInMarkerOrder();
            var layouts = new List<ComposedParagraphLayout>();
            var keys = new List<string>();
            for (var i = 0; i < notes.Count; i++)
            {
                // La clé porte le numéro, le texte ET les formats (0.50.0).
                var key = (i + 1) + "|" + notes[i].FormatKey();
                keys.Add(key);
                if (i < _noteKeys.Count && _noteKeys[i] == key
                    && i < Current.NoteParagraphs.Count)
                {
                    layouts.Add(Current.NoteParagraphs[i]);
                    continue;
                }
                layouts.Add(ComposeNote(i, notes[i]));
                changed.Add(i);
            }
            if (notes.Count < _noteKeys.Count) changed.Add(notes.Count);
            _noteKeys = keys;
            Current.NoteParagraphs = layouts;
            return changed;
        }

        /// <summary>Le préfixe « n. » d'une note composée (index dans l'ordre
        /// des appels) : son run 0 — les offsets plats du corps de la note
        /// commencent après lui (l'éditeur de notes en place le sait).</summary>
        public static string NotePrefix(int index)
        {
            return (index + 1) + ". ";
        }

        /// <summary>Le corps d'une note : le style « Notes de bas de page » de
        /// la feuille (0.50.0 ; avant, le corps à 85 % en dur), ses runs avec
        /// leurs formats, le numéro devant. Alinéa et espacements verticaux
        /// n'ont pas cours au bas d'une page.</summary>
        private ComposedParagraphLayout ComposeNote(int index, Footnote note)
        {
            var style = _styles.FootnoteStyle().Clone();
            // Le numéro en RETRAIT SUSPENDU (correctif 0.50.0) : « n. » dans la
            // marge du bloc, toutes les lignes du corps alignées après lui —
            // c'est aussi la géométrie du champ d'édition en place, qui
            // commence là (layout.Style.LeftIndent) et fait la largeur restante.
            var prefix = NotePrefix(index);
            var numberWidth = _metrics.AdvanceWidth(style.FontFamily, style.FontSize,
                style.EffectiveWeight(), style.Italic, prefix);
            style.LeftIndent = numberWidth;
            style.FirstLineIndent = -numberWidth;
            style.LastLineIndent = 0;
            style.SpaceBefore = 0;
            style.SpaceAfter = 0;
            // Pas de césure dans les notes : le champ d'édition (WPF) ne coupe
            // pas les mots comme nous — sans césure, les deux cassent les lignes
            // au même endroit (gloutons, à la largeur naturelle), et la note
            // s'édite telle qu'elle paraîtra.
            style.HyphenationEnabled = false;
            var paragraph = note.ToParagraph(StyleSheet.FootnoteId);
            paragraph.Runs.Insert(0, new TextRun { Text = prefix });
            return ComposeFullWidth(paragraph, style);
        }

        /// <summary>La largeur à laquelle les paragraphes se composent : celle
        /// d'UNE colonne (lot D, 05/12) — la zone de texte entière à une colonne.</summary>
        private double BodyWidth
        {
            get { return _widthOverride > 0 ? _widthOverride : _setup.ColumnWidthPx; }
        }

        private double _widthOverride = -1;

        /// <summary>Compose à la largeur de TOUTE la zone de texte, quel que
        /// soit le nombre de colonnes : les notes de bas de page, les légendes.</summary>
        private ComposedParagraphLayout ComposeFullWidth(TextParagraph paragraph, ParagraphStyle style)
        {
            var before = _widthOverride;
            _widthOverride = _setup.ContentWidthPx;
            try { return ComposeWithStyle(paragraph, style, 0, 0); }
            finally { _widthOverride = before; }
        }

        /// <summary>First page whose bottom notes reference a recomposed note
        /// (the pagination diff alone cannot see a text change that moved no
        /// line).</summary>
        private int NotesFirstChangedPage(HashSet<int> changed)
        {
            if (changed.Count == 0) return int.MaxValue;
            for (var k = 0; k < Current.Pages.Count; k++)
                foreach (var placed in Current.Pages[k].NoteLines)
                    if (changed.Contains(placed.ParagraphIndex)) return k;
            return int.MaxValue;
        }

        /// <summary>Reserved bottom height for the notes called from this line
        /// (0 when the line calls none). firstOnPage adds the rule gap.</summary>
        private double LineNotesHeight(ComposedParagraphLayout paragraph,
            ComposedLine line, bool firstOnPage)
        {
            if (paragraph.NoteIndices == null) return 0;
            double height = 0;
            var any = false;
            for (var j = 0; j < paragraph.NoteIndices.Count; j++)
            {
                var offset = paragraph.NoteOffsets[j];
                if (offset < line.Start || offset >= line.End) continue;
                var index = paragraph.NoteIndices[j];
                if (index < 0 || index >= Current.NoteParagraphs.Count) continue;
                height += ParagraphHeight(Current.NoteParagraphs[index]) + NoteGap;
                any = true;
            }
            if (any && firstOnPage) height += NotesRuleGap;
            return height;
        }

        /// <summary>Registers the line's notes on the page; returns the height
        /// newly reserved at the page bottom.</summary>
        private double AddLineNotes(ComposedPageLayout page,
            ComposedParagraphLayout paragraph, ComposedLine line)
        {
            if (paragraph.NoteIndices == null) return 0;
            double height = 0;
            for (var j = 0; j < paragraph.NoteIndices.Count; j++)
            {
                var offset = paragraph.NoteOffsets[j];
                if (offset < line.Start || offset >= line.End) continue;
                var index = paragraph.NoteIndices[j];
                if (index < 0 || index >= Current.NoteParagraphs.Count) continue;
                if (page.NoteIndices.Count == 0) height += NotesRuleGap;
                page.NoteIndices.Add(index);
                height += ParagraphHeight(Current.NoteParagraphs[index]) + NoteGap;
            }
            return height;
        }

        // ============================================================ fonts
        // FaceInfo, IGlyphMetrics et IFontEngine vivent dans Print/GlyphMetrics.cs
        // (batch 24, puis P0) ; le cache de mesure WPF est dans Wpf/WpfFontEngine.cs.

        /// <summary>tracking : approche en millièmes de cadratin, ajoutée à
        /// l'avance de CHAQUE caractère (unités InDesign). Les largeurs
        /// passent par _metrics — l'unique couture entre la composition et
        /// les polices réelles.</summary>
        private double MeasureText(string text, FaceInfo font, double size,
            double tracking = 0, int shaping = 0)
        {
            // Le texte façonné (20/11) : crénage, ligatures, petites capitales —
            // la même route que la pièce rendue, pour que coupure et rendu s'accordent.
            if (shaping != 0 && _shaper != null && font != null && font.HasGlyphs && text.Length > 0)
            {
                var shaped = Shape(text, font, size, tracking, shaping);
                if (shaped != null) return shaped.Width;
            }
            // Un blanc typographique absent de la face : la largeur suit le
            // même chemin que la pièce rendue (TryGlyphOrBlank), sinon la
            // plate-forme mesurait le mot en repli et la coupure divergeait.
            if (_fonts != null && font != null && font.HasGlyphs && HasTypographicBlank(text))
            {
                var extra = size * tracking / 1000.0;
                double width = 0;
                var complete = true;
                for (var i = 0; i < text.Length; i++)
                {
                    ushort glyph;
                    double advance;
                    if (!TryGlyphOrBlank(font, text[i], size, extra, out glyph, out advance)) { complete = false; break; }
                    width += advance;
                }
                if (complete) return width;
            }
            return _metrics.AdvanceWidth(font.Family, size, font.Weight,
                font.Italic, text) + size * tracking / 1000.0 * text.Length;
        }

        // ============================================================ atoms

        private sealed class Atom
        {
            public string Text;
            public bool IsSpace;
            public bool IsForcedBreak; // Shift+Enter
            /// <summary>Tabulation de conduite (28/12) : un espace (IsSpace) qui s'étire
            /// jusqu'à pousser la suite au bord droit, rempli de ce motif.</summary>
            public string Leader;
            public double Width;
            public double SpaceWidth;
            public FaceInfo Font;
            public double Size;
            public Ink Ink;
            public InkRole InkRole;
            public bool Superscript;
            public List<int> Breaks;
            // L'ancre d'une image (0.50.0) : un offset plat, aucune largeur.
            public bool IsAnchor;
            public TextRun Run;
            /// <summary>Image DANS LA LIGNE (lot C, 05/12) : l'ancre occupe Width × InlineHeight sur la ligne de base.</summary>
            public double InlineHeight;
            public bool IsRule;
            public int SourceStart = -1;
            public int SourceLength;
            public bool Underline, Strike;
            public Ink? Highlight;
            public HighlightRole HighlightRole;
            public double Tracking; // approche (em/1000)
            public int Shaping;     // crénage, ligatures, petites capitales (20/11)
            // Marque de [[lien]] masquée (18/09) : occupe ses offsets plats
            // (le curseur les traverse), aucune largeur, rien de dessiné —
            // le texte masqué de Word.
            public bool IsHidden;
            // Petites majuscules (0.50.0) : un mot est découpé en atomes de
            // deux tailles (capitales pleines, bas-de-casse en capitales
            // réduites) qui restent SOUDÉS — la ligne ne casse jamais entre
            // eux (FillLine mesure le groupe entier avant de le placer).
            public bool GluedToPrevious;
            // Une coupe de ligne est permise AVANT cet atome bien qu'aucune espace ne le
            // précède (21/11) : entre deux idéogrammes. Il n'est donc jamais soudé au précédent.
            public bool BreakBefore;
        }

        private ComposedParagraphLayout ComposeParagraph(TextParagraph paragraph,
            int listNumber, int noteBase)
        {
            var layout = ComposeWithStyle(paragraph, _styles.Find(paragraph.StyleId),
                listNumber, noteBase);
            foreach (var run in paragraph.Runs)
                if (run.ImageId != null) { layout.HasAnchor = true; break; }

            // Map the paragraph's footnote markers (flat offset → global marker
            // index) so pagination can pull each note to its page bottom.
            var offset = 0;
            var seen = 0;
            foreach (var run in paragraph.Runs)
            {
                if (run.FootnoteId != null)
                {
                    if (layout.NoteOffsets == null)
                    {
                        layout.NoteOffsets = new List<int>();
                        layout.NoteIndices = new List<int>();
                    }
                    layout.NoteOffsets.Add(offset);
                    layout.NoteIndices.Add(noteBase + seen);
                    seen++;
                    offset++;
                    continue;
                }
                if (run.IsLineBreak || run.IsRule || run.ImageId != null) { offset++; continue; }
                offset += run.Text.Length;
            }
            return layout;
        }

        private ComposedParagraphLayout ComposeWithStyle(TextParagraph paragraph,
            ParagraphStyle style, int listNumber, int noteBase)
        {
            var layout = new ComposedParagraphLayout
            {
                Style = style,
                SpaceBefore = style.SpaceBefore,
                SpaceAfter = style.SpaceAfter,
                PageBreakBefore = paragraph.PageBreakBefore,
                StartOnRecto = paragraph.StartOnRecto,
                FlatLength = PivotEdit.FlatLength(paragraph)
            };

            var contentWidth = BodyWidth;
            var perfAtoms = Perf.Begin();
            var atoms = BuildAtoms(paragraph, style, listNumber, noteBase);
            Perf.End("paragraphe : atomes", perfAtoms);
            var perfLines = Perf.Begin();
            // Les atomes sont gardés avec le paragraphe composé (0.50.0) : la
            // pagination les rejoue ligne à ligne autour des images.
            _atomsOf.Remove(layout);
            _atomsOf.Add(layout, atoms);
            var align = paragraph.AlignOverride ?? style.Align;
            var leading = Leading(style);
            // Décalage du paragraphe (17/09) : une valeur remplace retrait
            // gauche, alinéa et retrait de liste d'un bloc — 0 = à la marge.
            // La première ligne a sa propre position (21/09) : alinéa recréé
            // ou retrait suspendu (négatif = elle déborde à gauche du bloc).
            double leftIndent, firstX;
            paragraph.EffectiveIndents(style, out leftIndent, out firstX);
            // Les listes en RETRAIT SUSPENDU (15/10, 1.0.6) : les lignes
            // suivantes d'une puce ou d'un numéro s'alignent sur le texte qui
            // suit la marque, pas sur le retrait du bloc — avant, une phrase
            // longue revenait sous la puce, et même à sa gauche quand le style
            // porte un alinéa.
            var hang = paragraph.ListKind != null ? firstX + MarkerWidth(atoms) : leftIndent;
            layout.ListHang = paragraph.ListKind != null ? hang : (double?)null;
            // Une copie : FillLine remplace les atomes coupés (césure), la
            // liste gardée pour la pagination doit rester intacte.
            var original = atoms;
            atoms = new List<Atom>(atoms);
            // Un très gros paragraphe retient où commence chaque ligne (21/11) : la frappe
            // suivante ne recomposera que les lignes touchées (Composer.Incremental.cs).
            var flat = layout.FlatLength >= IncrementalThreshold ? PivotEdit.FlatText(paragraph) : null;
            var lineStarts = flat != null && IncrementalEligible(paragraph, flat) ? new List<int>() : null;

            var index = 0;
            var cursor = 0;
            var first = true;
            var consecutiveHyphens = 0;
            while (index < atoms.Count || first)
            {
                if (lineStarts != null) lineStarts.Add(index);
                layout.Lines.Add(NextLine(atoms, ref index, ref cursor, ref consecutiveHyphens, first, paragraph, style, layout, contentWidth, firstX, ref hang, align, leading));
                first = false;
                if (index >= atoms.Count) break;
            }
            if (lineStarts != null) RememberIncremental(layout, paragraph, style, original, lineStarts, flat, contentWidth);
            Perf.End("paragraphe : lignes", perfLines);
            return layout;
        }

        /// <summary>La ligne suivante d'un paragraphe : remplie, justifiée,
        /// posée à son abscisse. Le corps de la boucle de ComposeWithStyle,
        /// sorti le 21/11 pour que la recomposition partielle d'un très gros
        /// paragraphe passe par le MÊME code que la composition entière.</summary>
        private ComposedLine NextLine(List<Atom> atoms, ref int index, ref int cursor, ref int consecutiveHyphens, bool first,
            TextParagraph paragraph, ParagraphStyle style, ComposedParagraphLayout layout, double contentWidth, double firstX, ref double hang, string align, double leading)
        {
            var lineLeft = first ? firstX : hang;
            var avail = Math.Max(40, contentWidth - lineLeft - style.RightIndent);
            var line = FillLine(atoms, ref index, ref cursor, avail, style, ref consecutiveHyphens);
            line.EndsParagraph = index >= atoms.Count;
            if (line.EndsParagraph) line.End = layout.FlatLength;

            var lineAvail = avail - (line.EndsParagraph ? style.LastLineIndent : 0);
            ExpandLeaders(line, lineAvail);
            if (!line.ForcedBreak) JustifyLine(line, lineAvail, align, style);

            var x = lineLeft;
            if (align == "center") x += Math.Max(0, (lineAvail - LineWidth(line)) / 2);
            else if (align == "right") x += Math.Max(0, lineAvail - LineWidth(line));
            OffsetLine(line, x);
            FinalizeCharRights(line);
            if (first && paragraph.ListKind != null)
            {
                // La marque posée (justification comprise) : le retrait
                // suspendu exact, là où le texte commence vraiment.
                var textX = FirstSourceX(line);
                if (textX.HasValue) { hang = textX.Value; layout.ListHang = hang; }
            }

            line.Height = line.Height < 1 ? leading : Math.Max(line.Height, leading);
            return line;
        }

        private List<Atom> BuildAtoms(TextParagraph paragraph, ParagraphStyle style,
            int listNumber, int noteBase)
        {
            var atoms = new List<Atom>();
            if (paragraph.ListKind != null)
                AddTextAtoms(atoms, TextParagraph.ListMarker(paragraph.ListKind, paragraph.ListLevel, listNumber), style, null, false, -1);

            var offset = 0;
            var notesSeen = 0;
            // Les [[liens]] du paragraphe (18/09) : leurs marques se masquent
            // ou s'affichent, leur texte se met en évidence — sur les offsets
            // plats, un lien pouvant chevaucher plusieurs runs.
            var linkSpans = Links.Spans(PivotEdit.FlatText(paragraph));
            foreach (var run in paragraph.Runs)
            {
                if (run.IsLineBreak)
                {
                    atoms.Add(new Atom { IsForcedBreak = true, SourceStart = offset, SourceLength = 1 });
                    offset++;
                    continue;
                }
                if (run.IsRule)
                {
                    atoms.Add(new Atom { IsRule = true, SourceStart = offset, SourceLength = 1 });
                    offset++;
                    continue;
                }
                if (run.ImageId != null)
                {
                    // L'ancre (0.50.0) : l'image n'est plus un bloc dans la
                    // ligne — la pagination la pose sur la page de l'ancre.
                    var anchor = new Atom { IsAnchor = true, Run = run, SourceStart = offset, SourceLength = 1 };
                    if (run.Image != null && run.Image.IsInline)
                    {
                        // Dans la ligne (lot C) : l'ancre a la taille de son image.
                        double inlineWidth, inlineHeight;
                        InlineSize(run, out inlineWidth, out inlineHeight);
                        anchor.Width = inlineWidth;
                        anchor.InlineHeight = inlineHeight;
                    }
                    atoms.Add(anchor);
                    offset++;
                    continue;
                }
                if (run.FootnoteId != null)
                {
                    notesSeen++;
                    AddTextAtoms(atoms, (noteBase + notesSeen).ToString(), style, run, true, offset);
                    offset++;
                    continue;
                }
                AddRunAtoms(atoms, run, style, offset, linkSpans);
                offset += run.Text.Length;
            }
            GlueRunBoundaries(atoms);
            return atoms;
        }

        /// <summary>Deux atomes de texte qui se suivent SANS espace entre eux
        /// (une frontière de run au milieu d'un mot : « vraiment » en italique
        /// puis « ? » en romain, un appel de note collé au mot) forment un
        /// seul mot pour la coupure de ligne : le second est soudé au premier
        /// (GluedToPrevious, comme les segments des petites capitales). Sinon
        /// chaque atome était une occasion de couper, et une virgule ou un
        /// point d'interrogation partait seul en tête de ligne — surtout
        /// avec la césure, qui remplit les lignes au plus juste (29/09).</summary>
        private static void GlueRunBoundaries(List<Atom> atoms)
        {
            Atom previous = null;
            foreach (var atom in atoms)
            {
                if (atom.IsHidden || atom.IsAnchor) continue; // transparents
                if (atom.IsSpace || atom.IsForcedBreak || atom.IsRule) { previous = null; continue; }
                if (previous != null && !atom.GluedToPrevious && !atom.BreakBefore && atom.Text != null && atom.Text.Length > 0)
                    atom.GluedToPrevious = true;
                previous = atom;
            }
        }

        /// <summary>Le texte d'un run, découpé sur les plages de [[liens]] :
        /// une marque devient un atome masqué (liens cachés) ou du texte
        /// estompé (liens montrés) ; le texte d'un lien montré prend la
        /// teinte d'accent, cliquable à vue.</summary>
        private void AddRunAtoms(List<Atom> atoms, TextRun run, ParagraphStyle style,
            int offset, List<LinkSpan> spans)
        {
            var text = run.Text;
            if (string.IsNullOrEmpty(text)) return;
            if (spans.Count == 0) { AddTextAtoms(atoms, text, style, run, false, offset); return; }
            var runEnd = offset + text.Length;
            var pos = offset;
            var shown = Settings.AppSettings.ShowLinks;
            foreach (var span in spans)
            {
                var start = Math.Max(span.Start, pos);
                var end = Math.Min(span.End, runEnd);
                if (end <= start) continue;
                if (start > pos)
                    AddTextAtoms(atoms, text.Substring(pos - offset, start - pos), style, run, false, pos);
                var part = text.Substring(start - offset, end - start);
                if (span.IsMark && !shown)
                    atoms.Add(new Atom { IsHidden = true, SourceStart = start, SourceLength = end - start });
                else if (span.IsMark)
                    AddTextAtoms(atoms, part, style, run, false, start, InkRole.Faint, HighlightRole.None);
                else if (shown)
                    AddTextAtoms(atoms, part, style, run, false, start, span.IsTime ? InkRole.Time : InkRole.Accent, span.IsTime ? HighlightRole.Time : HighlightRole.Accent);
                else
                    AddTextAtoms(atoms, part, style, run, false, start);
                pos = end;
            }
            if (pos < runEnd)
                AddTextAtoms(atoms, text.Substring(pos - offset), style, run, false, pos);
        }

        /// <summary>sourceBase &lt; 0 = decoration (list prefix): occupies no
        /// flat offsets, the caret skips it. inkOverride / highlightOverride :
        /// la teinte d'un lien montré, par-dessus le run et le style.</summary>
        /// <summary>La taille des bas-de-casse rendus en capitales dans les
        /// petites majuscules (0.50.0) : 78 % du corps, la proportion usuelle.</summary>
        public const double SmallCapsRatio = 0.78;

        /// <summary>Le segment en capitales, caractère par caractère : un
        /// caractère dont la capitale ferait deux lettres (ß → SS) reste tel
        /// quel, pour que rendu et source gardent la même longueur.</summary>
        private static string UpperKeepingLength(string text)
        {
            var chars = text.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                var upper = chars[i].ToString().ToUpperInvariant();
                if (upper.Length == 1) chars[i] = upper[0];
            }
            return new string(chars);
        }

        private void AddTextAtoms(List<Atom> atoms, string text, ParagraphStyle style,
            TextRun run, bool superscript, int sourceBase,
            InkRole inkRole = InkRole.Explicit, HighlightRole highlightRole = HighlightRole.None)
        {
            if (string.IsNullOrEmpty(text)) return;
            var family = run != null && run.FontFamily != null ? run.FontFamily : style.FontFamily;
            var bold = run != null && run.Bold.HasValue ? run.Bold.Value : style.Bold;
            var italic = run != null && run.Italic.HasValue ? run.Italic.Value : style.Italic;
            var size = run != null && run.FontSize.HasValue ? run.FontSize.Value : style.FontSize;
            if (superscript) size = Math.Max(6, size * 0.65);
            // La graisse : celle du run (fine, ou Gras posé), sinon la
            // variante du style (01/10), sinon 400/700 selon Gras.
            var weight = run != null && run.Weight != null
                ? TextWeights.Parse(run.Weight)
                : run != null && run.Bold.HasValue ? (run.Bold.Value ? TextWeights.Bold : TextWeights.Normal)
                : style.EffectiveWeight();
            var font = _fonts.Resolve(family, weight, italic);
            var palette = CompositionPalette.Current;
            var ink = Ink.Black;
            if (run != null && run.Color != null)
                ink = Ink.Parse(run.Color);
            else if (style.Color != null)
                ink = Ink.Parse(style.Color);
            else if (inkRole == InkRole.Explicit)
                inkRole = InkRole.Default; // le noir implicite : l'écran le rend dans l'encre du thème

            var underline = run != null && run.Underline == true && !superscript;
            var strike = run != null && run.Strike == true && !superscript;
            Ink? highlight = run != null && run.Highlight != null
                ? Ink.Parse(run.Highlight)
                : (Ink?)null;
            var highlightKind = highlight.HasValue ? HighlightRole.Explicit : HighlightRole.None;
            // Passage annoté (révision) : teinte semi-transparente, filtrée par
            // les rendus papier (aperçu, impression, PDF) sur son alpha — et
            // éteinte quand l'utilisateur masque les annotations.
            if (highlight == null && run != null && run.AnnotationId != null
                && Settings.AppSettings.ShowAnnotations)
            {
                var annotation = _document == null ? null
                    : _document.FindAnnotation(run.AnnotationId);
                if (annotation != null && !annotation.Resolved)
                {
                    highlight = palette.AnnotationTint;
                    highlightKind = HighlightRole.Annotation;
                }
            }
            // La teinte d'un lien montré, par-dessus le run et le style.
            if (inkRole == InkRole.Faint) ink = palette.FaintText;
            else if (inkRole == InkRole.Accent) ink = palette.AccentStrong;
            else if (inkRole == InkRole.Time) ink = palette.TimeStrong;
            if (highlightRole == HighlightRole.Time)
            {
                highlight = palette.TimeTint;
                highlightKind = HighlightRole.Time;
            }
            if (highlightRole == HighlightRole.Accent)
            {
                highlight = palette.AccentTint;
                highlightKind = HighlightRole.Accent;
            }
            var tracking = run != null && run.Tracking.HasValue ? run.Tracking.Value : 0;

            var spaceWidth = MeasureText(" ", font, size, tracking);
            var smallCaps = run != null && run.SmallCaps == true && !superscript;
            // Le façonnage (20/11) : le crénage et les ligatures de la police, réglés par style ;
            // une approche posée à la main défait les ligatures (les lettres s'écartent).
            var layout = _shaper != null && font.HasGlyphs ? _shaper.Layout(font) : null;
            var shaping = 0;
            if (layout != null)
            {
                if (style.Kerning && layout.HasKerning) shaping |= ShapeKerning;
                if (style.Ligatures && layout.HasLigatures && Math.Abs(tracking) < 0.01) shaping |= ShapeLigatures;
            }
            // Les VRAIES petites capitales, quand la police les dessine : le mot reste un seul
            // atome, à son corps, ses bas-de-casse remplacés par les glyphes de la police.
            var realSmallCaps = smallCaps && layout != null && layout.HasSmallCaps && HasSmallCapFor(layout, font, 'a');
            var start = 0;
            // La tabulation de conduite (28/12) : dans un style qui en porte une, une
            // tabulation du texte sépare les mots comme une espace — et pousse la suite.
            var leaders = style.TabLeader != null && sourceBase >= 0 && !superscript;
            for (var i = 0; i <= text.Length; i++)
            {
                var isTab = leaders && i < text.Length && text[i] == '\t';
                var isSpace = i < text.Length && (text[i] == ' ' || isTab);
                if (i == text.Length || isSpace)
                {
                    if (i > start && realSmallCaps)
                    {
                        var word = text.Substring(start, i - start);
                        var caps = (shaping & ShapeKerning) | ShapeSmallCaps;
                        atoms.Add(new Atom
                        {
                            Text = word,
                            Width = MeasureText(word, font, size, tracking, caps),
                            Shaping = caps,
                            SpaceWidth = spaceWidth,
                            Font = font,
                            Size = size,
                            Ink = ink,
                            InkRole = inkRole,
                            Tracking = tracking,
                            SourceStart = sourceBase < 0 ? -1 : sourceBase + start,
                            SourceLength = word.Length,
                            Underline = underline,
                            Strike = strike,
                            Highlight = highlight,
                            HighlightRole = highlightKind
                        });
                    }
                    else if (i > start && smallCaps)
                    {
                        // Petites majuscules (0.50.0) : le mot en segments —
                        // les capitales à leur taille, les bas-de-casse mis en
                        // capitales à SmallCapsRatio — soudés (GluedToPrevious),
                        // un caractère source pour un caractère rendu (les
                        // offsets, le caret et la correction ne bougent pas) ;
                        // pas de césure sur un mot en petites capitales.
                        var word = text.Substring(start, i - start);
                        var segmentStart = 0;
                        var first = true;
                        while (segmentStart < word.Length)
                        {
                            var lower = char.IsLower(word[segmentStart]);
                            var segmentEnd = segmentStart + 1;
                            while (segmentEnd < word.Length && char.IsLower(word[segmentEnd]) == lower) segmentEnd++;
                            var segment = word.Substring(segmentStart, segmentEnd - segmentStart);
                            var rendered = lower ? UpperKeepingLength(segment) : segment;
                            var segmentSize = lower ? size * SmallCapsRatio : size;
                            atoms.Add(new Atom
                            {
                                Text = rendered,
                                Width = MeasureText(rendered, font, segmentSize, tracking, shaping & ShapeKerning),
                                Shaping = shaping & ShapeKerning,
                                SpaceWidth = spaceWidth,
                                Font = font,
                                Size = segmentSize,
                                Ink = ink,
                                InkRole = inkRole,
                                Tracking = tracking,
                                SourceStart = sourceBase < 0 ? -1 : sourceBase + start + segmentStart,
                                SourceLength = segment.Length,
                                Underline = underline,
                                Strike = strike,
                                Highlight = highlight,
                                HighlightRole = highlightKind,
                                GluedToPrevious = !first
                            });
                            first = false;
                            segmentStart = segmentEnd;
                        }
                    }
                    else if (i > start)
                    {
                        var whole = text.Substring(start, i - start);
                        // LES IDÉOGRAMMES (21/11) : le chinois et le japonais s'écrivent sans espaces —
                        // un paragraphe entier ne faisait qu'UN mot, qui débordait de la page sans
                        // jamais passer à la ligne. Un « mot » qui en porte est découpé : la ligne
                        // peut se couper entre deux idéogrammes (CjkBreaks dit où, ponctuation comprise).
                        var cuts = !superscript && sourceBase >= 0 ? CjkBreaks.Split(whole) : null;
                        var parts = cuts == null ? 1 : cuts.Count;
                        for (var part = 0; part < parts; part++)
                        {
                            var from = cuts == null ? 0 : cuts[part];
                            var to = cuts == null || part + 1 >= cuts.Count ? whole.Length : cuts[part + 1];
                            var word = cuts == null ? whole : whole.Substring(from, to - from);
                            atoms.Add(new Atom
                            {
                                Text = word,
                                Width = MeasureText(word, font, size, tracking, shaping),
                                Shaping = shaping,
                                SpaceWidth = spaceWidth,
                                Font = font,
                                Size = size,
                                Ink = ink,
                                InkRole = inkRole,
                                Tracking = tracking,
                                Superscript = superscript,
                                SourceStart = sourceBase < 0 ? -1 : (superscript ? sourceBase : sourceBase + start + from),
                                SourceLength = superscript ? 1 : word.Length,
                                Underline = underline,
                                Strike = strike,
                                Highlight = highlight,
                                HighlightRole = highlightKind,
                                BreakBefore = part > 0, // une coupe permise ici, sans espace
                                // La césure se règle PAR STYLE (09/10 : le bouton du
                                // document est retiré, deux commandes qui s'additionnaient
                                // pour un seul effet) — et jamais sur un mot des
                                // exceptions du projet.
                                Breaks = style.HyphenationEnabled && !superscript && cuts == null ? BreaksFor(word, style) : null
                            });
                        }
                    }
                    if (isSpace)
                        atoms.Add(new Atom
                        {
                            IsSpace = true,
                            Leader = isTab ? style.TabLeader : null,
                            Width = isTab ? Math.Max(spaceWidth * 2, size * 0.9) : spaceWidth,
                            SpaceWidth = spaceWidth,
                            Font = font,
                            Size = size,
                            Ink = ink,
                            InkRole = inkRole,
                            Tracking = tracking,
                            Underline = underline,
                            Strike = strike,
                            Highlight = highlight,
                            HighlightRole = highlightKind,
                            SourceStart = sourceBase < 0 ? -1 : sourceBase + i,
                            SourceLength = 1
                        });
                    start = i + 1;
                }
            }
        }

        // ============================================================ line fill

        private ComposedLine FillLine(List<Atom> atoms, ref int index, ref int cursor,
            double avail, ParagraphStyle style, ref int consecutiveHyphens)
        {
            var line = new ComposedLine { Start = cursor };
            double x = 0, ascent = 0, height = 0;
            double inline = 0; // la plus haute image dans la ligne
            var contentPlaced = false;

            while (index < atoms.Count)
            {
                var atom = atoms[index];

                if (atom.IsAnchor && atom.Width > 0)
                {
                    // Une image DANS LA LIGNE (lot C, 05/12) : un caractère de la
                    // taille de l'image, insécable, posé sur la ligne de base.
                    if (contentPlaced && x + atom.Width > avail + 0.05) break;
                    line.Pieces.Add(new ComposedPiece
                    {
                        Origin = new Pos(x, 0),
                        SourceStart = atom.SourceStart,
                        SourceLength = atom.SourceLength,
                        IsAnchor = true,
                        AnchorRun = atom.Run,
                        Rect = new Box(0, 0, atom.Width, atom.InlineHeight)
                    });
                    contentPlaced = true;
                    inline = Math.Max(inline, atom.InlineHeight);
                    x += atom.Width;
                    index++;
                    cursor = Advance(cursor, atom);
                    continue;
                }
                if (atom.IsHidden || atom.IsAnchor)
                {
                    // Une ancre d'image suit le mot qui la SUIT (règle de
                    // Word) : si ce mot passe à la ligne, l'ancre passe avec
                    // lui — sinon une ancre posée en tête de ligne finissait
                    // au bout de la ligne d'avant, et l'image sur l'autre page.
                    if (atom.IsAnchor && contentPlaced && !NextAtomFits(atoms, index, x, avail, style, consecutiveHyphens)) break;
                    // Marque de lien masquée, ou ancre d'image : une pièce sans
                    // glyphe ni largeur, dont les offsets restent adressables
                    // (le curseur y passe, la ligne ne bouge pas).
                    line.Pieces.Add(new ComposedPiece
                    {
                        Origin = new Pos(x, 0),
                        SourceStart = atom.SourceStart,
                        SourceLength = atom.SourceLength,
                        IsAnchor = atom.IsAnchor,
                        AnchorRun = atom.Run
                    });
                    index++;
                    cursor = Advance(cursor, atom);
                    continue;
                }
                if (atom.IsForcedBreak)
                {
                    index++;
                    cursor = Advance(cursor, atom);
                    line.ForcedBreak = true;
                    break;
                }
                if (atom.IsRule)
                {
                    if (contentPlaced) break;
                    line.Pieces.Add(new ComposedPiece
                    {
                        IsRule = true,
                        Rect = new Box(0, 0, avail, 1.5),
                        SourceStart = atom.SourceStart,
                        SourceLength = 1
                    });
                    line.Height = 14;
                    line.Ascent = 7;
                    index++;
                    cursor = Advance(cursor, atom);
                    line.End = cursor;
                    return line;
                }
                if (atom.Leader != null)
                {
                    // Une tabulation de conduite (28/12) : elle ne quitte jamais ce qui la
                    // suit (le numéro de page) — si l'ensemble ne tient plus, il passe à la
                    // ligne d'un bloc, et la conduite y court depuis la marge. Jamais mangée
                    // en tête de ligne.
                    var need = atom.Width;
                    for (var j = index + 1; j < atoms.Count; j++)
                    {
                        var next = atoms[j];
                        if (next.IsHidden || next.IsAnchor) continue;
                        if (next.IsSpace || next.IsForcedBreak || next.IsRule) break;
                        need += next.Width;
                    }
                    if (contentPlaced && x + need > avail + 0.05) break;
                    line.Pieces.Add(new ComposedPiece
                    {
                        IsSpace = true,
                        Leader = atom.Leader,
                        LeaderFace = atom.Font,
                        Origin = new Pos(x, 0),
                        SpaceWidth = atom.Width,
                        SpaceNatural = atom.Width,
                        SourceStart = atom.SourceStart,
                        SourceLength = 1,
                        Ink = atom.Ink,
                        InkRole = atom.InkRole,
                        FontSizePx = atom.Size
                    });
                    contentPlaced = true;
                    UpdateMetrics(atom, ref ascent, ref height);
                    x += atom.Width;
                    index++;
                    cursor = Advance(cursor, atom);
                    continue;
                }
                if (atom.IsSpace && !contentPlaced)
                {
                    index++;
                    cursor = Advance(cursor, atom); // eaten leading space
                    continue;
                }

                // Un groupe soudé (petites majuscules) se mesure ENTIER à sa
                // tête : il tient ou passe à la ligne d'un bloc ; ses suivants
                // ont déjà été comptés et tiennent toujours.
                var fitWidth = atom.Width;
                if (atom.GluedToPrevious) fitWidth = 0;
                else
                    for (var j = index + 1; j < atoms.Count && atoms[j].GluedToPrevious; j++)
                        fitWidth += atoms[j].Width;
                if (x + fitWidth <= avail + 0.05)
                {
                    if (atom.IsSpace)
                    {
                        line.Pieces.Add(new ComposedPiece
                        {
                            IsSpace = true,
                            Origin = new Pos(x, 0),
                            SpaceWidth = atom.Width,
                            SpaceNatural = atom.Width,
                            SourceStart = atom.SourceStart,
                            SourceLength = 1,
                            Ink = atom.Ink,
                            InkRole = atom.InkRole,
                            Underline = atom.Underline,
                            Strike = atom.Strike,
                            Highlight = atom.Highlight,
                            HighlightRole = atom.HighlightRole,
                            FontSizePx = atom.Size
                        });
                    }
                    else
                    {
                        AddAtomPiece(line, atom, atom.Text, atom.SourceLength, x);
                        contentPlaced = true;
                    }
                    UpdateMetrics(atom, ref ascent, ref height);
                    x += atom.Width;
                    index++;
                    cursor = Advance(cursor, atom);
                    continue;
                }

                // Overflow: hyphenation attempt — INCLUDING for the first atom
                // of the line. Un mot plus large que la colonne doit d'abord
                // tenter ses points de coupe ; le débordement dans la marge
                // n'est que le dernier recours (mot incoupable trop large).
                if (atom.Breaks != null && atom.Breaks.Count > 0
                    && style.HyphenConsecutiveLimit > 0
                    && consecutiveHyphens < style.HyphenConsecutiveLimit)
                {
                    var bestCut = 0; // jamais une coupe valide (0 lettre avant)
                    foreach (var cut in atom.Breaks)
                    {
                        var prefix = CutPrefix(atom.Text, cut);
                        if (x + MeasureText(prefix, atom.Font, atom.Size, atom.Tracking, atom.Shaping) <= avail + 0.05)
                            bestCut = cut;
                    }
                    if (bestCut != 0)
                    {
                        var cutLength = CutLength(bestCut);
                        AddAtomPiece(line, atom, CutPrefix(atom.Text, bestCut), cutLength, x);
                        UpdateMetrics(atom, ref ascent, ref height);
                        var rest = atom.Text.Substring(cutLength);
                        atoms[index] = new Atom
                        {
                            Text = rest,
                            Width = MeasureText(rest, atom.Font, atom.Size, atom.Tracking, atom.Shaping),
                            Shaping = atom.Shaping,
                            SpaceWidth = atom.SpaceWidth,
                            Font = atom.Font,
                            Size = atom.Size,
                            Ink = atom.Ink,
                            InkRole = atom.InkRole,
                            Tracking = atom.Tracking,
                            Underline = atom.Underline,
                            Strike = atom.Strike,
                            Highlight = atom.Highlight,
                            HighlightRole = atom.HighlightRole,
                            SourceStart = atom.SourceStart < 0 ? -1 : atom.SourceStart + cutLength,
                            SourceLength = atom.SourceLength - cutLength,
                            // Le reste du mot garde SES points (20/11) : ceux du mot
                            // entier, décalés — recalculés sur le tronçon, les motifs
                            // le prendraient pour un début de mot.
                            Breaks = FrenchHyphenator.ShiftPoints(atom.Breaks, cutLength, rest.Length, style.HyphenMinBefore, style.HyphenMinAfter)
                        };
                        line.Hyphenated = true;
                        consecutiveHyphens++;
                        cursor += cutLength;
                        RaiseForInline(inline, ref ascent, ref height);
                        line.Ascent = ascent;
                        line.Height = height;
                        line.End = cursor;
                        TrimTrailingSpaces(line);
                        return line;
                    }
                }

                // Last resort: nothing on the line yet and no exploitable cut —
                // the atom is placed overflowing so composition always advances
                // (never an infinite loop, never an empty line).
                if (!contentPlaced && !atom.IsSpace)
                {
                    AddAtomPiece(line, atom, atom.Text, atom.SourceLength, x);
                    contentPlaced = true;
                    UpdateMetrics(atom, ref ascent, ref height);
                    x += atom.Width;
                    index++;
                    cursor = Advance(cursor, atom);
                    continue;
                }
                break;
            }

            if (!line.Hyphenated) consecutiveHyphens = 0;
            RaiseForInline(inline, ref ascent, ref height);
            line.Ascent = ascent;
            line.Height = height;
            line.End = cursor;
            TrimTrailingSpaces(line);
            return line;
        }

        private static int Advance(int cursor, Atom atom)
        {
            return atom.SourceStart < 0 ? cursor : cursor + atom.SourceLength;
        }

        /// <summary>Le prochain atome visible après <paramref name="index"/>
        /// tient-il encore sur la ligne (entier, ou coupé) ? Vrai aussi en fin
        /// de paragraphe, devant une espace, un saut ou un filet.</summary>
        private bool NextAtomFits(List<Atom> atoms, int index, double x, double avail,
            ParagraphStyle style, int consecutiveHyphens)
        {
            var j = index + 1;
            while (j < atoms.Count && (atoms[j].IsHidden || atoms[j].IsAnchor)) j++;
            if (j >= atoms.Count) return true;
            var next = atoms[j];
            if (next.IsSpace || next.IsForcedBreak || next.IsRule) return true;
            var fitWidth = next.Width;
            for (var k = j + 1; k < atoms.Count && atoms[k].GluedToPrevious; k++) fitWidth += atoms[k].Width;
            if (x + fitWidth <= avail + 0.05) return true;
            if (next.Breaks != null && next.Breaks.Count > 0 && style.HyphenConsecutiveLimit > 0
                && consecutiveHyphens < style.HyphenConsecutiveLimit)
            {
                var prefix = CutPrefix(next.Text, next.Breaks[0]);
                if (x + MeasureText(prefix, next.Font, next.Size, next.Tracking, next.Shaping) <= avail + 0.05) return true;
            }
            return false;
        }

        /// <summary>Le début du mot avant une coupe : avec le trait ajouté
        /// (cut &gt; 0), ou jusqu'au trait que le mot porte déjà (cut &lt; 0,
        /// mots composés — 09/10).</summary>
        private static string CutPrefix(string text, int cut)
        {
            return cut < 0 ? text.Substring(0, -cut) : text.Substring(0, cut) + "-";
        }

        private static int CutLength(int cut) { return cut < 0 ? -cut : cut; }

        /// <summary>Une image dans la ligne la hausse : elle tient au-dessus de
        /// la ligne de base, les jambages du texte gardent leur place dessous.</summary>
        private static void RaiseForInline(double inline, ref double ascent, ref double height)
        {
            if (inline <= 0) return;
            var descent = Math.Max(0, height - ascent);
            if (inline > ascent) ascent = inline;
            height = Math.Max(height, ascent + descent);
        }

        private void UpdateMetrics(Atom atom, ref double ascent, ref double height)
        {
            if (atom.Font == null) return;
            var m = _metrics.Metrics(atom.Font.Family, atom.Size,
                atom.Font.Weight, atom.Font.Italic);
            if (m.Ascent > ascent) ascent = m.Ascent;
            if (m.LineHeight > height) height = m.LineHeight;
        }

        private static void TrimTrailingSpaces(ComposedLine line)
        {
            // Trailing spaces stay addressable (their offsets are in the line
            // range) but stop occupying justified width.
            for (var i = line.Pieces.Count - 1; i >= 0; i--)
            {
                if (!line.Pieces[i].IsSpace || line.Pieces[i].Leader != null) break; // une conduite garde sa place
                line.Pieces[i].SpaceWidth = 0;
            }
        }

        private void AddAtomPiece(ComposedLine line, Atom atom, string text,
            int sourceLength, double x)
        {
            var y = atom.Superscript ? -atom.Size * 0.35 : 0;
            var piece = BuildTextPiece(text, atom.Font, atom.Size, atom.Ink,
                new Pos(x, y), atom.Tracking, atom.Shaping);
            piece.SourceStart = atom.SourceStart;
            piece.SourceLength = atom.SourceStart < 0 ? 0 : sourceLength;
            piece.Underline = atom.Underline;
            piece.Strike = atom.Strike;
            piece.InkRole = atom.InkRole;
            piece.Highlight = atom.Highlight;
            piece.HighlightRole = atom.HighlightRole;
            piece.FontSizePx = atom.Size;
            line.Pieces.Add(piece);
        }

        /// <summary>Une pièce de texte : les glyphes de la face et leurs
        /// avances (approche comprise) quand tous les caractères y sont ;
        /// sinon le texte entier en repli, mesuré par la plate-forme — la
        /// même règle que les largeurs (MeasureText), pour que rendu et
        /// coupure de ligne suivent le même chemin.</summary>
        private ComposedPiece BuildTextPiece(string text, FaceInfo font, double size,
            Ink ink, Pos origin, double tracking = 0, int shaping = 0)
        {
            var piece = new ComposedPiece
            {
                Face = font,
                EmSize = size,
                Text = text,
                Origin = origin,
                Ink = ink
            };
            if (shaping != 0 && _shaper != null && font.HasGlyphs && text.Length > 0)
            {
                var shaped = Shape(text, font, size, tracking, shaping);
                if (shaped != null)
                {
                    piece.GlyphIndices = (ushort[])shaped.Glyphs.Clone();
                    piece.Advances = (double[])shaped.Advances.Clone(); // la justification les retouche : jamais celles du cache
                    piece.GlyphChars = shaped.Chars;
                    return piece;
                }
            }
            if (font.HasGlyphs && text.Length > 0)
            {
                var extra = size * tracking / 1000.0; // approche par caractère
                var indices = new ushort[text.Length];
                var advances = new double[text.Length];
                var complete = true;
                for (var i = 0; i < text.Length; i++)
                {
                    ushort glyph;
                    double advance;
                    if (!TryGlyphOrBlank(font, text[i], size, extra, out glyph, out advance))
                    { complete = false; break; }
                    indices[i] = glyph;
                    advances[i] = advance;
                }
                if (complete)
                {
                    piece.GlyphIndices = indices;
                    piece.Advances = advances;
                    return piece;
                }
            }
            var extent = _fonts.Measure(font, text, size);
            piece.FallbackWidth = extent.Width;
            piece.FallbackHeight = extent.Height;
            piece.FallbackBaseline = extent.Baseline;
            return piece;
        }

        // ------------------------------------------------- façonnage

        /// <summary>Un texte façonné : ses glyphes, leurs avances (approche et
        /// crénage compris), et le nombre de caractères que chacun porte
        /// (null si chaque glyphe en porte un).</summary>
        private sealed class ShapedText
        {
            public ushort[] Glyphs;
            public double[] Advances;
            public byte[] Chars;
            public double Width;
        }

        private readonly Dictionary<string, ShapedText> _shapedCache = new Dictionary<string, ShapedText>();

        private bool HasSmallCapFor(OpenTypeLayout layout, FaceInfo font, char c)
        {
            ushort glyph, small;
            return _fonts.TryGlyph(font, c, out glyph) && layout.TrySmallCap(glyph, out small);
        }

        /// <summary>Façonne un mot dans une face : chaque caractère en glyphe,
        /// puis les petites capitales de la police, ses ligatures, son
        /// crénage. Null si un caractère n'est pas dans la face (le mot part
        /// alors en repli, comme avant) ou si la face n'a pas de tables.</summary>
        private ShapedText Shape(string text, FaceInfo font, double size, double tracking, int shaping)
        {
            var key = font.Key + "|" + size.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + tracking.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + shaping + "|" + text;
            ShapedText known;
            if (_shapedCache.TryGetValue(key, out known)) return known;
            var layout = _shaper.Layout(font);
            ShapedText result = null;
            if (layout != null)
            {
                var extra = size * tracking / 1000.0;
                var glyphs = new List<ushort>(text.Length);
                var advances = new List<double>(text.Length);
                var chars = new List<byte>(text.Length);
                var complete = true;
                var changed = false;
                for (var i = 0; i < text.Length && complete; i++)
                {
                    ushort glyph;
                    double advance;
                    if (!TryGlyphOrBlank(font, text[i], size, extra, out glyph, out advance)) { complete = false; break; }
                    ushort small;
                    if ((shaping & ShapeSmallCaps) != 0 && !IsTypographicBlank(text[i]) && layout.TrySmallCap(glyph, out small))
                    {
                        glyph = small;
                        advance = _fonts.GlyphAdvance(font, glyph) * size + extra;
                        changed = true;
                    }
                    glyphs.Add(glyph);
                    advances.Add(advance);
                    chars.Add(1);
                }
                if (complete)
                {
                    if ((shaping & ShapeLigatures) != 0)
                        for (var i = 0; i < glyphs.Count - 1; i++)
                        {
                            ushort ligature;
                            int count;
                            if (!layout.TryLigature(glyphs, i, out ligature, out count)) continue;
                            glyphs[i] = ligature;
                            advances[i] = _fonts.GlyphAdvance(font, ligature) * size + extra;
                            chars[i] = (byte)count;
                            glyphs.RemoveRange(i + 1, count - 1);
                            advances.RemoveRange(i + 1, count - 1);
                            chars.RemoveRange(i + 1, count - 1);
                            changed = true;
                        }
                    if ((shaping & ShapeKerning) != 0)
                        for (var i = 0; i < glyphs.Count - 1; i++)
                        {
                            var kern = layout.Kern(glyphs[i], glyphs[i + 1]);
                            if (kern != 0) advances[i] += kern * size / layout.UnitsPerEm;
                        }
                    result = new ShapedText { Glyphs = glyphs.ToArray(), Advances = advances.ToArray(), Chars = changed ? chars.ToArray() : null };
                    foreach (var advance in result.Advances) result.Width += advance;
                }
            }
            if (_shapedCache.Count > 30000) _shapedCache.Clear();
            _shapedCache[key] = result;
            return result;
        }

        // ------------------------------------------------- blancs typographiques

        /// <summary>Les blancs d'Unicode que la typographie française sème
        /// (insécable, fine insécable, fine, cadratins…). Bien des polices
        /// n'en ont pas le glyphe — EB Garamond n'a pas U+202F, la fine
        /// insécable que Marabook pose avant ; ! ? — et le mot entier passait
        /// alors en repli de plate-forme : une autre face à l'écran, une image
        /// dans le PDF, à côté de mots nets (29/09).</summary>
        private static bool IsTypographicBlank(char c)
        {
            return c == ' ' || (c >= ' ' && c <= ' ') || c == ' ' || c == ' ';
        }

        private static bool HasTypographicBlank(string text)
        {
            for (var i = 0; i < text.Length; i++) if (IsTypographicBlank(text[i])) return true;
            return false;
        }

        /// <summary>Le glyphe et l'avance d'un caractère dans la face ; un blanc
        /// typographique que la face n'a pas emprunte le glyphe (vide) de
        /// l'espace avec l'avance du blanc voulu — celle du jumeau présent
        /// (U+2009 pour U+202F et inversement), sinon la fraction de cadratin
        /// d'Unicode. Le mot reste en glyphes, coupure et rendu compris.</summary>
        private bool TryGlyphOrBlank(FaceInfo font, char c, double size, double extra, out ushort glyph, out double advance)
        {
            if (_fonts.TryGlyph(font, c, out glyph))
            {
                advance = _fonts.GlyphAdvance(font, glyph) * size + extra;
                return true;
            }
            advance = 0;
            if (!IsTypographicBlank(c)) return false;
            ushort space;
            if (!_fonts.TryGlyph(font, ' ', out space)) return false;
            glyph = space;
            var spaceEm = _fonts.GlyphAdvance(font, space);
            double em;
            ushort other;
            switch (c)
            {
                case ' ': em = spaceEm; break;
                // La fine insécable absente (29/09) : 70 % de l'espace de la
                // face — la fine U+2009 d'EB Garamond ne fait que la moitié
                // d'une espace (0,1 cadratin), trop maigre devant ; ! ? ; Times
                // donne 0,2 pour une espace de 0,25, soit 80 %.
                case ' ': em = spaceEm * 0.7; break;
                case ' ': em = _fonts.TryGlyph(font, ' ', out other) ? _fonts.GlyphAdvance(font, other) : spaceEm * 0.5; break;
                case ' ': em = 0.1; break;                       // ultrafine
                case ' ': case ' ': em = 0.5; break;        // demi-cadratin
                case ' ': case ' ': em = 1.0; break;        // cadratin
                case ' ': em = 1.0 / 3; break;
                case ' ': em = 0.25; break;
                case ' ': em = 1.0 / 6; break;
                case ' ': em = _fonts.TryGlyph(font, '0', out other) ? _fonts.GlyphAdvance(font, other) : spaceEm; break; // chiffre
                case ' ': em = _fonts.TryGlyph(font, '.', out other) ? _fonts.GlyphAdvance(font, other) : spaceEm; break; // ponctuation
                case ' ': em = 4.0 / 18; break;                  // mathématique moyenne
                default: em = spaceEm; break;
            }
            advance = em * size + extra;
            return true;
        }

        // ============================================================ justification

        private static double LineWidth(ComposedLine line)
        {
            double width = 0;
            foreach (var piece in line.Pieces)
            {
                if (piece.IsSpace) { width = Math.Max(width, piece.Origin.X + piece.SpaceWidth); continue; }
                width = Math.Max(width, piece.Origin.X + PieceWidth(piece));
            }
            return width;
        }

        private static double PieceWidth(ComposedPiece piece)
        {
            return piece.VisualWidth();
        }

        /// <summary>LES TABULATIONS DE CONDUITE D'UNE LIGNE (2.1.0, 28/12) : la
        /// dernière s'étire de tout le blanc qui reste — ce qui la suit (le
        /// numéro de page) touche le bord droit — et son écart se remplit du
        /// motif du style. Les motifs se posent sur une grille comptée DEPUIS
        /// LE BORD DROIT : d'une ligne à l'autre de la table, les points
        /// tombent les uns sous les autres, quel que soit le titre.</summary>
        private void ExpandLeaders(ComposedLine line, double avail)
        {
            var at = -1;
            for (var i = line.Pieces.Count - 1; i >= 0; i--)
                if (line.Pieces[i].Leader != null && line.Pieces[i].IsSpace) { at = i; break; }
            if (at < 0) return;
            var gap = line.Pieces[at];
            var slack = avail - LineWidth(line);
            if (slack > 0.01)
            {
                gap.SpaceWidth += slack;
                for (var i = at + 1; i < line.Pieces.Count; i++)
                {
                    var piece = line.Pieces[i];
                    piece.Origin = new Pos(piece.Origin.X + slack, piece.Origin.Y);
                    if (piece.IsRule) piece.Rect = new Box(piece.Rect.X + slack, piece.Rect.Y, piece.Rect.Width, piece.Rect.Height);
                }
            }
            if (gap.Leader.Length == 0 || gap.LeaderFace == null) return;
            var unit = MeasureText(gap.Leader, gap.LeaderFace, gap.FontSizePx, 0);
            if (unit < 0.5) return;
            // Un souffle de chaque côté : le motif ne colle ni au titre, ni au numéro.
            var pad = gap.FontSizePx * 0.3;
            var from = gap.Origin.X + pad;
            var to = gap.Origin.X + gap.SpaceWidth - pad;
            var far = (int)Math.Floor((avail - from) / unit + 1e-6);          // la case la plus à gauche qui tient
            var near = (int)Math.Ceiling((avail - to) / unit - 1e-6) + 1;     // la case la plus à droite qui tient
            var count = far - near + 1;
            if (count <= 0) return;
            var text = new System.Text.StringBuilder(gap.Leader.Length * count);
            for (var k = 0; k < count; k++) text.Append(gap.Leader);
            var dots = BuildTextPiece(text.ToString(), gap.LeaderFace, gap.FontSizePx, gap.Ink, new Pos(avail - far * unit, 0));
            dots.InkRole = gap.InkRole;
            dots.FontSizePx = gap.FontSizePx;
            dots.SourceStart = -1; // un décor : le caret ne s'y arrête pas
            dots.SourceLength = 0;
            line.Pieces.Insert(at + 1, dots);
        }

        private static bool HasLeader(ComposedLine line)
        {
            foreach (var piece in line.Pieces)
                if (piece.Leader != null) return true;
            return false;
        }

        private void JustifyLine(ComposedLine line, double avail, string align, ParagraphStyle style)
        {
            if (align != "justify" || line.EndsParagraph || line.Pieces.Count == 0) return;
            if (HasLeader(line)) return; // la conduite a déjà rempli la ligne

            var spaces = new List<ComposedPiece>();
            double spaceBase = 0;
            // Les espaces de la marque de liste (SourceStart < 0) ne s'étirent
            // pas (15/10) : la puce garde son écart, le retrait suspendu tient.
            foreach (var piece in line.Pieces)
                if (piece.IsSpace && piece.SpaceWidth > 0 && piece.SourceStart >= 0) { spaces.Add(piece); spaceBase += piece.SpaceWidth; }

            var natural = LineWidth(line);
            var delta = avail - natural;
            if (Math.Abs(delta) < 0.25) return;

            double spaceAdjust = 0, glyphScale = 1.0, letterAdd = 0;
            if (spaces.Count > 0)
            {
                var min = spaceBase * (style.JustifyWordMin - 100) / 100.0;
                var max = spaceBase * (style.JustifyWordMax - 100) / 100.0;
                spaceAdjust = Math.Max(min, Math.Min(max, delta));
                delta -= spaceAdjust;
            }
            if (Math.Abs(delta) > 0.25 && spaces.Count > 0)
            {
                var gaps = 0;
                foreach (var piece in line.Pieces)
                    if (piece.GlyphIndices != null && piece.Advances.Length > 1)
                        gaps += piece.Advances.Length - 1;
                if (gaps > 0)
                {
                    var em = spaces[0].SpaceWidth;
                    var minAdd = em * style.JustifyLetterMin / 100.0;
                    var maxAdd = em * style.JustifyLetterMax / 100.0;
                    letterAdd = Math.Max(minAdd, Math.Min(maxAdd, delta / gaps));
                    delta -= letterAdd * gaps;
                }
            }
            if (Math.Abs(delta) > 0.25)
            {
                var textWidth = natural - spaceBase;
                if (textWidth > 1)
                {
                    var wanted = (textWidth + delta) / textWidth;
                    glyphScale = Math.Max(style.JustifyGlyphMin / 100.0,
                        Math.Min(style.JustifyGlyphMax / 100.0, wanted));
                    delta -= textWidth * (glyphScale - 1.0);
                }
            }
            if (Math.Abs(delta) > 0.25 && spaces.Count > 0)
                spaceAdjust += delta; // déversoir d'urgence (plafonds au backlog)

            var perSpace = spaces.Count > 0 ? spaceAdjust / spaces.Count : 0;
            if (spaces.Count > 0)
            {
                var naturalSpace = spaceBase / spaces.Count;
                line.LooseRatio = naturalSpace > 0 ? (naturalSpace + perSpace) / naturalSpace : 1.0;
                line.Loose = line.LooseRatio >= ComposedLine.LooseSpaceRatio;
            }
            double x = 0;
            foreach (var piece in line.Pieces)
            {
                if (piece.IsSpace)
                {
                    piece.Origin = new Pos(x, 0);
                    if (piece.SpaceWidth > 0 && piece.SourceStart >= 0)
                    {
                        piece.SpaceWidth += perSpace;
                        // Garde de rendu : sur une ligne sur-remplie le déversoir
                        // peut être très négatif — un espace ne descend jamais
                        // sous JustifyWordMin % de sa largeur naturelle, sinon
                        // les mots se chevauchent.
                        var floor = piece.SpaceNatural * style.JustifyWordMin / 100.0;
                        if (piece.SpaceWidth < floor) piece.SpaceWidth = floor;
                    }
                    x += piece.SpaceWidth;
                    continue;
                }
                piece.Origin = new Pos(x, piece.Origin.Y);
                piece.ScaleX = glyphScale;
                if (piece.GlyphIndices != null)
                {
                    double w = 0;
                    for (var g = 0; g < piece.Advances.Length; g++)
                    {
                        piece.Advances[g] += letterAdd / Math.Max(0.01, glyphScale);
                        w += piece.Advances[g];
                    }
                    piece.NativeCache = null; // les avances ont bougé : le rendu rebâtit
                    x += w * glyphScale;
                }
                else
                    x += PieceWidth(piece);
            }
        }

        /// <summary>La largeur naturelle de la MARQUE d'une liste (15/10) :
        /// les atomes de tête sans offset source (« •  », « 3.  »), espaces
        /// compris.</summary>
        private static double MarkerWidth(List<Atom> atoms)
        {
            double width = 0;
            foreach (var atom in atoms)
            {
                if (atom.IsHidden || atom.IsAnchor) continue;
                if (atom.SourceStart >= 0) break;
                width += atom.Width;
            }
            return width;
        }

        /// <summary>L'abscisse (depuis la marge) de la première pièce de
        /// TEXTE SOURCE d'une ligne posée — null si la ligne ne porte que sa
        /// marque de liste.</summary>
        private static double? FirstSourceX(ComposedLine line)
        {
            foreach (var piece in line.Pieces)
                if (piece.SourceStart >= 0 && piece.SourceLength > 0 && !piece.IsAnchor)
                    return piece.Origin.X;
            return null;
        }

        private static void OffsetLine(ComposedLine line, double x)
        {
            line.X += x;
            foreach (var piece in line.Pieces)
            {
                piece.Origin = new Pos(piece.Origin.X + x, piece.Origin.Y);
                if (piece.IsRule)
                    piece.Rect = new Box(piece.Rect.X + x, piece.Rect.Y,
                        piece.Rect.Width, piece.Rect.Height);
            }
        }

        /// <summary>Cumulative per-character right edges (piece-relative),
        /// computed after justification so the caret math is exact.</summary>
        private static void FinalizeCharRights(ComposedLine line)
        {
            foreach (var piece in line.Pieces)
            {
                if (piece.SourceStart < 0 || piece.SourceLength <= 0) continue;
                if (piece.IsAnchor)
                {
                    // L'ancre d'une image : sans largeur, sauf l'image dans la ligne.
                    var anchorRights = new double[piece.SourceLength];
                    for (var k = 0; k < anchorRights.Length; k++) anchorRights[k] = piece.Rect.Width;
                    piece.CharRights = anchorRights;
                    continue;
                }
                if (piece.IsSpace)
                {
                    // Trimmed trailing spaces keep their natural advance for
                    // the caret (typing a space must move the caret at once).
                    piece.CharRights = new[]
                    {
                        piece.SpaceWidth > 0.01 ? piece.SpaceWidth : piece.SpaceNatural
                    };
                    continue;
                }
                var rights = new double[piece.SourceLength];
                if (piece.GlyphIndices != null && piece.GlyphChars != null)
                {
                    // Une ligature porte plusieurs caractères (20/11) : son avance se partage
                    // entre eux ; un glyphe sans caractère source (le trait de coupe) s'ajoute au dernier.
                    double total = 0;
                    var c = 0;
                    for (var g = 0; g < piece.Advances.Length; g++)
                    {
                        var advance = piece.Advances[g];
                        var n = Math.Min(g < piece.GlyphChars.Length ? piece.GlyphChars[g] : 1, piece.SourceLength - c);
                        for (var k = 1; k <= n; k++) rights[c++] = (total + advance * k / n) * piece.ScaleX;
                        total += advance;
                        if (n <= 0 && c > 0) rights[c - 1] = total * piece.ScaleX;
                    }
                    for (; c < piece.SourceLength; c++) rights[c] = total * piece.ScaleX;
                }
                else if (piece.GlyphIndices != null)
                {
                    // Glyph count may exceed source length (hyphen appended):
                    // spread the visible advances over the source characters.
                    double total = 0;
                    var advances = piece.Advances;
                    var glyphsPerChar = (double)advances.Length / piece.SourceLength;
                    var g = 0;
                    for (var c = 0; c < piece.SourceLength; c++)
                    {
                        var until = (int)Math.Round((c + 1) * glyphsPerChar);
                        if (c == piece.SourceLength - 1) until = advances.Length;
                        for (; g < until && g < advances.Length; g++) total += advances[g];
                        rights[c] = total * piece.ScaleX;
                    }
                }
                else
                {
                    var width = PieceWidth(piece);
                    for (var c = 0; c < piece.SourceLength; c++)
                        rights[c] = width * (c + 1) / piece.SourceLength;
                }
                piece.CharRights = rights;
            }
        }

        /// <summary>Stacks each page's notes at the bottom of its text area,
        /// mirroring the heights reserved during placement, and positions the
        /// separator rule.</summary>
        private void PlaceNoteLines(List<ComposedPageLayout> pages, double top, double contentHeight)
        {
            foreach (var page in pages)
            {
                if (page.NoteIndices.Count == 0) { page.NotesRuleY = -1; continue; }
                var total = NotesRuleGap;
                foreach (var index in page.NoteIndices)
                    total += ParagraphHeight(Current.NoteParagraphs[index]) + NoteGap;
                var y = top + contentHeight - total + NotesRuleGap;
                // Garde de rendu : une pile de notes plus haute que la page
                // (note-fleuve sur page quasi vide) remonterait AU-DESSUS du
                // bloc de texte et se dessinerait par-dessus lui. Le filet ne
                // monte jamais plus haut que le bloc ; les lignes qui débordent
                // sous la page sont tronquées plutôt qu'empiétantes.
                if (y - 5 < top) y = top + 5;
                page.NotesRuleY = y - 5;
                var bottom = top + contentHeight;
                foreach (var index in page.NoteIndices)
                {
                    var layout = Current.NoteParagraphs[index];
                    for (var l = 0; l < layout.Lines.Count; l++)
                    {
                        if (y + layout.Lines[l].Height > bottom + 0.5) break; // tronqué
                        page.NoteLines.Add(new PlacedLine { ParagraphIndex = index, LineIndex = l, Y = y, Line = layout.Lines[l] });
                        y += layout.Lines[l].Height;
                    }
                    y += NoteGap;
                }
            }
        }

        private static int FirstChangedPage(List<ComposedPageLayout> before, List<ComposedPageLayout> after)
        {
            if (before == null) return 0;
            var common = Math.Min(before.Count, after.Count);
            for (var k = 0; k < common; k++)
            {
                if (PlacedDiffer(before[k].Lines, after[k].Lines)
                    || PlacedDiffer(before[k].NoteLines, after[k].NoteLines)
                    || Math.Abs(before[k].NotesRuleY - after[k].NotesRuleY) > 0.1) return k;
                if (before[k].WidowMarks.Count != after[k].WidowMarks.Count) return k;
                for (var i = 0; i < before[k].WidowMarks.Count; i++)
                    if (before[k].WidowMarks[i].Disabled != after[k].WidowMarks[i].Disabled
                        || Math.Abs(before[k].WidowMarks[i].Y - after[k].WidowMarks[i].Y) > 0.1)
                        return k;
                if (ImagesDiffer(before[k].Images, after[k].Images)) return k;
            }
            return before.Count == after.Count ? int.MaxValue : common;
        }

        private static bool PlacedDiffer(List<PlacedLine> a, List<PlacedLine> b)
        {
            if (a.Count != b.Count) return true;
            for (var i = 0; i < a.Count; i++)
                if (a[i].ParagraphIndex != b[i].ParagraphIndex
                    || a[i].LineIndex != b[i].LineIndex
                    || Math.Abs(a[i].Y - b[i].Y) > 0.1
                    || !SameLine(a[i].Line, b[i].Line)) return true;
            return false;
        }

        /// <summary>Deux lignes posées disent-elles la même chose ? La même
        /// ligne composée, ou — lignes composées pour leur page autour des
        /// images, objets neufs à chaque pagination — la même plage plate au
        /// même endroit avec les mêmes pièces. Le contenu d'un paragraphe
        /// édité est couvert par l'appelant (sa page compte toujours changée).</summary>
        private static bool SameLine(ComposedLine a, ComposedLine b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            if (a.Start != b.Start || a.End != b.End || a.Pieces.Count != b.Pieces.Count
                || Math.Abs(a.Height - b.Height) > 0.1) return false;
            for (var i = 0; i < a.Pieces.Count; i++)
                if (Math.Abs(a.Pieces[i].Origin.X - b.Pieces[i].Origin.X) > 0.1
                    || Math.Abs(a.Pieces[i].ScaleX - b.Pieces[i].ScaleX) > 0.001) return false;
            return true;
        }

        private static bool ImagesDiffer(List<PlacedImage> a, List<PlacedImage> b)
        {
            if (a.Count != b.Count) return true;
            for (var i = 0; i < a.Count; i++)
                if (!ReferenceEquals(a[i].Run, b[i].Run)
                    || Math.Abs(a[i].Rect.X - b[i].Rect.X) > 0.1 || Math.Abs(a[i].Rect.Y - b[i].Rect.Y) > 0.1
                    || Math.Abs(a[i].Rect.Width - b[i].Rect.Width) > 0.1 || Math.Abs(a[i].Rect.Height - b[i].Rect.Height) > 0.1
                    || a[i].Look != b[i].Look)
                    return true;
            return false;
        }

        private static int ChainStart(List<ComposedParagraphLayout> paragraphs, int p,
            int pageStartIndex, double contentHeight)
        {
            var start = p;
            while (start > pageStartIndex && paragraphs[start].Style.KeepWithPrevious)
                start--;
            if (start == pageStartIndex) return p;
            double total = 0;
            for (var i = start; i <= p; i++)
            {
                total += ParagraphHeight(paragraphs[i]);
                if (i > start) total += paragraphs[i].SpaceBefore + paragraphs[i - 1].SpaceAfter;
            }
            return total > contentHeight + 0.5 ? p : start;
        }

        private static double ParagraphHeight(ComposedParagraphLayout paragraph)
        {
            double height = 0;
            foreach (var line in paragraph.Lines) height += line.Height;
            return height;
        }
    }

    /// <summary>Static facade for one-shot composition (preview, print).
    /// fonts : le moteur de polices de l'app (WpfFontEngine ; demain Skia).</summary>
    public static class Composer
    {
        public static Composition Compose(TextDocument document, StyleSheet styles,
            PageSetup setup, Project project, IGlyphMetrics fonts)
        {
            var engine = new CompositionEngine(document, styles, setup, project, true, fonts);
            engine.ComposeAll();
            return engine.Current;
        }
    }
}
