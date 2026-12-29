using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Marabook.Model;

namespace Marabook.Print
{
    /// <summary>Une image posée sur une page (refonte des images, 0.50.0) :
    /// son run (l'ancre dans le texte), son rectangle en coordonnées de page
    /// et l'image du magasin qu'elle montre (P0 : plus de bitmap décodée ici —
    /// le rendu la décode et la met en cache ; Readable = false : illisible,
    /// un cadre de substitution).</summary>
    public class PlacedImage
    {
        public TextRun Run;
        public int ParagraphIndex;
        public Box Rect;
        public ProjectImage Stored;
        public bool Readable;
        public bool Wrap;     // texte de part et d'autre

        /// <summary>UN BLOC DE TEXTE (lot D, 05/12) : son genre (ImageLayout.BlockPull…),
        /// null pour une image. Ses lignes sont dans CaptionLines, DANS le cadre.</summary>
        public string Block;
        /// <summary>Le bloc de texte, à hauteur fixée, ne montre pas tout son texte (06/12).</summary>
        public bool BlockOverset;

        /// <summary>Un emplacement d'image encore vide (lot D, 05/12) : son cadre
        /// se voit à l'écran, rien ne s'imprime.</summary>
        public bool Slot { get { return Run != null && Run.IsImageSlot; } }
        public bool Attached; // suit la ligne de l'ancre (Y nul)

        /// <summary>LA ZONE de l'image (lot D, 05/12) : ce dans quoi elle doit
        /// tenir — la zone de texte, sa colonne ou ses colonnes, la page en
        /// placement libre. Vide quand la composition ne l'a pas dite.</summary>
        public Box Area;

        // ---- lot B (05/12) : Rect est LE CADRE, non tourné.

        /// <summary>Le cadre et son contenu (rognage, rotation, décor) : ce que dessinent l'écran et le PDF.</summary>
        public ImageFrame Frame;

        /// <summary>L'EMPRISE : le cadre tourné et sa légende — ce que le texte contourne.</summary>
        public Box Hold
        {
            get { return _held ? _hold : Rect; }
            set { _hold = value; _held = true; }
        }
        private Box _hold;
        private bool _held;

        /// <summary>Les marges d'habillage, par côté.</summary>
        public double GapLeft = CompositionEngine.ImageGap, GapTop = CompositionEngine.ImageGap,
            GapRight = CompositionEngine.ImageGap, GapBottom = CompositionEngine.ImageGap;

        /// <summary>Le texte traverse l'image (derrière ou devant lui) : elle n'est pas un obstacle.</summary>
        public bool Through;
        public bool Front; // dessinée par-dessus le texte

        /// <summary>La légende et le crédit composés : leurs lignes, à leur ordonnée de page, et leur bord gauche.</summary>
        public List<PlacedLine> CaptionLines;
        public double CaptionLeft;

        public int PixelWidth, PixelHeight;

        /// <summary>L'empreinte de ce qui se DESSINE sans déplacer le cadre (rognage, rotation,
        /// décor, légende) : une page dont seule l'apparence d'une image a changé est redessinée.</summary>
        public string Look;

        /// <summary>La largeur à laquelle l'image ENTIÈRE est rendue (celle qui fait ses ppp) : un cadre peut n'en montrer qu'une part.</summary>
        public double ContentWidth { get { return Frame != null ? Frame.Content.Width : Rect.Width; } }

        // ---- lot C (05/12)

        /// <summary>HORS-TEXTE : seule sur sa page (dans les marges, pleine page ou double page).</summary>
        public bool Plate;

        /// <summary>Dans la ligne : posée sur la ligne de base, à la place de son ancre.</summary>
        public bool Inline;

        /// <summary>La composition décide seule de sa place : elle ne se glisse ni ne se redimensionne sur la page.</summary>
        public bool Fixed { get { return Plate || Inline; } }

        /// <summary>Le numéro de figure de sa légende (0 = non numérotée).</summary>
        public int Figure;

        /// <summary>L'HABILLAGE AU CONTOUR : l'emprise horizontale du tracé, en
        /// coordonnées de page, par bandes de ContourRow px depuis ContourTop
        /// (NaN = la bande est vide). null = le texte contourne l'emprise entière.</summary>
        public double[] ContourLefts, ContourRights;
        public double ContourTop, ContourRow;

        /// <summary>Le haut du bloc de légende (qui se contourne en rectangle), ou l'infini.</summary>
        public double ContourCaptionTop = double.PositiveInfinity;

        /// <summary>Ce que le tracé occupe en largeur dans la bande [y, y+h),
        /// air d'habillage vertical compris. Faux : la bande passe à côté.</summary>
        public bool ContourSpan(double y, double h, out double x0, out double x1)
        {
            x0 = double.NaN;
            x1 = double.NaN;
            if (ContourLefts == null || ContourRow <= 0) return false;
            var from = y - GapBottom;
            var to = y + h + GapTop;
            var first = Math.Max(0, (int)Math.Floor((from - ContourTop) / ContourRow));
            var last = Math.Min(ContourLefts.Length - 1, (int)Math.Floor((to - ContourTop - 0.001) / ContourRow));
            for (var row = first; row <= last; row++)
            {
                if (double.IsNaN(ContourLefts[row])) continue;
                if (double.IsNaN(x0) || ContourLefts[row] < x0) x0 = ContourLefts[row];
                if (double.IsNaN(x1) || ContourRights[row] > x1) x1 = ContourRights[row];
            }
            if (to > ContourCaptionTop)
            {
                var hold = Hold;
                if (double.IsNaN(x0) || hold.X < x0) x0 = hold.X;
                if (double.IsNaN(x1) || hold.Right > x1) x1 = hold.Right;
            }
            return !double.IsNaN(x0);
        }
    }

    /// <summary>CompositionEngine, partie « pagination » (0.50.0). Avant, les
    /// images étaient des blocs dans la ligne ; elles sont désormais posées
    /// sur la page de leur ANCRE et le texte coule autour d'elles.
    ///
    /// Deux voies pour poser un paragraphe :
    /// — la voie PLEINE COLONNE : les lignes composées une fois pour toutes
    ///   (ComposeWithStyle), avec veuves/orphelines et blocs solidaires —
    ///   inchangée, c'est le cas de tous les paragraphes loin des images ;
    /// — la voie LIGNE À LIGNE : le paragraphe porte une ancre, ou sa bande
    ///   heurte une image de la page — ses atomes sont rejoués ligne par
    ///   ligne, chaque ligne mesurée dans les SEGMENTS que laissent les
    ///   images (« wrap » : de part et d'autre ; « exclude » : la ligne passe
    ///   dessous). Une image attachée à sa ligne apparaît quand l'ancre est
    ///   posée ; une image à position explicite peut être AU-DESSUS de son
    ///   ancre : la page est alors rejouée depuis son début avec l'image en
    ///   obstacle (au plus MaxRestarts fois). Une image reste sur la page où
    ///   son ancre est tombée d'abord, même si l'obstacle a fini par pousser
    ///   l'ancre à la page suivante (règle monotone : jamais d'oscillation).</summary>
    public partial class CompositionEngine
    {
        /// <summary>L'air entre le texte et une image, en px.</summary>
        internal const double ImageGap = 6;
        /// <summary>Le même, pour l'application (le panneau « Image » affiche la marge d'usage).</summary>
        public const double ImageGapPx = ImageGap;
        /// <summary>Un segment plus étroit ne reçoit pas de texte (≈ 3 cadratins).</summary>
        internal const double MinSegmentPx = 40;
        private const int MaxRestarts = 6;
        private const int MaxPages = 20000;

        /// <summary>Les atomes d'un paragraphe composé, gardés pour la voie
        /// ligne à ligne (faible : ils partent avec le paragraphe recomposé).</summary>
        private readonly ConditionalWeakTable<ComposedParagraphLayout, List<Atom>> _atomsOf =
            new ConditionalWeakTable<ComposedParagraphLayout, List<Atom>>();

        /// <summary>L'interligne d'un style, l'interligne du document compris.</summary>
        private double Leading(ParagraphStyle style)
        {
            var leading = style.LineHeight > 1
                ? style.LineHeight
                : style.FontSize * Math.Max(100, style.AutoLeadingPercent) / 100.0;
            // L'interligne du document (22/09) multiplie celui du style.
            if (_document.LineSpacing > 0) leading *= _document.LineSpacing;
            return leading;
        }

        private double ContentHeight
        {
            get { return Current.PageHeightPx - Current.TopPx - Current.BottomPx; }
        }

        /// <summary>Où en est le placement : le paragraphe en cours et, dedans,
        /// la prochaine ligne pleine colonne ou le prochain offset plat (voie
        /// ligne à ligne).</summary>
        private sealed class PlaceState
        {
            public int Paragraph;
            public int LineIndex;
            public int Cursor;
            public bool Shaped;
            public bool PageBreak; // la page s'est close sur un saut de page

            public PlaceState Clone() { return (PlaceState)MemberwiseClone(); }
        }

        private struct Segment
        {
            public double X, Width; // relatifs au bord gauche de la colonne
        }

        // ============================================================ colonnes (lot D, 05/12)

        // La page se remplit COLONNE PAR COLONNE : chaque colonne est un cadre
        // de texte que le même code remplit (LayoutColumn). Les lignes d'un
        // paragraphe composé une fois sont à la largeur d'une colonne ; dans
        // une colonne qui n'est pas la première, c'est une copie décalée qui
        // est posée (InColumn) — le rendu, le PDF et la vue lisent des
        // abscisses déjà justes, comme pour une ligne composée le long d'une image.
        private int _col;            // la colonne en cours
        private double _colX;        // son abscisse depuis le bord gauche de la zone de texte
        private int _colFirstLine;   // le nombre de lignes de la page à l'ouverture de la colonne
        private double _noteReserve; // la hauteur de notes réservée d'avance au bas de la page

        /// <summary>La colonne peut-elle se fermer sans rien recevoir de plus ?
        /// Oui dès que la page porte déjà une ligne, ou qu'une autre colonne
        /// suit : la pagination avance toujours.</summary>
        private bool CanDefer(ComposedPageLayout page)
        {
            return page.Lines.Count > 0 || _col < _setup.ColumnCount - 1;
        }

        private sealed class ShiftedLine
        {
            public double X;
            public int Start, End;
            public ComposedLine Line;
        }

        private readonly ConditionalWeakTable<ComposedLine, ShiftedLine> _shifted =
            new ConditionalWeakTable<ComposedLine, ShiftedLine>();

        /// <summary>La ligne d'un paragraphe composé une fois, telle que la
        /// colonne en cours la porte : elle-même dans la première, sinon sa
        /// copie décalée — gardée tant que la ligne ne change ni de colonne ni
        /// de plage (la recomposition partielle déplace les plages en place).</summary>
        private ComposedLine InColumn(ComposedLine line)
        {
            if (_colX == 0) return line;
            ShiftedLine cached;
            if (_shifted.TryGetValue(line, out cached))
            {
                if (cached.X == _colX && cached.Start == line.Start && cached.End == line.End) return cached.Line;
                _shifted.Remove(line);
            }
            cached = new ShiftedLine { X = _colX, Start = line.Start, End = line.End, Line = line.Shifted(_colX) };
            _shifted.Add(line, cached);
            return cached.Line;
        }

        /// <summary>La hauteur que les notes déjà appelées occupent au bas de la page.</summary>
        private double NotesHeightOf(ComposedPageLayout page)
        {
            if (page.NoteIndices.Count == 0) return 0;
            var total = NotesRuleGap;
            foreach (var index in page.NoteIndices)
                if (index >= 0 && index < Current.NoteParagraphs.Count)
                    total += ParagraphHeight(Current.NoteParagraphs[index]) + NoteGap;
            return total;
        }

        /// <summary>La zone qu'une image occupe en largeur : la colonne
        /// <paramref name="start"/>, ou les N colonnes d'une image qui en
        /// couvre plusieurs (elles partent de là, ramenées à gauche s'il en
        /// manque à droite).</summary>
        private void ColumnArea(ImageLayout layout, double fullLeft, int start, out double left, out double width)
        {
            var count = _setup.ColumnCount;
            if (count == 1) { left = fullLeft; width = _setup.ContentWidthPx; return; }
            var span = Math.Min(count, layout.ActiveSpan);
            start = Math.Max(0, Math.Min(start, count - span));
            left = fullLeft + _setup.ColumnXPx(start);
            width = span * _setup.ColumnWidthPx + (span - 1) * _setup.ColumnGapPx;
        }

        /// <summary>La première colonne d'une zone de <paramref name="width"/>
        /// px dont le centre est le plus près de l'abscisse donnée (depuis le
        /// bord gauche de la zone de texte).</summary>
        private int ColumnNear(double center, double width)
        {
            var step = _setup.ColumnWidthPx + _setup.ColumnGapPx;
            return step <= 0 ? 0 : (int)Math.Round((center - width / 2) / step);
        }

        // ============================================================ grille de lignes de base (lot D, 05/12)

        private double _gridStep; // le pas en px ; 0 = pas de grille

        /// <summary>Le pas de la grille : celui du document, sinon LA HAUTEUR
        /// RÉELLE d'une ligne du style Corps — pas son interligne théorique :
        /// une police dont l'œil dépasse l'interligne fait des lignes un peu
        /// plus hautes, et chacune sauterait un cran (texte en double
        /// interligne, vu le 05/12). La plus basse des lignes du corps est la
        /// ligne courante ; les autres portent un exposant, un corps plus gros.</summary>
        private double GridStepOf()
        {
            if (!_setup.BaselineGrid) return 0;
            if (_setup.BaselineStepPt > 0) return Math.Max(4, _setup.BaselineStepPt * 96.0 / 72.0);
            return AutoGridStepPx();
        }

        /// <summary>Le pas « auto » de la grille, en px, que la grille soit
        /// posée ou non (06/12 : le ruban l'affiche à côté de « auto »).</summary>
        public double AutoGridStepPx()
        {
            var body = _styles.Find("body");
            if (body == null) return 0;
            var lowest = double.MaxValue;
            var seen = 0;
            foreach (var paragraph in Current.Paragraphs)
            {
                if (paragraph == null || !ReferenceEquals(paragraph.Style, body)) continue;
                foreach (var line in paragraph.Lines)
                {
                    if (line.Height < 1 || !HasVisibleContent(line)) continue;
                    lowest = Math.Min(lowest, line.Height);
                    seen++;
                }
                if (seen > 400) break;
            }
            return Math.Max(4, lowest < double.MaxValue ? lowest : Leading(body));
        }

        /// <summary>Le haut d'une ligne ramené sur la grille : le prochain
        /// cran depuis le haut de la zone de texte. Toutes les lignes du corps
        /// ayant la même hauteur d'œil, leurs lignes de base s'alignent d'une
        /// colonne à l'autre et d'une page à l'autre.</summary>
        private double SnapY(double y)
        {
            if (_gridStep <= 0) return y;
            var top = Current.TopPx;
            var steps = Math.Ceiling((y - top) / _gridStep - 0.002); // à 2 ‰ de cran près : une ligne à peine plus haute ne saute pas un cran
            return top + Math.Max(0, steps) * _gridStep;
        }

        /// <summary>L'ordonnée où finit le paragraphe posé depuis y, grille comprise.</summary>
        private double EndOf(ComposedParagraphLayout paragraph, double y)
        {
            foreach (var line in paragraph.Lines) y = SnapY(y) + line.Height;
            return y;
        }

        // ============================================================ pagination

        /// <summary>Places every composed line on pages (no piece copies) with
        /// keeps and widow/orphan control. Space for the footnotes called from
        /// each placed line is reserved at the bottom of its page — a line and
        /// its notes always share a page. Returns the index of the first page
        /// whose content differs from the previous pagination.</summary>
        public int Repaginate()
        {
            var previous = Current.Pages;
            var pages = new List<ComposedPageLayout>();
            var paragraphs = Current.Paragraphs;
            var placedRuns = new HashSet<TextRun>();
            var state = new PlaceState();
            var plates = new List<PendingPlate>();
            NumberFigures();
            _gridStep = GridStepOf();
            Current.GridStepPx = _gridStep;
            Current.GridBaselinePx = _gridStep * 0.8;
            if (_gridStep > 0)
                foreach (var paragraph in paragraphs)
                    if (paragraph != null && paragraph.Style != null && paragraph.Style.Id == "body" && paragraph.Lines.Count > 0 && paragraph.Lines[0].Ascent >= 1)
                    {
                        Current.GridBaselinePx = paragraph.Lines[0].Ascent;
                        break;
                    }
            while (pages.Count < MaxPages)
            {
                // Chapter start of a book: land on a RECTO — an even folio
                // gets a blank verso inserted before it.
                if (state.PageBreak && state.Paragraph < paragraphs.Count
                    && paragraphs[state.Paragraph].StartOnRecto
                    && (pages.Count + 1 + Current.FolioOffset) % 2 == 0)
                    pages.Add(new ComposedPageLayout());
                var start = state.Clone();
                var obstacles = new List<PlacedImage>();
                _stopBefore = null;
                _noteReserve = 0;
                var reserveTries = 0;
                ComposedPageLayout page;
                for (var attempt = 0; ; attempt++)
                {
                    page = new ComposedPageLayout();
                    state = start.Clone();
                    LayoutPage(page, pages.Count, state, obstacles, placedRuns);
                    // Une image à position explicite découverte sur cette page :
                    // la page est rejouée avec elle en obstacle dès le début.
                    var added = false;
                    foreach (var image in page.Images)
                        if (!image.Attached && FindRun(obstacles, image.Run) == null)
                        {
                            obstacles.Add(image);
                            added = true;
                        }
                    if (added && attempt < MaxRestarts) continue;
                    // Un obstacle qui a poussé sa propre ancre à la page suivante
                    // (image en haut de page, ancre en bas) : l'image et sa
                    // ligne partent ensemble — la page se ferme AVANT la ligne
                    // de l'ancre (règle de Word : le bas de page reste vide).
                    var anchorsHere = AnchorsOn(page);
                    PlacedImage slipped = null;
                    foreach (var image in obstacles)
                        if (!anchorsHere.Contains(image.Run)) { slipped = image; break; }
                    if (slipped != null && attempt < MaxRestarts)
                    {
                        obstacles.Remove(slipped);
                        if (_stopBefore == null || IsBefore(slipped.Run, _stopBefore)) _stopBefore = slipped.Run;
                        continue;
                    }
                    // Colonnes (lot D) : les notes appelées d'une colonne rognent TOUTES
                    // les colonnes de la page — elle est rejouée avec leur hauteur réservée.
                    if (_setup.ColumnCount > 1 && reserveTries < 4)
                    {
                        var notes = NotesHeightOf(page);
                        if (notes > _noteReserve + 0.5) { _noteReserve = notes; reserveTries++; continue; }
                    }
                    break;
                }
                _stopBefore = null;
                _noteReserve = 0;
                _col = 0;
                _colX = 0;
                _colFirstLine = 0;
                // Les obstacles autour desquels le texte a coulé se dessinent ici.
                foreach (var image in obstacles)
                    if (FindRun(page.Images, image.Run) == null) page.Images.Add(image);
                foreach (var image in page.Images) placedRuns.Add(image.Run);
                pages.Add(page);
                // Les hors-texte dont l'ancre vient de tomber : leur page suit celle-ci.
                CollectPlates(page, placedRuns, plates);
                FlushPlates(pages, plates, state.Paragraph >= paragraphs.Count);
                if (state.Paragraph >= paragraphs.Count) break;
            }
            PlaceNoteLines(pages, Current.TopPx, ContentHeight);
            Current.Pages = pages;
            return FirstChangedPage(previous, pages);
        }

        // ============================================================ hors-texte (lot C, 05/12)

        private sealed class PendingPlate
        {
            public TextRun Run;
            public int Paragraph;
        }

        private static void CollectPlates(ComposedPageLayout page, HashSet<TextRun> placedRuns, List<PendingPlate> plates)
        {
            foreach (var placed in page.Lines)
                foreach (var piece in placed.Line.Pieces)
                {
                    if (!piece.IsAnchor || piece.AnchorRun == null) continue;
                    var layout = piece.AnchorRun.Image;
                    if (layout == null || !layout.IsPlate || !placedRuns.Add(piece.AnchorRun)) continue;
                    plates.Add(new PendingPlate { Run = piece.AnchorRun, Paragraph = placed.ParagraphIndex });
                }
        }

        /// <summary>Insère les pages des hors-texte en attente, dans l'ordre.
        /// Une DOUBLE PAGE commence sur une page de gauche (folio pair) : si la
        /// page qui vient est une page de droite, elle attend la suivante — le
        /// texte continue d'ici là. Au bout du texte, une page blanche l'y amène.</summary>
        private void FlushPlates(List<ComposedPageLayout> pages, List<PendingPlate> plates, bool last)
        {
            while (plates.Count > 0 && pages.Count < MaxPages)
            {
                var plate = plates[0];
                var kind = plate.Run.Image.ActivePlate;
                if (kind == ImageLayout.PlateSpread)
                {
                    if ((pages.Count + 1 + Current.FolioOffset) % 2 == 1)
                    {
                        if (!last) return;
                        pages.Add(new ComposedPageLayout());
                    }
                    for (var half = 0; half < 2; half++)
                    {
                        var side = new ComposedPageLayout { IsPlate = true };
                        side.Images.Add(BuildPlate(plate.Run, plate.Paragraph, pages.Count, kind, half));
                        pages.Add(side);
                    }
                }
                else
                {
                    var alone = new ComposedPageLayout { IsPlate = true };
                    alone.Images.Add(BuildPlate(plate.Run, plate.Paragraph, pages.Count, kind, 0));
                    pages.Add(alone);
                }
                plates.RemoveAt(0);
            }
        }

        /// <summary>L'image d'une page hors-texte. « area » : le cadre, à ses
        /// proportions, aussi grand que la zone de texte le permet, centré, sa
        /// légende dessous. « page » : le cadre couvre la page et son fond perdu.
        /// « spread » : il couvre les deux pages ; half = 0 la page de gauche,
        /// 1 la page de droite (le même cadre, vu de l'autre page). Le rognage
        /// (ajustement, grossissement, position du contenu) reste celui du cadre.</summary>
        private PlacedImage BuildPlate(TextRun run, int paragraphIndex, int pageIndex, string kind, int half)
        {
            var source = run.Image ?? new ImageLayout();
            ProjectImage stored;
            int pixelWidth, pixelHeight;
            var readable = ReadPixels(run, out stored, out pixelWidth, out pixelHeight);
            var layout = source.Clone();
            layout.Rotation = 0;
            var figure = FigureOf(run);
            var pageWidth = Current.PageWidthPx;
            var pageHeight = Current.PageHeightPx;
            Box rect;
            Box hold;
            List<PlacedLine> caption = null;
            double captionWidth = 0, captionHeight = 0;
            if (kind == ImageLayout.PlateArea)
            {
                var left = Current.LeftPxFor(pageIndex);
                var top = Current.TopPx;
                var contentWidth = _setup.ContentWidthPx;
                var contentHeight = ContentHeight;
                double w, h;
                NaturalSize(layout, pixelWidth, pixelHeight, out w, out h);
                w = Math.Max(1, w);
                h = Math.Max(1, h);
                var scale = Math.Min(contentWidth / w, contentHeight / h);
                var captionBlock = 0.0;
                if (layout.HasCaption)
                {
                    caption = ComposeCaption(layout, w * scale, figure, out captionWidth, out captionHeight);
                    captionBlock = captionHeight + CaptionGap;
                    var tighter = Math.Min(contentWidth / w, Math.Max(ImageLayout.MinSizePx, contentHeight - captionBlock) / h);
                    if (tighter < scale - 0.0001)
                    {
                        scale = tighter;
                        caption = ComposeCaption(layout, w * scale, figure, out captionWidth, out captionHeight);
                        captionBlock = captionHeight + CaptionGap;
                    }
                }
                w *= scale;
                h *= scale;
                rect = new Box(left + (contentWidth - w) / 2, top + Math.Max(0, (contentHeight - h - captionBlock) / 2), w, h);
                hold = new Box(rect.X, rect.Y, w, h + captionBlock);
            }
            else
            {
                // Pleine page, double page : ni coins, ni bordure, ni ombre — le papier s'arrête au bord.
                layout.Corner = 0;
                layout.BorderWidth = 0;
                layout.Shadow = 0;
                var bleed = ImageLayout.BleedPx;
                var width = kind == ImageLayout.PlateSpread ? pageWidth * 2 : pageWidth;
                rect = new Box(-bleed - (half == 1 ? pageWidth : 0), -bleed, width + 2 * bleed, pageHeight + 2 * bleed);
                hold = rect;
            }
            var placed = new PlacedImage
            {
                Run = run,
                ParagraphIndex = paragraphIndex,
                Rect = rect,
                Stored = stored,
                Readable = readable,
                Wrap = false,
                Attached = false,
                Frame = ImageFrame.Of(layout, rect, pixelWidth, pixelHeight),
                Hold = hold,
                Through = true,
                Plate = true,
                Figure = figure,
                PixelWidth = pixelWidth,
                PixelHeight = pixelHeight,
                Look = LookOf(source, figure) + "|" + half
            };
            if (caption != null)
            {
                var captionTop = rect.Bottom + CaptionGap;
                placed.CaptionLeft = hold.X + (hold.Width - captionWidth) / 2;
                placed.CaptionLines = new List<PlacedLine>();
                foreach (var line in caption)
                    placed.CaptionLines.Add(new PlacedLine { ParagraphIndex = -1, LineIndex = line.LineIndex, Y = captionTop + line.Y, Line = line.Line });
            }
            return placed;
        }

        // ============================================================ figures (B3 bis, 05/12)

        /// <summary>Les numéros de figure du document : chaque image à légende
        /// numérotée, dans l'ordre du texte, depuis FigureOffset (les figures
        /// des écrits qui précèdent dans le livre).</summary>
        private readonly Dictionary<TextRun, int> _figures = new Dictionary<TextRun, int>();

        private void NumberFigures()
        {
            _figures.Clear();
            var number = FigureOffset;
            foreach (var paragraph in _document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.ImageId != null && run.Image != null && run.Image.Numbered) _figures[run] = ++number;
        }

        private int FigureOf(TextRun run)
        {
            int number;
            return run != null && _figures.TryGetValue(run, out number) ? number : 0;
        }

        /// <summary>L'image du magasin et ses pixels, lus dans l'en-tête (rien n'est décodé).</summary>
        private bool ReadPixels(TextRun run, out ProjectImage stored, out int pixelWidth, out int pixelHeight)
        {
            stored = _project == null ? null : _project.FindImage(run.ImageId);
            pixelWidth = 0;
            pixelHeight = 0;
            var readable = stored != null && stored.Bytes != null
                && Platform.Images.TryGetSize(stored.Bytes, out pixelWidth, out pixelHeight);
            if (!readable) { pixelWidth = 0; pixelHeight = 0; }
            return readable;
        }

        // ============================================================ dans la ligne (lot C, 05/12)

        /// <summary>La taille d'une image dans la ligne : celle de son cadre,
        /// bornée à la colonne et aux quatre cinquièmes de sa hauteur.</summary>
        private void InlineSize(TextRun run, out double width, out double height)
        {
            ProjectImage stored;
            int pixelWidth, pixelHeight;
            ReadPixels(run, out stored, out pixelWidth, out pixelHeight);
            NaturalSize(run.Image, pixelWidth, pixelHeight, out width, out height);
            var maxWidth = _setup.ColumnWidthPx;
            var maxHeight = (_setup.PageHeightMm - _setup.MarginTopMm - _setup.MarginBottomMm) * PageSetup.PxPerMm * 0.8;
            var factor = Math.Min(1, Math.Min(maxWidth / Math.Max(1, width), maxHeight / Math.Max(1, height)));
            width = Math.Max(1, width * factor);
            height = Math.Max(1, height * factor);
        }

        private PlacedImage BuildInlineImage(TextRun run, int paragraphIndex, double x, double y, double width, double height)
        {
            ProjectImage stored;
            int pixelWidth, pixelHeight;
            var readable = ReadPixels(run, out stored, out pixelWidth, out pixelHeight);
            var layout = run.Image.Clone();
            layout.Rotation = 0;
            var rect = new Box(x, y, width, height);
            return new PlacedImage
            {
                Run = run,
                ParagraphIndex = paragraphIndex,
                Rect = rect,
                Stored = stored,
                Readable = readable,
                Wrap = false,
                Attached = true,
                Frame = ImageFrame.Of(layout, rect, pixelWidth, pixelHeight),
                Hold = rect,
                GapLeft = 0, GapTop = 0, GapRight = 0, GapBottom = 0,
                Through = true,
                Inline = true,
                PixelWidth = pixelWidth,
                PixelHeight = pixelHeight,
                Look = LookOf(run.Image, 0)
            };
        }

        private static PlacedImage FindRun(List<PlacedImage> images, TextRun run)
        {
            foreach (var image in images)
                if (ReferenceEquals(image.Run, run)) return image;
            return null;
        }

        /// <summary>L'ancre devant laquelle la page en cours doit se fermer
        /// (son image l'avait poussée à la page suivante), ou null.</summary>
        private TextRun _stopBefore;

        /// <summary>Les runs d'ancre présents dans les lignes posées d'une page.</summary>
        private static HashSet<TextRun> AnchorsOn(ComposedPageLayout page)
        {
            var anchors = new HashSet<TextRun>();
            foreach (var placed in page.Lines)
                foreach (var piece in placed.Line.Pieces)
                    if (piece.IsAnchor && piece.AnchorRun != null) anchors.Add(piece.AnchorRun);
            return anchors;
        }

        /// <summary>a précède-t-il b dans le document ?</summary>
        private bool IsBefore(TextRun a, TextRun b)
        {
            foreach (var paragraph in _document.Paragraphs)
                foreach (var run in paragraph.Runs)
                {
                    if (ReferenceEquals(run, a)) return true;
                    if (ReferenceEquals(run, b)) return false;
                }
            return false;
        }

        private static bool ContainsAnchor(List<ComposedLine> lines, TextRun run)
        {
            if (run == null) return false;
            foreach (var line in lines)
                foreach (var piece in line.Pieces)
                    if (piece.IsAnchor && ReferenceEquals(piece.AnchorRun, run)) return true;
            return false;
        }

        /// <summary>Les obstacles courants d'une page : ses images posées et
        /// celles héritées des rejeux.</summary>
        private static List<PlacedImage> ActiveObstacles(ComposedPageLayout page, List<PlacedImage> obstacles)
        {
            if (obstacles.Count == 0) return page.Images;
            var active = new List<PlacedImage>(page.Images);
            foreach (var image in obstacles)
                if (FindRun(active, image.Run) == null) active.Add(image);
            return active;
        }

        private static void Close(PlaceState state, int paragraph, int lineIndex, int cursor, bool shaped, bool pageBreak)
        {
            state.Paragraph = paragraph;
            state.LineIndex = lineIndex;
            state.Cursor = cursor;
            state.Shaped = shaped;
            state.PageBreak = pageBreak;
        }

        /// <summary>Remplit UNE page depuis l'état donné ; à la sortie, l'état
        /// dit où la page suivante reprend (ou Paragraph = Count : fini).</summary>
        private void LayoutPage(ComposedPageLayout page, int pageIndex, PlaceState state,
            List<PlacedImage> obstacles, HashSet<TextRun> placedRuns)
        {
            var columns = _setup.ColumnCount;
            for (var c = 0; c < columns; c++)
            {
                _col = c;
                _colX = _setup.ColumnXPx(c);
                _colFirstLine = page.Lines.Count;
                LayoutColumn(page, pageIndex, state, obstacles, placedRuns);
                if (state.Paragraph >= Current.Paragraphs.Count || state.PageBreak) break;
            }
        }

        /// <summary>Remplit UNE colonne de la page (lot D, 05/12 — la page
        /// entière à une colonne) depuis l'état donné.</summary>
        private void LayoutColumn(ComposedPageLayout page, int pageIndex, PlaceState state,
            List<PlacedImage> obstacles, HashSet<TextRun> placedRuns)
        {
            var paragraphs = Current.Paragraphs;
            var top = Current.TopPx;
            var contentHeight = ContentHeight;
            var left = Current.LeftPxFor(pageIndex) + _colX;
            var contentWidth = _setup.ColumnWidthPx;
            var y = top;
            var noteHeight = NotesHeightOf(page); // reserved at the current page's bottom
            var pageStartIndex = state.Paragraph;
            var lineIndex = state.LineIndex;
            var cursor = state.Cursor;
            var shaped = state.Shaped;
            state.PageBreak = false;

            for (var p = state.Paragraph; p < paragraphs.Count; p++)
            {
                if (p != state.Paragraph) { lineIndex = 0; cursor = 0; shaped = false; }
                var paragraph = paragraphs[p];
                var atStart = lineIndex == 0 && cursor == 0;
                if (atStart && paragraph.PageBreakBefore && page.Lines.Count > 0)
                {
                    Close(state, p, 0, 0, false, true);
                    return;
                }
                if (atStart) y += paragraph.SpaceBefore;

                // La voie ligne à ligne : le paragraphe porte une ancre, ou sa
                // bande sur cette page heurte une image.
                if (!shaped && (paragraph.HasAnchor
                    || IntersectsObstacles(p, lineIndex, y, left, contentWidth, ActiveObstacles(page, obstacles))))
                {
                    shaped = true;
                    cursor = lineIndex > 0 && lineIndex < paragraph.Lines.Count ? paragraph.Lines[lineIndex].Start : 0;
                }
                if (shaped)
                {
                    if (PlaceShaped(page, pageIndex, p, ref cursor, ref y, ref noteHeight, obstacles, placedRuns))
                    {
                        Close(state, p, 0, cursor, true, false);
                        return;
                    }
                    y += paragraph.SpaceAfter;
                    continue;
                }

                // ---- la voie pleine colonne (les lignes composées une fois)
                var height = ParagraphHeight(paragraph);
                var wholeNotes = 0.0;
                {
                    var anyOnPage = page.NoteIndices.Count > 0;
                    foreach (var line in paragraph.Lines)
                    {
                        var extra = LineNotesHeight(paragraph, line, !anyOnPage);
                        if (extra > 0) anyOnPage = true;
                        wholeNotes += extra;
                    }
                }
                var fitsWhole = (_gridStep > 0 ? EndOf(paragraph, y) : y + height) <= top + contentHeight - Math.Max(_noteReserve, noteHeight + wholeNotes) + 0.5;
                if (!fitsWhole && paragraph.Style.KeepLinesTogether
                    && height <= contentHeight && CanDefer(page))
                {
                    var chainStart = ChainStart(paragraphs, p, pageStartIndex, contentHeight);
                    if (chainStart < p)
                    {
                        // La page se ferme AVANT la chaîne solidaire : ce qui
                        // en était déjà posé est retiré, elle repart entière.
                        Truncate(page, chainStart);
                        Close(state, chainStart, 0, 0, false, false);
                        return;
                    }
                    Close(state, p, 0, 0, false, false);
                    return;
                }

                while (lineIndex < paragraph.Lines.Count)
                {
                    var remaining = paragraph.Lines.Count - lineIndex;
                    var fit = 0;
                    var probe = y;
                    var probeNotes = 0.0;
                    var probeAny = page.NoteIndices.Count > 0;
                    for (var k = lineIndex; k < paragraph.Lines.Count; k++)
                    {
                        var candidate = paragraph.Lines[k];
                        var extra = LineNotesHeight(paragraph, candidate, !probeAny);
                        probe = SnapY(probe);
                        if (probe + candidate.Height
                            > top + contentHeight - Math.Max(_noteReserve, noteHeight + probeNotes + extra) + 0.5) break;
                        probe += candidate.Height;
                        probeNotes += extra;
                        if (extra > 0) probeAny = true;
                        fit++;
                    }
                    var pageEmpty = page.Lines.Count == _colFirstLine && y <= top + paragraph.SpaceBefore + 0.5;
                    if (fit < remaining)
                    {
                        // Contrôle veuves/orphelines 2/2 — débrayable paragraphe
                        // par paragraphe (AllowWidows) : la correction saute,
                        // le marqueur de marge reste (grisé) pour la rétablir.
                        var allow = p < _document.Paragraphs.Count
                            && _document.Paragraphs[p].AllowWidows;
                        var adjusted = false;
                        if (remaining - fit == 1 && fit > 1)
                        {
                            adjusted = true;
                            if (!allow) fit--;
                        }
                        if (fit == 1 && lineIndex == 0 && remaining >= 2 && !pageEmpty)
                        {
                            adjusted = true;
                            if (!allow) fit = 0;
                        }
                        if (fit <= 0 && pageEmpty) fit = 1;
                        // Pas de mot coupé d'une page à l'autre (20/11) : la
                        // ligne qui finit sur un trait d'union ne ferme pas la
                        // page, elle passe à la suivante — sans laisser pour
                        // autant une orpheline derrière elle.
                        if (fit > 0 && paragraph.Lines[lineIndex + fit - 1].Hyphenated)
                        {
                            var less = fit - 1;
                            if (less == 1 && lineIndex == 0 && !allow) less = 0;
                            if (less > 0 || !pageEmpty) fit = less;
                        }
                        if (adjusted)
                        {
                            // Le bas des lignes gardées — sur la grille quand elle est posée (06/12).
                            var keptEnd = y;
                            for (var k = 0; k < fit && lineIndex + k < paragraph.Lines.Count; k++)
                                keptEnd = SnapY(keptEnd) + paragraph.Lines[lineIndex + k].Height;
                            page.WidowMarks.Add(new WidowMark
                            {
                                ParagraphIndex = p,
                                Y = Math.Min(keptEnd, top + contentHeight - 14),
                                Disabled = allow
                            });
                        }
                    }
                    for (var k = 0; k < fit; k++)
                    {
                        var line = paragraph.Lines[lineIndex];
                        y = SnapY(y);
                        page.Lines.Add(new PlacedLine { ParagraphIndex = p, LineIndex = lineIndex, Y = y, Column = _col, Line = InColumn(line) });
                        noteHeight += AddLineNotes(page, paragraph, line);
                        y += line.Height;
                        lineIndex++;
                    }
                    if (lineIndex < paragraph.Lines.Count)
                    {
                        Close(state, p, lineIndex, 0, false, false);
                        return;
                    }
                }
                y += paragraph.SpaceAfter;
            }
            Close(state, paragraphs.Count, 0, 0, false, false);
        }

        /// <summary>Retire de la page tout ce qui appartient aux paragraphes à
        /// partir de <paramref name="fromParagraph"/> (chaîne solidaire qui
        /// repart sur la page suivante) et recompte ses notes.</summary>
        private void Truncate(ComposedPageLayout page, int fromParagraph)
        {
            page.Lines.RemoveAll(delegate(PlacedLine placed) { return placed.ParagraphIndex >= fromParagraph; });
            page.Images.RemoveAll(delegate(PlacedImage image) { return image.ParagraphIndex >= fromParagraph; });
            page.WidowMarks.RemoveAll(delegate(WidowMark mark) { return mark.ParagraphIndex >= fromParagraph; });
            page.NoteIndices.Clear();
            foreach (var placed in page.Lines)
                AddLineNotes(page, Current.Paragraphs[placed.ParagraphIndex], placed.Line);
        }

        /// <summary>La bande qu'occuperaient les lignes restantes du paragraphe
        /// (pleine colonne) depuis y heurte-t-elle une image de la page ?</summary>
        private bool IntersectsObstacles(int p, int lineIndex, double y, double left, double contentWidth,
            List<PlacedImage> obstacles)
        {
            if (obstacles.Count == 0) return false;
            var layout = Current.Paragraphs[p];
            var height = 0.0;
            for (var l = lineIndex; l < layout.Lines.Count; l++) height += layout.Lines[l].Height;
            var bottom = Math.Min(y + height, Current.TopPx + ContentHeight);
            if (bottom <= y) return false;
            foreach (var image in obstacles)
                if (Overlaps(image, y, bottom - y, left, contentWidth)) return true;
            return false;
        }

        /// <summary>Une image (avec son air) touche-t-elle la bande [y, y+h)
        /// de la colonne ?</summary>
        private static bool Overlaps(PlacedImage image, double y, double h, double left, double width)
        {
            if (image.Through) return false; // derrière ou devant le texte (lot B) : il ne s'écarte pas
            var rect = image.Hold;
            return rect.Bottom + image.GapBottom > y + 0.01 && rect.Y - image.GapTop < y + h - 0.01
                && rect.Right > left + 0.01 && rect.X < left + width - 0.01;
        }

        /// <summary>Les segments de colonne disponibles pour une ligne de
        /// hauteur h à l'ordonnée y — y peut descendre (image « exclude »,
        /// ou image « wrap » qui ne laisse rien d'utilisable).</summary>
        private static List<Segment> SlotsAt(ref double y, double h, double left, double width,
            List<PlacedImage> obstacles)
        {
            var result = new List<Segment>();
            for (var guard = 0; guard < 64; guard++)
            {
                var pushed = false;
                foreach (var image in obstacles)
                {
                    if (image.Wrap || !Overlaps(image, y, h, left, width)) continue;
                    y = image.Hold.Bottom + image.GapBottom;
                    pushed = true;
                }
                if (pushed) continue; // tout se reteste à la nouvelle ordonnée
                result.Clear();
                result.Add(new Segment { X = 0, Width = width });
                foreach (var image in obstacles)
                {
                    if (!image.Wrap || !Overlaps(image, y, h, left, width)) continue;
                    var cut0 = image.Hold.X - image.GapLeft - left;
                    var cut1 = image.Hold.Right + image.GapRight - left;
                    if (image.ContourLefts != null)
                    {
                        // Au contour (lot C) : la ligne n'évite que ce que le tracé occupe à sa hauteur.
                        // Un côté trop étroit pour le texte le long du CADRE reste fermé :
                        // sans cela, quelques mots s'y glisseraient ligne par ligne, au gré
                        // du tracé, et la lecture sauterait par-dessus l'image.
                        double c0, c1;
                        if (!image.ContourSpan(y, h, out c0, out c1)) continue;
                        var leftOpen = cut0 >= MinSegmentPx;
                        var rightOpen = width - cut1 >= MinSegmentPx;
                        cut0 = leftOpen ? c0 - image.GapLeft - left : 0;
                        cut1 = rightOpen ? c1 + image.GapRight - left : width;
                    }
                    var next = new List<Segment>();
                    foreach (var segment in result)
                    {
                        var a = segment.X;
                        var b = segment.X + segment.Width;
                        if (cut1 <= a || cut0 >= b) { next.Add(segment); continue; }
                        if (cut0 > a) next.Add(new Segment { X = a, Width = cut0 - a });
                        if (cut1 < b) next.Add(new Segment { X = cut1, Width = b - cut1 });
                    }
                    result = next;
                }
                result.RemoveAll(delegate(Segment segment) { return segment.Width < MinSegmentPx; });
                if (result.Count > 0) return result;
                // Rien d'utilisable de part et d'autre : sous la plus basse
                // des images qui coupent la ligne.
                var lowest = double.MinValue;
                var contoured = false;
                foreach (var image in obstacles)
                    if (image.Wrap && Overlaps(image, y, h, left, width))
                    {
                        lowest = Math.Max(lowest, image.Hold.Bottom + image.GapBottom);
                        if (image.ContourLefts != null
                            && (image.Hold.X - image.GapLeft - left >= MinSegmentPx || left + width - image.Hold.Right - image.GapRight >= MinSegmentPx))
                            contoured = true; // un côté ouvert : le tracé peut laisser passer la ligne plus bas
                    }
                if (lowest == double.MinValue) break;
                // Un tracé s'affine plus bas : la ligne descend d'un cran, pas sous toute l'image.
                y = contoured ? Math.Min(lowest, y + Math.Max(2, h / 2)) : lowest;
            }
            result.Clear();
            result.Add(new Segment { X = 0, Width = width });
            return result;
        }

        /// <summary>Une ligne plus haute que l'interligne prévu peut heurter une
        /// image « exclude » sous elle : elle passe dessous (sa largeur ne
        /// change pas).</summary>
        private static void PushBelowExclude(ref double y, double h, double left, double width,
            List<PlacedImage> obstacles)
        {
            for (var guard = 0; guard < 16; guard++)
            {
                var pushed = false;
                foreach (var image in obstacles)
                {
                    if (image.Wrap || !Overlaps(image, y, h, left, width)) continue;
                    y = image.Hold.Bottom + image.GapBottom;
                    pushed = true;
                }
                if (!pushed) return;
            }
        }

        private static bool HasVisibleContent(ComposedLine line)
        {
            foreach (var piece in line.Pieces)
                if (piece.HasText || piece.IsRule) return true;
            return false;
        }

        /// <summary>Positionne l'index d'atome sur l'offset plat de reprise ;
        /// un mot coupé par une césure à la page d'avant repart de sa fin.</summary>
        private void SkipTo(List<Atom> atoms, ref int index, int cursor, ParagraphStyle style)
        {
            if (cursor <= 0) return;
            while (index < atoms.Count)
            {
                var atom = atoms[index];
                if (atom.SourceStart < 0) { index++; continue; } // décor (puce, numéro) : jamais en milieu de paragraphe
                var end = atom.SourceStart + atom.SourceLength;
                if (end <= cursor) { index++; continue; }
                if (atom.SourceStart < cursor && atom.Text != null && !atom.IsSpace && !atom.Superscript)
                {
                    var cut = cursor - atom.SourceStart;
                    if (cut > 0 && cut < atom.Text.Length)
                    {
                        var rest = atom.Text.Substring(cut);
                        atoms[index] = new Atom
                        {
                            Text = rest,
                            Width = MeasureText(rest, atom.Font, atom.Size, atom.Tracking, atom.Shaping),
                            Shaping = atom.Shaping,
                            SpaceWidth = atom.SpaceWidth,
                            Font = atom.Font,
                            Size = atom.Size,
                            Ink = atom.Ink,
                            Tracking = atom.Tracking,
                            Underline = atom.Underline,
                            Strike = atom.Strike,
                            Highlight = atom.Highlight,
                            SourceStart = cursor,
                            SourceLength = atom.SourceLength - cut,
                            Breaks = atom.Breaks == null ? null : FrenchHyphenator.BreakPoints(rest,
                                style.HyphenMinWordLength, style.HyphenMinBefore, style.HyphenMinAfter)
                        };
                    }
                }
                return;
            }
        }

        private static int PlacedLinesOf(ComposedPageLayout page, int paragraphIndex)
        {
            var count = 0;
            foreach (var placed in page.Lines)
                if (placed.ParagraphIndex == paragraphIndex) count++;
            return count;
        }

        /// <summary>La voie ligne à ligne : pose le paragraphe p depuis
        /// l'offset plat <paramref name="cursor"/>, ligne après ligne, dans
        /// les segments que laissent les images. Rend vrai quand la page est
        /// pleine (cursor = l'offset de reprise), faux quand le paragraphe est
        /// entièrement posé. Le contrôle des veuves et des orphelines s'y fait
        /// aussi (lot C, 05/12) : HoldWidows, à la fermeture de la page.</summary>
        private bool PlaceShaped(ComposedPageLayout page, int pageIndex, int p, ref int cursor,
            ref double y, ref double noteHeight, List<PlacedImage> obstacles, HashSet<TextRun> placedRuns)
        {
            var layout = Current.Paragraphs[p];
            var paragraph = _document.Paragraphs[p];
            var style = layout.Style;
            var top = Current.TopPx;
            var bottom = top + ContentHeight;
            // La colonne en cours (lot D) : sa largeur, et son bord gauche dans la page.
            var contentWidth = _setup.ColumnWidthPx;
            var pageLeft = Current.LeftPxFor(pageIndex);
            var left = pageLeft + _colX;

            List<Atom> cached;
            if (!_atomsOf.TryGetValue(layout, out cached))
                cached = BuildAtoms(paragraph, style, _listNumbers[p], _noteBases[p]);
            var atoms = new List<Atom>(cached);
            var index = 0;
            SkipTo(atoms, ref index, cursor, style);
            var align = paragraph.AlignOverride ?? style.Align;
            var leading = Leading(style);
            double leftIndent, firstX;
            paragraph.EffectiveIndents(style, out leftIndent, out firstX);
            // Le retrait suspendu des listes (15/10) : celui posé par la
            // composition de base, sinon la marque à sa largeur naturelle.
            var hang = paragraph.ListKind == null ? leftIndent
                : layout.ListHang ?? firstX + MarkerWidth(cached);
            var first = cursor == 0;
            var consecutiveHyphens = 0;
            var lineCounter = PlacedLinesOf(page, p);
            var marks = new List<ShapedMark>(); // une marque par ligne posée ici : de quoi la reprendre
            var fullWidth = Math.Max(40, contentWidth - style.RightIndent - hang);

            while (index < atoms.Count || first)
            {
                var active = ActiveObstacles(page, obstacles);
                var lineY = SnapY(y);
                var segments = SlotsAt(ref lineY, leading, left, contentWidth, active);
                // Grille de lignes de base : une ligne poussée sous une image se recale sur la grille.
                for (var guard = 0; guard < 8 && _gridStep > 0; guard++)
                {
                    var snapped = SnapY(lineY);
                    if (snapped - lineY < 0.01) break;
                    lineY = snapped;
                    segments = SlotsAt(ref lineY, leading, left, contentWidth, active);
                }
                if (lineY + leading > bottom - Math.Max(_noteReserve, noteHeight) + 0.5 && CanDefer(page))
                {
                    HoldWidows(page, p, marks, ref atoms, ref index, ref cursor, ref consecutiveHyphens,
                        ref y, ref noteHeight, style, fullWidth);
                    return true;
                }

                // De quoi revenir en arrière si la ligne ne tient pas : la
                // césure remplace des atomes de la liste.
                var snapshot = new List<Atom>(atoms);
                var snapIndex = index;
                var snapCursor = cursor;
                var snapHyphens = consecutiveHyphens;
                var snapFirst = first;

                var lines = new List<ComposedLine>();
                foreach (var segment in segments)
                {
                    var s0 = Math.Max(segment.X, first ? firstX : hang);
                    var s1 = Math.Min(segment.X + segment.Width, contentWidth - style.RightIndent);
                    if (s1 - s0 < MinSegmentPx && segments.Count > 1) continue;
                    var avail = Math.Max(40, s1 - s0);
                    var line = FillLine(atoms, ref index, ref cursor, avail, style, ref consecutiveHyphens);
                    line.EndsParagraph = index >= atoms.Count;
                    if (line.EndsParagraph) line.End = layout.FlatLength;
                    var lineAvail = avail - (line.EndsParagraph ? style.LastLineIndent : 0);
                    ExpandLeaders(line, lineAvail);
                    if (!line.ForcedBreak) JustifyLine(line, lineAvail, align, style);
                    var x = s0;
                    if (align == "center") x += Math.Max(0, (lineAvail - LineWidth(line)) / 2);
                    else if (align == "right") x += Math.Max(0, lineAvail - LineWidth(line));
                    OffsetLine(line, x + _colX);
                    FinalizeCharRights(line);
                    if (first && paragraph.ListKind != null)
                    {
                        var textX = FirstSourceX(line);
                        if (textX.HasValue) hang = textX.Value - _colX;
                    }
                    line.Height = line.Height < 1 ? leading : Math.Max(line.Height, leading);
                    lines.Add(line);
                    first = false;
                    if (index >= atoms.Count) break;
                }
                if (lines.Count == 0)
                {
                    // Tous les segments trop étroits pour les retraits : sous
                    // l'image la plus basse qui coupe la ligne.
                    var lowest = lineY;
                    var contoured = false;
                    foreach (var image in active)
                        if (Overlaps(image, lineY, leading, left, contentWidth))
                        {
                            lowest = Math.Max(lowest, image.Hold.Bottom + image.GapBottom);
                            if (image.ContourLefts != null) contoured = true;
                        }
                    // Un tracé s'affine plus bas : la ligne descend d'un cran, pas sous toute l'image.
                    y = lowest > lineY && !contoured ? lowest : lineY + leading;
                    continue;
                }
                // La page se ferme devant cette ancre (son image l'avait
                // poussée à la page suivante) — jamais sur une page vide.
                if (_stopBefore != null && CanDefer(page) && ContainsAnchor(lines, _stopBefore))
                {
                    atoms = snapshot; index = snapIndex; cursor = snapCursor;
                    consecutiveHyphens = snapHyphens; first = snapFirst;
                    return true;
                }
                var lineHeight = 0.0;
                foreach (var line in lines) lineHeight = Math.Max(lineHeight, line.Height);
                PushBelowExclude(ref lineY, lineHeight, left, contentWidth, active);
                lineY = SnapY(lineY);

                var notes = 0.0;
                var any = page.NoteIndices.Count > 0;
                foreach (var line in lines)
                {
                    var extra = LineNotesHeight(layout, line, !any);
                    if (extra > 0) any = true;
                    notes += extra;
                }
                var limit = bottom - Math.Max(_noteReserve, noteHeight + notes);
                if (lineY + lineHeight > limit + 0.5 && CanDefer(page))
                {
                    atoms = snapshot; index = snapIndex; cursor = snapCursor;
                    consecutiveHyphens = snapHyphens; first = snapFirst;
                    HoldWidows(page, p, marks, ref atoms, ref index, ref cursor, ref consecutiveHyphens,
                        ref y, ref noteHeight, style, fullWidth);
                    return true;
                }

                // Les images dont l'ancre vient d'être posée.
                var imagesHere = new List<PlacedImage>();
                var rollback = false;
                foreach (var line in lines)
                {
                    foreach (var piece in line.Pieces)
                    {
                        if (!piece.IsAnchor || piece.AnchorRun == null) continue;
                        var run = piece.AnchorRun;
                        if (placedRuns.Contains(run) || FindRun(page.Images, run) != null || FindRun(imagesHere, run) != null) continue;
                        if (run.Image != null && run.Image.IsPlate) continue; // hors-texte : sa page vient après celle-ci
                        if (run.Image != null && run.Image.IsInline && piece.Rect.Width > 0)
                        {
                            // Dans la ligne : là où est son ancre, sur la ligne de base.
                            imagesHere.Add(BuildInlineImage(run, p, pageLeft + piece.Origin.X,
                                lineY + line.Ascent - piece.Rect.Height, piece.Rect.Width, piece.Rect.Height));
                            continue;
                        }
                        var image = FindRun(obstacles, run)
                            ?? BuildPlacedImage(run, p, pageIndex, lineY, lineY + lineHeight, !HasVisibleContent(line));
                        if (image.Attached && image.Hold.Bottom > limit + 0.5)
                        {
                            // L'image attachée ne tient pas sous sa ligne : la
                            // ligne et elle passent à la page suivante — sauf
                            // sur une page vide, où l'image se réduit à la place
                            // (rebâtie à la hauteur qui reste : son emprise, légende comprise).
                            if (CanDefer(page)) { rollback = true; break; }
                            image = BuildPlacedImage(run, p, pageIndex, lineY, lineY + lineHeight, !HasVisibleContent(line),
                                Math.Max(ImageLayout.MinSizePx, limit - image.Hold.Y));
                        }
                        imagesHere.Add(image);
                    }
                    if (rollback) break;
                }
                if (rollback)
                {
                    atoms = snapshot; index = snapIndex; cursor = snapCursor;
                    consecutiveHyphens = snapHyphens; first = snapFirst;
                    return true;
                }

                marks.Add(new ShapedMark
                {
                    Atoms = snapshot, Index = snapIndex, Cursor = snapCursor, Hyphens = snapHyphens,
                    Y = y, NoteHeight = noteHeight, Lines = page.Lines.Count, LineCounter = lineCounter,
                    Images = imagesHere.Count > 0 || ContainsAnyAnchor(lines)
                });
                if (marks.Count > 3) marks[marks.Count - 4].Atoms = null; // seules les dernières lignes se reprennent
                foreach (var image in imagesHere) page.Images.Add(image);
                foreach (var line in lines)
                {
                    page.Lines.Add(new PlacedLine { ParagraphIndex = p, LineIndex = lineCounter++, Y = lineY, Column = _col, Line = line });
                    noteHeight += AddLineNotes(page, layout, line);
                }
                y = lineY + lineHeight;
                if (index >= atoms.Count)
                {
                    cursor = layout.FlatLength;
                    return false;
                }
            }
            cursor = layout.FlatLength;
            return false;
        }

        // ============================================================ veuves et orphelines autour des images (lot C)

        /// <summary>Ce qu'il faut pour reprendre une ligne posée sur la voie ligne à ligne.</summary>
        private sealed class ShapedMark
        {
            public List<Atom> Atoms;
            public int Index, Cursor, Hyphens, Lines, LineCounter;
            public double Y, NoteHeight;
            public bool Images; // la ligne porte une ancre : elle ne se reprend pas
        }

        private static bool ContainsAnyAnchor(List<ComposedLine> lines)
        {
            foreach (var line in lines)
                foreach (var piece in line.Pieces)
                    if (piece.IsAnchor) return true;
            return false;
        }

        /// <summary>LE CONTRÔLE VEUVES / ORPHELINES SUR LA VOIE LIGNE À LIGNE
        /// (lot C, 05/12) : la page se ferme au milieu du paragraphe p, dont
        /// <paramref name="marks"/> donne les lignes posées ici. La règle est
        /// celle de la pleine colonne (2 / 2) : une seule ligne resterait pour
        /// la page suivante → la dernière d'ici l'accompagne ; une seule ligne
        /// du début resterait ici → le paragraphe part entier. Débrayable
        /// paragraphe par paragraphe (AllowWidows), avec la même marque de marge.
        /// Une ligne qui porte l'ancre d'une image ne se reprend pas.</summary>
        private void HoldWidows(ComposedPageLayout page, int p, List<ShapedMark> marks,
            ref List<Atom> atoms, ref int index, ref int cursor, ref int hyphens,
            ref double y, ref double noteHeight, ParagraphStyle style, double fullWidth)
        {
            var here = marks.Count;
            if (here == 0 || index >= atoms.Count) return;
            // Ce qui reste, composé pleine colonne : une ligne, ou davantage ?
            var rest = 0;
            {
                var simulated = new List<Atom>(atoms);
                var i = index;
                var c = cursor;
                var h = hyphens;
                for (var guard = 0; guard < 3 && i < simulated.Count && rest < 2; guard++)
                {
                    var line = FillLine(simulated, ref i, ref c, fullWidth, style, ref h);
                    if (HasVisibleContent(line)) rest++;
                }
            }
            if (rest == 0) return;
            var startedHere = marks[0].Cursor == 0;
            var pull = 0;
            if (rest == 1 && here > 1) pull = 1;
            if (here - pull == 1 && startedHere && marks[0].Lines > _colFirstLine) pull = here;
            if (pull == 0) return;
            for (var k = here - pull; k < here; k++)
                if (marks[k].Images || marks[k].Atoms == null) return;
            var mark = marks[here - pull];
            if (mark.Lines <= _colFirstLine) return; // jamais une page (ni une colonne) vide
            var allow = p < _document.Paragraphs.Count && _document.Paragraphs[p].AllowWidows;
            var top = Current.TopPx;
            page.WidowMarks.Add(new WidowMark
            {
                ParagraphIndex = p,
                Y = Math.Min(allow ? y : mark.Y, top + ContentHeight - 14),
                Disabled = allow
            });
            if (allow) return;
            page.Lines.RemoveRange(mark.Lines, page.Lines.Count - mark.Lines);
            page.NoteIndices.Clear();
            foreach (var placed in page.Lines)
                AddLineNotes(page, Current.Paragraphs[placed.ParagraphIndex], placed.Line);
            atoms = mark.Atoms;
            index = mark.Index;
            cursor = mark.Cursor;
            hyphens = mark.Hyphens;
            y = mark.Y;
            noteHeight = mark.NoteHeight;
        }

        // ============================================================ géométrie des images

        /// <summary>La taille affichée d'une image : celle du placement, sinon
        /// ses pixels (à 96 dpi), sinon un cadre de substitution. pixelWidth /
        /// pixelHeight : les dimensions lues par le codec (0 = illisible).</summary>
        private static void NaturalSize(ImageLayout layout, int pixelWidth, int pixelHeight,
            out double width, out double height)
        {
            ImageLayout.NaturalSize(layout, pixelWidth, pixelHeight, out width, out height);
        }

        /// <summary>L'air entre une image et sa légende.</summary>
        internal const double CaptionGap = 4;

        /// <summary>Le rectangle de page d'une image dont l'ancre vient d'être
        /// posée : sa taille réduite à la zone (ou à la page en placement
        /// libre), sa position explicite ou attachée à la ligne de l'ancre.
        /// Lot B (05/12) : le rectangle est LE CADRE ; son emprise (Hold) — le
        /// cadre tourné, plus la légende — est ce qui doit tenir dans la zone
        /// et ce que le texte contourne. maxHoldHeight > 0 : l'emprise ne
        /// dépasse pas cette hauteur (image réduite sur une page vide).</summary>
        private PlacedImage BuildPlacedImage(TextRun run, int paragraphIndex, int pageIndex,
            double anchorTop, double anchorBottom, bool anchorLineEmpty, double maxHoldHeight = 0)
        {
            var layout = run.Image ?? new ImageLayout();
            // Les dimensions par l'en-tête (le codec ne décode qu'en dernier
            // recours) : rien n'est décodé à chaque frappe, le rendu garde la
            // bitmap dans son cache (ImageCache, 23/09).
            ProjectImage stored;
            int pixelWidth, pixelHeight;
            var readable = ReadPixels(run, out stored, out pixelWidth, out pixelHeight);
            var figure = FigureOf(run);
            // La zone de texte entière (pour la marge extérieure), puis CELLE DE
            // L'IMAGE (lot D) : la colonne de son ancre, ou les colonnes qu'elle couvre.
            var fullLeft = Current.LeftPxFor(pageIndex);
            var fullWidth = _setup.ContentWidthPx;
            var top = Current.TopPx;
            double left, contentWidth;
            ColumnArea(layout, fullLeft, _col, out left, out contentWidth);
            var contentHeight = ContentHeight;

            // Les ANCRAGES (lot C, 05/12). Vertical : collée en haut ou en bas
            // de la zone de texte. Horizontal, EN MIROIR selon le folio : bord
            // extérieur, bord de la reliure, ou marge extérieure — à droite sur
            // une page de droite (folio impair), à gauche sur une page de gauche.
            var pinV = layout.ActivePinV;
            if (pinV == ImageLayout.PinLine) pinV = null; // illisible, sans taille : elle retombe sous sa ligne
            var pinH = layout.ActivePinH;
            var recto = Current.FolioOf(pageIndex) % 2 == 1;
            var inMargin = false;
            var marginArea = new Box(0, 0, 0, 0);
            if (pinH == ImageLayout.PinMargin)
            {
                var air = recto ? layout.GapOf(0, ImageGap) : layout.GapOf(2, ImageGap);
                var room = (recto ? Current.PageWidthPx - (fullLeft + fullWidth) : fullLeft) - air - MarginEdgePx;
                if (room >= ImageLayout.MinSizePx)
                {
                    inMargin = true;
                    marginArea = new Box(recto ? fullLeft + fullWidth + air : MarginEdgePx, top, room, contentHeight);
                }
                else pinH = ImageLayout.PinOuter; // marge trop étroite : au bord extérieur de la colonne
            }
            // Placement libre : la page — ET son fond perdu pour un cadre (lot C) :
            // mené au bord, il peut le dépasser, comme l'imprimeur le demande.
            // L'image simple, elle, reste dans la page.
            var bleed = layout.Framed ? ImageLayout.BleedPx : 0;
            var area = inMargin ? marginArea
                : layout.Free
                ? new Box(-bleed, -bleed, Current.PageWidthPx + 2 * bleed, Current.PageHeightPx + 2 * bleed)
                : new Box(left, top, contentWidth, contentHeight);
            // UN BLOC DE TEXTE (lot D) : sa largeur est la sienne (celle de sa zone
            // s'il n'en a pas), sa HAUTEUR celle de son texte — ou celle qu'on lui
            // a tirée à la main (06/12), quel que soit son texte.
            BlockText block = null;
            if (run.IsTextBlock)
            {
                layout = layout.Clone();
                layout.Framed = true;
                layout.Rotation = 0;
                layout.Caption = null;
                layout.Credit = null;
                layout.Numbered = false;
                var blockWidth = Math.Min(area.Width, layout.Width > 0 ? layout.Width : inMargin || !layout.Free ? area.Width : contentWidth);
                blockWidth = Math.Max(Math.Min(BlockMinWidthPx, area.Width), blockWidth);
                block = ComposeBlock(layout, blockWidth);
                layout.Width = blockWidth;
                layout.Height = layout.BlockHeight > 0 ? Math.Max(BlockMinHeightPx, Math.Min(layout.BlockHeight, area.Height)) : block.Height;
            }
            var rotation = layout.Framed ? ImageFrame.Normalize(layout.Rotation) : 0;
            double w, h;
            NaturalSize(layout, pixelWidth, pixelHeight, out w, out h);
            var factor = block != null ? 1 : ImageFrame.FitFactor(w, h, rotation, area.Width, area.Height);
            w *= factor;
            h *= factor;

            // La légende, composée à la largeur de l'emprise ; l'ensemble doit tenir en hauteur.
            var bounds = ImageFrame.RotatedBounds(new Box(0, 0, w, h), rotation);
            List<PlacedLine> caption = null;
            double captionWidth = 0, captionHeight = 0;
            if (layout.HasCaption) caption = ComposeCaption(layout, bounds.Width, figure, out captionWidth, out captionHeight);
            var captionBlock = caption == null ? 0 : captionHeight + CaptionGap;
            var maxHeight = maxHoldHeight > 0 ? Math.Min(area.Height, maxHoldHeight) : area.Height;
            if (block == null && bounds.Height + captionBlock > maxHeight + 0.01 && bounds.Height > 0)
            {
                var shrink = Math.Max(0, maxHeight - captionBlock) / bounds.Height;
                var smallest = ImageLayout.MinSizePx / Math.Max(1, Math.Min(w, h));
                shrink = Math.Min(1, Math.Max(shrink, Math.Min(1, smallest)));
                w *= shrink;
                h *= shrink;
                bounds = ImageFrame.RotatedBounds(new Box(0, 0, w, h), rotation);
                if (caption != null)
                {
                    caption = ComposeCaption(layout, bounds.Width, figure, out captionWidth, out captionHeight);
                    captionBlock = captionHeight + CaptionGap;
                }
            }

            var gapTop = layout.GapOf(1, ImageGap);
            // POSÉE À LA MAIN dans un texte en colonnes (lot D) : elle tient dans
            // la colonne où elle a été glissée (celle sous son centre), plus dans
            // celle de son ancre. Une image qui suit sa ligne reste avec elle.
            if (_setup.ColumnCount > 1 && !inMargin && !layout.Free && pinH == null
                && layout.X.HasValue && (layout.Y.HasValue || pinV != null))
            {
                ColumnArea(layout, fullLeft, ColumnNear(layout.X.Value + bounds.X + bounds.Width / 2, contentWidth),
                    out left, out contentWidth);
                area = new Box(left, top, contentWidth, contentHeight);
            }
            double x;
            if (inMargin) x = (recto ? area.X : area.Right - bounds.Width) - bounds.X;
            else if (pinH == ImageLayout.PinOuter) x = (recto ? left + contentWidth - bounds.Width : left) - bounds.X;
            else if (pinH == ImageLayout.PinInner) x = (recto ? left : left + contentWidth - bounds.Width) - bounds.X;
            // L'abscisse choisie compte depuis le bord de la ZONE DE TEXTE, colonnes ou non.
            else x = layout.X.HasValue ? fullLeft + layout.X.Value : left + (contentWidth - w) / 2;
            var placedY = layout.Y.HasValue || pinV != null; // l'ordonnée ne dépend pas de la ligne de l'ancre
            double y;
            if (pinV == ImageLayout.PinTop) y = top - bounds.Y;
            else if (pinV == ImageLayout.PinBottom) y = top + contentHeight - (bounds.Height + captionBlock) - bounds.Y;
            else if (layout.Y.HasValue) y = top + layout.Y.Value;
            // Dans la marge, l'image se tient À CÔTÉ de sa ligne, pas dessous.
            else y = (anchorLineEmpty || inMargin ? anchorTop : anchorBottom + gapTop) - bounds.Y;
            var hold = new Box(x + bounds.X, y + bounds.Y, bounds.Width, bounds.Height + captionBlock);
            // Dans la zone (ou la page) : une image attachée ne borne que son
            // abscisse — son bas qui déborde la pousse à la page suivante.
            var clamped = ImageLayout.ClampInto(hold, area);
            var dx = clamped.X - hold.X;
            var dy = placedY ? clamped.Y - hold.Y : 0;
            var rect = new Box(x + dx, y + dy, w, h);
            hold = new Box(hold.X + dx, hold.Y + dy, hold.Width, hold.Height);
            var placed = new PlacedImage
            {
                Run = run,
                ParagraphIndex = paragraphIndex,
                Rect = rect,
                Stored = stored,
                Readable = readable,
                Wrap = layout.IsWrap,
                Attached = !placedY,
                Area = area,
                Figure = figure,
                Frame = ImageFrame.Of(layout, rect, pixelWidth, pixelHeight),
                Hold = hold,
                GapLeft = layout.GapOf(0, ImageGap),
                GapTop = gapTop,
                GapRight = layout.GapOf(2, ImageGap),
                GapBottom = layout.GapOf(3, ImageGap),
                Through = layout.IsThrough,
                Front = layout.IsFront,
                PixelWidth = pixelWidth,
                PixelHeight = pixelHeight,
                Look = LookOf(layout, figure) + (block == null ? "" : "|b|" + layout.ActiveBlockKind + "|" + layout.BlockHeight.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "|" + (layout.Text ?? ""))
            };
            if (block != null)
            {
                placed.Block = layout.ActiveBlockKind;
                placed.CaptionLeft = rect.X + block.PadX;
                placed.CaptionLines = new List<PlacedLine>();
                // Une hauteur fixée (06/12) : plus haute que le texte, un exergue s'y
                // centre entre ses filets, les autres genres restent en tête ; plus
                // basse, les lignes qui n'y tiennent pas ne se posent pas.
                var slack = rect.Height - block.Height;
                var shift = slack > 0 && placed.Block == ImageLayout.BlockPull ? slack / 2 : 0;
                foreach (var line in block.Lines)
                {
                    if (line.Y + line.Line.Height > rect.Height + 0.5) { placed.BlockOverset = true; continue; } // tant qu'elle tient dans le cadre, la ligne se montre
                    placed.CaptionLines.Add(new PlacedLine { ParagraphIndex = -1, LineIndex = line.LineIndex, Y = rect.Y + shift + line.Y, Line = line.Line });
                }
                return placed;
            }
            if (layout.IsContour) TraceContour(placed, run, bounds.Height);
            if (caption != null)
            {
                placed.ContourCaptionTop = hold.Y + bounds.Height;
                var captionTop = hold.Y + bounds.Height + CaptionGap;
                placed.CaptionLeft = hold.X + (hold.Width - captionWidth) / 2;
                placed.CaptionLines = new List<PlacedLine>();
                foreach (var line in caption)
                    placed.CaptionLines.Add(new PlacedLine { ParagraphIndex = -1, LineIndex = line.LineIndex, Y = captionTop + line.Y, Line = line.Line });
            }
            return placed;
        }

        // ============================================================ blocs de texte (lot D, 05/12)

        /// <summary>Un bloc de texte ne se compose pas plus étroit.</summary>
        public const double BlockMinWidthPx = 60;
        /// <summary>…ni plus bas, à la main comme d'office.</summary>
        public const double BlockMinHeightPx = 24;

        /// <summary>Le fond d'un encadré, et le trait des filets d'un exergue.</summary>
        public const string BlockBoxFill = "#EEECE6";
        public const double BlockRulePx = 0.8;

        private sealed class BlockText
        {
            public List<PlacedLine> Lines = new List<PlacedLine>();
            public double Height;
            public double PadX;
        }

        /// <summary>LE TEXTE D'UN BLOC, composé dans sa largeur depuis le style
        /// Corps : un EXERGUE est plus grand (× 1,4), en italique, centré,
        /// entre deux filets ; un ENCADRÉ un peu plus petit (× 0,92), sur un
        /// fond, son premier paragraphe en gras s'il en a plusieurs ; un CHAPÔ
        /// en gras, un peu plus grand (× 1,2). Les ordonnées rendues partent
        /// du haut du cadre.</summary>
        private BlockText ComposeBlock(ImageLayout layout, double width)
        {
            var kind = layout.ActiveBlockKind;
            var block = new BlockText();
            var padX = kind == ImageLayout.BlockBox ? 10.0 : 0;
            var padY = kind == ImageLayout.BlockBox ? 8.0 : kind == ImageLayout.BlockPull ? 9.0 : 0;
            block.PadX = padX;
            var contentWidth = _setup.ContentWidthPx;
            var inner = Math.Max(Math.Min(40, contentWidth), Math.Min(width - 2 * padX, contentWidth));
            var body = _styles.Find("body") ?? new ParagraphStyle();
            var parts = TextBlocks.ParagraphsOf(layout.Text);
            var scale = kind == ImageLayout.BlockPull ? 1.4 : kind == ImageLayout.BlockLead ? 1.2 : 0.92;
            var y = padY;
            for (var i = 0; i < parts.Count; i++)
            {
                var style = body.Clone();
                style.LeftIndent = 0;
                style.FirstLineIndent = 0;
                style.LastLineIndent = 0;
                style.SpaceBefore = 0;
                style.SpaceAfter = 0;
                style.RightIndent = Math.Max(0, contentWidth - inner);
                style.FontSize = Math.Max(6, style.FontSize * scale);
                if (style.LineHeight > 0) style.LineHeight *= scale;
                style.Weight = null;
                style.Italic = kind == ImageLayout.BlockPull;
                style.Bold = kind == ImageLayout.BlockLead || (kind == ImageLayout.BlockBox && i == 0 && parts.Count > 1);
                var paragraph = new TextParagraph { StyleId = "body", AlignOverride = kind == ImageLayout.BlockPull ? "center" : "left" };
                paragraph.Runs.Add(new TextRun { Text = parts[i] });
                var composed = ComposeFullWidth(paragraph, style);
                if (i > 0 && composed.Lines.Count > 0) y += composed.Lines[0].Height * 0.4;
                for (var k = 0; k < composed.Lines.Count; k++)
                {
                    block.Lines.Add(new PlacedLine { ParagraphIndex = -1, LineIndex = k, Y = y, Line = composed.Lines[k] });
                    y += composed.Lines[k].Height;
                }
            }
            block.Height = Math.Max(BlockMinHeightPx, y + padY);
            return block;
        }

        /// <summary>À combien du bord de la page s'arrête une image posée dans la marge extérieure (3 mm).</summary>
        internal const double MarginEdgePx = 3 * PageSetup.PxPerMm;

        // ---- l'habillage au contour (lot C, 05/12)

        private sealed class ContourTrace
        {
            public string Key;
            public double X, Y, Top, Row;
            public double[] Lefts, Rights;
        }

        /// <summary>Un tracé par image, gardé tant que ni le cadre ni son contenu
        /// ne changent : un cadre déplacé le décale, rien n'est recalculé à la frappe.</summary>
        private readonly Dictionary<TextRun, ContourTrace> _contours = new Dictionary<TextRun, ContourTrace>();

        private const double ContourRowPx = 2;
        private const int ContourMaskPixels = 160000;

        /// <summary>Donne à l'image posée l'emprise de son TRACÉ, bande par
        /// bande — lue dans sa transparence. Une image opaque n'en a pas : le
        /// texte contourne alors son emprise, comme « de part et d'autre ».</summary>
        private void TraceContour(PlacedImage placed, TextRun run, double boundsHeight)
        {
            var frame = placed.Frame;
            if (frame == null || placed.Stored == null) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var key = (run.ImageId ?? "") + "|" + placed.Rect.Width.ToString("R", inv) + "|" + placed.Rect.Height.ToString("R", inv) + "|" + placed.Look;
            ContourTrace trace;
            if (!_contours.TryGetValue(run, out trace) || trace.Key != key)
            {
                trace = new ContourTrace { Key = key };
                var alpha = placed.Stored.Alpha();
                if (alpha != null)
                {
                    var box = frame.Frame;
                    var scale = Math.Min(1, Math.Sqrt(ContourMaskPixels / Math.Max(1, box.Width * box.Height)));
                    var silhouette = ImageSilhouette.Of(alpha, frame, scale, 0);
                    var rows = Math.Max(1, (int)Math.Ceiling(boundsHeight / ContourRowPx));
                    trace.X = placed.Rect.X;
                    trace.Y = placed.Rect.Y;
                    trace.Top = placed.Hold.Y;
                    trace.Row = ContourRowPx;
                    trace.Lefts = new double[rows];
                    trace.Rights = new double[rows];
                    silhouette.PageSpans(frame, trace.Top, trace.Row, rows, trace.Lefts, trace.Rights);
                }
                _contours[run] = trace;
            }
            if (trace.Lefts == null) return;
            var dx = placed.Rect.X - trace.X;
            var dy = placed.Rect.Y - trace.Y;
            placed.ContourRow = trace.Row;
            placed.ContourTop = trace.Top + dy;
            if (Math.Abs(dx) < 0.0005)
            {
                placed.ContourLefts = trace.Lefts;
                placed.ContourRights = trace.Rights;
                return;
            }
            placed.ContourLefts = new double[trace.Lefts.Length];
            placed.ContourRights = new double[trace.Rights.Length];
            for (var i = 0; i < trace.Lefts.Length; i++)
            {
                placed.ContourLefts[i] = trace.Lefts[i] + dx;
                placed.ContourRights[i] = trace.Rights[i] + dx;
            }
        }

        private static string LookOf(ImageLayout layout, int figure)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var caption = layout.CaptionText(figure) + "\u0001" + (layout.Credit ?? "")
                + "\u0001" + (layout.ActivePlate ?? "") + (layout.ActivePinV ?? "") + (layout.ActivePinH ?? "") + layout.ActiveSpan;
            if (!layout.Framed) return "s|" + caption;
            return string.Join("|", new[]
            {
                "f", layout.Fit ?? "", layout.Zoom.ToString("R", inv), layout.PanX.ToString("R", inv), layout.PanY.ToString("R", inv),
                layout.Rotation.ToString("R", inv), layout.FlipH ? "h" : "", layout.FlipV ? "v" : "", layout.BorderWidth.ToString("R", inv),
                layout.BorderColor ?? "", layout.Corner.ToString("R", inv), layout.Shadow.ToString("R", inv), layout.Opacity.ToString("R", inv),
                layout.ActiveWrap, caption,
                layout.Brightness.ToString("R", inv), layout.Contrast.ToString("R", inv), layout.Gray ? "g" : ""
            });
        }

        /// <summary>LA LÉGENDE ET LE CRÉDIT d'une image (lot B, 05/12), composés
        /// dans la largeur de l'image : la légende en italique, centrée ; le
        /// crédit dessous, plus petit, calé à droite. Le corps est celui des
        /// notes de bas de page de la feuille de styles. Les ordonnées rendues
        /// partent de zéro.</summary>
        private List<PlacedLine> ComposeCaption(ImageLayout layout, double width, int figure, out double captionWidth, out double height)
        {
            var contentWidth = _setup.ContentWidthPx;
            captionWidth = Math.Max(Math.Min(60, contentWidth), Math.Min(width, contentWidth));
            var lines = new List<PlacedLine>();
            var y = 0.0;
            for (var part = 0; part < 2; part++)
            {
                // B3 bis (05/12) : la légende a SON style (« Légendes d'image »),
                // et son numéro de figure quand elle est numérotée.
                var text = part == 0 ? layout.CaptionText(figure) : layout.Credit;
                if (string.IsNullOrWhiteSpace(text)) continue;
                var style = _styles.CaptionStyle().Clone();
                style.LeftIndent = 0;
                style.FirstLineIndent = 0;
                style.LastLineIndent = 0;
                style.SpaceBefore = 0;
                style.SpaceAfter = 0;
                style.RightIndent = Math.Max(0, contentWidth - captionWidth);
                if (part == 1)
                {
                    style.FontSize = Math.Max(6, style.FontSize * 0.88);
                    if (style.LineHeight > 0) style.LineHeight *= 0.88;
                    style.Italic = false;
                    style.Bold = false;
                }
                var paragraph = new TextParagraph { StyleId = StyleSheet.CaptionId, AlignOverride = part == 0 ? null : "right" };
                paragraph.Runs.Add(new TextRun { Text = text.Replace("\r", " ").Replace("\n", " ").Trim() });
                var composed = ComposeFullWidth(paragraph, style);
                for (var k = 0; k < composed.Lines.Count; k++)
                {
                    lines.Add(new PlacedLine { ParagraphIndex = -1, LineIndex = k, Y = y, Line = composed.Lines[k] });
                    y += composed.Lines[k].Height;
                }
            }
            height = y;
            return lines;
        }
    }
}
