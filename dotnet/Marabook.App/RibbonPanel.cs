using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>Le panneau d'un onglet du ruban (17/09/2026) : les enfants
    /// sont posés à la suite, découpés en SECTIONS par les séparateurs
    /// verticaux (Tag = <see cref="SeparatorTag"/>).
    /// UNE SEULE RANGÉE (26/12/2026, Rémi : le ruban tient sur une ligne) :
    /// les sections qui ne tiennent pas passent, entières et en commençant par
    /// la droite, dans le bouton « ⋮ » au bout de la rangée. Son volet les
    /// montre avec leurs VRAIS contrôles (listes, bascules, champ d'approche) :
    /// à l'ouverture ils y déménagent, un témoin de même largeur gardant leur
    /// place dans la rangée ; à la fermeture ils reviennent. Ce qui est posé
    /// est une fonction de la seule largeur : rien n'oscille à une largeur
    /// limite. Un séparateur en tête de rangée ne se dessine pas.</summary>
    public sealed class RibbonPanel : Panel
    {
        public const string SeparatorTag = "ribbon-rule";
        public const string MoreTag = "ribbon-more";
        private const string GhostTag = "ribbon-ghost";
        public const double LineGap = 6;
        /// <summary>La place du bouton « ⋮ » : constante, pour que la décision ne dépende que de la largeur.</summary>
        public const double MoreWidth = 32;

        public double LineHeight { get; set; }

        private readonly Button _more;
        private readonly Popup _popup;
        private readonly StackPanel _drawer;
        private readonly List<KeyValuePair<Control, Control>> _moved = new List<KeyValuePair<Control, Control>>(); // contrôle → témoin
        private List<Section> _overflow = new List<Section>();
        private bool _moreWanted;

        public RibbonPanel()
        {
            LineHeight = 56;
            ClipToBounds = true; // les sections en trop sont posées hors champ
            _more = Buttons.Icon("dots-three-vertical-bold", "Plus d'outils", Buttons.Compact, Buttons.Look.Calm);
            _more.Tag = MoreTag;
            _more.IsVisible = false;
            _more.VerticalAlignment = VerticalAlignment.Center;
            _more.HorizontalAlignment = HorizontalAlignment.Center;
            _more.Focusable = false; // le clavier reste à la page
            Avalonia.Automation.AutomationProperties.SetName(_more, "Plus d'outils");
            _drawer = new StackPanel { Spacing = 6 };
            _popup = new Popup
            {
                PlacementTarget = _more,
                Placement = PlacementMode.BottomEdgeAlignedRight,
                IsLightDismissEnabled = true,
                VerticalOffset = 4,
                Child = new Border
                {
                    Background = Chrome.RaisedBg,
                    BorderBrush = Chrome.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = Skin.Corner(8),
                    Padding = new Thickness(10, 8, 10, 8),
                    Child = _drawer,
                    Tag = "ribbon-drawer"
                }
            };
            try { ((ISetLogicalParent)_popup).SetParent(_more); } catch (Exception) { } // les styles de la fenêtre (cf. SpecialCharsDrawer)
            _popup.Closed += delegate { BringBack(); };
            _more.Click += delegate { if (_popup.IsOpen) _popup.IsOpen = false; else OpenDrawer(); };
            Children.Add(_more);
            // La largeur change : le volet se ferme (ses contrôles reviennent avant la nouvelle répartition).
            SizeChanged += delegate(object sender, SizeChangedEventArgs e) { if (_popup.IsOpen && Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) _popup.IsOpen = false; };
            DetachedFromVisualTree += delegate { if (_popup.IsOpen) _popup.IsOpen = false; };
        }

        private static bool IsSeparator(Control child)
        {
            return child != null && Equals(child.Tag, SeparatorTag);
        }

        /// <summary>Les sections : listes d'enfants consécutifs entre deux
        /// séparateurs (le séparateur qui PRÉCÈDE une section est mémorisé
        /// avec elle).</summary>
        private List<Section> Sections()
        {
            var sections = new List<Section>();
            var current = new Section();
            foreach (Control child in Children)
            {
                if (child == null || ReferenceEquals(child, _more)) continue;
                if (IsSeparator(child))
                {
                    if (current.Items.Count > 0 || current.Leading != null) sections.Add(current);
                    current = new Section { Leading = child };
                    continue;
                }
                if (!child.IsVisible) { current.Hidden.Add(child); continue; }
                current.Items.Add(child);
            }
            if (current.Items.Count > 0 || current.Leading != null) sections.Add(current);
            return sections;
        }

        private sealed class Section
        {
            public Control Leading; // le séparateur qui la précède, ou null
            public readonly List<Control> Items = new List<Control>();
            public readonly List<Control> Hidden = new List<Control>();
            public double Width;
            public bool ShowLeading;
            public bool Overflow;
            public double X;
        }

        private List<Section> Layout(double availableWidth, out double neededWidth, out bool more)
        {
            var sections = Sections();
            var line = new Size(double.PositiveInfinity, LineHeight);
            _more.Measure(line);
            foreach (var section in sections)
            {
                section.Width = 0;
                if (section.Leading != null) section.Leading.Measure(line);
                foreach (var item in section.Items) { item.Measure(line); section.Width += item.DesiredSize.Width; }
                foreach (var item in section.Hidden) item.Measure(line);
            }
            // Tout tient-il sur la rangée ? Sinon le bouton « ⋮ » prend sa place au bout, et les sections
            // passent dans son volet à partir de la première qui ne tient plus.
            var total = 0.0;
            var first = true;
            foreach (var section in sections)
            {
                if (section.Items.Count == 0) continue;
                total += section.Width + (first || section.Leading == null ? 0 : section.Leading.DesiredSize.Width);
                first = false;
            }
            more = !double.IsInfinity(availableWidth) && total > availableWidth + 0.5;
            var budget = more ? availableWidth - MoreWidth : double.PositiveInfinity;
            var x = 0.0;
            var cut = false;
            foreach (var section in sections)
            {
                section.Overflow = false;
                if (section.Items.Count == 0) { section.ShowLeading = false; continue; } // séparateur orphelin
                var leadingWidth = section.Leading == null || x <= 0 ? 0 : section.Leading.DesiredSize.Width;
                if (cut || x + leadingWidth + section.Width > budget + 0.5)
                {
                    cut = true;
                    section.Overflow = true;
                    section.ShowLeading = false;
                    continue;
                }
                section.ShowLeading = leadingWidth > 0;
                x += leadingWidth;
                section.X = x;
                x += section.Width;
            }
            neededWidth = more ? x + MoreWidth : x;
            return sections;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double width;
            bool more;
            Layout(availableSize.Width, out width, out more);
            return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), LineHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double width;
            bool more;
            var sections = Layout(finalSize.Width, out width, out more);
            var away = new Rect(-20000, 0, 0, LineHeight);
            var overflow = new List<Section>();
            var end = 0.0;
            foreach (var section in sections)
            {
                foreach (var item in section.Hidden) item.Arrange(away);
                if (section.Overflow)
                {
                    overflow.Add(section);
                    if (section.Leading != null) section.Leading.Arrange(away);
                    foreach (var item in section.Items) item.Arrange(new Rect(-20000, 0, item.DesiredSize.Width, LineHeight));
                    continue;
                }
                if (section.Leading != null)
                {
                    if (section.ShowLeading)
                        section.Leading.Arrange(new Rect(section.X - section.Leading.DesiredSize.Width, 0, section.Leading.DesiredSize.Width, LineHeight));
                    else section.Leading.Arrange(away);
                }
                var x = section.X;
                foreach (var item in section.Items)
                {
                    var w = item.DesiredSize.Width;
                    item.Arrange(new Rect(x, 0, w, LineHeight));
                    x += w;
                }
                if (x > end) end = x;
            }
            _overflow = overflow;
            if (more) _more.Arrange(new Rect(end, 0, MoreWidth, LineHeight)); else _more.Arrange(away);
            // Le bouton n'apparaît que s'il contient quelque chose — hors de la passe de mise en page.
            if (more != _moreWanted)
            {
                _moreWanted = more;
                Dispatcher.UIThread.Post(delegate { _more.IsVisible = _moreWanted; if (!_moreWanted && _popup.IsOpen) _popup.IsOpen = false; }, DispatcherPriority.Render);
            }
            return new Size(finalSize.Width, Math.Max(finalSize.Height, LineHeight));
        }

        // ------------------------------------------------------------ le volet « Plus d'outils »

        /// <summary>Ouvre le volet : les sections en trop y déménagent avec leurs vrais contrôles, chacune sur
        /// sa rangée ; un témoin de même largeur garde leur place dans le ruban (la répartition ne bouge pas).</summary>
        private void OpenDrawer()
        {
            if (_overflow.Count == 0 || _popup.IsOpen) return;
            BringBack();
            _drawer.Children.Clear();
            var firstRow = true;
            foreach (var section in _overflow)
            {
                if (!firstRow) _drawer.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 0, 0, 0) });
                firstRow = false;
                var row = new StackPanel { Orientation = Orientation.Horizontal, Height = LineHeight };
                var items = new List<Control>(section.Items);
                items.AddRange(section.Hidden);
                // dans l'ordre du ruban (les cachés — par un profil — gardent leur rang)
                items.Sort(delegate(Control a, Control b) { return Children.IndexOf(a).CompareTo(Children.IndexOf(b)); });
                foreach (var item in items)
                {
                    var index = Children.IndexOf(item);
                    if (index < 0) continue;
                    var ghost = new Border { Width = item.IsVisible ? item.DesiredSize.Width : 0, Tag = GhostTag, IsVisible = item.IsVisible };
                    Children[index] = ghost;
                    row.Children.Add(item);
                    _moved.Add(new KeyValuePair<Control, Control>(item, ghost));
                }
                _drawer.Children.Add(row);
            }
            _popup.IsOpen = true;
        }

        /// <summary>Le volet fermé : chaque contrôle reprend sa place dans la rangée.</summary>
        private void BringBack()
        {
            if (_moved.Count == 0) return;
            foreach (var pair in _moved)
            {
                var row = pair.Key.Parent as Panel;
                if (row != null) row.Children.Remove(pair.Key);
                var index = Children.IndexOf(pair.Value);
                if (index >= 0) Children[index] = pair.Key; else Children.Add(pair.Key);
            }
            _moved.Clear();
            _drawer.Children.Clear();
            InvalidateMeasure();
        }

        /// <summary>Le bouton « ⋮ » (sonde, et l'éditeur qui veut montrer un contrôle).</summary>
        internal Button MoreButton { get { return _more; } }
        internal bool MoreShown { get { return _moreWanted; } }
        internal bool DrawerOpen { get { return _popup.IsOpen; } }
        internal void CloseDrawer() { if (_popup.IsOpen) _popup.IsOpen = false; }
        internal void OpenDrawerNow() { OpenDrawer(); }

        /// <summary>Ce contrôle est-il dans une section passée dans le volet (ouvert ou non) ?</summary>
        internal bool InOverflow(Control control)
        {
            foreach (var pair in _moved) if (IsOrHolds(pair.Key, control)) return true;
            foreach (var section in _overflow)
                foreach (var item in section.Items) if (IsOrHolds(item, control)) return true;
            return false;
        }

        private static bool IsOrHolds(Control holder, Control control)
        {
            for (Visual v = control; v != null; v = v.GetVisualParent()) if (ReferenceEquals(v, holder)) return true;
            for (ILogical l = control; l != null; l = l.LogicalParent) if (ReferenceEquals(l, holder)) return true;
            return false;
        }

        /// <summary>Le nombre de sections dans le volet (sonde).</summary>
        internal int OverflowCount { get { return _overflow.Count; } }
    }
}
