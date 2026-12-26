using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>ComposedView, partie « images » (refonte des images, 0.50.0) :
    /// la sélection d'une image au clic, son cadre et ses huit poignées, le
    /// glisser-déposer sur la page (et d'une page à l'autre : l'ancre suit),
    /// le redimensionnement proportionnel (Maj = libre), la grille de
    /// placement aimantée (0,5 cm, repères du centre de la page), les
    /// raccourcis d'alignement, l'habillage, le placement libre, la
    /// suppression et l'annotation. Rien de tout cela ne verrouille l'image.
    /// Seul un clic ailleurs sur la surface la désélectionne — le ruban et
    /// le rail la gardent.</summary>
    public partial class ComposedView
    {
        private const double HandleSize = 7;
        private const double DragThreshold = 3;

        private TextRun _selectedImage;

        /// <summary>Le glisser en cours : déplacement (Handle = -1) ou
        /// redimensionnement par une poignée.</summary>
        private sealed class ImageDrag
        {
            public TextRun Run;
            public int Page;
            public int Handle;
            public Point Start;
            public Rect StartRect;
            public bool Moved;
            public bool Content;              // lot B : c'est le CONTENU qu'on déplace dans son cadre
            public double StartPanX, StartPanY;
        }
        private ImageDrag _imageDrag;

        // ---- B2 bis et lot C (05/12)

        /// <summary>La poignée de ROTATION : un rond au-dessus du milieu du haut du cadre.</summary>
        private const int RotationHandle = 8;
        private const double RotationKnobOffset = 22;
        private const double RotationKnobSize = 9;

        /// <summary>Les autres images de la sélection (Ctrl + clic, même page) : alignées et réparties ensemble.</summary>
        private readonly List<TextRun> _imageExtras = new List<TextRun>();

        /// <summary>Les REPÈRES MAGNÉTIQUES montrés pendant un glisser : là où l'image s'est alignée.</summary>
        private sealed class ImageGuide
        {
            public bool Vertical;
            public double At;
        }
        private readonly List<ImageGuide> _imageGuides = new List<ImageGuide>();
        private int _imageGuidePage;
        private const double GuideReach = 5;

        /// <summary>Combien d'images sont sélectionnées (0, 1, ou davantage avec Ctrl + clic).</summary>
        public int SelectedImageCount
        {
            get
            {
                if (_selectedImage == null || _engine == null) return 0;
                int pageIndex;
                return SelectedPlacedImages(out pageIndex).Count;
            }
        }

        // ---- lot B (05/12) : le cadre

        private bool _imageContentMode;
        private bool _hitThroughLocked; // Alt enfoncé : même une image verrouillée derrière le texte se laisse saisir

        /// <summary>LE RECADRAGE : image en cadre sélectionnée, glisser dans le
        /// cadre déplace son CONTENU (le cadre ne bouge pas). Un double-clic
        /// sur un cadre l'allume et l'éteint ; changer d'image l'éteint.</summary>
        public bool ImageContentMode
        {
            get { return _imageContentMode && _selectedImage != null && _selectedImage.Image != null && _selectedImage.Image.Framed; }
            set
            {
                if (_imageContentMode == value) return;
                _imageContentMode = value;
                if (_engine != null)
                {
                    _keepScroll = true;
                    try { UpdateCaretVisual(); }
                    finally { _keepScroll = false; }
                }
                RaiseImageSelection();
            }
        }

        /// <summary>Double-clic sur une image : la coquille ouvre son panneau au rail.</summary>
        public event Action ImageActivated;

        /// <summary>Double-clic sur un emplacement d'image vide (lot D) : l'éditeur ouvre le choix du fichier.</summary>
        public event Action ImageSlotActivated;

        /// <summary>« Remplacer l'image… » du menu contextuel.</summary>
        public event Action ImageReplaceRequested;

        /// <summary>Sonde : un point du cadre de l'image sélectionnée, donné en
        /// fractions de ce cadre (0,5 ; 0,5 = son centre) dans SON repère — donc
        /// tourné avec lui —, rendu en coordonnées de la colonne.</summary>
        internal Point? ImagePointForProbe(double fx, double fy)
        {
            int pageIndex;
            var image = SelectedPlacedImage(out pageIndex);
            if (image == null) return null;
            var x = image.Rect.X + image.Rect.Width * fx;
            var y = image.Rect.Y + image.Rect.Height * fy;
            if (image.Frame != null && Math.Abs(image.Frame.Rotation) > 0.01)
            {
                var turned = image.Frame.ToPageSpace(x, y);
                x = turned.X;
                y = turned.Y;
            }
            return new Point(x, PageTop(pageIndex) + y);
        }

        /// <summary>Sonde : ce que la surcouche de l'image sélectionnée dessine — « image-frame-outline »,
        /// « image-content-outline », et « poignée » pour chaque poignée.</summary>
        internal List<string> ImageOverlayForProbe()
        {
            var found = new List<string>();
            foreach (var child in _overlay.Children)
            {
                var group = child as Canvas;
                if (group == null) continue;
                foreach (var part in group.Children)
                {
                    var shape = part as Shape;
                    if (shape == null) continue;
                    found.Add(shape.Tag as string ?? "poignée");
                }
            }
            // Hors du calque tourné : le contour d'un hors-texte, les repères, les autres images de la sélection.
            foreach (var child in _overlay.Children)
            {
                var loose = child as Shape;
                if (loose != null && loose.Tag is string) found.Add((string)loose.Tag);
            }
            return found;
        }

        /// <summary>Sonde : le centre d'une image posée, en coordonnées de la colonne.</summary>
        internal Point? ImageCenterForProbe(TextRun run)
        {
            int pageIndex;
            var image = FindPlacedImage(run, out pageIndex);
            if (image == null) return null;
            var hold = image.Rect;
            return new Point(hold.X + hold.Width / 2, PageTop(pageIndex) + hold.Y + hold.Height / 2);
        }

        /// <summary>Sonde : le haut d'une page, en coordonnées de la colonne.</summary>
        internal double PageTopForProbe(int pageIndex) { return PageTop(pageIndex); }

        private void OnImagesReady()
        {
            RedrawPages(); // une image attendue vient d'être décodée (chargement différé, 05/12)
        }

        /// <summary>Un point de page ramené dans le repère du cadre d'une image (sa rotation défaite).</summary>
        private static Point InFrame(PlacedImage image, Point point)
        {
            if (image.Frame == null || Math.Abs(image.Frame.Rotation) < 0.01) return point;
            var local = image.Frame.ToFrameSpace(point.X, point.Y);
            return new Point(local.X, local.Y);
        }

        /// <summary>L'image sélectionnée a changé (sélection, désélection,
        /// suppression) — le ruban et le rail suivent.</summary>
        public event Action ImageSelectionChanged;

        /// <summary>Le run de l'image sélectionnée, ou null.</summary>
        public TextRun SelectedImage { get { return _selectedImage; } }

        private void RaiseImageSelection()
        {
            var handler = ImageSelectionChanged;
            if (handler != null) handler();
        }

        // ============================================================ recherche

        /// <summary>Le run à un offset plat (celui qui le contient), ou null.</summary>
        private static TextRun RunAtFlat(TextParagraph paragraph, int offset)
        {
            int runIndex, inner;
            PivotEdit.Locate(paragraph, offset, out runIndex, out inner);
            return runIndex < paragraph.Runs.Count ? paragraph.Runs[runIndex] : null;
        }

        /// <summary>L'image posée pour ce run, et sa page ; null si le run
        /// n'est posé nulle part (supprimé, annulé, illisible).</summary>
        private PlacedImage FindPlacedImage(TextRun run, out int pageIndex)
        {
            pageIndex = 0;
            var composition = _engine == null ? null : _engine.Current;
            if (run == null || composition == null) return null;
            for (var k = 0; k < composition.Pages.Count; k++)
                foreach (var image in composition.Pages[k].Images)
                    if (ReferenceEquals(image.Run, run))
                    {
                        pageIndex = k;
                        return image;
                    }
            return null;
        }

        /// <summary>L'image sélectionnée telle que posée (et sa page), ou null.</summary>
        public PlacedImage SelectedPlacedImage(out int pageIndex)
        {
            return FindPlacedImage(_selectedImage, out pageIndex);
        }

        /// <summary>Le paragraphe et l'offset plat de l'ancre d'un run image.</summary>
        private bool LocateRun(TextRun run, out int paragraphIndex, out int offset)
        {
            paragraphIndex = -1;
            offset = 0;
            if (_item == null || run == null) return false;
            for (var p = 0; p < _item.Document.Paragraphs.Count; p++)
            {
                var cursor = 0;
                foreach (var candidate in _item.Document.Paragraphs[p].Runs)
                {
                    if (ReferenceEquals(candidate, run))
                    {
                        paragraphIndex = p;
                        offset = cursor;
                        return true;
                    }
                    cursor += PivotEdit.IsElement(candidate) ? 1 : (candidate.Text ?? "").Length;
                }
            }
            return false;
        }

        /// <summary>Le run image ancré à cet endroit du document, ou null.</summary>
        private TextRun ImageRunAt(int paragraphIndex, int offset)
        {
            if (_item == null || paragraphIndex < 0 || paragraphIndex >= _item.Document.Paragraphs.Count) return null;
            var cursor = 0;
            foreach (var candidate in _item.Document.Paragraphs[paragraphIndex].Runs)
            {
                if (cursor == offset && candidate.ImageId != null) return candidate;
                cursor += PivotEdit.IsElement(candidate) ? 1 : (candidate.Text ?? "").Length;
                if (cursor > offset) break;
            }
            return null;
        }

        private int PageIndexAt(Point point)
        {
            return PageIndexAt(point.Y); // pages disposées (hotfix 1.0.3-a)
        }

        /// <summary>Les huit poignées d'un rectangle (coordonnées de page) :
        /// haut-gauche puis dans le sens horaire.</summary>
        private static Rect[] HandleRects(Rect rect)
        {
            var h = HandleSize;
            var cx = rect.X + rect.Width / 2 - h / 2;
            var cy = rect.Y + rect.Height / 2 - h / 2;
            var x0 = rect.X - h / 2;
            var x1 = rect.Right - h / 2;
            var y0 = rect.Y - h / 2;
            var y1 = rect.Bottom - h / 2;
            return new[]
            {
                new Rect(x0, y0, h, h), new Rect(cx, y0, h, h), new Rect(x1, y0, h, h),
                new Rect(x1, cy, h, h), new Rect(x1, y1, h, h), new Rect(cx, y1, h, h),
                new Rect(x0, y1, h, h), new Rect(x0, cy, h, h)
            };
        }

        /// <summary>Ce qu'il y a sous un point de la colonne : une poignée de
        /// l'image sélectionnée (handle 0–7), sinon une image (handle -1) —
        /// la dernière posée en premier (elle est dessinée dessus).</summary>
        private bool HitImage(Point point, out PlacedImage image, out int pageIndex, out int handle)
        {
            image = null;
            handle = -1;
            pageIndex = 0;
            var composition = _engine == null ? null : _engine.Current;
            if (composition == null || composition.Pages.Count == 0) return false;
            pageIndex = PageIndexAt(point);
            var inPage = new Point(point.X, point.Y - PageTop(pageIndex));
            var page = composition.Pages[pageIndex];
            if (_selectedImage != null)
            {
                var selected = FindRunOnPage(page, _selectedImage);
                // Ni poignées sur une image verrouillée, ni sur un hors-texte (sa page décide de sa taille).
                if (selected != null && !selected.Plate && !(selected.Run.Image != null && selected.Run.Image.IsLocked))
                {
                    var handles = HandleRects(selected.Rect.ToRect());
                    var local = InFrame(selected, inPage);
                    for (var i = 0; i < handles.Length; i++)
                    {
                        var zone = handles[i];
                        zone = zone.Inflate(2);
                        if (zone.Contains(local)) { image = selected; handle = i; return true; }
                    }
                    // La poignée de rotation (B2 bis) : un cadre seulement, dans son repère.
                    if (HasRotationKnob(selected))
                    {
                        var kx = selected.Rect.X + selected.Rect.Width / 2 - local.X;
                        var ky = selected.Rect.Y - RotationKnobOffset - local.Y;
                        if (kx * kx + ky * ky <= (RotationKnobSize / 2 + 3) * (RotationKnobSize / 2 + 3))
                        {
                            image = selected;
                            handle = RotationHandle;
                            return true;
                        }
                    }
                }
            }
            // D'abord ce qui est dessiné dessus : les cadres « devant le texte », puis les autres.
            for (var pass = 0; pass < 2; pass++)
                for (var i = page.Images.Count - 1; i >= 0; i--)
                {
                    var candidate = page.Images[i];
                    if (candidate.Front != (pass == 0)) continue;
                    // Verrouillée DERRIÈRE le texte : le clic va au texte qui la couvre (Alt + clic la saisit).
                    var layout = candidate.Run.Image;
                    if (layout != null && layout.IsLocked && candidate.Through && !candidate.Front && !_hitThroughLocked
                        && !ReferenceEquals(candidate.Run, _selectedImage)) continue;
                    var local = InFrame(candidate, inPage);
                    if (candidate.Rect.Contains(local.X, local.Y)) { image = candidate; return true; }
                }
            return false;
        }

        private bool HasRotationKnob(PlacedImage image)
        {
            var layout = image == null ? null : image.Run.Image;
            return layout != null && layout.Framed && !layout.IsLocked && !image.Fixed && !ReadOnly && image.Block == null; // un bloc de texte ne tourne pas
        }

        private static PlacedImage FindRunOnPage(ComposedPageLayout page, TextRun run)
        {
            foreach (var image in page.Images)
                if (ReferenceEquals(image.Run, run)) return image;
            return null;
        }

        /// <summary>Le curseur à montrer sur ce point, ou null (texte).</summary>
        private Cursor ImageCursorAt(Point point)
        {
            PlacedImage image;
            int pageIndex, handle;
            if (!HitImage(point, out image, out pageIndex, out handle)) return null;
            var hitLayout = image.Run.Image;
            if (hitLayout != null && hitLayout.IsLocked) return new Cursor(StandardCursorType.Arrow);
            if (handle < 0 && ImageContentMode && ReferenceEquals(image.Run, _selectedImage)) return new Cursor(StandardCursorType.Hand);
            if (handle < 0 && image.Fixed) return new Cursor(StandardCursorType.Arrow); // sa place n'est pas à elle : rien à glisser
            switch (handle)
            {
                case RotationHandle: return new Cursor(StandardCursorType.Hand);
                case 0: case 4: return new Cursor(StandardCursorType.TopLeftCorner);
                case 2: case 6: return new Cursor(StandardCursorType.TopRightCorner);
                case 1: case 5: return new Cursor(StandardCursorType.SizeNorthSouth);
                case 3: case 7: return new Cursor(StandardCursorType.SizeWestEast);
                default: return new Cursor(StandardCursorType.SizeAll);
            }
        }

        // ============================================================ sélection

        /// <summary>Sélectionne l'image de ce run et l'amène à l'écran. Faux si
        /// le run n'est posé sur aucune page.</summary>
        public bool SelectImageRun(TextRun run)
        {
            int pageIndex;
            var image = FindPlacedImage(run, out pageIndex);
            if (image == null) return false;
            var changed = !ReferenceEquals(_selectedImage, run);
            if (changed) _imageContentMode = false; // le recadrage ne suit pas d'une image à l'autre
            if (changed) _imageExtras.Clear();
            _selectedImage = run;
            ClearSelection();
            _keepScroll = true;
            try { UpdateCaretVisual(); }
            finally { _keepScroll = false; }
            EnsureCaretVisible(PageTop(pageIndex) + image.Rect.Y, image.Rect.Height);
            if (changed) RaiseImageSelection();
            return true;
        }

        /// <summary>Lâche l'image sélectionnée (rien si aucune).</summary>
        public void DeselectImage(bool redraw)
        {
            if (_selectedImage == null) return;
            _selectedImage = null;
            _imageDrag = null;
            _imageContentMode = false;
            _imageExtras.Clear();
            _imageGuides.Clear();
            if (redraw && _engine != null)
            {
                _keepScroll = true;
                try { UpdateCaretVisual(); }
                finally { _keepScroll = false; }
            }
            RaiseImageSelection();
        }

        /// <summary>Le cadre, les poignées et la grille de l'image sélectionnée
        /// — redessinés avec le caret (UpdateCaretVisual). Une image qui n'est
        /// plus posée (annulation, suppression) lâche la sélection.</summary>
        private void DrawImageOverlay()
        {
            if (_selectedImage == null) return;
            int pageIndex;
            var image = FindPlacedImage(_selectedImage, out pageIndex);
            if (image == null)
            {
                _selectedImage = null;
                _imageDrag = null;
                RaiseImageSelection();
                return;
            }
            var pageTop = PageTop(pageIndex);
            if (Settings.AppSettings.ImageGrid) DrawGrid(pageTop);
            var rect = image.Rect.ToRect();
            var layout = image.Run.Image;
            var locked = layout != null && layout.IsLocked;
            var content = ImageContentMode && image.Frame != null;
            DrawImageGuides();
            DrawExtraOutlines(pageIndex, pageTop);
            if (image.Plate && !content)
            {
                // Un hors-texte : son cadre déborde la page (fond perdu, double page) — le contour s'arrête à elle.
                var visible = rect.Intersect(new Rect(0, 0, _engine.Current.PageWidthPx, _engine.Current.PageHeightPx));
                var plate = new Rectangle
                {
                    Width = Math.Max(1, visible.Width - 2),
                    Height = Math.Max(1, visible.Height - 2),
                    Stroke = Chrome.Accent,
                    StrokeThickness = 1.6,
                    IsHitTestVisible = false,
                    Tag = "image-frame-outline"
                };
                Canvas.SetLeft(plate, visible.X + 1);
                Canvas.SetTop(plate, pageTop + visible.Y + 1);
                _overlay.Children.Add(plate);
                return;
            }
            // Le cadre et ses poignées tournent avec l'image (lot B) : un calque à sa taille, tourné autour de son centre.
            var group = new Canvas { Width = rect.Width, Height = rect.Height, IsHitTestVisible = false };
            if (image.Frame != null && Math.Abs(image.Frame.Rotation) > 0.01)
            {
                group.RenderTransformOrigin = RelativePoint.Center;
                group.RenderTransform = new RotateTransform(image.Frame.Rotation);
            }
            Canvas.SetLeft(group, rect.X);
            Canvas.SetTop(group, pageTop + rect.Y);
            _overlay.Children.Add(group);
            if (content)
            {
                // Recadrage : le CONTENU entier en pointillé — ce qui dépasse du cadre est ce qui est rogné.
                var whole = image.Frame.Content.ToRect();
                var outline = new Rectangle
                {
                    Width = whole.Width,
                    Height = whole.Height,
                    Stroke = Chrome.Warn,
                    StrokeThickness = 1.2,
                    StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 3 },
                    Tag = "image-content-outline"
                };
                Canvas.SetLeft(outline, whole.X - rect.X);
                Canvas.SetTop(outline, whole.Y - rect.Y);
                group.Children.Add(outline);
            }
            var frame = new Rectangle
            {
                Width = rect.Width + 2,
                Height = rect.Height + 2,
                Stroke = locked ? Chrome.SoftText : Chrome.Accent,
                StrokeThickness = 1.2,
                Tag = "image-frame-outline"
            };
            if (locked) frame.StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 2, 2 };
            Canvas.SetLeft(frame, -1);
            Canvas.SetTop(frame, -1);
            group.Children.Add(frame);
            if (locked || image.Plate) return; // verrouillée, hors-texte : ni poignées, ni glisser
            if (HasRotationKnob(image))
            {
                // La poignée de rotation (B2 bis) : une tige et un rond au-dessus du cadre, qui tournent avec lui.
                var stem = new Rectangle { Width = 1.2, Height = RotationKnobOffset - RotationKnobSize / 2, Fill = Chrome.Accent, Tag = "image-rotation-stem" };
                Canvas.SetLeft(stem, rect.Width / 2 - 0.6);
                Canvas.SetTop(stem, -(RotationKnobOffset - RotationKnobSize / 2));
                group.Children.Add(stem);
                var knob = new Ellipse
                {
                    Width = RotationKnobSize,
                    Height = RotationKnobSize,
                    Fill = Chrome.PaperBg,
                    Stroke = Chrome.Accent,
                    StrokeThickness = 1.2,
                    Tag = "image-rotation-knob"
                };
                Canvas.SetLeft(knob, rect.Width / 2 - RotationKnobSize / 2);
                Canvas.SetTop(knob, -RotationKnobOffset - RotationKnobSize / 2);
                group.Children.Add(knob);
            }
            foreach (var handle in HandleRects(new Rect(0, 0, rect.Width, rect.Height)))
            {
                var box = new Rectangle
                {
                    Width = HandleSize,
                    Height = HandleSize,
                    Fill = Chrome.PaperBg,
                    Stroke = Chrome.Accent,
                    StrokeThickness = 1.2,
                    };
                Canvas.SetLeft(box, handle.X);
                Canvas.SetTop(box, handle.Y);
                group.Children.Add(box);
            }
        }

        /// <summary>Les repères magnétiques du glisser en cours : un trait d'accent en travers de la page.</summary>
        private void DrawImageGuides()
        {
            if (_imageGuides.Count == 0 || _imageDrag == null || _engine == null) return;
            var composition = _engine.Current;
            if (_imageGuidePage < 0 || _imageGuidePage >= composition.Pages.Count) return;
            var pageTop = PageTop(_imageGuidePage);
            foreach (var guide in _imageGuides)
            {
                var line = new Rectangle
                {
                    Width = guide.Vertical ? 1 : composition.PageWidthPx,
                    Height = guide.Vertical ? composition.PageHeightPx : 1,
                    Fill = Chrome.Warn,
                    IsHitTestVisible = false,
                    Tag = "image-guide"
                };
                Canvas.SetLeft(line, guide.Vertical ? guide.At : 0);
                Canvas.SetTop(line, pageTop + (guide.Vertical ? 0 : guide.At));
                _overlay.Children.Add(line);
            }
        }

        /// <summary>Le contour des autres images de la sélection (Ctrl + clic).</summary>
        private void DrawExtraOutlines(int pageIndex, double pageTop)
        {
            if (_imageExtras.Count == 0) return;
            var page = _engine.Current.Pages[pageIndex];
            for (var i = _imageExtras.Count - 1; i >= 0; i--)
            {
                var extra = FindRunOnPage(page, _imageExtras[i]);
                if (extra == null) { _imageExtras.RemoveAt(i); continue; }
                var hold = extra.Hold;
                var outline = new Rectangle
                {
                    Width = hold.Width + 2,
                    Height = hold.Height + 2,
                    Stroke = Chrome.Accent,
                    StrokeThickness = 1.2,
                    StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 3, 2 },
                    IsHitTestVisible = false,
                    Tag = "image-extra-outline"
                };
                Canvas.SetLeft(outline, hold.X - 1);
                Canvas.SetTop(outline, pageTop + hold.Y - 1);
                _overlay.Children.Add(outline);
            }
        }

        /// <summary>La grille de placement sur la page de l'image : un trait
        /// tous les 0,5 cm depuis le coin de la page, les repères du centre
        /// horizontal et vertical en accent.</summary>
        private void DrawGrid(double pageTop)
        {
            var composition = _engine.Current;
            var width = composition.PageWidthPx;
            var height = composition.PageHeightPx;
            var step = ImageLayout.GridStepPx;
            var lines = new StreamGeometry();
            using (var ctx = lines.Open())
            {
                for (var x = step; x < width - 0.5; x += step)
                {
                    ctx.BeginFigure(new Point(x, 0), false);
                    ctx.LineTo(new Point(x, height));
                    ctx.EndFigure(false);
                }
                for (var y = step; y < height - 0.5; y += step)
                {
                    ctx.BeginFigure(new Point(0, y), false);
                    ctx.LineTo(new Point(width, y));
                    ctx.EndFigure(false);
                }
            }
            var grid = new Path
            {
                Data = lines,
                Stroke = Chrome.Border,
                StrokeThickness = 0.8,
                Opacity = 0.9,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(grid, 0);
            Canvas.SetTop(grid, pageTop);
            _overlay.Children.Insert(0, grid);
            var centers = new StreamGeometry();
            using (var ctx = centers.Open())
            {
                ctx.BeginFigure(new Point(width / 2, 0), false);
                ctx.LineTo(new Point(width / 2, height));
                    ctx.EndFigure(false);
                ctx.BeginFigure(new Point(0, height / 2), false);
                ctx.LineTo(new Point(width, height / 2));
                    ctx.EndFigure(false);
            }
            var axes = new Path
            {
                Data = centers,
                Stroke = Chrome.Accent,
                StrokeThickness = 1,
                Opacity = 0.7,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(axes, 0);
            Canvas.SetTop(axes, pageTop);
            _overlay.Children.Insert(1, axes);
        }

        // ============================================================ souris

        private bool ImageMouseDown(PointerPressedEventArgs e)
        {
            if (_engine == null) return false;
            _hitThroughLocked = (e.KeyModifiers & KeyModifiers.Alt) != 0;
            bool hit;
            try { hit = ImagePressAt(e.GetPosition(_pages), (e.KeyModifiers & KeyModifiers.Control) != 0); }
            finally { _hitThroughLocked = false; }
            if (!hit) return false;
            if (e.ClickCount == 2 && _selectedImage != null)
            {
                // Double-clic (lot B) : le panneau de l'image s'ouvre au rail ; sur un cadre, le recadrage bascule.
                _imageDrag = null;
                if (_selectedImage.IsTextBlock)
                {
                    // Un bloc de texte (lot D) : pas de recadrage — le panneau s'ouvre sur son texte.
                    var open = ImageActivated;
                    if (open != null) open();
                    return true;
                }
                if (_selectedImage.IsImageSlot)
                {
                    // Un emplacement vide (lot D) : le double-clic demande l'image à y mettre.
                    var fill = ImageSlotActivated;
                    if (fill != null && !ReadOnly) fill();
                    return true;
                }
                if (_selectedImage.Image != null && _selectedImage.Image.Framed && !_selectedImage.Image.IsLocked && !ReadOnly)
                    ImageContentMode = !_imageContentMode;
                var handler = ImageActivated;
                if (handler != null) handler();
                return true;
            }
            if (_imageDrag != null) e.Pointer.Capture(this);
            return true;
        }

        private bool ImageMouseMove(PointerEventArgs e)
        {
            if (_imageDrag == null) return false;
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _imageDrag = null;
                e.Pointer.Capture(null);
                return false;
            }
            // Les repères magnétiques aimantent le glisser ; Ctrl enfoncé les lâche.
            ImageDragTo(e.GetPosition(_pages), (e.KeyModifiers & KeyModifiers.Shift) != 0,
                (e.KeyModifiers & KeyModifiers.Control) == 0);
            return true;
        }

        private bool ImageMouseUp(PointerReleasedEventArgs e)
        {
            if (_imageDrag == null) return false;
            e.Pointer.Capture(null);
            ImageReleaseAt(e.GetPosition(_pages));
            return true;
        }

        /// <summary>Le bouton pressé sur un point de la colonne : vrai s'il
        /// touche une image (sélectionnée, glisser amorcé) ou une poignée.
        /// Les trois gestes prennent des points (et non des événements) pour
        /// que les sondes les rejouent sans souris.</summary>
        internal bool ImagePressAt(Point point, bool add = false)
        {
            PlacedImage image;
            int pageIndex, handle;
            if (!HitImage(point, out image, out pageIndex, out handle)) return false;
            if (add && _selectedImage != null && !ReferenceEquals(image.Run, _selectedImage))
            {
                // Ctrl + clic (lot C) : l'image rejoint la sélection, ou la quitte — même page seulement.
                int selectedPage;
                if (FindPlacedImage(_selectedImage, out selectedPage) != null && selectedPage == pageIndex)
                {
                    if (!_imageExtras.Remove(image.Run)) _imageExtras.Add(image.Run);
                    _keepScroll = true;
                    try { UpdateCaretVisual(); }
                    finally { _keepScroll = false; }
                    RaiseImageSelection();
                    return true;
                }
            }
            if (add && ReferenceEquals(image.Run, _selectedImage)) return true; // Ctrl + clic sur la première : rien ne bouge
            SelectImageRun(image.Run);
            if (ReadOnly) return true;
            var pressed = image.Run.Image;
            if (pressed != null && pressed.IsLocked) return true; // verrouillée : sélectionnée, jamais glissée
            // Hors-texte, image dans la ligne : la composition tient leur place. Le recadrage
            // reste ouvert, et une image dans la ligne se redimensionne par ses poignées.
            if (image.Fixed && !(handle < 0 && ImageContentMode) && !(image.Inline && handle >= 0 && handle != RotationHandle)) return true;
            _imageDrag = new ImageDrag
            {
                Run = image.Run,
                Page = pageIndex,
                Handle = handle,
                Start = point,
                StartRect = image.Rect.ToRect(),
                Content = handle < 0 && ImageContentMode,
                StartPanX = pressed == null ? 0.5 : pressed.PanX,
                StartPanY = pressed == null ? 0.5 : pressed.PanY
            };
            return true;
        }

        /// <summary>Le pointeur bouge, bouton enfoncé : déplacement (aimanté à
        /// la grille, borné à la zone ou à la page) ou redimensionnement par
        /// la poignée (proportionnel, sauf <paramref name="shift"/>).</summary>
        internal void ImageDragTo(Point point, bool shift, bool magnet = false)
        {
            var drag = _imageDrag;
            if (drag == null) return;
            _imageGuides.Clear();
            var dx = point.X - drag.Start.X;
            var dy = point.Y - drag.Start.Y;
            if (!drag.Moved && Math.Abs(dx) < DragThreshold && Math.Abs(dy) < DragThreshold) return;
            if (!drag.Moved)
            {
                drag.Moved = true;
                PushUndo(false); // un cran pour tout le glisser
            }
            var layout = drag.Run.EnsureImage();
            var composition = _engine.Current;
            var left = composition.LeftPxFor(drag.Page);
            var top = composition.TopPx;
            var area = AreaOf(drag.Page, layout);
            // Le geste dans le repère du cadre (lot B) : sa rotation défaite.
            var rotation = layout.Framed ? ImageFrame.Normalize(layout.Rotation) : 0;
            var turned = Math.Abs(rotation) > 0.01;
            double fdx = dx, fdy = dy;
            if (turned)
            {
                var radians = -rotation * Math.PI / 180;
                fdx = dx * Math.Cos(radians) - dy * Math.Sin(radians);
                fdy = dx * Math.Sin(radians) + dy * Math.Cos(radians);
            }
            Rect rect;
            if (drag.Content)
            {
                // Recadrage : le contenu glisse dans son cadre, qui ne bouge pas.
                int placedPage;
                var placed = FindPlacedImage(drag.Run, out placedPage);
                if (placed == null || placed.Frame == null) return;
                double panX, panY;
                placed.Frame.PanBy(fdx, fdy, drag.StartPanX, drag.StartPanY, out panX, out panY);
                layout.PanX = panX;
                layout.PanY = panY;
            }
            else if (drag.Handle == RotationHandle)
            {
                // B2 bis : le cadre tourne autour de son centre, sa poignée suit le pointeur.
                // Maj = crans de 15° ; sinon les angles droits et les diagonales aimantent à 2° près.
                var cx = drag.StartRect.X + drag.StartRect.Width / 2;
                var cy = drag.StartRect.Y + drag.StartRect.Height / 2 + PageTop(drag.Page);
                var degrees = Math.Atan2(point.X - cx, -(point.Y - cy)) * 180 / Math.PI;
                if (shift) degrees = Math.Round(degrees / 15) * 15;
                else
                {
                    var notch = Math.Round(degrees / 45) * 45;
                    if (Math.Abs(degrees - notch) < 2) degrees = notch;
                    degrees = Math.Round(degrees * 2) / 2;
                }
                layout.Rotation = ImageFrame.Normalize(degrees);
            }
            else if (drag.Handle < 0)
            {
                rect = new Rect(drag.StartRect.X + dx, drag.StartRect.Y + dy, drag.StartRect.Width, drag.StartRect.Height);
                rect = SnapToGrid(rect);
                if (magnet && layout.Framed) rect = SnapToGuides(rect, rotation, drag.Page, drag.Run, layout); // l'image simple se glisse comme avant
                rect = ImageLayout.ClampInto(rect.ToBox(), area.ToBox()).ToRect();
                // Un ancrage TIENT (lot C) : l'axe ancré ne se glisse pas, il se libère dans le panneau.
                if (layout.ActivePinH == null) layout.X = rect.X - left;
                if (layout.ActivePinV == null) layout.Y = rect.Y - top; // l'image quitte sa ligne : position explicite
            }
            else
            {
                var handle = drag.Handle;
                // Une image attachée à sa ligne grandit vers le bas : ses
                // poignées du haut agissent comme celles du bas.
                if (layout.IsAttached && !turned && (handle == 0 || handle == 1 || handle == 2)) handle = 6 - handle;
                // Une image simple garde ses proportions (Maj = libre) ; un CADRE se
                // tire librement, son contenu s'y réajuste (Maj = proportions gardées).
                var free = drag.Run.IsTextBlock || (layout.Framed ? !shift : shift); // un bloc de texte se tire dans tous les sens (06/12)
                var resized = ImageLayout.Resize(drag.StartRect.ToBox(), handle, fdx, fdy, free);
                if (turned)
                {
                    // Le côté opposé reste fixe À L'ÉCRAN : le centre du nouveau cadre, calculé
                    // dans le repère de l'ancien, est reporté sur la page.
                    var before = new ImageFrame { Frame = drag.StartRect.ToBox(), Rotation = rotation };
                    var center = before.ToPageSpace(resized.X + resized.Width / 2, resized.Y + resized.Height / 2);
                    resized = new Box(center.X - resized.Width / 2, center.Y - resized.Height / 2, resized.Width, resized.Height);
                }
                var factor = ImageFrame.FitFactor(resized.Width, resized.Height, rotation, area.Width, area.Height);
                var w = resized.Width * factor;
                var h = resized.Height * factor;
                rect = turned ? new Rect(resized.X, resized.Y, w, h)
                    : ImageLayout.ClampInto(new Box(resized.X, resized.Y, w, h), area.ToBox()).ToRect();
                layout.Width = rect.Width;
                layout.Height = rect.Height;
                // Un bloc de texte (06/12) : toute poignée qui touche à sa hauteur la FIXE — il
                // n'attend plus son texte ; les poignées des côtés ne règlent que la largeur.
                if (drag.Run.IsTextBlock && Math.Abs(rect.Height - drag.StartRect.Height) > 0.5)
                    layout.BlockHeight = Math.Max(CompositionEngine.BlockMinHeightPx, rect.Height);
                if (!layout.IsInline)
                {
                    if (layout.ActivePinH == null) layout.X = rect.X - left;
                    if (!layout.IsAttached && layout.ActivePinV == null) layout.Y = rect.Y - top;
                }
            }
            ApplyImageEdit(drag.Page, layout.IsInline);
        }

        /// <summary>LES REPÈRES MAGNÉTIQUES (lot C, 05/12) : le cadre glissé
        /// s'aligne — bords et centre — sur la zone de texte, sur la page et
        /// son fond perdu en placement libre, et sur les autres images de la
        /// page, à 5 px près. Les repères retenus se dessinent en travers de la page.</summary>
        private Rect SnapToGuides(Rect rect, double rotation, int pageIndex, TextRun moving, ImageLayout layout)
        {
            var composition = _engine.Current;
            var bounds = ImageFrame.RotatedBounds(rect.ToBox(), rotation);
            var xs = new List<double>();
            var ys = new List<double>();
            var text = AreaOf(pageIndex, false);
            xs.Add(text.X); xs.Add(text.X + text.Width / 2); xs.Add(text.Right);
            ys.Add(text.Y); ys.Add(text.Y + text.Height / 2); ys.Add(text.Bottom);
            // La grille de lignes de base, quand elle se voit (lot D) : le haut et le
            // bas du cadre s'aimantent au cran le plus proche (haut des lignes).
            if (composition.GridStepPx > 0 && composition.Setup.ShowBaselineGrid && ComposedRenderer.ShowPrintMarks)
                foreach (var edge in new[] { bounds.Y, bounds.Bottom })
                {
                    var step = composition.GridStepPx;
                    ys.Add(text.Y + Math.Round((edge - text.Y) / step) * step);
                }
            // Texte en colonnes (lot D) : les deux bords de chaque colonne.
            var setup = composition.Setup;
            for (var c = 0; c < setup.ColumnCount && setup.ColumnCount > 1; c++)
            {
                xs.Add(text.X + setup.ColumnXPx(c));
                xs.Add(text.X + setup.ColumnXPx(c) + setup.ColumnWidthPx);
            }
            if (layout.Free)
            {
                var w = composition.PageWidthPx;
                var h = composition.PageHeightPx;
                xs.Add(0); xs.Add(w / 2); xs.Add(w);
                ys.Add(0); ys.Add(h / 2); ys.Add(h);
                if (layout.Framed)
                {
                    var bleed = ImageLayout.BleedPx;
                    xs.Add(-bleed); xs.Add(w + bleed);
                    ys.Add(-bleed); ys.Add(h + bleed);
                }
            }
            foreach (var other in composition.Pages[pageIndex].Images)
            {
                if (ReferenceEquals(other.Run, moving) || other.Fixed) continue;
                var hold = other.Hold;
                xs.Add(hold.X); xs.Add(hold.X + hold.Width / 2); xs.Add(hold.Right);
                ys.Add(hold.Y); ys.Add(hold.Y + hold.Height / 2); ys.Add(hold.Bottom);
            }
            double dx = 0, atX = 0, dy = 0, atY = 0;
            var snapX = layout.ActivePinH == null
                && NearestGuide(xs, bounds.X, bounds.X + bounds.Width / 2, bounds.Right, out dx, out atX);
            var snapY = layout.ActivePinV == null
                && NearestGuide(ys, bounds.Y, bounds.Y + bounds.Height / 2, bounds.Bottom, out dy, out atY);
            _imageGuidePage = pageIndex;
            if (snapX) _imageGuides.Add(new ImageGuide { Vertical = true, At = atX });
            if (snapY) _imageGuides.Add(new ImageGuide { Vertical = false, At = atY });
            return new Rect(rect.X + (snapX ? dx : 0), rect.Y + (snapY ? dy : 0), rect.Width, rect.Height);
        }

        private static bool NearestGuide(List<double> guides, double low, double middle, double high, out double delta, out double at)
        {
            delta = 0;
            at = 0;
            var best = GuideReach + 0.001;
            var found = false;
            foreach (var guide in guides)
                for (var k = 0; k < 3; k++)
                {
                    var edge = k == 0 ? low : k == 1 ? middle : high;
                    var distance = Math.Abs(guide - edge);
                    if (distance >= best) continue;
                    best = distance;
                    delta = guide - edge;
                    at = guide;
                    found = true;
                }
            return found;
        }

        /// <summary>Le bouton relâché : fin du glisser ; lâchée sur une autre
        /// page, l'ancre de l'image y suit.</summary>
        internal void ImageReleaseAt(Point point)
        {
            var drag = _imageDrag;
            if (drag == null) return;
            _imageDrag = null;
            if (_imageGuides.Count > 0)
            {
                // Les repères s'effacent avec le geste.
                _imageGuides.Clear();
                _keepScroll = true;
                try { UpdateCaretVisual(); }
                finally { _keepScroll = false; }
            }
            if (!drag.Moved) return;
            if (drag.Handle < 0 && !drag.Content)
            {
                var dropPage = PageIndexAt(point);
                if (dropPage != drag.Page)
                    RelocateImage(drag.Run, dropPage,
                        new Point(drag.StartRect.X + point.X - drag.Start.X,
                            drag.StartRect.Y + point.Y - drag.Start.Y - (PageTop(dropPage) - PageTop(drag.Page))));
            }
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
        }

        /// <summary>La zone où l'image peut aller : le bloc de texte, ou la
        /// page entière en placement libre (coordonnées de page).</summary>
        private Rect AreaOf(int pageIndex, ImageLayout layout)
        {
            // Un CADRE en placement libre va jusqu'au fond perdu (lot C) ; l'image simple reste dans la page.
            var area = AreaOf(pageIndex, layout != null && layout.Free);
            if (layout == null || !layout.Free || !layout.Framed) return area;
            return area.Inflate(ImageLayout.BleedPx);
        }

        /// <summary>La zone où une image s'ALIGNE (lot D, 05/12) : la zone de
        /// texte — ou, dans un texte en colonnes, la colonne (les colonnes) que
        /// la composition lui a données. Elle garde la hauteur de la zone de texte.</summary>
        private Rect AlignAreaOf(int pageIndex, PlacedImage image)
        {
            var text = AreaOf(pageIndex, false);
            var layout = image == null || image.Run == null ? null : image.Run.Image;
            if (_engine.Current.Setup.ColumnCount <= 1 || image == null || image.Area.Width <= 0 || (layout != null && layout.Free)) return text;
            if (image.Area.X < text.X - 0.5 || image.Area.Right > text.Right + 0.5) return text; // dans la marge : la zone de texte
            return new Rect(image.Area.X, text.Y, image.Area.Width, text.Height);
        }

        private Rect AreaOf(int pageIndex, bool free)
        {
            var composition = _engine.Current;
            if (free) return new Rect(0, 0, composition.PageWidthPx, composition.PageHeightPx);
            return new Rect(composition.LeftPxFor(pageIndex), composition.TopPx,
                composition.Setup.ContentWidthPx,
                composition.PageHeightPx - composition.TopPx - composition.BottomPx);
        }

        /// <summary>La grille de placement, quand elle est active : le coin de
        /// l'image sur un pas de 0,5 cm depuis le coin de la page — et son
        /// centre sur celui de la page quand il en est à moins d'un demi-pas.</summary>
        private Rect SnapToGrid(Rect rect)
        {
            if (!Settings.AppSettings.ImageGrid) return rect;
            var composition = _engine.Current;
            var step = ImageLayout.GridStepPx;
            var x = ImageLayout.Snap(rect.X, step);
            var y = ImageLayout.Snap(rect.Y, step);
            var centerX = composition.PageWidthPx / 2;
            var centerY = composition.PageHeightPx / 2;
            if (Math.Abs(rect.X + rect.Width / 2 - centerX) < step / 2) x = centerX - rect.Width / 2;
            if (Math.Abs(rect.Y + rect.Height / 2 - centerY) < step / 2) y = centerY - rect.Height / 2;
            return new Rect(x, y, rect.Width, rect.Height);
        }

        /// <summary>Après un changement de placement : repagination, pages
        /// redessinées sans bouger la vue, position du modèle recalée sur ce
        /// qui a été posé (une image ramenée dans la zone garde une position
        /// vraie), ruban resynchronisé.</summary>
        private void ApplyImageEdit(int pageIndex, bool recompose = false)
        {
            // Une image DANS LA LIGNE est un caractère de son paragraphe : il se recompose.
            var anchorParagraph = 0;
            var anchorOffset = 0;
            var first = recompose && _selectedImage != null && LocateRun(_selectedImage, out anchorParagraph, out anchorOffset)
                ? _engine.RecomposeParagraph(anchorParagraph)
                : _engine.Repaginate();
            _keepScroll = true;
            try
            {
                RefreshPages(Math.Min(first, pageIndex));
                if (_selectedImage != null)
                {
                    int placedPage;
                    var placed = FindPlacedImage(_selectedImage, out placedPage);
                    var layout = _selectedImage.Image;
                    if (placed != null && layout != null)
                    {
                        var left = _engine.Current.LeftPxFor(placedPage);
                        var top = _engine.Current.TopPx;
                        if (layout.X.HasValue && Math.Abs(left + layout.X.Value - placed.Rect.X) > 0.01) layout.X = placed.Rect.X - left;
                        if (layout.Y.HasValue && Math.Abs(top + layout.Y.Value - placed.Rect.Y) > 0.01) layout.Y = placed.Rect.Y - top;
                    }
                }
                UpdateCaretVisual();
            }
            finally { _keepScroll = false; }
        }

        /// <summary>L'image lâchée sur une autre page : son ancre passe dans
        /// le paragraphe de la ligne la plus proche du point de dépôt, et sa
        /// position se lit dans la zone de texte de cette page.</summary>
        private void RelocateImage(TextRun run, int toPage, Point topLeftOnPage)
        {
            var composition = _engine.Current;
            if (toPage < 0 || toPage >= composition.Pages.Count) return;
            int fromParagraph, fromOffset;
            if (!LocateRun(run, out fromParagraph, out fromOffset)) return;
            var layout = run.EnsureImage();
            var area = AreaOf(toPage, layout);
            var rect = ImageLayout.ClampInto(SnapToGrid(new Rect(topLeftOnPage.X, topLeftOnPage.Y,
                layout.Width > 0 ? layout.Width : area.Width / 2, layout.Height > 0 ? layout.Height : area.Height / 3)).ToBox(), area.ToBox()).ToRect();
            layout.X = rect.X - composition.LeftPxFor(toPage);
            layout.Y = rect.Y - composition.TopPx;
            var firstTouched = Math.Min(toPage, FirstPageOfParagraph(fromParagraph));
            // L'ancre va d'abord dans la ligne la plus proche du point de dépôt.
            // Mais retirer l'image de sa page d'origine y libère de la place :
            // le texte remonte, et la ligne choisie peut remonter avec lui —
            // l'ancre repart alors dans la PREMIÈRE ligne de la page visée,
            // qui, elle, ne remonte plus (au plus deux fois).
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var page = _engine.Current.Pages[toPage];
                if (page.Lines.Count == 0) break;
                var target = attempt == 0 ? page.Lines[page.Lines.Count - 1] : page.Lines[0];
                if (attempt == 0)
                    foreach (var placed in page.Lines)
                        if (placed.Y + placed.Line.Height >= topLeftOnPage.Y) { target = placed; break; }
                MoveAnchor(run, target.ParagraphIndex, target.Line.Start);
                ApplyImageEdit(firstTouched);
                int placedPage;
                if (FindPlacedImage(run, out placedPage) != null && placedPage == toPage) break;
                if (toPage >= _engine.Current.Pages.Count) break;
            }
            ClampCaret();
        }

        /// <summary>Déplace l'ancre d'un run image dans un autre paragraphe, à
        /// un offset plat ; les deux paragraphes sont recomposés.</summary>
        private void MoveAnchor(TextRun run, int toParagraph, int toOffset)
        {
            int fromParagraph, fromOffset;
            if (!LocateRun(run, out fromParagraph, out fromOffset)) return;
            var document = _item.Document;
            PivotEdit.DeleteInParagraph(document.Paragraphs[fromParagraph], fromOffset, fromOffset + 1);
            if (toParagraph == fromParagraph && toOffset > fromOffset) toOffset--;
            toOffset = Math.Max(0, Math.Min(toOffset, PivotEdit.FlatLength(document.Paragraphs[toParagraph])));
            PivotEdit.InsertElement(document.Paragraphs[toParagraph], toOffset, run);
            _engine.RecomposeParagraph(fromParagraph);
            if (toParagraph != fromParagraph) _engine.RecomposeParagraph(toParagraph);
        }

        private int FirstPageOfParagraph(int paragraphIndex)
        {
            var composition = _engine.Current;
            for (var k = 0; k < composition.Pages.Count; k++)
                foreach (var placed in composition.Pages[k].Lines)
                    if (placed.ParagraphIndex == paragraphIndex) return k;
            return 0;
        }

        // ============================================================ clavier

        /// <summary>Les touches quand une image est sélectionnée : Échap la
        /// lâche, Suppr/Retour l'efface, les flèches la poussent (d'un pas de
        /// grille si la grille est active, sinon d'un pixel ; Maj = dix).</summary>
        private bool ImageKeyDown(KeyEventArgs e)
        {
            if (_selectedImage == null) return false;
            switch (e.Key)
            {
                case Key.Escape:
                    DeselectImage(true);
                    return true;
                case Key.Return:
                    DeselectImage(true); // Entrée rend la main au texte (le saut de paragraphe suit)
                    return false;
                case Key.Delete:
                case Key.Back:
                    if (!ReadOnly && !SelectedImageLocked) DeleteSelectedImage();
                    return true;
                case Key.Left: case Key.Right: case Key.Up: case Key.Down:
                    if (ReadOnly || SelectedImageLocked) return true;
                    var step = Settings.AppSettings.ImageGrid ? ImageLayout.GridStepPx
                        : ((e.KeyModifiers & KeyModifiers.Shift) != 0 ? 10 : 1);
                    NudgeSelectedImage(
                        e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0,
                        e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0);
                    return true;
            }
            return false;
        }

        private void NudgeSelectedImage(double dx, double dy)
        {
            int pageIndex;
            var image = SelectedPlacedImage(out pageIndex);
            if (image == null) return;
            if (image.Fixed) return; // hors-texte, dans la ligne : la composition tient sa place
            PushUndo(false);
            var layout = _selectedImage.EnsureImage();
            var composition = _engine.Current;
            var rect = new Rect(image.Rect.X + dx, image.Rect.Y + dy, image.Rect.Width, image.Rect.Height);
            if (Settings.AppSettings.ImageGrid)
            {
                // Avec la grille, une flèche pose l'image sur le trait SUIVANT
                // dans sa direction (un pas quand elle est déjà sur la grille).
                var step = ImageLayout.GridStepPx;
                var x = dx > 0 ? (Math.Floor(image.Rect.X / step + 0.001) + 1) * step
                    : dx < 0 ? (Math.Ceiling(image.Rect.X / step - 0.001) - 1) * step : image.Rect.X;
                var y = dy > 0 ? (Math.Floor(image.Rect.Y / step + 0.001) + 1) * step
                    : dy < 0 ? (Math.Ceiling(image.Rect.Y / step - 0.001) - 1) * step : image.Rect.Y;
                rect = new Rect(x, y, rect.Width, rect.Height);
            }
            rect = ImageLayout.ClampInto(rect.ToBox(), AreaOf(pageIndex, layout).ToBox()).ToRect();
            if (layout.ActivePinH == null) layout.X = rect.X - composition.LeftPxFor(pageIndex);
            if (layout.ActivePinV == null) layout.Y = rect.Y - composition.TopPx;
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
        }

        /// <summary>Efface l'image sélectionnée (son ancre quitte le texte, le
        /// caret se pose à sa place). Un cran d'annulation.</summary>
        public void DeleteSelectedImage()
        {
            int paragraphIndex, offset;
            if (_selectedImage == null || !LocateRun(_selectedImage, out paragraphIndex, out offset)) return;
            PushUndo(false);
            PivotEdit.DeleteInParagraph(_item.Document.Paragraphs[paragraphIndex], offset, offset + 1);
            _caretParagraph = paragraphIndex;
            _caretOffset = offset;
            ClearSelection();
            DeselectImage(false);
            AfterEdit(_engine.RecomposeParagraph(paragraphIndex));
        }

        // ============================================================ commandes du ruban

        /// <summary>L'état de l'image sélectionnée pour le ruban : alignement
        /// horizontal et vertical qu'elle traduit (null = aucun), habillage,
        /// placement libre. Faux sans image sélectionnée.</summary>
        public bool SelectedImageState(out string horizontal, out string vertical, out string wrap, out bool free)
        {
            horizontal = vertical = wrap = null;
            free = false;
            int pageIndex;
            var image = SelectedPlacedImage(out pageIndex);
            if (image == null) return false;
            var layout = _selectedImage.Image ?? new ImageLayout();
            var composition = _engine.Current;
            var area = AlignAreaOf(pageIndex, image);
            horizontal = ImageLayout.HorizontalAlignOf(image.Rect.X - area.X, image.Rect.Width, area.Width);
            vertical = layout.IsAttached ? null
                : ImageLayout.VerticalAlignOf(image.Rect.Y - area.Y, image.Rect.Height, area.Height);
            wrap = layout.Wrap;
            free = layout.Free;
            return true;
        }

        /// <summary>Raccourci d'alignement dans la zone de texte : horizontal
        /// (« left », « center », « right ») et/ou vertical (« top »,
        /// « center », « bottom ») — null = inchangé. L'image reste libre de
        /// bouger ensuite.</summary>
        public void AlignSelectedImage(string horizontal, string vertical)
        {
            int pageIndex;
            var image = SelectedPlacedImage(out pageIndex);
            if (image == null || ReadOnly) return;
            PushUndo(false);
            var layout = _selectedImage.EnsureImage();
            var area = AlignAreaOf(pageIndex, image);
            if (layout.Width <= 0) { layout.Width = image.Rect.Width; layout.Height = image.Rect.Height; }
            // L'abscisse compte depuis le bord de la zone de texte ; la zone d'alignement peut être une colonne.
            if (horizontal != null) layout.X = area.X - _engine.Current.LeftPxFor(pageIndex) + ImageLayout.AlignedX(horizontal, image.Rect.Width, area.Width);
            if (vertical != null) layout.Y = ImageLayout.AlignedY(vertical, image.Rect.Height, area.Height);
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
        }

        // ============================================================ aligner, répartir (lot C, 05/12)

        /// <summary>Les images sélectionnées, posées : la première, puis celles ajoutées par Ctrl + clic.</summary>
        private List<PlacedImage> SelectedPlacedImages(out int pageIndex)
        {
            var list = new List<PlacedImage>();
            var primary = SelectedPlacedImage(out pageIndex);
            if (primary == null) return list;
            list.Add(primary);
            var page = _engine.Current.Pages[pageIndex];
            for (var i = _imageExtras.Count - 1; i >= 0; i--)
            {
                var extra = FindRunOnPage(page, _imageExtras[i]);
                if (extra == null) _imageExtras.RemoveAt(i);
                else list.Add(extra);
            }
            return list;
        }

        /// <summary>ALIGNE la sélection : « left », « center », « right »,
        /// « top », « middle », « bottom ». Une seule image s'aligne sur la
        /// zone de texte (sur la page en placement libre) ; plusieurs
        /// s'alignent ENTRE ELLES, sur l'emprise qu'elles forment. Une image
        /// verrouillée, hors-texte, dans la ligne ou ancrée sur cet axe ne
        /// bouge pas. Un cran d'annulation.</summary>
        public bool AlignImages(string edge)
        {
            int pageIndex;
            var images = SelectedPlacedImages(out pageIndex);
            if (images.Count == 0 || ReadOnly) return false;
            var horizontal = edge == "left" || edge == "center" || edge == "right";
            Rect target;
            if (images.Count == 1)
            {
                var only = images[0].Run.Image;
                target = only != null && only.Free ? AreaOf(pageIndex, true) : AlignAreaOf(pageIndex, images[0]);
            }
            else
            {
                target = images[0].Hold.ToRect();
                foreach (var image in images) target = target.Union(image.Hold.ToRect());
            }
            var composition = _engine.Current;
            var left = composition.LeftPxFor(pageIndex);
            var top = composition.TopPx;
            PushUndo(false);
            var moved = false;
            foreach (var image in images)
            {
                var layout = image.Run.EnsureImage();
                if (layout.IsLocked || image.Fixed) continue;
                var hold = image.Hold;
                if (layout.Width <= 0) { layout.Width = image.Rect.Width; layout.Height = image.Rect.Height; }
                if (horizontal)
                {
                    if (layout.ActivePinH != null) continue;
                    var to = edge == "left" ? target.X : edge == "right" ? target.Right - hold.Width : target.X + (target.Width - hold.Width) / 2;
                    layout.X = image.Rect.X + (to - hold.X) - left;
                }
                else
                {
                    if (layout.ActivePinV != null) continue;
                    var to = edge == "top" ? target.Y : edge == "bottom" ? target.Bottom - hold.Height : target.Y + (target.Height - hold.Height) / 2;
                    layout.Y = image.Rect.Y + (to - hold.Y) - top;
                }
                moved = true;
            }
            if (!moved) return false;
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
            RaiseImageSelection();
            return true;
        }

        /// <summary>RÉPARTIT la sélection (trois images au moins) : les deux
        /// extrêmes restent en place, les autres prennent entre elles des
        /// intervalles égaux — en largeur, ou en hauteur.</summary>
        public bool DistributeImages(bool horizontal)
        {
            int pageIndex;
            var images = SelectedPlacedImages(out pageIndex);
            if (images.Count < 3 || ReadOnly) return false;
            images.Sort(delegate(PlacedImage a, PlacedImage b)
            {
                return horizontal ? a.Hold.X.CompareTo(b.Hold.X) : a.Hold.Y.CompareTo(b.Hold.Y);
            });
            double sizes = 0;
            foreach (var image in images) sizes += horizontal ? image.Hold.Width : image.Hold.Height;
            var first = images[0].Hold;
            var last = images[images.Count - 1].Hold;
            var span = horizontal ? last.Right - first.X : last.Bottom - first.Y;
            var gap = (span - sizes) / (images.Count - 1);
            var composition = _engine.Current;
            var left = composition.LeftPxFor(pageIndex);
            var top = composition.TopPx;
            PushUndo(false);
            var at = horizontal ? first.X : first.Y;
            var moved = false;
            for (var i = 0; i < images.Count; i++)
            {
                var image = images[i];
                var hold = image.Hold;
                var layout = image.Run.EnsureImage();
                var pinned = horizontal ? layout.ActivePinH != null : layout.ActivePinV != null;
                if (i > 0 && i < images.Count - 1 && !layout.IsLocked && !image.Fixed && !pinned)
                {
                    if (layout.Width <= 0) { layout.Width = image.Rect.Width; layout.Height = image.Rect.Height; }
                    if (horizontal) layout.X = image.Rect.X + (at - hold.X) - left;
                    else layout.Y = image.Rect.Y + (at - hold.Y) - top;
                    moved = true;
                }
                at += (horizontal ? hold.Width : hold.Height) + gap;
            }
            if (!moved) return false;
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
            RaiseImageSelection();
            return true;
        }

        /// <summary>RAMÈNE L'IMAGE SÉLECTIONNÉE À 300 PPP (lot A des images,
        /// 05/12) : la plus grande taille à laquelle ses pixels tiennent le
        /// standard d'impression. Ne fait que RÉDUIRE (une image déjà à
        /// 300 ppp ou mieux ne bouge pas) ; le coin haut-gauche reste en place.
        /// Rend vrai si la taille a changé.</summary>
        public bool FitSelectedImageToPrint()
        {
            int pageIndex;
            var image = SelectedPlacedImage(out pageIndex);
            if (image == null || ReadOnly || image.Stored == null || image.Stored.Bytes == null) return false;
            int pixelWidth, pixelHeight;
            if (!Platform.Images.TryGetSize(image.Stored.Bytes, out pixelWidth, out pixelHeight)) return false;
            var width = ImageQuality.MaxWidthPxAtPrint(pixelWidth);
            // Un cadre (lot B) : c'est son CONTENU qui fait les ppp — le cadre est réduit d'autant.
            var shown = image.ContentWidth;
            if (width <= 0 || shown <= 0 || width >= shown - 0.01) return false;
            var scale = width / shown;
            if (image.Rect.Width * scale < ImageLayout.MinSizePx) scale = ImageLayout.MinSizePx / image.Rect.Width;
            PushUndo(false);
            var layout = _selectedImage.EnsureImage();
            layout.Width = image.Rect.Width * scale;
            layout.Height = image.Rect.Height * scale;
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
            return true;
        }

        /// <summary>L'habillage de l'image sélectionnée : « exclude » (texte
        /// au-dessus et en dessous) ou « wrap » (de part et d'autre).</summary>
        public void SetSelectedImageWrap(string wrap)
        {
            int pageIndex;
            if (SelectedPlacedImage(out pageIndex) == null || ReadOnly) return;
            var layout = _selectedImage.EnsureImage();
            var value = wrap == ImageLayout.WrapAround ? ImageLayout.WrapAround
                : layout.Framed && (wrap == ImageLayout.WrapBehind || wrap == ImageLayout.WrapFront || wrap == ImageLayout.WrapContour) ? wrap // derrière, devant, au contour : cadre seulement
                : ImageLayout.WrapExclude;
            if (layout.Wrap == value) return;
            PushUndo(false);
            layout.Wrap = value;
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
        }

        /// <summary>Le placement libre de l'image sélectionnée : hors de la
        /// zone de texte, jusqu'aux bords de la page.</summary>
        public void SetSelectedImageFree(bool free)
        {
            int pageIndex;
            if (SelectedPlacedImage(out pageIndex) == null || ReadOnly) return;
            var layout = _selectedImage.EnsureImage();
            if (layout.Free == free) return;
            PushUndo(false);
            layout.Free = free;
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
        }

        /// <summary>La grille de placement (réglage d'application) : affichée
        /// sur la page de l'image sélectionnée, elle aimante les déplacements.
        /// L'éteindre laisse l'image où elle est.</summary>
        public void SetImageGrid(bool on)
        {
            if (Settings.AppSettings.ImageGrid == on) return;
            Settings.AppSettings.ImageGrid = on;
            Settings.AppSettings.Save();
            if (_engine == null) return;
            _keepScroll = true;
            try { UpdateCaretVisual(); }
            finally { _keepScroll = false; }
        }

        // ============================================================ le cadre (lot B, 05/12)

        private bool SelectedImageLocked
        {
            get { return _selectedImage != null && _selectedImage.Image != null && _selectedImage.Image.IsLocked; }
        }

        private string _imageEditKey;
        private TextRun _imageEditRun;
        private DateTime _imageEditAt;

        /// <summary>Change le placement de l'image sélectionnée (le panneau du
        /// rail) : un cran d'annulation, repagination, page redessinée. Des
        /// changements de même clé qui se suivent de près (un curseur qu'on
        /// fait glisser) ne font qu'UN cran. Faux si rien n'a changé.</summary>
        public bool EditSelectedImage(Action<ImageLayout> change, string key = null)
        {
            int pageIndex;
            if (change == null || ReadOnly || SelectedPlacedImage(out pageIndex) == null) return false;
            var layout = _selectedImage.EnsureImage();
            var before = layout.Clone();
            change(layout);
            // À la valeur près : SameAs tolère un centième, et un curseur mené lentement n'était plus suivi (05/12).
            if (layout.Identical(before)) return false;
            var chained = key != null && key == _imageEditKey && ReferenceEquals(_imageEditRun, _selectedImage)
                && (DateTime.UtcNow - _imageEditAt).TotalMilliseconds < 900;
            if (!chained)
            {
                // L'annulation photographie l'état D'AVANT : le changement est défait, le cran pris, puis rejoué.
                var after = layout.Clone();
                CopyLayout(before, layout);
                PushUndo(false);
                CopyLayout(after, layout);
            }
            _imageEditKey = key;
            _imageEditRun = _selectedImage;
            _imageEditAt = DateTime.UtcNow;
            if (!layout.Framed) _imageContentMode = false;
            ApplyImageEdit(pageIndex, before.IsInline || layout.IsInline);
            if (before.ActivePlate != layout.ActivePlate || before.ActivePinV != layout.ActivePinV || before.ActivePinH != layout.ActivePinH)
            {
                // Hors-texte, ancrage : l'image a pu partir loin (une autre page, le bas de la sienne) — la vue la suit.
                // Après la disposition : les pages ajoutées ou retirées changent la hauteur de la colonne.
                var followed = _selectedImage;
                Dispatcher.UIThread.Post(delegate
                {
                    int movedPage;
                    var moved = ReferenceEquals(followed, _selectedImage) ? SelectedPlacedImage(out movedPage) : null;
                    if (moved == null) return;
                    SelectedPlacedImage(out movedPage);
                    EnsureCaretVisible(PageTop(movedPage) + Math.Max(0, moved.Rect.Y), Math.Min(moved.Rect.Height, 240));
                }, DispatcherPriority.Background);
            }
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
            return true;
        }

        private static void CopyLayout(ImageLayout from, ImageLayout to)
        {
            foreach (var field in typeof(ImageLayout).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                field.SetValue(to, field.GetValue(from));
        }

        /// <summary>Remplace l'image sélectionnée par une autre du magasin, en
        /// gardant son placement — cadre, rognage, légende. Un cran d'annulation.</summary>
        public bool ReplaceSelectedImage(string imageId, string name)
        {
            int paragraphIndex, offset;
            if (ReadOnly || _selectedImage == null || string.IsNullOrEmpty(imageId) || !LocateRun(_selectedImage, out paragraphIndex, out offset)) return false;
            if (_selectedImage.ImageId == imageId) return false;
            var run = _selectedImage;
            PushUndo(false);
            run.ImageId = imageId;
            var layout = run.EnsureImage();
            if (!string.IsNullOrEmpty(name)) layout.Name = name;
            if (!layout.Framed)
            {
                // Une image simple prend les proportions de la nouvelle, à la même largeur.
                int pixelWidth, pixelHeight;
                var stored = _project == null ? null : _project.FindImage(imageId);
                if (layout.Width > 0 && stored != null && Platform.Images.TryGetSize(stored.Bytes, out pixelWidth, out pixelHeight) && pixelWidth > 0)
                    layout.Height = layout.Width * pixelHeight / pixelWidth;
            }
            AfterEdit(_engine.RecomposeParagraph(paragraphIndex));
            SelectImageRun(run);
            RaiseImageSelection();
            return true;
        }

        /// <summary>Le nom de l'image sélectionnée (rail Général).</summary>
        public void RenameSelectedImage(string name)
        {
            if (_selectedImage == null || ReadOnly) return;
            var layout = _selectedImage.EnsureImage();
            var value = string.IsNullOrEmpty(name) ? null : name.Trim();
            if (layout.Name == value) return;
            layout.Name = value;
            var handler = Edited;
            if (handler != null) handler();
        }

        /// <summary>Annote l'image sélectionnée (révision) : l'ancre porte
        /// l'annotation, comme un passage de texte.</summary>
        private bool AnnotateSelectedImage(string id)
        {
            int paragraphIndex, offset;
            if (_selectedImage == null || !LocateRun(_selectedImage, out paragraphIndex, out offset)) return false;
            PushUndo(false);
            _selectedImage.AnnotationId = id;
            _engine.RecomposeParagraph(paragraphIndex);
            _keepScroll = true;
            try { AfterEdit(0); }
            finally { _keepScroll = false; }
            return true;
        }

        /// <summary>Insère une image au caret et la sélectionne aussitôt.</summary>
        public void InsertImageAtCaret(TextRun element)
        {
            InsertElementAtCaret(element);
            SelectImageRun(element);
        }

        /// <summary>Colle des images du presse-papiers au caret (lot A des
        /// images, 05/12) : chacune entre FIDÈLE dans le magasin, naît
        /// attachée à sa ligne comme une image insérée ; la dernière est
        /// sélectionnée. Rend le nombre d'images collées. Internal : la sonde
        /// colle sans presse-papiers.</summary>
        internal int PasteImages(List<ClipboardImage> images)
        {
            if (_item == null || _engine == null || _project == null || ReadOnly || images == null) return 0;
            var pasted = 0;
            foreach (var image in images)
            {
                if (image == null || image.Bytes == null) continue;
                var kept = ImageImport.Keep(image.Bytes, image.Extension);
                int width, height;
                // Rien d'illisible n'entre : un cadre vide collé ne servirait à personne.
                if (kept == null || kept.Bytes == null || !Platform.Images.TryGetSize(kept.Bytes, out width, out height)) continue;
                var id = _project.AddImage(kept.Bytes, kept.Extension, kept.Original, kept.OriginalExtension);
                InsertImageAtCaret(new TextRun { ImageId = id, Image = new ImageLayout { Name = image.Name } });
                pasted++;
            }
            return pasted;
        }

        // ============================================================ menu contextuel

        /// <summary>« Annoter l'image » du menu contextuel : l'éditeur ouvre
        /// une annotation (Révision) sur l'image sélectionnée.</summary>
        public event Action ImageAnnotateRequested;

        /// <summary>« Enregistrer l'image… » du menu contextuel : la coquille
        /// enregistre les octets de l'image sélectionnée.</summary>
        public event Action ImageSaveRequested;

        private bool ImageContextMenu(PointerPressedEventArgs e)
        {
            if (_engine == null) return false;
            PlacedImage image;
            int pageIndex, handle;
            if (!HitImage(e.GetPosition(_pages), out image, out pageIndex, out handle)) return false;
            SelectImageRun(image.Run);
            var menu = BuildImageMenu();
            menu.Placement = PlacementMode.Pointer;
            Ui.ShowMenu(menu, this);
            return true;
        }

        /// <summary>Le menu d'une image sélectionnée : les mêmes options que
        /// l'onglet Image, cochées selon son état, plus annoter, enregistrer
        /// et supprimer. Public pour les sondes.</summary>
        internal ContextMenu BuildImageMenu()
        {
            var menu = new ContextMenu();
            string horizontal, vertical, wrap;
            bool free;
            SelectedImageState(out horizontal, out vertical, out wrap, out free);
            var editable = !ReadOnly;
            menu.Items.Add(MenuEntry("Aligner à gauche", horizontal == "left", editable, delegate { AlignSelectedImage("left", null); }));
            menu.Items.Add(MenuEntry("Centrer", horizontal == "center", editable, delegate { AlignSelectedImage("center", null); }));
            menu.Items.Add(MenuEntry("Aligner à droite", horizontal == "right", editable, delegate { AlignSelectedImage("right", null); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry("En haut de la page", vertical == "top", editable, delegate { AlignSelectedImage(null, "top"); }));
            menu.Items.Add(MenuEntry("Au centre de la page", vertical == "center", editable, delegate { AlignSelectedImage(null, "center"); }));
            menu.Items.Add(MenuEntry("En bas de la page", vertical == "bottom", editable, delegate { AlignSelectedImage(null, "bottom"); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry("Texte au-dessus et en dessous", wrap != ImageLayout.WrapAround, editable,
                delegate { SetSelectedImageWrap(ImageLayout.WrapExclude); }));
            menu.Items.Add(MenuEntry("Texte de part et d'autre", wrap == ImageLayout.WrapAround, editable,
                delegate { SetSelectedImageWrap(ImageLayout.WrapAround); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry("Placement libre", free, editable, delegate { SetSelectedImageFree(!free); }));
            var grid = Settings.AppSettings.ImageGrid;
            menu.Items.Add(MenuEntry("Grille de placement", grid, true, delegate { SetImageGrid(!grid); RaiseSelectionState(); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry("Annoter l'image…", false, editable, delegate
            {
                var handler = ImageAnnotateRequested;
                if (handler != null) handler();
            }));
            menu.Items.Add(MenuEntry("Remplacer l'image…", false, editable, delegate
            {
                var handler = ImageReplaceRequested;
                if (handler != null) handler();
            }));
            menu.Items.Add(MenuEntry("Enregistrer l'image…", false, true, delegate
            {
                var handler = ImageSaveRequested;
                if (handler != null) handler();
            }));
            menu.Items.Add(MenuEntry("Réglages de l'image…", false, true, delegate
            {
                var handler = ImageActivated;
                if (handler != null) handler();
            }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MenuEntry("Supprimer l'image", false, editable && !SelectedImageLocked, delegate { DeleteSelectedImage(); }));
            return menu;
        }

        private static MenuItem MenuEntry(string header, bool isChecked, bool enabled, Action action)
        {
            var item = new MenuItem { Header = header, IsChecked = isChecked, IsEnabled = enabled };
            item.Click += delegate { action(); };
            return item;
        }

        // ============================================================ dépôt de fichiers

        private void InitImageDrop()
        {
            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, delegate(object sender, DragEventArgs e)
            {
                if (_item == null || ReadOnly || _project == null || ImageFilesOf(e.Data).Count == 0) { e.DragEffects = DragDropEffects.None; return; }
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
            });
            AddHandler(DragDrop.DropEvent, delegate(object sender, DragEventArgs e)
            {
                if (_item == null || ReadOnly || _project == null) return;
                var files = ImageFilesOf(e.Data);
                if (files.Count == 0) return;
                DropImageFiles(files.ToArray(), e.GetPosition(_pages));
                e.Handled = true;
            });
        }

        /// <summary>Les fichiers image (ImportedImages.Supported) d'un glisser de
        /// l'Explorateur, ou une liste vide.</summary>
        private static List<string> ImageFilesOf(IDataObject data)
        {
            var result = new List<string>();
            try
            {
                if (data == null) return result;
                var items = data.GetFiles();
                if (items == null) return result;
                foreach (var item in items)
                {
                    var file = item.TryGetLocalPath();
                    if (file == null) continue;
                    var extension = System.IO.Path.GetExtension(file).ToLowerInvariant();
                    if (Array.IndexOf(Exchange.ImportedImages.Supported, extension) >= 0) result.Add(file);
                }
            }
            catch (Exception) { }
            return result;
        }

        /// <summary>Pose des fichiers image à un point de la colonne : chaque
        /// image entre dans le magasin, son ancre va dans la ligne sous le
        /// point, sa position est celle du dépôt (les suivantes décalées) ; la
        /// dernière est sélectionnée. Un cran d'annulation. Rend le nombre
        /// d'images posées. Internal : les sondes déposent sans souris.</summary>
        internal int DropImageFiles(string[] files, Point point)
        {
            if (_item == null || _engine == null || _project == null || ReadOnly || files == null) return 0;
            var composition = _engine.Current;
            if (composition.Pages.Count == 0) return 0;
            // Lâchés sur un emplacement vide (lot D) : ils le remplissent, et les emplacements vides qui suivent.
            PlacedImage under;
            int underPage, underHandle;
            if (HitImage(point, out under, out underPage, out underHandle) && under.Slot) return FillSlots(underPage, under, files);
            var pageIndex = PageIndexAt(point);
            var inPage = new Point(point.X, point.Y - PageTop(pageIndex));
            var left = composition.LeftPxFor(pageIndex);
            var top = composition.TopPx;
            int paragraph, offset;
            if (!HitTestAt(point, out paragraph, out offset))
            {
                paragraph = _caretParagraph;
                offset = _caretOffset;
            }
            var placed = 0;
            TextRun last = null;
            foreach (var file in files)
            {
                byte[] bytes;
                try
                {
                    var info = new System.IO.FileInfo(file);
                    if (!info.Exists || info.Length == 0 || info.Length > Exchange.ImportedImages.MaxBytes) continue;
                    bytes = System.IO.File.ReadAllBytes(file);
                }
                catch (Exception) { continue; }
                var kept = ImageImport.Keep(bytes, System.IO.Path.GetExtension(file)); // déposée dans un écrit : fidèle (lot A des images, 05/12)
                if (kept == null || kept.Bytes == null) continue; // un TIFF que Marabook ne lit pas
                if (placed == 0) PushUndo(false);
                var id = _project.AddImage(kept.Bytes, kept.Extension, kept.Original, kept.OriginalExtension);
                MainWindow.NoteImageSource(_project, id, file); // le lien à son fichier, si l'auteur le veut (lot E, 07/12)
                var run = new TextRun
                {
                    ImageId = id,
                    Image = new ImageLayout
                    {
                        Name = System.IO.Path.GetFileName(file),
                        X = Math.Max(0, inPage.X - left) + placed * 24,
                        Y = Math.Max(0, inPage.Y - top) + placed * 24
                    }
                };
                PivotEdit.InsertElement(_item.Document.Paragraphs[paragraph], offset, run);
                offset++;
                placed++;
                last = run;
            }
            if (placed == 0) return 0;
            ClearSelection();
            _engine.RecomposeParagraph(paragraph);
            ApplyImageEdit(pageIndex);
            var edited = Edited;
            if (edited != null) edited();
            if (last != null) SelectImageRun(last);
            return placed;
        }
    }
}
