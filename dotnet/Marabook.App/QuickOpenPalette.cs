using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>La palette « Ouvrir par le nom » (1.1.0, 29/10, Rémi) :
    /// Ctrl+, pose un VOILE sombre sur toute la fenêtre et, dessus, une
    /// barre de recherche qui cherche les éléments de la Pile PAR LEUR NOM
    /// seulement (même règle que la recherche de la Pile : sans casse ni
    /// accents, corbeille exclue). Flèches et Entrée choisissent ; un clic
    /// sur un résultat ouvre et referme ; un clic sur le voile ou Échap
    /// referme sans rien faire. Le voile vit dans la grille de la coquille,
    /// au-dessus de tout — un Popup ne pouvait pas assombrir le reste.</summary>
    /// <summary>Une DESTINATION qui n'est pas un élément du projet (24/12/2026, Rémi) : une page de la Pile
    /// (Atelier, Relectures, Gros Graph, Profiler, Centre d'aide, Journal perso) ou un outil de l'Atelier,
    /// nommément. Elle répond à son nom dans la palette et s'ouvre par son geste.</summary>
    public sealed class QuickDestination
    {
        public string Title, Path, Icon;
        public BinderItem Item; // la page de la Pile, pour son icône
        public Action Open;
    }

    public sealed class QuickOpenPalette
    {
        private const int Cap = 60;
        private readonly Grid _overlay;
        private readonly TextBox _box;
        private readonly ListBox _list;
        private readonly TextBlock _hint;
        private Project _project;
        private Action<string> _open;
        private IList<QuickDestination> _destinations;
        private const string DestinationTag = "\u0002dest:";
        /// <summary>LE SÉSAME (25/11/2026) : ce que fait la palette quand la phrase secrète (Skins.Sesame)
        /// y est tapée seule puis validée. Posé par la coquille.</summary>
        public Action Sesame;
        private const string SesameTag = "\u0001sesame", DevAscensionTag = "\u0001dev-ascension";
        /// <summary>Le code « dev-ascension » (26/11) : rejouer la fenêtre « Vous avez réussi », sans export.</summary>
        public Action DevAscension;
        private const string DevLauncherTag = "\u0001dev-launcher";
        /// <summary>Le code « dev-launcher » (04/12) : remontrer la fenêtre de lancement, l'application ouverte.</summary>
        public Action DevLauncher;

        public QuickOpenPalette(Panel host)
        {
            _box = new TextBox
            {
                Watermark = "Nom d'un écrit, d'une fiche, d'un plan, d'une page, d'un outil…",
                FontSize = 15,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _list = new ListBox
            {
                MaxHeight = 320,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsVisible = false
            };
            _hint = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 11,
                Margin = new Thickness(2, 4, 0, 0),
                Text = IdleHint
            };
            var stack = new StackPanel { Width = 520 };
            stack.Children.Add(_box);
            stack.Children.Add(_list);
            stack.Children.Add(_hint);
            var frame = new Border
            {
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.BorderStrong,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12),
                Child = stack,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 120, 0, 0), // au milieu en largeur, dans le tiers haut : la liste grandit sans faire sauter la barre
                BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 10, Blur = 32, Color = Color.FromArgb(0x60, 0, 0, 0) })
            };
            // Le voile : tout le reste s'assombrit, un clic dessus referme.
            var backdrop = new Border { Background = new SolidColorBrush(Color.FromArgb(0x6A, 0x10, 0x14, 0x1C)) };
            backdrop.PointerPressed += delegate(object sender, PointerPressedEventArgs e) { Close(); e.Handled = true; };
            _overlay = new Grid { IsVisible = false, Tag = "quick-open-overlay" };
            _overlay.Children.Add(backdrop);
            _overlay.Children.Add(frame);
            host.Children.Add(_overlay);

            _box.TextChanged += delegate { Refresh(); };
            _box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (e.Key == Key.Down) { Move(1); e.Handled = true; }
                else if (e.Key == Key.Up) { Move(-1); e.Handled = true; }
                else if (e.Key == Key.Return || e.Key == Key.Enter) { ChooseSelected(); e.Handled = true; }
            };
            // Un clic sur un résultat : ouvre et referme (la sélection seule
            // ne suffit pas — les flèches la déplacent sans ouvrir).
            _list.PointerReleased += delegate(object sender, PointerReleasedEventArgs e)
            {
                if (_list.SelectedItem != null) { ChooseSelected(); e.Handled = true; }
            };
        }

        private const string IdleHint = "Tapez un nom — ↑ ↓ pour choisir, Entrée pour ouvrir, Échap ou un clic à côté pour fermer.";

        public bool IsOpen { get { return _overlay.IsVisible; } }

        /// <summary>Montre la palette (vide) sur ce projet ; open reçoit l'id choisi.</summary>
        public void Show(Project project, Action<string> open) { Show(project, open, null); }

        /// <summary>destinations (24/12) : les pages et les outils qui répondent aussi à leur nom, APRÈS les éléments du projet.</summary>
        public void Show(Project project, Action<string> open, IList<QuickDestination> destinations)
        {
            _project = project;
            _open = open;
            _destinations = destinations;
            if (_project == null) return;
            _box.Text = "";
            Refresh();
            _overlay.IsVisible = true;
            Dispatcher.UIThread.Post(delegate { _box.Focus(); _box.SelectAll(); }, DispatcherPriority.Input);
        }

        public void Close()
        {
            if (!_overlay.IsVisible) return;
            _overlay.IsVisible = false;
            _box.Text = "";
        }

        private void Refresh()
        {
            var query = (_box.Text ?? "").Trim();
            _list.Items.Clear();
            if (query.Length == 0 || _project == null)
            {
                _list.IsVisible = false;
                _hint.Text = IdleHint;
                return;
            }
            if (DevAscension != null && Skins.IsDevAscension(query))
            {
                _list.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = "Appuyez sur Entrée pour rejouer « Vous avez réussi » (mise au point).", Foreground = Chrome.Ink, FontStyle = FontStyle.Italic },
                    Tag = DevAscensionTag,
                    Padding = new Thickness(8, 4, 8, 4)
                });
                _list.IsVisible = true;
                _list.SelectedIndex = 0;
                _hint.Text = "…";
                return;
            }
            if (DevLauncher != null && Skins.IsDevLauncher(query))
            {
                _list.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = "Appuyez sur Entrée pour revoir la fenêtre de lancement (mise au point).", Foreground = Chrome.Ink, FontStyle = FontStyle.Italic },
                    Tag = DevLauncherTag,
                    Padding = new Thickness(8, 4, 8, 4)
                });
                _list.IsVisible = true;
                _list.SelectedIndex = 0;
                _hint.Text = "…";
                return;
            }
            if (Sesame != null && Skins.IsSesame(query))
            {
                // L'option secrète : une seule ligne, qui ne dit que de valider.
                _list.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = "Appuyez sur Entrée pour confirmer la recherche.", Foreground = Chrome.Ink, FontStyle = FontStyle.Italic },
                    Tag = SesameTag,
                    Padding = new Thickness(8, 4, 8, 4)
                });
                _list.IsVisible = true;
                _list.SelectedIndex = 0;
                _hint.Text = "…";
                return;
            }
            var matches = BinderView.NameMatches(_project, query, SearchKind.All, Cap, true); // sections de la Pile et livres compris (1/11)
            // LE PROJET ACTIF D'ABORD (24/12, Rémi) : ce qui vit dans l'écrit, le dossier ou le livre marqué
            // « Projet actif » passe en tête, dans l'ordre de la Pile, et porte sa pastille verte — deux
            // « Chapitre 1 » de deux livres ne se confondent plus. Le reste du projet suit ; les pages et les
            // outils de l'Atelier viennent ENSUITE : un écrit du même nom qu'eux reste devant.
            var scope = _project.ActiveScope();
            var inScope = new List<BinderItem>();
            var others = new List<BinderItem>();
            foreach (var item in matches) (Under(item, scope) ? inScope : others).Add(item);
            foreach (var item in inScope) _list.Items.Add(Row(item, true));
            foreach (var item in others) _list.Items.Add(Row(item, false));
            var count = matches.Count;
            if (_destinations != null)
                for (var i = 0; i < _destinations.Count && count < Cap; i++)
                {
                    var destination = _destinations[i];
                    if (!BinderView.ContainsLoose(destination.Title ?? "", query)) continue;
                    _list.Items.Add(Row(destination, i));
                    count++;
                }
            _list.IsVisible = count > 0;
            if (count > 0) _list.SelectedIndex = 0;
            _hint.Text = count == 0 ? "Aucun nom ne correspond."
                : count == 1 ? "1 élément — Entrée pour l'ouvrir."
                : count >= Cap ? Cap + " premiers éléments — précisez le nom."
                : count + " éléments — ↑ ↓ puis Entrée, ou un clic.";
        }

        /// <summary>Vrai si l'élément est le projet actif, ou vit dedans.</summary>
        private static bool Under(BinderItem item, BinderItem scope)
        {
            if (scope == null) return false;
            for (var at = item; at != null; at = at.Parent) if (ReferenceEquals(at, scope)) return true;
            return false;
        }

        private static ListBoxItem Row(QuickDestination destination, int index)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            Control icon = destination.Item != null ? ItemIcons.Render(destination.Item, 13, Chrome.SoftText)
                : Icons.Make(string.IsNullOrEmpty(destination.Icon) ? "gear-six-bold" : destination.Icon, 13, Chrome.SoftText);
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 8, 0);
            line.Children.Add(icon);
            line.Children.Add(new TextBlock { Text = destination.Title, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(destination.Path))
                line.Children.Add(new TextBlock { Text = "  " + destination.Path, Foreground = Chrome.SoftText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            return new ListBoxItem { Content = line, Tag = DestinationTag + index, Padding = new Thickness(8, 4, 8, 4) };
        }

        private static ListBoxItem Row(BinderItem item, bool active)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = ItemIcons.Render(item, 13, Chrome.SoftText);
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, active ? 0 : 8, 0);
            line.Children.Add(icon);
            if (active)
                line.Children.Add(new Avalonia.Controls.Shapes.Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Fill = Chrome.Ok,
                    Margin = new Thickness(5, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    [ToolTip.TipProperty] = "Projet actif",
                    Tag = "quick-active" // sonde
                });
            line.Children.Add(new TextBlock
            {
                Text = item.Title,
                Foreground = Chrome.Ink,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var path = BinderView.PathOf(item);
            if (path.Length > 0)
                line.Children.Add(new TextBlock
                {
                    Text = "  " + path,
                    Foreground = Chrome.SoftText,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            return new ListBoxItem { Content = line, Tag = item.Id, Padding = new Thickness(8, 4, 8, 4) };
        }

        private void Move(int delta)
        {
            if (_list.Items.Count == 0) return;
            var index = _list.SelectedIndex + delta;
            if (index < 0) index = _list.Items.Count - 1;
            if (index >= _list.Items.Count) index = 0;
            _list.SelectedIndex = index;
            _list.ScrollIntoView(index);
        }

        private void ChooseSelected()
        {
            var entry = (_list.SelectedItem ?? (_list.Items.Count > 0 ? _list.Items[0] : null)) as ListBoxItem;
            if (entry == null || entry.Tag == null) return;
            var id = (string)entry.Tag;
            if (id == DevAscensionTag)
            {
                Close();
                var dev = DevAscension;
                if (dev != null) dev();
                return;
            }
            if (id == DevLauncherTag)
            {
                Close();
                var launcher = DevLauncher;
                if (launcher != null) launcher();
                return;
            }
            if (id == SesameTag)
            {
                Close();
                var sesame = Sesame;
                if (sesame != null) sesame();
                return;
            }
            if (id.StartsWith(DestinationTag, StringComparison.Ordinal))
            {
                int at;
                var destinations = _destinations;
                Close();
                if (destinations != null && int.TryParse(id.Substring(DestinationTag.Length), out at) && at >= 0 && at < destinations.Count && destinations[at].Open != null) destinations[at].Open();
                return;
            }
            Close();
            var open = _open;
            if (open != null) open(id);
        }

        // — Sonde (29/10).
        internal void TypeForProbe(string text) { _box.Text = text; }
        internal int ResultCountForProbe { get { return _list.Items.Count; } }
        internal string FirstResultIdForProbe { get { var entry = _list.Items.Count > 0 ? _list.Items[0] as ListBoxItem : null; return entry == null ? null : entry.Tag as string; } }
        internal void ChooseForProbe() { ChooseSelected(); }
        /// <summary>Le titre de la ligne : son premier texte.</summary>
        internal string TitleForProbe(int index)
        {
            var entry = index >= 0 && index < _list.Items.Count ? _list.Items[index] as ListBoxItem : null;
            var line = entry == null ? null : entry.Content as Panel;
            if (line == null) { var alone = entry == null ? null : entry.Content as TextBlock; return alone == null ? null : alone.Text; }
            foreach (var child in line.Children) { var text = child as TextBlock; if (text != null) return text.Text; }
            return null;
        }
        internal void ChooseForProbe(int index) { _list.SelectedIndex = index; ChooseSelected(); }
        internal List<string> ResultIdsForProbe { get { var ids = new List<string>(); foreach (var each in _list.Items) { var entry = each as ListBoxItem; ids.Add(entry == null ? null : entry.Tag as string); } return ids; } }
        internal bool ActiveMarkedForProbe(int index)
        {
            var entry = index >= 0 && index < _list.Items.Count ? _list.Items[index] as ListBoxItem : null;
            var line = entry == null ? null : entry.Content as StackPanel;
            if (line == null) return false;
            foreach (var child in line.Children) if ((child.Tag as string) == "quick-active") return true;
            return false;
        }
        internal bool BackdropShownForProbe { get { return _overlay.IsVisible && _overlay.Children.Count > 1 && _overlay.Children[0].IsVisible; } }
    }
}
