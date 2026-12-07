using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Marabook.Model;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>« IMAGES DU PROJET » (lot E du chantier des images, 07/12/2026) :
    /// une fenêtre, deux onglets.
    /// — LA MÉDIATHÈQUE (E1) : toutes les images du projet, les plus lourdes
    ///   d'abord — vignette, dimensions, poids, résolution là où elles sont
    ///   posées, usages, lien. Une image choisie se déplie : ses usages (un
    ///   clic y mène), « Remplacer partout… », son lien, « Enregistrer… ».
    /// — LE CONTRÔLE (E2) : ce qui poserait un problème à l'impression ou à la
    ///   publication, rangé par famille, du plus grave au simple constat ; un
    ///   clic sur un constat mène à l'image.
    /// La fenêtre ne fait que montrer : tout ce qui change le projet passe par
    /// la fenêtre principale (Host), donc par l'historique.</summary>
    public sealed class ImageLibraryDialog : Window
    {
        public sealed class Host
        {
            public Action<BinderItem, TextRun> GoTo;
            public Func<string, Task<bool>> ReplaceEverywhere;
            public Func<IList<string>, int> UpdateLinks;
            public Action<string> LinkTo;
            public Action<string> Unlink;
            public Action<string> Save;
            public Func<BinderItem, Composition> Compose;
            /// <summary>Le livre de l'écrit ouvert : la portée d'office du contrôle (null = tout le projet).</summary>
            public BinderItem Scope;
        }

        private const string All = "all", Unused = "unused", Weak = "weak", Linked = "linked";

        private readonly Project _project;
        private readonly Host _host;
        private readonly ToggleButton _libraryTab, _preflightTab;
        private readonly DockPanel _libraryPage, _preflightPage;
        private readonly TextBlock _total, _summary, _verdict, _progress;
        private readonly StackPanel _rows, _issues, _filters;
        private readonly Button _updateAll;
        private readonly ComboBox _scope;
        private readonly List<BinderItem> _scopes = new List<BinderItem>();
        private List<LibraryImage> _images = new List<LibraryImage>();
        private List<ImageIssue> _found = new List<ImageIssue>();
        private readonly HashSet<string> _openKinds = new HashSet<string>();
        private string _filter = All;
        private string _selected;   // l'image dépliée
        private bool _open = true, _preflightDone, _settingScope;
        private int _thumbToken, _runToken;

        public ImageLibraryDialog(Window owner, Project project, Host host, bool preflight)
        {
            _project = project;
            _host = host ?? new Host();
            TimelineUi.Dress(this, owner, "Images du projet");
            Width = 760;
            Height = 680;
            MinWidth = 560;
            MinHeight = 380;

            // ------------------------------------------------------------ les onglets
            _libraryTab = Buttons.TextToggle("Médiathèque", "Toutes les images du projet : où elles servent, ce qu'elles pèsent, leur résolution", Buttons.Bar, Buttons.Look.Outline);
            _libraryTab.Tag = "library-tab";
            _preflightTab = Buttons.TextToggle("Contrôle", "Ce qui, dans les images, poserait un problème à l'impression ou à la publication", Buttons.Bar, Buttons.Look.Outline);
            _preflightTab.Tag = "preflight-tab";
            _preflightTab.Margin = new Thickness(6, 0, 0, 0);
            _libraryTab.Click += delegate { ShowTab(false); };
            _preflightTab.Click += delegate { ShowTab(true); };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 16, 20, 0) };
            tabs.Children.Add(_libraryTab);
            tabs.Children.Add(_preflightTab);

            var close = new Button { Content = "Fermer", IsDefault = true, IsCancel = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(20, 10, 20, 16), Tag = "library-close" };
            close.Click += delegate { Close(); };

            // ------------------------------------------------------------ la médiathèque
            _total = new TextBlock { Foreground = Chrome.Ink, FontSize = 16, FontWeight = FontWeight.SemiBold, Tag = "library-total" };
            _summary = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), Tag = "library-summary" };
            _filters = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            _updateAll = Buttons.Text("Mettre à jour", "Reprend tous les fichiers liés qui ont changé, partout où leurs images sont posées", Buttons.Compact, Buttons.Look.Primary);
            _updateAll.Tag = "library-update-all";
            _updateAll.Click += delegate
            {
                var ids = new List<string>();
                foreach (var entry in _images) if (entry.LinkState == ImageLinks.Changed && !entry.Unused) ids.Add(entry.Id);
                if (ids.Count > 0 && _host.UpdateLinks != null) _host.UpdateLinks(ids);
                Reload();
            };
            var filterRow = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            DockPanel.SetDock(_updateAll, Dock.Right);
            _updateAll.VerticalAlignment = VerticalAlignment.Bottom;
            filterRow.Children.Add(_updateAll);
            filterRow.Children.Add(_filters);
            var head = new StackPanel { Margin = new Thickness(20, 14, 20, 8) };
            head.Children.Add(_total);
            head.Children.Add(_summary);
            head.Children.Add(filterRow);
            _rows = new StackPanel { Margin = new Thickness(20, 0, 20, 8) };
            _libraryPage = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            _libraryPage.Children.Add(head);
            _libraryPage.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows, Tag = "library-scroll" });

            // ------------------------------------------------------------ le contrôle
            _verdict = new TextBlock { Foreground = Chrome.Ink, FontSize = 16, FontWeight = FontWeight.SemiBold, Tag = "preflight-verdict" };
            _progress = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), Tag = "preflight-progress" };
            _scope = new ComboBox { MinWidth = 220, Tag = "preflight-scope", VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(_scope, "Ce que le contrôle regarde : tout le projet, ou un seul livre");
            _scopes.Add(null);
            _scope.Items.Add("Tout le projet");
            foreach (var item in project.AllItems())
            {
                if (item.Kind != ItemKind.Book || ImageLibrary.IsInTrash(item)) continue;
                _scopes.Add(item);
                _scope.Items.Add(string.IsNullOrEmpty(item.Title) ? "Livre sans titre" : item.Title);
            }
            var at = _host.Scope == null ? 0 : _scopes.IndexOf(_host.Scope);
            _settingScope = true;
            _scope.SelectedIndex = at < 0 ? 0 : at;
            _settingScope = false;
            _scope.SelectionChanged += delegate { if (!_settingScope && _open) RunPreflight(false); };
            var again = Buttons.Text("Recontrôler", "Refait le contrôle : à lancer après avoir corrigé", Buttons.Compact, Buttons.Look.Outline);
            again.Tag = "preflight-again";
            again.Margin = new Thickness(8, 0, 0, 0);
            again.Click += delegate { RunPreflight(false); };
            var scopeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            scopeRow.Children.Add(new TextBlock { Text = "Portée", Foreground = Chrome.SoftText, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            scopeRow.Children.Add(_scope);
            scopeRow.Children.Add(again);
            var preflightHead = new StackPanel { Margin = new Thickness(20, 14, 20, 8) };
            preflightHead.Children.Add(_verdict);
            preflightHead.Children.Add(_progress);
            preflightHead.Children.Add(scopeRow);
            _issues = new StackPanel { Margin = new Thickness(20, 0, 20, 8) };
            _preflightPage = new DockPanel();
            DockPanel.SetDock(preflightHead, Dock.Top);
            _preflightPage.Children.Add(preflightHead);
            _preflightPage.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _issues, Tag = "preflight-scroll" });

            var root = new DockPanel();
            DockPanel.SetDock(tabs, Dock.Top);
            DockPanel.SetDock(close, Dock.Bottom);
            root.Children.Add(tabs);
            root.Children.Add(close);
            var pages = new Grid();
            pages.Children.Add(_libraryPage);
            pages.Children.Add(_preflightPage);
            root.Children.Add(pages);
            Content = root;

            Closed += delegate { _open = false; _thumbToken++; _runToken++; };
            Reload();
            ShowTab(preflight);
        }

        // ================================================================ onglets

        public void ShowTab(bool preflight)
        {
            _libraryTab.IsChecked = !preflight;
            _preflightTab.IsChecked = preflight;
            _libraryPage.IsVisible = !preflight;
            _preflightPage.IsVisible = preflight;
            if (preflight && !_preflightDone) RunPreflight(false);
        }

        internal bool PreflightShownForProbe { get { return _preflightPage.IsVisible; } }
        internal List<LibraryImage> ImagesForProbe { get { return _images; } }
        internal List<ImageIssue> IssuesForProbe { get { return _found; } }
        internal void SetFilterForProbe(string filter) { _filter = filter; BuildRows(); }
        internal void SelectForProbe(string id) { _selected = id; BuildRows(); }
        internal void RunPreflightForProbe() { RunPreflight(true); }
        internal void OpenKindForProbe(string kind) { _openKinds.Add(kind); ShowIssues(null); }

        // ================================================================ médiathèque

        /// <summary>Relit le projet : après un remplacement, un lien posé ou retiré, une annulation.</summary>
        public void Reload()
        {
            if (!_open) return;
            _images = ImageLibrary.Inventory(_project);
            BuildRows();
            if (_preflightDone) RunPreflight(false);
        }

        private bool Matches(LibraryImage entry)
        {
            switch (_filter)
            {
                case Unused: return entry.Unused;
                case Weak: return entry.MinPpi > 0 && ImageQuality.Level(entry.MinPpi) != ImageQuality.Good;
                case Linked: return entry.Image.IsLinked;
                default: return true;
            }
        }

        private int CountOf(string filter)
        {
            var kept = _filter;
            _filter = filter;
            var count = 0;
            foreach (var entry in _images) if (Matches(entry)) count++;
            _filter = kept;
            return count;
        }

        private void BuildRows()
        {
            long weight = 0, unusedWeight = 0;
            int unused = 0, changed = 0;
            foreach (var entry in _images)
            {
                weight += entry.Weight;
                if (entry.Unused) { unused++; unusedWeight += entry.Weight; }
                else if (entry.LinkState == ImageLinks.Changed) changed++;
            }
            _total.Text = _images.Count == 0 ? "Ce projet n'a pas encore d'image"
                : TimeSystem.Count(_images.Count, "image", "images") + "  ·  " + ImageLibrary.WeightLabel(weight);
            _summary.Text = _images.Count == 0 ? "Les images des écrits, des fiches, des tuiles et des couvertures se retrouveront ici."
                : unused > 0 ? TimeSystem.Count(unused, "image ne sert plus", "images ne servent plus") + " (" + ImageLibrary.WeightLabel(unusedWeight)
                    + ") : " + (unused > 1 ? "elles quitteront" : "elle quittera") + " le fichier du projet au prochain enregistrement."
                : "Toutes servent. Les plus lourdes sont en tête.";
            _updateAll.IsVisible = changed > 0;
            var label = _updateAll.Content as TextBlock;
            var text = changed > 1 ? "Mettre à jour les " + changed + " fichiers modifiés" : "Mettre à jour le fichier modifié";
            if (label != null) label.Text = text; else _updateAll.Content = text;

            _filters.Children.Clear();
            _filters.IsVisible = _images.Count > 0;
            AddFilter(All, "Toutes", "Toutes les images du projet");
            AddFilter(Unused, "Inutilisées", "Les images qui ne servent plus nulle part");
            AddFilter(Weak, "Sous 300 ppp", "Les images posées trop grand pour leur définition : elles s'imprimeraient molles");
            AddFilter(Linked, "Liées", "Les images liées à leur fichier d'origine");

            _rows.Children.Clear();
            var thumbs = new List<KeyValuePair<Image, ProjectImage>>();
            var shown = 0;
            foreach (var entry in _images)
            {
                if (!Matches(entry)) continue;
                _rows.Children.Add(Row(entry, thumbs));
                shown++;
            }
            if (shown == 0 && _images.Count > 0)
                _rows.Children.Add(new TextBlock { Text = "Aucune image ne répond à ce filtre.", Foreground = Chrome.SoftText, FontSize = 12.5, Margin = new Thickness(0, 14, 0, 0), Tag = "library-empty" });
            LoadThumbs(thumbs);
        }

        private void AddFilter(string key, string label, string tooltip)
        {
            var count = CountOf(key);
            var button = Buttons.TextToggle(label + (key == All ? "" : "  " + count), tooltip, Buttons.Compact, Buttons.Look.Outline);
            button.Tag = "library-filter:" + key;
            button.IsChecked = _filter == key;
            button.IsEnabled = key == All || count > 0 || _filter == key;
            button.Margin = new Thickness(0, 0, 6, 0);
            button.Click += delegate { _filter = key; BuildRows(); };
            _filters.Children.Add(button);
        }

        private Control Row(LibraryImage entry, List<KeyValuePair<Image, ProjectImage>> thumbs)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var open = _selected == entry.Id;
            var picture = new Image { Width = 56, Height = 56, Stretch = Stretch.Uniform };
            thumbs.Add(new KeyValuePair<Image, ProjectImage>(picture, entry.Image));
            var frame = new Border
            {
                Child = picture, Width = 60, Height = 60, Background = Chrome.RaisedBg, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true
            };

            var text = new StackPanel();
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(new TextBlock { Text = entry.Name, Foreground = Chrome.Ink, FontSize = 13.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 380, VerticalAlignment = VerticalAlignment.Center });
            if (entry.Unused) title.Children.Add(Badge("Inutilisée", Chrome.SoftText, Chrome.Border));
            if (!entry.Readable) title.Children.Add(Badge("Illisible", Chrome.Danger, Chrome.Danger));
            if (entry.LinkState == ImageLinks.Fresh) title.Children.Add(Badge("Liée", Chrome.Ok, Chrome.Ok));
            else if (entry.LinkState == ImageLinks.Changed) title.Children.Add(Badge("Fichier modifié", Chrome.Warn, Chrome.Warn));
            else if (entry.LinkState == ImageLinks.Missing) title.Children.Add(Badge("Fichier introuvable", Chrome.Danger, Chrome.Danger));
            text.Children.Add(title);

            var facts = new List<string>();
            if (entry.IsVector) facts.Add("dessin vectoriel");
            else if (entry.PixelWidth > 0) facts.Add(entry.PixelWidth.ToString("N0", fr) + " × " + entry.PixelHeight.ToString("N0", fr) + " px");
            facts.Add((entry.Image.Extension ?? "").TrimStart('.').ToUpperInvariant() + (entry.Image.HasOriginal ? " + original CMJN" : ""));
            var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
            meta.Children.Add(new TextBlock { Text = string.Join("  ·  ", facts.ToArray()), Foreground = Chrome.SoftText, FontSize = 12 });
            if (entry.MinPpi > 0)
            {
                var level = ImageQuality.Level(entry.MinPpi);
                meta.Children.Add(new TextBlock
                {
                    Text = "  ·  " + ImageQuality.PpiLabel(entry.MinPpi) + (entry.Uses.Count > 1 ? " au plus juste" : ""), FontSize = 12, Tag = "library-ppi",
                    Foreground = level == ImageQuality.Good ? Chrome.SoftText : level == ImageQuality.Under ? Chrome.Warn : Chrome.Danger
                });
            }
            text.Children.Add(meta);
            text.Children.Add(new TextBlock { Text = ImageLibrary.UsesLabel(entry), Foreground = Chrome.FaintText, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0), Tag = "library-uses" });

            var size = new TextBlock { Text = ImageLibrary.WeightLabel(entry.Weight), Foreground = Chrome.Ink, FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 1, 0, 0), Tag = "library-weight" };
            var top = new DockPanel();
            DockPanel.SetDock(frame, Dock.Left);
            DockPanel.SetDock(size, Dock.Right);
            top.Children.Add(frame);
            top.Children.Add(size);
            top.Children.Add(text);

            var card = new StackPanel();
            card.Children.Add(top);
            if (open) card.Children.Add(Details(entry));
            var border = new Border
            {
                Child = card, Background = open ? Chrome.AccentTint : Chrome.CardBg, BorderBrush = open ? Chrome.Accent : Chrome.Border, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 14, 11), Margin = new Thickness(0, 8, 0, 0), Tag = "library-row", Cursor = new Cursor(StandardCursorType.Hand)
            };
            ToolTip.SetTip(border, open ? null : "Cliquer pour voir ses usages et ce qu'on peut en faire");
            var id = entry.Id;
            top.Background = Brushes.Transparent; // tout le haut de la carte répond au clic
            top.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(top).Properties.IsLeftButtonPressed) return;
                _selected = _selected == id ? null : id;
                e.Handled = true;
                BuildRows();
            };
            return border;
        }

        private static Border Badge(string text, IBrush ink, IBrush line)
        {
            return new Border
            {
                Child = new TextBlock { Text = text, FontSize = 10.5, Foreground = ink },
                BorderBrush = line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(9, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, Tag = "library-badge"
            };
        }

        /// <summary>Le dépliant d'une image : ses usages, puis ce qu'on peut en faire.</summary>
        private Control Details(LibraryImage entry)
        {
            var panel = new StackPanel { Margin = new Thickness(72, 8, 0, 0), Tag = "library-details" };
            var id = entry.Id;
            var listed = 0;
            foreach (var use in entry.Uses)
            {
                if (listed == 12)
                {
                    panel.Children.Add(new TextBlock { Text = "… et " + TimeSystem.Count(entry.Uses.Count - listed, "autre usage", "autres usages"), Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
                    break;
                }
                listed++;
                var label = use.Describe();
                if (use.Ppi > 0) label += "  ·  " + ImageQuality.PpiLabel(use.Ppi);
                var item = use.Item;
                var run = use.Run;
                if (item == null) { panel.Children.Add(new TextBlock { Text = label, Foreground = Chrome.Ink, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) }); continue; }
                var go = Buttons.IconText("arrow-right-bold", label, "Ferme la fenêtre et y va", Buttons.Compact, Buttons.Look.Calm);
                go.Tag = "library-go";
                go.HorizontalAlignment = HorizontalAlignment.Left;
                go.Click += delegate { GoTo(item, run); };
                panel.Children.Add(go);
            }
            if (entry.Image.IsLinked)
                panel.Children.Add(new TextBlock { Text = entry.Image.LinkPath, Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Tag = "library-link-path" });

            var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var writable = !_project.ReadOnlyNewerFormat;
            if (!entry.Unused && writable)
            {
                if (entry.LinkState == ImageLinks.Changed)
                    actions.Children.Add(Action("library-update", "Mettre à jour", "Reprend le fichier lié tel qu'il est maintenant, partout où l'image est posée", Buttons.Look.Primary, delegate
                    {
                        if (_host.UpdateLinks != null) _host.UpdateLinks(new[] { id });
                        Reload();
                    }));
                actions.Children.Add(Action("library-replace", "Remplacer partout…", "Un fichier prend la place de cette image partout où elle sert : placements, cadres et légendes sont gardés", Buttons.Look.Outline, delegate { Replace(id); }));
            }
            if (entry.InTexts && writable)
            {
                actions.Children.Add(Action("library-link", entry.Image.IsLinked ? "Relier…" : "Lier à un fichier…",
                    "Choisit le fichier dont cette image vient : Marabook verra quand il change. L'image reste dans le projet", Buttons.Look.Outline,
                    delegate { if (_host.LinkTo != null) _host.LinkTo(id); }));
                if (entry.Image.IsLinked)
                    actions.Children.Add(Action("library-unlink", "Délier", "Retire le lien : l'image reste dans le projet, son fichier n'est plus surveillé", Buttons.Look.Outline,
                        delegate { if (_host.Unlink != null) _host.Unlink(id); }));
            }
            actions.Children.Add(Action("library-save", "Enregistrer…", "Écrit l'image dans un fichier, telle qu'elle est dans le projet", Buttons.Look.Outline, delegate { if (_host.Save != null) _host.Save(id); }));
            panel.Children.Add(actions);
            return panel;
        }

        private static Button Action(string tag, string label, string tooltip, Buttons.Look look, Action run)
        {
            var button = Buttons.Text(label, tooltip, Buttons.Compact, look);
            button.Tag = tag;
            button.Margin = new Thickness(0, 0, 6, 4);
            button.Click += delegate { run(); };
            return button;
        }

        private async void Replace(string id)
        {
            if (_host.ReplaceEverywhere == null) return;
            await _host.ReplaceEverywhere(id);
            // La fenêtre principale a rechargé la liste si quelque chose a changé ; l'image d'avant, désormais inutilisée, reste dépliée.
        }

        private void GoTo(BinderItem item, TextRun run)
        {
            Close();
            if (_host.GoTo != null) _host.GoTo(item, run);
        }

        /// <summary>Les vignettes : l'aperçu gardé avec l'image s'il existe,
        /// sinon un décodage réduit, une image après l'autre, hors du fil de
        /// l'interface — la liste est là tout de suite.</summary>
        private void LoadThumbs(List<KeyValuePair<Image, ProjectImage>> thumbs)
        {
            var token = ++_thumbToken;
            var late = new List<KeyValuePair<Image, ProjectImage>>();
            foreach (var pair in thumbs)
            {
                var ready = ImageCache.Placeholder(pair.Value);
                if (ready != null) pair.Key.Source = ready;
                else late.Add(pair);
            }
            if (late.Count == 0) return;
            Task.Run(new Action(delegate
            {
                foreach (var pair in late)
                {
                    if (token != _thumbToken) return;
                    Bitmap bitmap = null;
                    try
                    {
                        bitmap = ImageCache.TryDecode(pair.Value.Data.Peek(), 168);
                        ImageCache.EnsurePreview(pair.Value, bitmap);
                    }
                    catch (Exception) { bitmap = null; }
                    if (bitmap == null) continue;
                    var target = pair.Key;
                    var decoded = bitmap;
                    Dispatcher.UIThread.Post(delegate { if (token == _thumbToken) target.Source = decoded; });
                }
            }));
        }

        // ================================================================ contrôle

        /// <summary>Lance le contrôle. Ce qui se lit dans le modèle s'affiche
        /// tout de suite ; la place dans la page demande de composer chaque
        /// écrit qui porte des images : un écrit à la fois, la fenêtre reste
        /// vivante. now : tout d'un trait (la sonde).</summary>
        private void RunPreflight(bool now)
        {
            _preflightDone = true;
            var token = ++_runToken;
            var scope = _scope.SelectedIndex > 0 && _scope.SelectedIndex < _scopes.Count ? _scopes[_scope.SelectedIndex] : null;
            var texts = ImagePreflight.Texts(_project, scope);
            var issues = ImagePreflight.Scan(_project, texts);
            _found = issues;
            if (now || texts.Count == 0 || _host.Compose == null)
            {
                if (_host.Compose != null) foreach (var text in texts) AddPages(issues, text);
                ShowIssues(null);
                return;
            }
            ShowIssues("Contrôle des pages… 0 / " + texts.Count);
            var index = 0;
            Action step = null;
            step = delegate
            {
                if (token != _runToken || !_open) return;
                if (index >= texts.Count) { ShowIssues(null); return; }
                AddPages(issues, texts[index]);
                index++;
                _progress.Text = "Contrôle des pages… " + index + " / " + texts.Count;
                Ui.Post(DispatcherPriority.Background, step);
            };
            Ui.Post(DispatcherPriority.Background, step);
        }

        private void AddPages(List<ImageIssue> issues, BinderItem text)
        {
            Composition composition = null;
            try { composition = _host.Compose(text); }
            catch (Exception) { }
            if (composition == null) return;
            issues.AddRange(ImagePreflight.ScanPages(text, composition, ImagePreflight.BleedOf(text)));
        }

        private static IBrush LevelBrush(int level)
        {
            return level == ImagePreflight.Problem ? Chrome.Danger : level == ImagePreflight.Warning ? Chrome.Warn : Chrome.SoftText;
        }

        /// <summary>Montre les constats ; running : le texte d'avancement tant que les pages se contrôlent (null = fini).</summary>
        private void ShowIssues(string running)
        {
            var images = 0;
            var scope = _scope.SelectedIndex > 0 && _scope.SelectedIndex < _scopes.Count ? _scopes[_scope.SelectedIndex] : null;
            var texts = ImagePreflight.Texts(_project, scope);
            foreach (var text in texts)
                foreach (var paragraph in text.Document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                        if (run.ImageId != null && !run.IsTextBlock) images++;
            _verdict.Text = running != null && _found.Count == 0 ? "Contrôle en cours…" : ImagePreflight.Summary(_found);
            _verdict.Foreground = Chrome.Ink;
            _progress.Text = running ?? (images == 0 ? "Aucune image dans les écrits de cette portée."
                : TimeSystem.Count(images, "image contrôlée", "images contrôlées") + " dans " + TimeSystem.Count(texts.Count, "écrit", "écrits")
                    + ". Un clic sur un constat mène à l'image.");
            _issues.Children.Clear();
            if (_found.Count == 0 && running == null && images > 0)
            {
                var fine = AstrolabeUi.Notice("Résolution, place dans la page, texte alternatif, liens : rien à reprendre dans les images de cette portée.");
                fine.Tag = "preflight-fine";
                fine.Margin = new Thickness(0, 8, 0, 0);
                _issues.Children.Add(fine);
            }
            foreach (var group in ImagePreflight.Group(_found))
                _issues.Children.Add(GroupCard(group.Key, group.Value));
        }

        private Control GroupCard(string kind, List<ImageIssue> list)
        {
            var level = ImagePreflight.LevelOf(kind);
            var open = level != ImagePreflight.Info || _openKinds.Contains(kind);
            if (_openKinds.Contains("-" + kind)) open = false;
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = LevelBrush(level), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
            var count = new TextBlock { Text = list.Count.ToString(CultureInfo.InvariantCulture) + (open ? "  ▾" : "  ▸"), Foreground = Chrome.SoftText, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var header = new DockPanel { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Tag = "preflight-group:" + kind };
            ToolTip.SetTip(header, open ? "Replier" : "Déplier");
            DockPanel.SetDock(dot, Dock.Left);
            DockPanel.SetDock(count, Dock.Right);
            header.Children.Add(dot);
            header.Children.Add(count);
            header.Children.Add(new TextBlock { Text = ImagePreflight.Title(kind, list.Count), Foreground = Chrome.Ink, FontSize = 13.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            header.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) return;
                if (open) { _openKinds.Remove(kind); _openKinds.Add("-" + kind); }
                else { _openKinds.Remove("-" + kind); _openKinds.Add(kind); }
                e.Handled = true;
                ShowIssues(null);
            };
            var card = new StackPanel();
            card.Children.Add(header);
            if (open)
            {
                card.Children.Add(new TextBlock { Text = ImagePreflight.Advice(kind), Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(19, 4, 0, 4) });
                var shown = 0;
                foreach (var issue in list)
                {
                    if (shown == 60)
                    {
                        card.Children.Add(new TextBlock { Text = "… et " + TimeSystem.Count(list.Count - shown, "autre", "autres"), Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(19, 2, 0, 0) });
                        break;
                    }
                    shown++;
                    card.Children.Add(IssueRow(issue));
                }
            }
            return new Border
            {
                Child = card, Background = Chrome.CardBg, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 8, 0, 0), Tag = "preflight-card"
            };
        }

        private Control IssueRow(ImageIssue issue)
        {
            var where = issue.Item == null ? "" : "« " + (string.IsNullOrEmpty(issue.Item.Title) ? "sans titre" : issue.Item.Title) + " »" + (issue.Page > 0 ? ", page " + issue.Page : "");
            var label = issue.Name + (where.Length > 0 ? "  —  " + where : "");
            var go = Buttons.IconText("arrow-right-bold", label, string.IsNullOrEmpty(issue.Text) ? "Ferme la fenêtre et va à l'image" : issue.Text + "\nUn clic ferme la fenêtre et va à l'image", Buttons.Compact, Buttons.Look.Calm);
            go.Tag = "preflight-issue";
            go.HorizontalAlignment = HorizontalAlignment.Left;
            go.Margin = new Thickness(11, 0, 0, 0);
            var item = issue.Item;
            var run = issue.Run;
            go.Click += delegate { GoTo(item, run); };
            if (string.IsNullOrEmpty(issue.Text) || issue.Kind == ImagePreflight.Rgb && issue.Text.Length == 0) return go;
            var row = new StackPanel();
            row.Children.Add(go);
            row.Children.Add(new TextBlock { Text = issue.Text, Foreground = Chrome.SoftText, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(41, 0, 0, 3) });
            return row;
        }
    }
}
