using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    // ================================================================ sections personnalisées
    // Les SECTIONS PERSONNALISÉES du Texte libre d'une fiche (23/12/2026, Rémi) —
    // la première : l'agrégat. Le modèle est dans Model/SheetSections.cs (la
    // marque « {{agregat|…}} », le filtre, la liste). Ici :
    //   SectionOverlay  — dans l'éditeur, chaque marque est recouverte d'un bloc
    //                     (résumé, Modifier, Supprimer) : on ne lit jamais la marque ;
    //   SectionBlocks   — le bloc du miroir : le titre, la liste, et la retouche
    //                     à la main (écarter une fiche, en ajouter une) ;
    //   AggregateDialog — la fenêtre qui règle un agrégat.

    /// <summary>Ce qu'un bloc de section sait demander à la fiche qui le porte.</summary>
    public sealed class SectionActions
    {
        public Action<SheetSection> Edit;
        public Action<SheetSection> Remove;
        /// <summary>Réécrit la marque de la section (retouche de la liste).</summary>
        public Action<SheetSection, string> Replace;
    }

    /// <summary>LES BLOCS DE L'ÉDITEUR : posé PAR-DESSUS la zone de texte, dans la
    /// même case de grille (comme SpellOverlay), ce calque demande au TextLayout
    /// les rectangles de chaque marque de section et y pose un bloc opaque. Seuls
    /// les blocs répondent à la souris ; le reste traverse jusqu'au texte.</summary>
    public sealed class SectionOverlay : Canvas
    {
        private readonly TextBox _box;
        private readonly Func<SheetSection, Control> _build;
        private TextPresenter _presenter;
        private ScrollViewer _scroll;
        private List<SheetSection> _sections = new List<SheetSection>();
        private string _signature = "";

        public SectionOverlay(TextBox box, Func<SheetSection, Control> build)
        {
            _box = box;
            _build = build;
            ClipToBounds = true;
            _box.LayoutUpdated += delegate { Place(); };
            _box.TemplateApplied += delegate { Hook(); Place(); };
        }

        public IReadOnlyList<SheetSection> Sections { get { return _sections; } }

        private void Hook()
        {
            if (_presenter == null) _presenter = _box.FindDescendantOfType<TextPresenter>();
            var scroll = _box.FindDescendantOfType<ScrollViewer>();
            if (scroll != null && scroll != _scroll)
            {
                _scroll = scroll;
                _scroll.ScrollChanged += delegate { Place(); };
            }
        }

        /// <summary>Relit les marques du texte. Les blocs ne sont rebâtis que
        /// si une marque a changé (ou sur demande : la liste d'un agrégat
        /// dépend du projet, pas du seul texte).</summary>
        public void Refresh(bool rebuild = false)
        {
            var sections = SheetSections.Find(_box.Text ?? "");
            var sb = new System.Text.StringBuilder();
            foreach (var section in sections) sb.Append(section.Raw).Append('\n');
            var signature = sb.ToString();
            _sections = sections;
            if (rebuild || signature != _signature || Children.Count != sections.Count)
            {
                _signature = signature;
                Children.Clear();
                foreach (var section in sections)
                {
                    var index = Children.Count;
                    var block = new Border
                    {
                        Background = Chrome.BarBgLight,
                        BorderBrush = Chrome.AccentSoft,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(6, 0, 3, 0),
                        Cursor = new Cursor(StandardCursorType.Arrow),
                        Child = _build(section),
                        IsVisible = false,
                        Tag = "section-block"
                    };
                    // Le clic sur le bloc ne pose jamais le caret DANS la marque : il passe après elle.
                    block.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
                    {
                        if (index >= _sections.Count) return;
                        e.Handled = true;
                        _box.Focus();
                        Ui.Select(_box, Math.Min((_box.Text ?? "").Length, _sections[index].End + 1), 0);
                    };
                    // La molette au-dessus d'un bloc fait défiler le texte dessous.
                    block.PointerWheelChanged += delegate(object sender, PointerWheelEventArgs e)
                    {
                        if (_scroll == null || Ui.HasCommand(e.KeyModifiers)) return;
                        _scroll.Offset = new Vector(_scroll.Offset.X, Math.Max(0, _scroll.Offset.Y - Ui.Wheel(e)));
                        e.Handled = true;
                    };
                    Children.Add(block);
                }
            }
            Place();
        }

        /// <summary>Pose chaque bloc sur les rectangles de sa marque : toute la
        /// largeur du texte quand la marque est seule sur sa ligne, sinon la
        /// seule étendue de la marque.</summary>
        private void Place()
        {
            if (Children.Count == 0) return;
            Hook();
            if (_presenter == null || _presenter.TextLayout == null) return;
            var text = _box.Text ?? "";
            var layout = _presenter.TextLayout;
            for (var i = 0; i < Children.Count && i < _sections.Count; i++)
            {
                var block = (Border)Children[i];
                var section = _sections[i];
                if (section.End > text.Length) { if (block.IsVisible) block.IsVisible = false; continue; }
                var any = false;
                double left = 0, top = 0, right = 0, bottom = 0;
                foreach (var rect in layout.HitTestTextRange(section.Start, section.End - section.Start))
                {
                    if (!any) { left = rect.X; top = rect.Y; right = rect.Right; bottom = rect.Bottom; any = true; }
                    else { left = Math.Min(left, rect.X); top = Math.Min(top, rect.Y); right = Math.Max(right, rect.Right); bottom = Math.Max(bottom, rect.Bottom); }
                }
                if (!any) { if (block.IsVisible) block.IsVisible = false; continue; }
                if (SheetSections.AloneOnLine(text, section)) { left = 0; right = Math.Max(right, _presenter.Bounds.Width); }
                var origin = _presenter.TranslatePoint(new Point(left, top), this);
                if (origin == null) { if (block.IsVisible) block.IsVisible = false; continue; }
                var x = Math.Round(origin.Value.X);
                var y = Math.Round(origin.Value.Y);
                var width = Math.Max(40, Math.Round(right - left));
                // Les rectangles du TextLayout s'arrêtent à la ligne de base ou presque : sans ce
                // surplus, les jambages de la marque dépassaient sous le bloc.
                var height = Math.Max(14, Math.Round(bottom - top) + Math.Ceiling(_box.FontSize * 0.2));
                // Rien n'est reposé qui n'ait bougé : Place est appelé à chaque disposition.
                if (GetLeft(block) != x) SetLeft(block, x);
                if (GetTop(block) != y) SetTop(block, y);
                if (block.Width != width) block.Width = width;
                if (block.Height != height) block.Height = height;
                if (!block.IsVisible) block.IsVisible = true;
            }
        }

        /// <summary>Sonde : le bloc de la n-ième section, ou null.</summary>
        internal Border BlockForProbe(int index)
        {
            return index >= 0 && index < Children.Count ? Children[index] as Border : null;
        }
    }

    public static class SectionBlocks
    {
        /// <summary>Le nom d'une sorte de section, tel qu'on le lit.</summary>
        public static string KindLabel(string kind)
        {
            return kind == SheetSections.AggregateKind ? "Agrégat" : "Section";
        }

        private static string Count(int n, string one, string many)
        {
            return n + " " + (n > 1 ? many : one);
        }

        /// <summary>Le contenu du bloc de l'ÉDITEUR : une ligne — la sorte, le
        /// titre, le compte, puis Modifier et Supprimer.</summary>
        public static Control Chip(SheetSection section, Project project, BinderItem host, SectionActions actions, double zoom)
        {
            var aggregate = Aggregate.From(section);
            var entries = aggregate.Entries(project, host);
            var row = new DockPanel { LastChildFill = true };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var size = Math.Max(14, Math.Min(22, Math.Round(16 * zoom)));
            var edit = SmallButton("pencil-simple-line", "Modifier l'agrégat", size, "section-edit");
            edit.Click += delegate { if (actions != null && actions.Edit != null) actions.Edit(section); };
            var remove = SmallButton("trash-bold", "Supprimer l'agrégat", size, "section-remove");
            remove.Click += delegate { if (actions != null && actions.Remove != null) actions.Remove(section); };
            buttons.Children.Add(edit);
            buttons.Children.Add(remove);
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);
            var icon = Icons.Make("list-bullets", Math.Round(11 * zoom), Chrome.Accent);
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            var label = new TextBlock
            {
                FontSize = Math.Round(11.5 * zoom * 2) / 2,
                Foreground = Chrome.Ink,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Tag = "section-label"
            };
            label.Inlines.Add(new Avalonia.Controls.Documents.Run(KindLabel(section.Kind) + (aggregate.Title.Length > 0 ? " · " + aggregate.Title : "")) { FontWeight = FontWeight.SemiBold });
            label.Inlines.Add(new Avalonia.Controls.Documents.Run("  —  " + Count(entries.Count, "fiche", "fiches") + "  ·  " + aggregate.Describe(project, host)) { Foreground = Chrome.SoftText });
            ToolTip.SetTip(label, aggregate.Describe(project, host) + "\n" + Count(entries.Count, "fiche", "fiches")
                + (aggregate.Excluded.Count > 0 ? ", " + Count(aggregate.Excluded.Count, "écartée", "écartées") : "")
                + "\nDouble-clic : modifier.");
            label.DoubleTapped += delegate { if (actions != null && actions.Edit != null) actions.Edit(section); };
            row.Children.Add(label);
            return row;
        }

        private static Button SmallButton(string icon, string tooltip, double size, string tag)
        {
            var button = Buttons.Icon(icon, tooltip, size, Buttons.Look.Calm);
            button.Tag = tag;
            button.Focusable = false;
            // Un petit bouton : l'icône (16 px d'office) se met à sa mesure.
            var glyph = button.Content as Control;
            if (glyph != null) { glyph.Width = Math.Round(size * 0.6); glyph.Height = Math.Round(size * 0.6); }
            button.VerticalAlignment = VerticalAlignment.Center;
            return button;
        }

        /// <summary>Le bloc du MIROIR : le titre, la liste des fiches (chacune
        /// un lien), et — quand la fiche donne ses actions — la retouche à la
        /// main : écarter une ligne, ajouter une fiche, modifier, supprimer.</summary>
        public static Control Card(SheetSection section, Project project, BinderItem host, Action<string> linkClicked, SectionActions actions, Window owner)
        {
            var aggregate = Aggregate.From(section);
            var all = aggregate.All(project, host);
            var shown = all.FindAll(delegate(AggregateEntry entry) { return !entry.Excluded; });
            var away = all.Count - shown.Count;

            var stack = new StackPanel();
            var head = new DockPanel { LastChildFill = true };
            if (actions != null)
            {
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var edit = SmallButton("pencil-simple-line", "Modifier l'agrégat", 20, "section-edit");
                edit.Click += delegate { if (actions.Edit != null) actions.Edit(section); };
                var remove = SmallButton("trash-bold", "Supprimer l'agrégat", 20, "section-remove");
                remove.Click += delegate { if (actions.Remove != null) actions.Remove(section); };
                buttons.Children.Add(edit);
                buttons.Children.Add(remove);
                DockPanel.SetDock(buttons, Dock.Right);
                head.Children.Add(buttons);
            }
            var icon = Icons.Make("list-bullets", 13, Chrome.Accent);
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 7, 0);
            DockPanel.SetDock(icon, Dock.Left);
            head.Children.Add(icon);
            var title = new TextBlock { FontSize = 13.5, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            title.Inlines.Add(new Avalonia.Controls.Documents.Run(aggregate.Title.Length > 0 ? aggregate.Title : KindLabel(section.Kind)) { FontWeight = FontWeight.SemiBold });
            title.Inlines.Add(new Avalonia.Controls.Documents.Run("   " + Count(shown.Count, "fiche", "fiches")) { Foreground = Chrome.FaintText, FontSize = 11.5 });
            ToolTip.SetTip(title, aggregate.Describe(project, host));
            head.Children.Add(title);
            stack.Children.Add(head);

            if (shown.Count == 0)
                stack.Children.Add(new TextBlock { Text = "Aucune fiche ne correspond.", FontStyle = FontStyle.Italic, Foreground = Chrome.SoftText, FontSize = 13, Margin = new Thickness(20, 6, 0, 2) });
            foreach (var entry in shown)
            {
                var item = entry.Item;
                var line = new DockPanel { LastChildFill = false, Margin = new Thickness(20, 3, 0, 0), Background = Brushes.Transparent, Tag = "section-entry" };
                line.Children.Add(new TextBlock { Text = "•", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                var link = new TextBlock
                {
                    Text = item.Title,
                    FontFamily = new FontFamily("Georgia"),
                    FontSize = 14.5,
                    Foreground = Chrome.Accent,
                    TextDecorations = TextDecorations.Underline,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = Brushes.Transparent
                };
                link.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
                {
                    if (!e.GetCurrentPoint(link).Properties.IsLeftButtonPressed) return;
                    e.Handled = true;
                    if (linkClicked != null) linkClicked(item.Title);
                };
                link.PointerEntered += delegate { SheetPreview.Hover(link, item); };
                link.PointerExited += delegate { SheetPreview.Leave(link); };
                line.Children.Add(link);
                if (entry.Added)
                    line.Children.Add(new TextBlock { Text = "ajoutée", Foreground = Chrome.FaintText, FontSize = 11, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                if (actions != null && actions.Replace != null)
                {
                    var added = entry.Added;
                    var drop = SmallButton("x-bold", added ? "Retirer cette fiche de l'agrégat" : "Écarter cette fiche de l'agrégat (elle ne reviendra pas d'elle-même)", 18, "section-drop");
                    drop.Margin = new Thickness(6, 0, 0, 0);
                    drop.Opacity = 0; // au survol de la ligne seulement
                    line.PointerEntered += delegate { drop.Opacity = 1; };
                    line.PointerExited += delegate { drop.Opacity = 0; };
                    drop.Click += delegate
                    {
                        var changed = Aggregate.From(section);
                        if (added) changed.Added.Remove(item.Id);
                        else if (!changed.Excluded.Contains(item.Id)) changed.Excluded.Add(item.Id);
                        actions.Replace(section, changed.Markup());
                    };
                    line.Children.Add(drop);
                }
                stack.Children.Add(line);
            }

            if (actions != null && actions.Replace != null)
            {
                var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 8, 0, 0) };
                var add = new Button
                {
                    Content = Icons.Label("plus-bold", "Ajouter une fiche", 10, Chrome.Ink),
                    Padding = new Thickness(8, 2, 8, 2),
                    FontSize = 11,
                    Tag = "section-add"
                };
                add.Click += async delegate
                {
                    var picked = await ItemPickerDialog.Ask(owner, project, "Ajouter une fiche à l'agrégat", new[] { "fiche" });
                    if (picked == null || ReferenceEquals(picked, host)) return;
                    var changed = Aggregate.From(section);
                    changed.Excluded.Remove(picked.Id);
                    if (!changed.Added.Contains(picked.Id) && all.Find(delegate(AggregateEntry e) { return ReferenceEquals(e.Item, picked) && !e.Added; }) == null) changed.Added.Add(picked.Id);
                    actions.Replace(section, changed.Markup());
                };
                foot.Children.Add(add);
                if (away > 0)
                    foot.Children.Add(new TextBlock
                    {
                        Text = Count(away, "fiche écartée", "fiches écartées") + " — « Modifier » pour la rappeler",
                        Foreground = Chrome.FaintText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0)
                    });
                stack.Children.Add(foot);
            }

            return new Border
            {
                Background = Chrome.BarBgLight,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 10, 10),
                Margin = new Thickness(0, 6, 0, 10),
                Child = stack,
                Tag = "section-card"
            };
        }
    }

    /// <summary>LA FENÊTRE D'UN AGRÉGAT : son titre, les fiches à parcourir (une
    /// catégorie, ou toutes), le champ à lire, la référence à y trouver (la
    /// fiche ouverte, une autre, ou un texte), l'option « même sans lien » — et,
    /// dessous, la liste telle qu'elle sortira, que l'on retouche : décocher
    /// écarte une fiche, « Ajouter une fiche » en pose une à la main.</summary>
    public sealed class AggregateDialog : Window
    {
        private readonly Project _project;
        private readonly BinderItem _host;
        private readonly Aggregate _aggregate;
        private readonly TextBox _title;
        private readonly ComboBox _category;
        private readonly ComboBox _field;
        private readonly ComboBox _reference;
        private readonly Button _targetButton;
        private readonly TextBox _text;
        private readonly CheckBox _loose;
        private readonly StackPanel _list;
        private readonly TextBlock _count;
        private bool _filling;
        private bool _accepted;

        /// <summary>Sonde : la réponse à rendre sans ouvrir la fenêtre (l'agrégat courant → le nouveau, null = annulé).</summary>
        internal static Func<Aggregate, Aggregate> AnswerForProbe;

        private AggregateDialog(Window owner, Project project, BinderItem host, Aggregate current)
        {
            _project = project;
            _host = host;
            _aggregate = Aggregate.From(SheetSections.Find((current ?? new Aggregate()).Markup())[0]); // une copie de travail
            TimelineUi.Dress(this, owner, "Agrégat");
            SizeToContent = SizeToContent.WidthAndHeight;
            CanResize = false;

            var panel = new StackPanel { Margin = new Thickness(20, 16, 20, 16), Width = 500 };
            panel.Children.Add(new TextBlock { Text = "Agrégat", Foreground = Chrome.Ink, FontSize = 15, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(new TextBlock
            {
                Text = "Une liste de fiches tenue à jour toute seule : celles dont un champ cite la référence.",
                Foreground = Chrome.SoftText, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6)
            });

            _title = new TextBox { Text = _aggregate.Title, Watermark = "ex. Habitants (facultatif)", Tag = "aggregate-title" };
            panel.Children.Add(Row("Titre", _title));

            _category = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "aggregate-category" };
            _category.Items.Add(new ComboBoxItem { Content = "Toutes les fiches", Tag = null });
            if (project != null)
                foreach (var category in project.OrderedCategories())
                    _category.Items.Add(new ComboBoxItem { Content = project.CategoryPath(category), Tag = category.Id });
            SelectByTag(_category, _aggregate.CategoryId);
            panel.Children.Add(Row("Fiches", _category));

            _field = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "aggregate-field" };
            panel.Children.Add(Row("Champ", _field));
            FillFields(_aggregate.Field);

            _reference = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "aggregate-reference" };
            _reference.Items.Add(new ComboBoxItem { Content = "Cette fiche" + (host != null ? " (" + host.Title + ")" : "") });
            _reference.Items.Add(new ComboBoxItem { Content = "Une autre fiche" });
            _reference.Items.Add(new ComboBoxItem { Content = "Un texte" });
            _reference.SelectedIndex = !string.IsNullOrEmpty(_aggregate.Text) ? 2 : _aggregate.TargetId != null ? 1 : 0;
            panel.Children.Add(Row("Cite", _reference));

            _targetButton = Buttons.Text("", "Choisir la fiche de référence", Buttons.Compact, Buttons.Look.Outline);
            _targetButton.HorizontalAlignment = HorizontalAlignment.Left;
            _targetButton.Tag = "aggregate-target";
            _targetButton.Click += async delegate
            {
                var picked = await ItemPickerDialog.Ask(this, _project, "La fiche de référence", new[] { "fiche" });
                if (picked == null) return;
                _aggregate.TargetId = ReferenceEquals(picked, _host) ? null : picked.Id;
                if (_aggregate.TargetId == null) _reference.SelectedIndex = 0;
                Sync();
            };
            _text = new TextBox { Text = _aggregate.Text ?? "", Watermark = "le texte à trouver dans le champ", Tag = "aggregate-text" };
            var detail = new Grid { Margin = new Thickness(90, 6, 0, 0) };
            detail.Children.Add(_targetButton);
            detail.Children.Add(_text);
            panel.Children.Add(detail);

            _loose = new CheckBox
            {
                Content = "Compter aussi le nom écrit sans lien vers la fiche",
                IsChecked = _aggregate.Loose,
                Margin = new Thickness(90, 6, 0, 0),
                Tag = "aggregate-loose"
            };
            ToolTip.SetTip(_loose, "Sans cette option, seuls comptent un champ « Fiche liée » qui désigne la fiche et un [[lien]] vers elle.\nAvec elle, son nom suffit — à vous d'écarter ensuite les homonymes.");
            panel.Children.Add(_loose);

            _count = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var add = new Button { Content = Icons.Label("plus-bold", "Ajouter une fiche", 10, Chrome.Ink), Padding = new Thickness(8, 2, 8, 2), FontSize = 11, Tag = "aggregate-add" };
            add.Click += async delegate
            {
                var picked = await ItemPickerDialog.Ask(this, _project, "Ajouter une fiche à l'agrégat", new[] { "fiche" });
                if (picked == null || ReferenceEquals(picked, _host)) return;
                _aggregate.Excluded.Remove(picked.Id);
                if (!_aggregate.Added.Contains(picked.Id)) _aggregate.Added.Add(picked.Id);
                Sync();
            };
            var listHead = new DockPanel { Margin = new Thickness(0, 14, 0, 4), LastChildFill = true };
            DockPanel.SetDock(add, Dock.Right);
            listHead.Children.Add(add);
            listHead.Children.Add(_count);
            panel.Children.Add(listHead);

            _list = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
            panel.Children.Add(new Border
            {
                Background = Chrome.FieldBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Height = 210,
                Child = new ScrollViewer { VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = _list }
            });
            panel.Children.Add(new TextBlock
            {
                Text = "Décochez une fiche pour l'écarter : elle ne reviendra pas d'elle-même.",
                Foreground = Chrome.FaintText, FontSize = 11, Margin = new Thickness(0, 4, 0, 0)
            });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = Buttons.Text("Enregistrer", null, Buttons.Bar, Buttons.Look.Primary);
            ok.MinWidth = 100;
            ok.Click += delegate { _accepted = true; Close(); };
            var cancel = Buttons.Text("Annuler", null, Buttons.Bar, Buttons.Look.Outline);
            cancel.MinWidth = 80;
            cancel.IsCancel = true;
            cancel.Click += delegate { Close(); };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Dialogs.Arrange(buttons, ok);
            panel.Children.Add(buttons);
            Content = panel;

            _category.SelectionChanged += delegate
            {
                if (_filling) return;
                var name = _aggregate.FieldName(_project);
                _aggregate.CategoryId = TagOf(_category);
                FillFields(name.Length == 0 ? null : name);
                Sync();
            };
            _field.SelectionChanged += delegate { if (!_filling) Sync(); };
            _reference.SelectionChanged += delegate { if (!_filling) Sync(); };
            _text.TextChanged += delegate { if (!_filling) Sync(); };
            _loose.IsCheckedChanged += delegate { if (!_filling) Sync(); };
            Sync();
            Opened += delegate { _title.Focus(); };
        }

        private static Control Row(string label, Control field)
        {
            var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = label, Foreground = Chrome.SoftText, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(field, 1);
            row.Children.Add(field);
            return row;
        }

        private static string TagOf(ComboBox box)
        {
            var item = box.SelectedItem as ComboBoxItem;
            return item == null ? null : item.Tag as string;
        }

        private static void SelectByTag(ComboBox box, string tag)
        {
            for (var i = 0; i < box.Items.Count; i++)
            {
                var item = box.Items[i] as ComboBoxItem;
                if (item != null && (item.Tag as string) == tag) { box.SelectedIndex = i; return; }
            }
            box.SelectedIndex = 0;
        }

        /// <summary>Les champs que portent les fiches parcourues : ceux du
        /// modèle de la catégorie (et de ses sous-catégories) — rangés par leur
        /// id, qui tient au renommage ; pour « Toutes les fiches », tous les
        /// noms de champ du projet. « wanted » : l'id ou le nom à reprendre.</summary>
        private void FillFields(string wanted)
        {
            _filling = true;
            _field.Items.Clear();
            _field.Items.Add(new ComboBoxItem { Content = "N'importe quel champ", Tag = null });
            var names = new List<string>();
            Action<SheetField, bool> offer = delegate(SheetField field, bool byId)
            {
                if (field == null || string.IsNullOrWhiteSpace(field.Name)) return;
                foreach (var known in names) if (Links.SameTitle(known, field.Name)) return;
                names.Add(field.Name);
                _field.Items.Add(new ComboBoxItem { Content = field.Name, Tag = byId ? field.Id : field.Name });
            };
            if (_project != null)
            {
                var category = _aggregate.CategoryId == null ? null : _project.FindSheetCategory(_aggregate.CategoryId);
                if (category != null)
                {
                    var template = _project.FindTemplate(_project.BaseTemplateIdOf(category));
                    if (template != null) foreach (var field in template.Fields) offer(field, true);
                    foreach (var field in category.ExtraFields) offer(field, true);
                    foreach (var sub in _project.SubCategoriesOf(category))
                        foreach (var field in sub.ExtraFields) offer(field, true);
                }
                else
                {
                    foreach (var template in _project.Templates)
                        foreach (var field in template.Fields) offer(field, false);
                    foreach (var any in _project.SheetCategories)
                        foreach (var field in any.ExtraFields) offer(field, false);
                }
            }
            // Par l'id, sinon par le nom (deux champs du même nom n'en font qu'un dans la liste).
            var index = 0;
            var wantedName = string.IsNullOrEmpty(wanted) ? "" : new Aggregate { Field = wanted }.FieldName(_project);
            if (!string.IsNullOrEmpty(wanted))
                for (var i = 1; i < _field.Items.Count; i++)
                {
                    var item = (ComboBoxItem)_field.Items[i];
                    if ((item.Tag as string) == wanted || Links.SameTitle(item.Content as string, wantedName)) { index = i; break; }
                }
            _field.SelectedIndex = index;
            _filling = false;
        }

        /// <summary>Les réglages vers l'agrégat de travail, puis la liste telle qu'elle sortira.</summary>
        private void Sync()
        {
            _aggregate.Title = (_title.Text ?? "").Trim();
            _aggregate.CategoryId = TagOf(_category);
            _aggregate.Field = TagOf(_field);
            var mode = _reference.SelectedIndex;
            _aggregate.Text = mode == 2 ? (_text.Text ?? "").Trim() : null;
            if (mode == 0) _aggregate.TargetId = null;
            _aggregate.Loose = mode != 2 && _loose.IsChecked == true;
            _targetButton.IsVisible = mode == 1;
            _text.IsVisible = mode == 2;
            _loose.IsVisible = mode != 2;
            var target = mode == 1 && _aggregate.TargetId != null && _project != null ? FieldKinds.SheetOf(_aggregate.TargetId, _project) : null;
            ((TextBlock)_targetButton.Content).Text = target != null ? target.Title + " — changer…" : "Choisir une fiche…";

            _list.Children.Clear();
            var pending = mode == 1 && target == null || mode == 2 && string.IsNullOrEmpty(_aggregate.Text);
            var all = pending ? new List<AggregateEntry>() : _aggregate.All(_project, _host);
            if (pending) all = WithAdded();
            var kept = 0;
            foreach (var entry in all)
            {
                var item = entry.Item;
                var added = entry.Added;
                if (!entry.Excluded) kept++;
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(new TextBlock { Text = item.Title, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
                content.Children.Add(new TextBlock { Text = entry.Reason, Foreground = Chrome.FaintText, FontSize = 11, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                var box = new CheckBox { IsChecked = !entry.Excluded, Content = content, Tag = "aggregate-entry", Margin = new Thickness(0, 1, 0, 1) };
                box.IsCheckedChanged += delegate
                {
                    var on = box.IsChecked == true;
                    if (added) { if (!on) _aggregate.Added.Remove(item.Id); }
                    else if (on) _aggregate.Excluded.Remove(item.Id);
                    else if (!_aggregate.Excluded.Contains(item.Id)) _aggregate.Excluded.Add(item.Id);
                    Avalonia.Threading.Dispatcher.UIThread.Post(Sync); // la ligne se refait hors de son propre événement
                };
                _list.Children.Add(box);
            }
            if (all.Count == 0)
                _list.Children.Add(new TextBlock
                {
                    Text = mode == 1 && target == null ? "Choisissez la fiche de référence." : mode == 2 && string.IsNullOrEmpty(_aggregate.Text) ? "Écrivez le texte à trouver." : "Aucune fiche ne correspond pour l'instant.",
                    Foreground = Chrome.SoftText, FontStyle = FontStyle.Italic, FontSize = 12.5, Margin = new Thickness(2, 4, 0, 0)
                });
            _count.Text = kept + (kept > 1 ? " fiches dans la liste" : " fiche dans la liste") + (all.Count > kept ? " · " + (all.Count - kept) + (all.Count - kept > 1 ? " écartées" : " écartée") : "");
        }

        /// <summary>Sans référence encore, seules les fiches ajoutées à la main se montrent.</summary>
        private List<AggregateEntry> WithAdded()
        {
            var only = new Aggregate { Text = null, TargetId = "-", Added = _aggregate.Added };
            return only.All(_project, _host);
        }

        private Aggregate Result()
        {
            Sync();
            // Les fiches écartées qui n'existent plus s'oublient.
            _aggregate.Excluded.RemoveAll(delegate(string id) { return _project == null || _project.FindById(id) == null; });
            _aggregate.Added.RemoveAll(delegate(string id) { return _project == null || _project.FindById(id) == null; });
            return _aggregate;
        }

        /// <summary>L'agrégat réglé, ou null si la fenêtre est annulée.</summary>
        public static async Task<Aggregate> Ask(Window owner, Project project, BinderItem host, Aggregate current)
        {
            if (AnswerForProbe != null) return AnswerForProbe(current);
            var dialog = new AggregateDialog(owner, project, host, current);
            Dialogs.FitToScreen(dialog, owner);
            await Dialogs.ShowModal(dialog, owner);
            return dialog._accepted ? dialog.Result() : null;
        }

        /// <summary>La fabrique d'images de l'aide (23/12) : la fenêtre montrée sans bloquer, à refermer par Close() ; rien n'est écrit.</summary>
        internal static AggregateDialog OpenForTutorial(Window owner, Project project, BinderItem host, Aggregate current)
        {
            var dialog = new AggregateDialog(owner, project, host, current);
            Dialogs.FitToScreen(dialog, owner);
            dialog.Show(owner);
            return dialog;
        }

        internal static AggregateDialog BuildForProbe(Window owner, Project project, BinderItem host, Aggregate current) { return new AggregateDialog(owner, project, host, current); }
        internal Aggregate ResultForProbe() { return Result(); }
    }
}
