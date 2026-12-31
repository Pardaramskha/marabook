using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

using Marabook.Model;

namespace Marabook.App
{
    /// <summary>L'onglet « Maquette prépresse » de la page livre (31/12/2026, Rémi) : LE CONTRÔLE AVANT
    /// IMPRESSION (2.2.0, lot 9), sorti de l'onglet Publication où il se cachait sous la check-list. À la
    /// demande (il met le livre en pages) — Print.PrintCheck fait le travail, ici on montre.</summary>
    public class BookPrepressTab : StackPanel
    {
        public const string Label = "Maquette prépresse";

        private BinderItem _item;
        private Project _project;
        private readonly StackPanel _printList;
        private readonly TextBlock _printStatus;
        private readonly Button _printRun;
        private List<Marabook.Print.PrintPoint> _printPoints;
        private bool _printRunning, _printShowDismissed;
        /// <summary>La mise en pages d'un écrit, telle que le PDF la sortira (posée par la fenêtre).</summary>
        public Func<BinderItem, Marabook.Print.Composition> ComposeText;
        /// <summary>« Y aller » : ouvrir cet écrit, le curseur à ce paragraphe.</summary>
        public event Action<BinderItem, int> OpenParagraphRequested;
        /// <summary>Un point écarté ou rétabli : le projet a changé.</summary>
        public event Action PrintDismissedChanged;

        public BookPrepressTab()
        {
            Margin = new Thickness(24, SheetLibraryView.TopGap, 24, 24);
            MaxWidth = 760;
            HorizontalAlignment = HorizontalAlignment.Left;

            Children.Add(BookPanelParts.Caption("Contrôle avant impression", 0));
            // Ce que le contrôle regarde se lit ici, à l'écran : l'infobulle du bouton reste courte.
            Children.Add(new TextBlock
            {
                Text = "Marabook met le livre en pages et relève ce que rien d'autre ne signale : titre ou ornement seul en bas de page, page vide, "
                    + "mot coupé entre deux pages, ligne aux espaces trop larges, fin de paragraphe réduite à un bout de mot, numéro ou titre courant "
                    + "mal placé, dernière page trop courte, nombre de pages, police des pages de titre, image en couleur, espaces des guillemets, "
                    + "mentions légales. Le contrôle prévient ; il n'empêche jamais d'exporter.",
                Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8), Tag = "print-lead"
            });
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
            _printRun = Buttons.IconText("magnifying-glass-bold", "Contrôler le livre", "Met le livre en pages et relève ce qui gênerait l'impression", Buttons.Bar, Buttons.Look.Primary);
            _printRun.Tag = "print-run";
            _printRun.Click += delegate { RunPrintCheck(); };
            bar.Children.Add(_printRun);
            _printStatus = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
            bar.Children.Add(_printStatus);
            Children.Add(bar);
            _printList = new StackPanel();
            Children.Add(_printList);
        }

        /// <summary>Lance le contrôle : un écrit après l'autre, la main rendue à l'interface entre deux.</summary>
        internal async void RunPrintCheck()
        {
            if (_printRunning || _item == null) return;
            var book = _item;
            var texts = new List<BinderItem>();
            BookFlow.Texts(book, texts);
            _printRunning = true;
            _printRun.IsEnabled = false;
            var points = new List<Marabook.Print.PrintPoint>();
            var pages = new Dictionary<string, int>(StringComparer.Ordinal);
            try
            {
                for (var i = 0; i < texts.Count; i++)
                {
                    _printStatus.Text = "Contrôle… écrit " + (i + 1) + " sur " + texts.Count;
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(delegate { }, Avalonia.Threading.DispatcherPriority.Background);
                    if (_item != book) return; // un autre livre a pris la place
                    points.AddRange(Marabook.Print.PrintCheck.RunText(texts[i], _project, ComposeText, pages));
                }
                points.AddRange(Marabook.Print.PrintCheck.ScanLegal(book, texts));
                points.AddRange(Marabook.Print.PrintCheck.ScanBook(book, _project, texts, pages));
                points.Sort(delegate(Marabook.Print.PrintPoint a, Marabook.Print.PrintPoint b) { return b.Level.CompareTo(a.Level); });
                _printPoints = points;
                _printStatus.Text = "Contrôlé à " + DateTime.Now.ToString("HH:mm") + " — " + texts.Count + " écrit" + (texts.Count > 1 ? "s" : "");
                RebuildPrintList();
            }
            finally
            {
                _printRunning = false;
                _printRun.IsEnabled = true;
            }
        }

        private void RebuildPrintList()
        {
            _printList.Children.Clear();
            if (_printPoints == null || _item == null) return;
            var open = new List<Marabook.Print.PrintPoint>();
            var dismissed = new List<Marabook.Print.PrintPoint>();
            foreach (var point in _printPoints)
                (Marabook.Print.PrintCheck.IsDismissed(_item, point) ? dismissed : open).Add(point);
            if (open.Count == 0)
            {
                var none = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var check = Icons.Make("check-square-bold", 14, Chrome.Ok) as Control;
                if (check != null) { check.Margin = new Thickness(0, 3, 8, 0); DockPanel.SetDock(check, Dock.Left); none.Children.Add(check); }
                none.Children.Add(new TextBlock { Text = dismissed.Count == 0 ? "Rien à signaler." : "Rien d'autre à signaler.", Foreground = Chrome.Ink });
                _printList.Children.Add(none);
            }
            // PAR CATÉGORIES (31/12/2026, Rémi) : une liste courte s'ouvre entière ; une longue (le premier
            // contrôle d'un roman) se présente repliée, un titre et un compte par catégorie. Ce que l'auteur
            // ouvre ou replie reste comme il l'a mis, d'un contrôle à l'autre.
            foreach (var category in Marabook.Print.PrintCheck.Categories)
            {
                var inside = new List<Marabook.Print.PrintPoint>();
                for (var level = Marabook.Print.PrintCheck.Fault; level >= Marabook.Print.PrintCheck.Unverified; level--)
                    foreach (var point in open)
                        if (point.Level == level && Marabook.Print.PrintCheck.CategoryOf(point.Kind) == category) inside.Add(point);
                if (inside.Count == 0) continue;
                _printList.Children.Add(CategoryBlock(category, inside, open.Count));
            }
            if (dismissed.Count > 0)
            {
                var toggle = Buttons.Text((_printShowDismissed ? "Masquer" : "Voir") + " les " + (dismissed.Count > 1 ? dismissed.Count + " points écartés" : "points écartés (1)"),
                    "Un point écarté le reste pour ce livre", Buttons.Compact, Buttons.Look.Calm);
                toggle.HorizontalAlignment = HorizontalAlignment.Left;
                toggle.Margin = new Thickness(0, 8, 0, 2);
                toggle.Click += delegate { _printShowDismissed = !_printShowDismissed; RebuildPrintList(); };
                _printList.Children.Add(toggle);
                if (_printShowDismissed)
                    foreach (var point in dismissed) _printList.Children.Add(PrintRow(point, true));
            }
        }

        /// <summary>En dessous, tout s'ouvre ; au-dessus, les catégories arrivent repliées.</summary>
        internal const int OpenUpTo = 12;
        /// <summary>Les lignes montrées d'un coup dans une catégorie ; le reste vient à la demande.</summary>
        internal const int PageOfRows = 40;
        private readonly Dictionary<string, bool> _categoryOpen = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _categoryShown = new Dictionary<string, int>(StringComparer.Ordinal);

        private bool IsCategoryOpen(string category, int total)
        {
            bool chosen;
            return _categoryOpen.TryGetValue(category, out chosen) ? chosen : total <= OpenUpTo;
        }

        private Control CategoryBlock(string category, List<Marabook.Print.PrintPoint> points, int total)
        {
            var isOpen = IsCategoryOpen(category, total);
            var block = new StackPanel { Margin = new Thickness(0, 6, 0, 2), Tag = "print-category:" + category };
            var head = new DockPanel { Background = Brushes.Transparent, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Tag = "print-category-head" };
            var caret = Icons.Make(isOpen ? "caret-down-bold" : "caret-right-bold", 11, Chrome.SoftText) as Control;
            if (caret != null) { caret.VerticalAlignment = VerticalAlignment.Center; caret.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(caret, Dock.Left); head.Children.Add(caret); }
            var faults = 0;
            foreach (var point in points) if (point.Level == Marabook.Print.PrintCheck.Fault) faults++;
            var count = new TextBlock
            {
                Text = (points.Count > 1 ? points.Count + " points" : "1 point") + (faults > 0 ? " · " + faults + (faults > 1 ? " fautes" : " faute") : ""),
                Foreground = Chrome.SoftText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0)
            };
            DockPanel.SetDock(count, Dock.Right);
            head.Children.Add(count);
            head.Children.Add(new TextBlock { Text = category, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            ToolTip.SetTip(head, isOpen ? "Replier cette catégorie" : "Déplier cette catégorie");
            head.PointerReleased += delegate(object sender, Avalonia.Input.PointerReleasedEventArgs e)
            {
                if (e.InitialPressMouseButton != Avalonia.Input.MouseButton.Left) return;
                e.Handled = true;
                ToggleCategory(category, total);
            };
            block.Children.Add(head);
            block.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 4, 0, 2) });
            if (!isOpen) return block;
            int shown;
            if (!_categoryShown.TryGetValue(category, out shown)) shown = PageOfRows;
            for (var i = 0; i < points.Count && i < shown; i++) block.Children.Add(PrintRow(points[i], false));
            if (points.Count > shown)
            {
                var rest = points.Count - shown;
                var more = Buttons.Text("Afficher les " + Math.Min(rest, PageOfRows) + " suivants (" + rest + " restants)", "Montre la suite de cette catégorie", Buttons.Compact, Buttons.Look.Calm);
                more.HorizontalAlignment = HorizontalAlignment.Left;
                more.Margin = new Thickness(22, 4, 0, 2);
                more.Tag = "print-more";
                more.Click += delegate { _categoryShown[category] = shown + PageOfRows; RebuildPrintList(); };
                block.Children.Add(more);
            }
            return block;
        }

        private void ToggleCategory(string category, int total)
        {
            _categoryOpen[category] = !IsCategoryOpen(category, total);
            RebuildPrintList();
        }

        private Control PrintRow(Marabook.Print.PrintPoint point, bool dismissed)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), Tag = "print-" + point.Kind, Opacity = dismissed ? 0.7 : 1 };
            var icon = Alerts.Make(14, point.Level == Marabook.Print.PrintCheck.Fault ? AlertLevel.Blocking
                : point.Level == Marabook.Print.PrintCheck.Verify ? AlertLevel.Check : AlertLevel.Info);
            if (icon != null)
            {
                icon.VerticalAlignment = VerticalAlignment.Top;
                icon.Margin = new Thickness(0, 3, 8, 0);
                DockPanel.SetDock(icon, Dock.Left);
                row.Children.Add(icon);
            }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(actions, Dock.Right);
            if (point.Item != null)
            {
                var go = Buttons.Text("Y aller", "Ouvre l'écrit à l'endroit concerné", Buttons.Compact, Buttons.Look.Outline);
                go.Tag = "Y aller";
                go.Click += delegate
                {
                    var handler = OpenParagraphRequested;
                    if (handler != null) handler(point.Item, Math.Max(0, point.Paragraph));
                };
                actions.Children.Add(go);
            }
            var set = Buttons.Text(dismissed ? "Rétablir" : "Écarter", dismissed ? "Remet ce point dans la liste" : "Ce point ne sera plus signalé pour ce livre", Buttons.Compact, Buttons.Look.Calm);
            set.Margin = new Thickness(6, 0, 0, 0);
            set.Tag = dismissed ? "Rétablir" : "Écarter";
            set.Click += delegate
            {
                if (dismissed) Marabook.Print.PrintCheck.Restore(_item, point);
                else Marabook.Print.PrintCheck.Dismiss(_item, point);
                var handler = PrintDismissedChanged;
                if (handler != null) handler();
                RebuildPrintList();
            };
            actions.Children.Add(set);
            row.Children.Add(actions);
            var lines = new StackPanel();
            var head = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Chrome.Ink };
            head.Inlines.Add(new Avalonia.Controls.Documents.Run(Marabook.Print.PrintCheck.LevelLabel(point.Level) + " — ") { FontWeight = FontWeight.SemiBold });
            head.Inlines.Add(new Avalonia.Controls.Documents.Run(point.Text));
            lines.Children.Add(head);
            if (!string.IsNullOrEmpty(point.Advice))
                lines.Children.Add(new TextBlock { Text = point.Advice, Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(lines);
            return row;
        }

        // — Sonde (lot 9).
        internal List<Marabook.Print.PrintPoint> PrintPointsForProbe { get { return _printPoints; } }
        internal bool PrintRunningForProbe { get { return _printRunning; } }
        internal string RunTipForProbe { get { return ToolTip.GetTip(_printRun) as string; } }
        private void CollectRows(Panel panel, List<DockPanel> rows)
        {
            foreach (var child in panel.Children)
            {
                var row = child as DockPanel;
                if (row != null && (row.Tag as string ?? "").StartsWith("print-", StringComparison.Ordinal) && (row.Tag as string) != "print-category-head") { rows.Add(row); continue; }
                var block = child as StackPanel;
                if (block != null && (block.Tag as string ?? "").StartsWith("print-category:", StringComparison.Ordinal)) CollectRows(block, rows);
            }
        }
        internal int PrintRowsForProbe()
        {
            var rows = new List<DockPanel>();
            CollectRows(_printList, rows);
            return rows.Count;
        }
        /// <summary>Les catégories affichées, dans l'ordre : « nom|ouverte ou repliée|lignes montrées ».</summary>
        internal List<string> PrintCategoriesForProbe()
        {
            var list = new List<string>();
            foreach (var child in _printList.Children)
            {
                var block = child as StackPanel;
                var tag = block == null ? null : block.Tag as string;
                if (tag == null || !tag.StartsWith("print-category:", StringComparison.Ordinal)) continue;
                var rows = new List<DockPanel>();
                CollectRows(block, rows);
                list.Add(tag.Substring(15) + "|" + (block.Children.Count > 2 ? "ouverte" : "repliée") + "|" + rows.Count);
            }
            return list;
        }
        internal void PrintOpenAllForProbe()
        {
            foreach (var category in Marabook.Print.PrintCheck.Categories) _categoryOpen[category] = true;
            RebuildPrintList();
        }
        internal void PrintToggleCategoryForProbe(string category)
        {
            var open = 0;
            if (_printPoints != null) foreach (var point in _printPoints) if (!Marabook.Print.PrintCheck.IsDismissed(_item, point)) open++;
            ToggleCategory(category, open);
        }
        internal void PrintSetPointsForProbe(List<Marabook.Print.PrintPoint> points) { _printPoints = points; _categoryOpen.Clear(); _categoryShown.Clear(); RebuildPrintList(); }
        internal bool PrintMoreForProbe()
        {
            foreach (var child in _printList.Children)
            {
                var block = child as StackPanel;
                if (block == null) continue;
                foreach (var part in block.Children)
                {
                    var button = part as Button;
                    if (button != null && (button.Tag as string) == "print-more") { button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); return true; }
                }
            }
            return false;
        }
        internal bool PrintClickForProbe(string kind, string label)
        {
            var rows = new List<DockPanel>();
            CollectRows(_printList, rows);
            foreach (var row in rows)
            {
                if ((row.Tag as string) != "print-" + kind) continue;
                foreach (var part in row.Children)
                {
                    var actions = part as StackPanel;
                    if (actions == null || actions.Orientation != Orientation.Horizontal) continue;
                    foreach (var action in actions.Children)
                    {
                        var button = action as Button;
                        if (button != null && (button.Tag as string) == label)
                        {
                            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                            return true;
                        }
                    }
                }
            }
            return false;
        }
        internal void PrintShowDismissedForProbe() { _printShowDismissed = true; RebuildPrintList(); }

        public void Load(BinderItem book, Project project)
        {
            if (_item != book)
            {
                // Un autre livre : le contrôle d'avant ne le concerne pas.
                _printPoints = null;
                _printList.Children.Clear();
                _printStatus.Text = "Pas encore contrôlé.";
                _categoryOpen.Clear();
                _categoryShown.Clear();
            }
            _item = book;
            _project = project;
        }

        public void Clear() { _item = null; _printPoints = null; _printList.Children.Clear(); _printStatus.Text = ""; }
    }
}
