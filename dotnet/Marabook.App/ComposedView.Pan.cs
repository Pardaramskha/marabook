using System;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Marabook.App
{
    /// <summary>LA MAIN (06/12/2026, Rémi) : le clic molette maintenu attrape
    /// la page et la déplace librement, dans toutes les directions et jusque
    /// dans le vide autour d'elle (11/12) — l'équivalent de la
    /// barre d'espace d'InDesign. Dans l'éditeur seulement ; rien ne se
    /// sélectionne, le caret ne bouge pas.</summary>
    public partial class ComposedView
    {
        private bool _panning;
        private Point _panFrom;
        private Vector _panOffset;
        private Cursor _panCursorBefore;

        private void InitPan()
        {
            // En tunnel : la main passe avant la sélection, les images et les bulles.
            AddHandler(PointerPressedEvent, OnPanDown, RoutingStrategies.Tunnel);
            AddHandler(PointerMovedEvent, OnPanMove, RoutingStrategies.Tunnel);
            AddHandler(PointerReleasedEvent, OnPanUp, RoutingStrategies.Tunnel);
            PointerCaptureLost += delegate { EndPan(); };
            ScrollChanged += delegate { PanShiftOnScroll(); };
        }

        private void OnPanDown(object sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.MiddleButtonPressed) return;
            if (_item == null) return;
            var source = e.Source as Visual;
            while (source != null)
            {
                if (source is ScrollBar) return; // la barre de défilement garde ses clics
                source = source.GetVisualParent();
            }
            BeginPan(e.GetPosition(this));
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        private void OnPanMove(object sender, PointerEventArgs e)
        {
            if (!_panning) return;
            if (!e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed) { EndPan(); return; } // relâché hors de la fenêtre
            PanTo(e.GetPosition(this));
            e.Handled = true;
        }

        private void OnPanUp(object sender, PointerReleasedEventArgs e)
        {
            if (!_panning || e.InitialPressMouseButton != MouseButton.Middle) return;
            EndPan();
            e.Pointer.Capture(null);
            e.Handled = true;
        }

        private void BeginPan(Point at)
        {
            _panning = true;
            _panFrom = at;
            _panOffset = Offset + _panShift; // là où la page en est, vide compris
            _panCursorBefore = Cursor;
            Cursor = new Cursor(StandardCursorType.SizeAll);
        }

        // ------------------------------------------------ dans le vide (11/12/2026, Rémi)
        // La main va dans TOUTES les directions, et plus loin que le défilement : jusqu'à 60 % de la
        // largeur / de la hauteur d'une page ajoutés hors champ, de chaque côté. Ce que le défilement
        // ne sait pas donner (il s'arrête à ses bornes) est un simple décalage du contenu.

        private const double PanVoid = 0.6;
        private const double PanKeep = 96;  // ce qui reste toujours en vue de la page, à l'écran
        private Vector _panShift;      // la part du déplacement au-delà des bornes du défilement
        private double _panShiftAtY;   // le défilement vertical au moment où ce décalage a été posé
        private bool _panTouched;      // la main a servi depuis le dernier recentrage

        /// <summary>Le décalage a changé (les règles et le bouton « Recentrer » suivent).</summary>
        public event EventHandler PanShiftChanged;

        /// <summary>Le défilement horizontal qui met les pages au milieu de la fenêtre (au plus près,
        /// dans les bornes du défilement).</summary>
        private double CenteredX
        {
            get
            {
                var maxX = Math.Max(0, Extent.Width - Viewport.Width);
                var content = Content as Visual;
                if (maxX <= 0 || content == null) return 0;
                var middle = _pages.TranslatePoint(new Point(_pages.Bounds.Width / 2, 0), content);
                if (middle == null) return Offset.X;
                return Math.Max(0, Math.Min(maxX, middle.Value.X - Viewport.Width / 2));
            }
        }

        /// <summary>La main a-t-elle laissé la page ailleurs qu'à sa place (dans le vide, ou
        /// décentrée) ? Le bouton flottant « Recentrer » ne paraît qu'alors.</summary>
        public bool PanOffCentre
        {
            get
            {
                if (_item == null) return false;
                if (Math.Abs(_panShift.X) > 0.5 || Math.Abs(_panShift.Y) > 0.5) return true;
                return _panTouched && Math.Abs(Offset.X - CenteredX) > 0.5;
            }
        }

        /// <summary>Le vide permis de chaque côté, à l'écran. En Brouillon — une colonne sans fin —
        /// la hauteur d'une feuille A4 tient lieu de page, comme pour « Retour en haut ».</summary>
        private Vector PanVoidLimit()
        {
            if (_engine == null || _engine.Current == null) return default(Vector);
            // Jamais au point de perdre la page : dans une petite fenêtre, il en reste un bord en vue.
            return new Vector(
                Math.Max(0, Math.Min(PanVoid * _engine.Current.PageWidthPx * _zoom, Viewport.Width - PanKeep)),
                Math.Max(0, Math.Min(PanVoid * Math.Min(_engine.Current.PageHeightPx, 1123) * _zoom, Viewport.Height - PanKeep)));
        }

        /// <summary>La page suit la souris : le point attrapé reste sous elle — dans les limites du
        /// défilement d'abord, puis dans le vide jusqu'au seuil.</summary>
        private void PanTo(Point at)
        {
            var limit = PanVoidLimit();
            var maxX = Math.Max(0, Extent.Width - Viewport.Width);
            var maxY = Math.Max(0, Extent.Height - Viewport.Height);
            var wantX = Math.Max(-limit.X, Math.Min(maxX + limit.X, _panOffset.X - (at.X - _panFrom.X)));
            var wantY = Math.Max(-limit.Y, Math.Min(maxY + limit.Y, _panOffset.Y - (at.Y - _panFrom.Y)));
            var x = Math.Max(0, Math.Min(maxX, wantX));
            var y = Math.Max(0, Math.Min(maxY, wantY));
            _panTouched = true;
            Offset = new Vector(x, y);
            SetPanShift(new Vector(wantX - Offset.X, wantY - Offset.Y));
        }

        private void SetPanShift(Vector shift)
        {
            _panShiftAtY = Offset.Y;
            if (shift == _panShift) return;
            _panShift = shift;
            _zoomHost.RenderTransform = shift == default(Vector) ? null : new TranslateTransform(-shift.X, -shift.Y);
            var changed = PanShiftChanged;
            if (changed != null) changed(this, EventArgs.Empty);
        }

        /// <summary>Le défilement vertical a repris sans la main (molette, caret, ascenseur) : le
        /// vide du haut ou du bas se referme — sinon le caret serait suivi de travers.</summary>
        private void PanShiftOnScroll()
        {
            if (_panning || Math.Abs(_panShift.Y) < 0.01 || Math.Abs(Offset.Y - _panShiftAtY) < 0.5) return;
            SetPanShift(new Vector(_panShift.X, 0));
        }

        /// <summary>RECENTRER (bouton flottant) : la page revient du vide et se remet au milieu de
        /// la fenêtre ; on ne change pas de page.</summary>
        public void Recentre()
        {
            if (_panning) EndPan();
            _panTouched = false;
            SetPanShift(default(Vector));
            Offset = new Vector(CenteredX, Offset.Y);
            var changed = PanShiftChanged;
            if (changed != null) changed(this, EventArgs.Empty);
        }

        /// <summary>Un autre écrit, ou plus d'écrit : la page est à sa place.</summary>
        private void ResetPan()
        {
            EndPan();
            _panTouched = false;
            SetPanShift(default(Vector));
        }

        private void EndPan()
        {
            if (!_panning) return;
            _panning = false;
            Cursor = _panCursorBefore;
            _panCursorBefore = null;
        }

        internal Vector PanShiftForProbe { get { return _panShift; } }
        internal double ZoomForProbe { get { return _zoom; } }
        internal bool PanningForProbe { get { return _panning; } }
        internal void PanForProbe(Point from, Point to) { BeginPan(from); PanTo(to); }
        internal void EndPanForProbe() { EndPan(); }
    }
}
