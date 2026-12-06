using System;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Marabook.App
{
    /// <summary>LA MAIN (06/12/2026, Rémi) : le clic molette maintenu attrape
    /// la page et la déplace librement, dans les deux sens — l'équivalent de la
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
            _panOffset = Offset;
            _panCursorBefore = Cursor;
            Cursor = new Cursor(StandardCursorType.SizeAll);
        }

        /// <summary>La page suit la souris : le point attrapé reste sous elle, dans les limites du défilement.</summary>
        private void PanTo(Point at)
        {
            var maxX = Math.Max(0, Extent.Width - Viewport.Width);
            var maxY = Math.Max(0, Extent.Height - Viewport.Height);
            var x = Math.Max(0, Math.Min(maxX, _panOffset.X - (at.X - _panFrom.X)));
            var y = Math.Max(0, Math.Min(maxY, _panOffset.Y - (at.Y - _panFrom.Y)));
            Offset = new Vector(x, y);
        }

        private void EndPan()
        {
            if (!_panning) return;
            _panning = false;
            Cursor = _panCursorBefore;
            _panCursorBefore = null;
        }

        internal bool PanningForProbe { get { return _panning; } }
        internal void PanForProbe(Point from, Point to) { BeginPan(from); PanTo(to); }
        internal void EndPanForProbe() { EndPan(); }
    }
}
