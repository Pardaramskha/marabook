using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Marabook.App
{
    /// <summary>LA LISTE DES IGNORÉS (01/12/2026, Rémi) : tout ce que le correcteur tait pour l'écrit
    /// ouvert, rangé par portée — ici (ce passage précis), dans tout l'écrit, dans tout le projet,
    /// dans tous les projets — avec, sur chaque ligne, de quoi le RÉACTIVER. La fenêtre ne sait rien des
    /// listes : l'éditeur lui donne les lignes (Entries) et rejoue la passe après chaque réactivation.</summary>
    public class IgnoredListDialog : Window
    {
        /// <summary>Une ligne : ce qui est ignoré, un mot d'explication, et le geste qui le rend au correcteur.</summary>
        public sealed class Entry
        {
            public string Scope = "";   // le titre de sa portée
            public string Label = "";   // « Kaladin », « Adverbes en -ment »…
            public string Detail;       // le message du signalement, la nature de l'entrée
            public Action Restore;
        }

        public const string ScopeHere = "Ignorés ici";
        public const string ScopeItem = "Ignorés dans tout cet écrit";
        public const string ScopeProject = "Ignorés dans tout le projet";
        public const string ScopeEverywhere = "Ignorés dans tous les projets";

        private static readonly string[] Scopes = { ScopeHere, ScopeItem, ScopeProject, ScopeEverywhere };
        private static readonly string[] Notes =
        {
            "Un passage précis de cet écrit. Retoucher son paragraphe le fait signaler de nouveau.",
            "Un mot ou une règle, partout dans cet écrit.",
            "Un mot ou une règle, dans tous les écrits de ce projet.",
            "Un mot, dans tous vos projets."
        };

        private readonly Func<List<Entry>> _entries;
        private readonly StackPanel _list;
        private readonly TextBlock _count;

        /// <summary>Sonde : combien de lignes sont montrées.</summary>
        internal int RowsForProbe;

        private IgnoredListDialog(string itemTitle, Func<List<Entry>> entries)
        {
            _entries = entries;
            Title = "Liste des ignorés";
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Width = 520;
            Height = 560;
            CanResize = true;
            MinWidth = 380;
            MinHeight = 280;
            ShowInTaskbar = false;
            Background = Chrome.RaisedBg;

            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(head, Dock.Top);
            head.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(itemTitle) ? "Ce que le correcteur ne signale plus" : "Ce que le correcteur ne signale plus dans « " + itemTitle + " »",
                Foreground = Chrome.Ink,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            _count = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            head.Children.Add(_count);
            root.Children.Add(head);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            var close = Buttons.Text("Fermer", null, Buttons.Bar, Buttons.Look.Primary);
            close.MinWidth = 80;
            close.IsDefault = true;
            close.IsCancel = true;
            close.Click += delegate { Close(); };
            buttons.Children.Add(close);
            root.Children.Add(buttons);

            _list = new StackPanel();
            root.Children.Add(new ScrollViewer
            {
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                [ScrollViewer.HorizontalScrollBarVisibilityProperty] = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content = _list
            });
            Content = root;
            Fill();
        }

        private void Fill()
        {
            _list.Children.Clear();
            var entries = _entries() ?? new List<Entry>();
            RowsForProbe = entries.Count;
            _count.Text = entries.Count == 0
                ? "Rien n'est ignoré : le correcteur signale tout ce qu'il relève."
                : entries.Count == 1 ? "Un élément ignoré. « Réactiver » le rend au correcteur."
                : entries.Count + " éléments ignorés. « Réactiver » en rend un au correcteur.";
            for (var s = 0; s < Scopes.Length; s++)
            {
                var rows = entries.FindAll(delegate(Entry e) { return e.Scope == Scopes[s]; });
                if (rows.Count == 0) continue;
                _list.Children.Add(new TextBlock
                {
                    Text = Scopes[s] + " (" + rows.Count + ")",
                    Foreground = Chrome.Ink,
                    FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(0, _list.Children.Count == 0 ? 0 : 14, 0, 2),
                    Tag = "ignored-scope"
                });
                _list.Children.Add(new TextBlock { Text = Notes[s], Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
                _list.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 0, 0, 2) });
                foreach (var entry in rows) _list.Children.Add(Row(entry));
            }
        }

        private Control Row(Entry entry)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), Tag = "ignored-row" };
            var restore = Buttons.Text("Réactiver", "Le correcteur signalera de nouveau cet élément", Buttons.Compact, Buttons.Look.Outline);
            restore.Tag = "ignored-restore";
            restore.VerticalAlignment = VerticalAlignment.Center;
            restore.Margin = new Thickness(10, 0, 4, 0);
            var entryRef = entry;
            restore.Click += delegate
            {
                if (entryRef.Restore != null) entryRef.Restore();
                Fill();
            };
            DockPanel.SetDock(restore, Dock.Right);
            row.Children.Add(restore);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = entry.Label, Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(entry.Detail))
                texts.Children.Add(new TextBlock { Text = entry.Detail, Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(texts);
            return row;
        }

        public static async Task Show(Window owner, string itemTitle, Func<List<Entry>> entries)
        {
            var dialog = new IgnoredListDialog(itemTitle, entries);
            Dialogs.FitToScreen(dialog, owner);
            if (owner != null) await dialog.ShowDialog(owner);
            else dialog.Show();
        }

        /// <summary>Sonde : la fenêtre bâtie, sans la montrer en modal.</summary>
        internal static IgnoredListDialog BuildForProbe(string itemTitle, Func<List<Entry>> entries)
        {
            return new IgnoredListDialog(itemTitle, entries);
        }

        /// <summary>Sonde : réactive la première ligne de cette portée.</summary>
        internal bool RestoreFirstForProbe()
        {
            foreach (var child in _list.Children)
            {
                var row = child as DockPanel;
                if (row == null || !"ignored-row".Equals(row.Tag)) continue;
                var button = row.Children[0] as Button;
                if (button == null) continue;
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                return true;
            }
            return false;
        }
    }
}
