using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Threading;

namespace Marabook.App
{
    /// <summary>LA RANGÉE DES ONGLETS DU RUBAN (26/12/2026, Rémi : une seule rangée).
    /// Les onglets sont posés à la suite ; ceux qui ne tiennent pas, en commençant
    /// par la droite, ne sont pas posés — l'onglet ACTIF, lui, se voit toujours.
    /// Sans limite de largeur (la mesure de <see cref="RibbonStrip"/>), tous
    /// comptent : c'est la largeur qu'il leur faudrait.</summary>
    public sealed class RibbonTabRow : Panel
    {
        private readonly List<TabItem> _hidden = new List<TabItem>();

        public RibbonTabRow() { ClipToBounds = true; }

        /// <summary>Les onglets que la rangée ne montre pas, dans leur ordre.</summary>
        public IReadOnlyList<TabItem> Hidden { get { return _hidden; } }

        private List<Control> Shown(double available, out List<Control> hidden)
        {
            var shown = new List<Control>();
            hidden = new List<Control>();
            var total = 0.0;
            foreach (var child in Children)
            {
                if (!child.IsVisible) continue;
                shown.Add(child);
                total += child.DesiredSize.Width;
            }
            if (double.IsInfinity(available)) return shown;
            // De la droite vers la gauche, sauf l'onglet actif.
            for (var i = shown.Count - 1; i >= 0 && total > available + 0.5; i--)
            {
                var tab = shown[i] as TabItem;
                if (tab != null && tab.IsSelected) continue;
                total -= shown[i].DesiredSize.Width;
                hidden.Insert(0, shown[i]);
                shown.RemoveAt(i);
            }
            return shown;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var height = 0.0;
            foreach (var child in Children)
            {
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                if (child.IsVisible && child.DesiredSize.Height > height) height = child.DesiredSize.Height;
            }
            List<Control> hidden;
            var width = 0.0;
            foreach (var child in Shown(availableSize.Width, out hidden)) width += child.DesiredSize.Width;
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            List<Control> hidden;
            var shown = Shown(finalSize.Width, out hidden);
            var x = 0.0;
            foreach (var child in shown)
            {
                child.Arrange(new Rect(x, 0, child.DesiredSize.Width, finalSize.Height));
                x += child.DesiredSize.Width;
            }
            _hidden.Clear();
            foreach (var child in hidden)
            {
                child.Arrange(new Rect(-20000, 0, child.DesiredSize.Width, finalSize.Height)); // hors champ
                var tab = child as TabItem;
                if (tab != null) _hidden.Add(tab);
            }
            foreach (var child in Children) if (!child.IsVisible) child.Arrange(new Rect(-20000, 0, 0, 0));
            return finalSize;
        }
    }

    /// <summary>LA BANDE HAUTE DU RUBAN (26/12/2026) : les onglets à gauche, le bouton
    /// « … » des onglets qui ne tiennent pas au bout de la rangée, l'axe d'affichage
    /// (Pages, Brouillon, Calme) à droite. Tout se décide sur la seule largeur, dans
    /// cet ordre : l'axe d'affichage passe en icônes AVANT qu'un onglet ne parte dans
    /// le menu ; le bouton « … » n'existe que s'il a quelque chose à montrer.</summary>
    public sealed class RibbonStrip : Panel
    {
        public const double MoreWidth = 34;

        private readonly TabControl _tabs;
        private readonly ItemsPresenter _chips;
        private readonly ContentPresenter _extra;
        private readonly Button _more;
        private double _extraFull = -1; // la largeur de l'axe d'affichage en toutes lettres
        private bool _compact, _overflow, _moreShown;

        /// <summary>L'axe d'affichage doit passer en icônes (vrai) ou revenir en toutes lettres (faux).</summary>
        public event Action<bool> CompactChanged;

        public RibbonStrip(TabControl tabs, ItemsPresenter chips, ContentPresenter extra)
        {
            _tabs = tabs;
            _chips = chips;
            _extra = extra;
            ClipToBounds = true;
            _more = Buttons.Text("…", "Autres onglets", Buttons.Compact, Buttons.Look.Calm);
            _more.Tag = "ribbon-tabs-more";
            _more.IsVisible = false;
            _more.Focusable = false;
            _more.VerticalAlignment = VerticalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(_more, "Autres onglets");
            _more.Click += delegate { OpenMenu(); };
            Children.Add(chips);
            Children.Add(_more);
            Children.Add(extra);
            tabs.SelectionChanged += delegate
            {
                // l'onglet actif se voit toujours : la rangée se répartit à nouveau
                var row = Row;
                if (row != null) { row.InvalidateMeasure(); row.InvalidateArrange(); }
                InvalidateMeasure();
            };
        }

        private RibbonTabRow Row { get { return _chips.Panel as RibbonTabRow; } }

        /// <summary>Les onglets partis dans le menu « … ».</summary>
        public IReadOnlyList<TabItem> HiddenTabs { get { var row = Row; return row == null ? new List<TabItem>() : row.Hidden; } }
        internal Button MoreButton { get { return _more; } }
        internal bool MoreShown { get { return _moreShown; } }
        internal bool Compact { get { return _compact; } }

        /// <summary>Le menu : les onglets cachés, par leur nom ; en choisir un l'ouvre.</summary>
        internal ContextMenu BuildMenu()
        {
            var menu = new ContextMenu { Placement = PlacementMode.Bottom };
            foreach (var tab in HiddenTabs)
            {
                var chosen = tab;
                var entry = new MenuItem { Header = tab.Header as string ?? "Onglet", IsEnabled = tab.IsEnabled };
                entry.Click += delegate { _tabs.SelectedItem = chosen; };
                menu.Items.Add(entry);
            }
            return menu;
        }

        private void OpenMenu()
        {
            if (HiddenTabs.Count == 0) return;
            var menu = BuildMenu();
            _more.ContextMenu = menu;
            menu.Closed += delegate { _more.ContextMenu = null; };
            menu.Open(_more);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var any = new Size(double.PositiveInfinity, availableSize.Height);
            _more.Measure(any);
            _extra.Measure(any);
            var extra = _extra.DesiredSize.Width;
            if (!_compact && extra > 0) _extraFull = extra;
            _chips.Measure(any); // la largeur qu'il faudrait à tous les onglets
            var needed = _chips.DesiredSize.Width;
            var width = availableSize.Width;
            if (double.IsInfinity(width))
            {
                _overflow = false;
                return new Size(needed + extra, Math.Max(_chips.DesiredSize.Height, _extra.DesiredSize.Height));
            }
            // 1. l'axe d'affichage en icônes, dès que les onglets ne tiennent plus à côté de lui en toutes lettres
            var compact = _extraFull > 0 && needed > width - _extraFull + 0.5;
            if (compact != _compact)
            {
                _compact = compact;
                var handler = CompactChanged;
                if (handler != null) Dispatcher.UIThread.Post(delegate { handler(_compact); }, DispatcherPriority.Render);
            }
            // 2. puis le menu « … », si même ainsi les onglets ne tiennent pas
            _overflow = needed > width - extra + 0.5;
            _chips.Measure(new Size(Math.Max(0, width - extra - (_overflow ? MoreWidth : 0)), availableSize.Height));
            return new Size(width, Math.Max(_chips.DesiredSize.Height, _extra.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var extra = _extra.DesiredSize.Width;
            _extra.Arrange(new Rect(Math.Max(0, finalSize.Width - extra), 0, extra, finalSize.Height));
            var chips = Math.Max(0, Math.Min(_chips.DesiredSize.Width, finalSize.Width - extra - (_overflow ? MoreWidth : 0)));
            _chips.Arrange(new Rect(0, 0, chips, finalSize.Height));
            if (_overflow) _more.Arrange(new Rect(chips, 0, MoreWidth, finalSize.Height));
            else _more.Arrange(new Rect(-20000, 0, MoreWidth, finalSize.Height));
            if (_overflow != _moreShown)
            {
                _moreShown = _overflow;
                Dispatcher.UIThread.Post(delegate { _more.IsVisible = _moreShown; }, DispatcherPriority.Render);
            }
            return finalSize;
        }
    }
}
