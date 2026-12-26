using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.App
{
    /// <summary>« Importer depuis un .plot » (2.0.0, 04/12/2026, Rémi) : ce qu'un AUTRE projet peut donner
    /// à celui qui est ouvert — « Tout », ou au détail, toutes sections confondues : chaque élément de
    /// sa Pile se coche (un élément coché emporte ce qu'il contient), puis le cadre (styles, modèles de
    /// fiches, calendriers, dictionnaire, polices incorporées). Sous la liste, ce que l'import fera,
    /// dit avant : ce qui suit, les polices incorporées, les conflits.</summary>
    public sealed class PlotImportDialog : Window
    {
        private readonly PlotImport _import;
        private readonly Dictionary<BinderItem, CheckBox> _checks = new Dictionary<BinderItem, CheckBox>();
        private readonly Dictionary<BinderItem, CheckBox> _sections = new Dictionary<BinderItem, CheckBox>();
        private readonly Dictionary<string, CheckBox> _frames = new Dictionary<string, CheckBox>();
        private readonly StackPanel _notes = new StackPanel();
        private readonly TextBlock _count = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Tag = "import-count" };
        private readonly Button _go;
        private bool _syncing;

        public bool Accepted { get; private set; }

        private PlotImportDialog(Window owner, PlotImport import, string sourceName)
        {
            _import = import;
            TimelineUi.Dress(this, owner, "Importer depuis un .plot");
            Width = 660;
            Height = 760;
            MinWidth = 480;
            MinHeight = 420;

            var head = new StackPanel { Margin = new Thickness(20, 16, 20, 10) };
            head.Children.Add(new TextBlock { Text = "Depuis « " + sourceName + " »", Foreground = Chrome.Ink, FontSize = 16, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Tag = "import-source" });
            head.Children.Add(new TextBlock
            {
                Text = "Cochez ce que ce projet doit recevoir. Un élément coché emporte ce qu'il contient ; ce dont il a besoin (styles, modèle de fiche, calendrier, images) le suit de lui-même. Le projet d'origine n'est pas modifié.",
                Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 10)
            });
            var quick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var all = Buttons.Text("Tout", "Tout ce que ce projet contient : chaque section de sa Pile et tout son cadre", Buttons.Bar, Buttons.Look.Outline);
            all.Tag = "import-all";
            all.Click += delegate { _import.SelectAll(); Sync(); };
            var none = Buttons.Text("Rien", "Tout décocher", Buttons.Bar, Buttons.Look.Calm);
            none.Tag = "import-none";
            none.Click += delegate { _import.SelectNone(); Sync(); };
            quick.Children.Add(all);
            quick.Children.Add(none);
            quick.Children.Add(_count);
            head.Children.Add(quick);

            var list = new StackPanel { Margin = new Thickness(20, 4, 20, 12) };
            foreach (var root in _import.Sections()) list.Children.Add(BuildSection(root));
            list.Children.Add(BuildFrames());

            _go = new Button { Content = "Importer", IsDefault = true, MinWidth = 110, Tag = "import-go" };
            _go.Click += delegate { Accepted = true; Close(); };
            var cancel = new Button { Content = "Annuler", IsCancel = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
            cancel.Click += delegate { Close(); };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(20, 10, 20, 16) };
            buttons.Children.Add(cancel);
            buttons.Children.Add(_go);

            var foot = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 210, Content = _notes, Margin = new Thickness(20, 10, 20, 0) };
            var page = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            DockPanel.SetDock(buttons, Dock.Bottom);
            DockPanel.SetDock(foot, Dock.Bottom);
            page.Children.Add(head);
            page.Children.Add(buttons);
            page.Children.Add(foot);
            page.Children.Add(new Border
            {
                Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list },
                BorderBrush = Chrome.Border, BorderThickness = new Thickness(0, 1, 0, 1)
            });
            Content = page;
            Sync();
        }

        // ------------------------------------------------------------ les sections de la Pile

        private Control BuildSection(BinderItem root)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            var rows = _import.Rows(root);
            var check = new CheckBox
            {
                Content = Label(root.Title, TimeSystem.Count(rows.Count, "élément", "éléments"), true),
                Tag = "import-section", Margin = new Thickness(0, 0, 0, 2)
            };
            _sections[root] = check;
            check.IsCheckedChanged += delegate
            {
                if (_syncing) return;
                foreach (var row in rows) _import.Checked.Remove(row.Item.Id);
                if (check.IsChecked == true)
                    foreach (var child in root.Children) if (child.Kind != ItemKind.PageTemplate) _import.Checked.Add(child.Id);
                Sync();
            };
            panel.Children.Add(check);
            foreach (var child in root.Children)
                if (child.Kind != ItemKind.PageTemplate) panel.Children.Add(BuildNode(child, 1));
            return panel;
        }

        /// <summary>Un élément et, repliés, ceux qu'il contient (bâtis à la première ouverture : un
        /// projet de plusieurs milliers d'éléments ne coûte que ce qu'on déplie).</summary>
        private Control BuildNode(BinderItem item, int depth)
        {
            var kids = new List<BinderItem>();
            foreach (var child in item.Children) if (child.Kind != ItemKind.PageTemplate) kids.Add(child);
            var holder = new StackPanel();
            var line = new DockPanel { Margin = new Thickness(depth * 20 - 20, 0, 0, 0) };
            var below = new StackPanel { IsVisible = false };
            Control lead;
            if (kids.Count > 0)
            {
                var fold = new Button
                {
                    Content = "▸", Width = 22, Height = 22, Padding = new Thickness(0), FontSize = 14, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                    Foreground = Chrome.SoftText, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Tag = "import-fold"
                };
                ToolTip.SetTip(fold, "Voir ce que cet élément contient, pour n'en prendre qu'une partie");
                fold.Click += delegate
                {
                    if (below.Children.Count == 0)
                    {
                        foreach (var kid in kids) below.Children.Add(BuildNode(kid, depth + 1));
                        Sync();
                    }
                    below.IsVisible = !below.IsVisible;
                    fold.Content = below.IsVisible ? "▾" : "▸";
                };
                lead = fold;
            }
            else lead = new Border { Width = 22 };
            DockPanel.SetDock(lead, Dock.Left);
            line.Children.Add(lead);
            var inside = Count(item) - 1;
            var check = new CheckBox
            {
                Content = Label(string.IsNullOrEmpty(item.Title) ? "Sans titre" : item.Title,
                    PlotImport.KindLabel(item) + (inside > 0 ? "  ·  " + TimeSystem.Count(inside, "élément", "éléments") : ""), false),
                Tag = "import-item", MinHeight = 26
            };
            _checks[item] = check;
            check.IsCheckedChanged += delegate
            {
                if (_syncing) return;
                if (check.IsChecked == true) _import.Checked.Add(item.Id);
                else _import.Checked.Remove(item.Id);
                Sync();
            };
            line.Children.Add(check);
            holder.Children.Add(line);
            holder.Children.Add(below);
            return holder;
        }

        private static int Count(BinderItem item)
        {
            var total = item.Kind == ItemKind.PageTemplate ? 0 : 1;
            foreach (var child in item.Children) total += Count(child);
            return total;
        }

        private static Control Label(string title, string detail, bool strong)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = title, Foreground = Chrome.Ink, FontSize = strong ? 13.5 : 13, FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 380 });
            if (!string.IsNullOrEmpty(detail))
                row.Children.Add(new TextBlock { Text = detail, Foreground = Chrome.FaintText, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 1, 0, 0) });
            return row;
        }

        // ------------------------------------------------------------ le cadre

        private Control BuildFrames()
        {
            var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            panel.Children.Add(new TextBlock { Text = "Cadre du projet", Foreground = Chrome.Ink, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
            panel.Children.Add(new TextBlock
            {
                Text = "Tout ce que ce projet n'a pas encore, que des éléments importés s'en servent ou non.",
                Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4)
            });
            foreach (var frame in PlotImport.Frames)
            {
                var key = frame;
                var check = new CheckBox { Content = Label(PlotImport.FrameTitle(key), _import.FrameDetail(key), false), IsEnabled = _import.FrameCount(key) > 0, Tag = "import-frame-" + key, MinHeight = 26 };
                _frames[key] = check;
                check.IsCheckedChanged += delegate
                {
                    if (_syncing) return;
                    if (check.IsChecked == true) _import.CheckedFrames.Add(key);
                    else _import.CheckedFrames.Remove(key);
                    Sync();
                };
                panel.Children.Add(check);
            }
            return panel;
        }

        // ------------------------------------------------------------ l'état

        private void Sync()
        {
            _syncing = true;
            try
            {
                foreach (var pair in _checks)
                {
                    pair.Value.IsChecked = _import.IsTaken(pair.Key);
                    pair.Value.IsEnabled = !_import.IsInherited(pair.Key);
                }
                foreach (var pair in _sections)
                {
                    int tops = 0, taken = 0;
                    foreach (var child in pair.Key.Children)
                    {
                        if (child.Kind == ItemKind.PageTemplate) continue;
                        tops++;
                        if (_import.Checked.Contains(child.Id)) taken++;
                    }
                    pair.Value.IsChecked = tops > 0 && taken == tops;
                }
                foreach (var pair in _frames) pair.Value.IsChecked = _import.CheckedFrames.Contains(pair.Key);
            }
            finally { _syncing = false; }

            var count = _import.TakenCount;
            _count.Text = count == 0 ? "Aucun élément de la Pile" : TimeSystem.Count(count, "élément de la Pile", "éléments de la Pile");
            _go.IsEnabled = _import.HasSelection;
            _notes.Children.Clear();
            foreach (var note in _import.Preview())
            {
                if (note.Warning)
                {
                    var notice = AstrolabeUi.Notice(note.Text, false, "import-warning");
                    notice.Margin = new Thickness(0, 0, 0, 6);
                    _notes.Children.Add(notice);
                }
                else
                {
                    var hint = TimelineUi.Hint(note.Text);
                    hint.Tag = "import-note";
                    hint.Margin = new Thickness(0, 0, 0, 6);
                    _notes.Children.Add(hint);
                }
            }
        }

        public static async Task<bool> Show(Window owner, PlotImport import, string sourceName)
        {
            var dialog = new PlotImportDialog(owner, import, sourceName);
            await Dialogs.ShowModal(dialog, owner);
            return dialog.Accepted;
        }

        internal static PlotImportDialog BuildForProbe(Window owner, PlotImport import, string sourceName)
        {
            return new PlotImportDialog(owner, import, sourceName);
        }
    }
}
