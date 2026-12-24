using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LES ÉDITEURS DE CHAMP (b47 bis) : une nature (FieldKinds) →
    /// le bon petit outil de saisie, la valeur restant une chaîne. Un texte
    /// (une ligne ou long), un nombre (vérifié en douceur : la valeur passe
    /// en avertissement si elle ne commence pas par un nombre, jamais
    /// bloquée), une date (texte libre + calendrier pour une vraie date),
    /// une note sur 5 (ronds cliquables, re-cliquer la note efface), une
    /// liste (chips + saisie « a, b, c »), un choix (sélecteur des options
    /// du modèle), une fiche liée (sélecteur des fiches + ouvrir).
    /// onChanged est appelé à chaque changement VENANT DE L'UTILISATEUR,
    /// jamais à la construction.</summary>
    public static class FieldEditors
    {
        /// <summary>L'élément à poser dans la rangée. Son Tag est le contrôle
        /// à focaliser (la zone de texte d'un éditeur composé), s'il diffère.</summary>
        public static Control Build(string kind, string value, List<string> options,
            Project project, BinderItem self, Action<string> onChanged, Action<BinderItem> navigate, Action<string> linkClicked = null)
        {
            value = value ?? "";
            _linkClicked = linkClicked;
            try { return BuildCore(kind, value, options, project, self, onChanged, navigate); }
            finally { _linkClicked = null; }
        }

        // Le suivi d'un lien pour la construction en cours (fil UI seulement) : évite de le passer à chaque éditeur.
        [ThreadStatic] private static Action<string> _linkClicked;

        private static Control BuildCore(string kind, string value, List<string> options,
            Project project, BinderItem self, Action<string> onChanged, Action<BinderItem> navigate)
        {
            switch (FieldKinds.Normalize(kind))
            {
                case FieldKinds.Multiline: return TextEditor(value, true, onChanged);
                case FieldKinds.Number: return NumberEditor(value, onChanged);
                case FieldKinds.Date: return DateEditor(value, onChanged);
                case FieldKinds.Rating: return RatingEditor(value, onChanged);
                case FieldKinds.List: return ListEditor(value, onChanged);
                case FieldKinds.Choice: return ChoiceEditor(value, options, onChanged);
                case FieldKinds.Multi: return MultiEditor(value, options, onChanged);
                case FieldKinds.Bool: return BoolEditor(value, onChanged);
                case FieldKinds.Color: return ColorEditor(value, onChanged);
                case FieldKinds.Coords: return CoordsEditor(value, onChanged);
                case FieldKinds.Sheet: return SheetEditor(value, project, self, onChanged, navigate);
                default: return LinkFace(TextEditor(value, false, onChanged));
            }
        }

        /// <summary>LE VISAGE LU D'UN CHAMP D'UNE LIGNE (24/12/2026) : un lien posé dans un champ — surtout un lien
        /// de date, « [[date:Frise@E5.878|12 Mars 878]] » dans « Date de naissance » — s'affichait BRUT, avec ses
        /// crochets et sa cible. Tant que la zone n'a pas le clavier, elle montre ce que le lecteur voit : le texte
        /// du lien, souligné, à la teinte des liens (celle du temps pour une date), et le clic le suit. Un clic
        /// ailleurs dans la zone, ou Tab, rend la notation pour la modifier. La valeur n'est jamais réécrite.</summary>
        private static Control LinkFace(TextBox box)
        {
            var follow = _linkClicked;
            if (follow == null) return box;
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true, Tag = "field-link-face" };
            var face = new Border { Background = Brushes.Transparent, Child = line, IsVisible = false, Cursor = new Cursor(StandardCursorType.Ibeam) };
            Action refresh = delegate
            {
                var text = box.Text ?? "";
                var links = box.IsFocused ? null : Links.Find(text);
                var shown = links != null && links.Count > 0;
                face.IsVisible = shown;
                // Le texte de la zone s'efface sous le visage (son cadre et son fond restent) ; il revient avec le clavier.
                // (ClearValue, pas une teinte gardée : la zone reprend celle de son thème, clair ou sombre.)
                if (shown) box.Foreground = Brushes.Transparent; else box.ClearValue(TextBox.ForegroundProperty);
                line.Children.Clear();
                if (!shown) return;
                face.Padding = new Thickness(box.Padding.Left + box.BorderThickness.Left, 0, box.Padding.Right + box.BorderThickness.Right, 0);
                var cursor = 0;
                foreach (var link in links)
                {
                    if (link.Start > cursor) line.Children.Add(new TextBlock { Text = text.Substring(cursor, link.Start - cursor), Foreground = Chrome.Ink, FontSize = box.FontSize });
                    var target = link.Target;
                    var time = TimeLinks.IsTimeLink(target);
                    var chip = new TextBlock
                    {
                        Text = link.Text,
                        Foreground = time ? Chrome.Time : Chrome.Accent,
                        TextDecorations = TextDecorations.Underline,
                        FontSize = box.FontSize,
                        Cursor = new Cursor(StandardCursorType.Hand),
                        Background = Brushes.Transparent,
                        Tag = "field-link",
                        [ToolTip.TipProperty] = time ? "Ouvrir la frise à cette date" : "Ouvrir « " + target + " »"
                    };
                    chip.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
                    {
                        if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
                        e.Handled = true;
                        follow(target);
                    };
                    line.Children.Add(chip);
                    cursor = link.End;
                }
                if (cursor < text.Length) line.Children.Add(new TextBlock { Text = text.Substring(cursor), Foreground = Chrome.Ink, FontSize = box.FontSize });
            };
            face.PointerPressed += delegate(object sender, PointerPressedEventArgs e) { if (!e.Handled) { e.Handled = true; box.Focus(); } };
            box.GotFocus += delegate { refresh(); };
            box.LostFocus += delegate { refresh(); };
            box.TextChanged += delegate { refresh(); };
            box.AttachedToVisualTree += delegate { refresh(); };
            var grid = new Grid { Tag = box };
            grid.Children.Add(box);
            grid.Children.Add(face);
            refresh();
            return grid;
        }

        /// <summary>Le contrôle à focaliser / sélectionner pour un éditeur (le
        /// TextBox d'un composé, l'élément lui-même sinon).</summary>
        public static Control FocusTarget(Control editor)
        {
            if (editor == null) return null;
            var inner = editor.Tag as Control;
            return inner ?? editor as Control;
        }

        // ------------------------------------------------------------ texte

        private static TextBox TextEditor(string value, bool multiline, Action<string> onChanged)
        {
            var box = new TextBox { Text = value };
            if (multiline)
            {
                box.AcceptsReturn = true;
                box.TextWrapping = TextWrapping.Wrap;
                box.MinHeight = 52;
                box.VerticalContentAlignment = VerticalAlignment.Top;
            }
            box.TextChanged += delegate { onChanged(box.Text); };
            return box;
        }

        // ----------------------------------------------------------- nombre

        private static TextBox NumberEditor(string value, Action<string> onChanged)
        {
            var box = new TextBox { Text = value, [ToolTip.TipProperty] = "Un nombre, avec son unité si vous voulez : « 1,78 m », « 34 »" };
            var normal = box.Foreground;
            Action check = delegate
            {
                double n;
                var bad = (box.Text ?? "").Trim().Length > 0 && !FieldKinds.TryNumber(box.Text, out n);
                box.Foreground = bad ? Chrome.Warn : normal;
                ToolTip.SetTip(box, bad ? "Cette valeur ne commence pas par un nombre — elle est gardée telle quelle"
                    : "Un nombre, avec son unité si vous voulez : « 1,78 m », « 34 »");
            };
            check();
            box.TextChanged += delegate { check(); onChanged(box.Text); };
            return box;
        }

        // ------------------------------------------------------------- date

        /// <summary>Texte libre (« an 342 du Cycle » vaut) ; le bouton ouvre
        /// un calendrier qui écrit JJ/MM/AAAA.</summary>
        private static Control DateEditor(string value, Action<string> onChanged)
        {
            var row = new DockPanel();
            var box = new TextBox { Text = value, [ToolTip.TipProperty] = "Une date du monde — réelle (JJ/MM/AAAA, le calendrier aide) ou libre (« an 342 du Cycle »)" };
            box.TextChanged += delegate { onChanged(box.Text); };
            var pick = new Button
            {
                Content = "📅",
                Width = 28,
                Padding = new Thickness(0, 2, 0, 2),
                Margin = new Thickness(4, 0, 0, 0),
                [ToolTip.TipProperty] = "Choisir une date réelle",
                Focusable = false
            };
            var calendar = new Avalonia.Controls.Calendar { SelectionMode = CalendarSelectionMode.SingleDate };
            var popup = new Popup
            {
                PlacementTarget = pick,
                Placement = PlacementMode.Bottom,
                IsLightDismissEnabled = true,
                Child = new Border
                {
                    Background = Chrome.RaisedBg,
                    BorderBrush = Chrome.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(4),
                    Child = calendar
                }
            };
            pick.Click += delegate
            {
                DateTime parsed;
                if (DateTime.TryParseExact((box.Text ?? "").Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                    calendar.SelectedDate = calendar.DisplayDate = parsed;
                popup.IsOpen = true;
            };
            calendar.SelectedDatesChanged += delegate
            {
                if (calendar.SelectedDate == null) return;
                box.Text = calendar.SelectedDate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                popup.IsOpen = false;
            };
            // Le calendrier garde le clic de sélection : sans ça, le premier
            // clic dehors est avalé (piège connu du Calendar WPF).
            calendar.AddHandler(InputElement.PointerReleasedEvent, delegate(object sender, PointerReleasedEventArgs e)
            {
                if (e.Pointer.Captured is CalendarItem) e.Pointer.Capture(null);
            }, RoutingStrategies.Tunnel);
            DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(pick);
            row.Children.Add(LinkFace(box)); // un lien de date s'y lit comme un lien (24/12)
            row.Tag = box;
            return row;
        }

        // ------------------------------------------------------------- note

        private static Control RatingEditor(string value, Action<string> onChanged)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            var rating = FieldKinds.RatingOf(value);
            var dots = new List<Ellipse>();
            Action paint = delegate
            {
                for (var i = 0; i < dots.Count; i++)
                {
                    dots[i].Fill = i < rating ? (IBrush)Chrome.Accent : Chrome.Border;
                    dots[i].Stroke = i < rating ? Chrome.AccentStrong : Chrome.BorderStrong;
                }
            };
            for (var i = 1; i <= FieldKinds.RatingMax; i++)
            {
                var dot = new Ellipse { Width = 16, Height = 16, StrokeThickness = 1, Margin = new Thickness(0, 0, 6, 0), Cursor = new Cursor(StandardCursorType.Hand) };
                var n = i;
                ToolTip.SetTip(dot, n + " / " + FieldKinds.RatingMax);
                dot.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) {
                    rating = rating == n ? 0 : n; // re-cliquer la note l'efface
                    paint();
                    onChanged(rating == 0 ? "" : rating.ToString(CultureInfo.InvariantCulture));
                };
                dots.Add(dot);
                row.Children.Add(dot);
            }
            paint();
            var label = new TextBlock { Foreground = Chrome.SoftText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            Action relabel = delegate { label.Text = rating == 0 ? "—" : rating + " / " + FieldKinds.RatingMax; };
            relabel();
            foreach (var dot in dots) dot.PointerReleased += delegate(object sender, PointerReleasedEventArgs e) { relabel(); };
            row.Children.Add(label);
            return row;
        }

        // ------------------------------------------------------------ liste

        /// <summary>La liste (refonte 07/10) : les éléments en pastilles,
        /// chacune avec sa croix pour la retirer ; dessous, une zone pour
        /// le prochain élément — Entrée ou le « + » à sa droite le pose dans
        /// la liste (une virgule dans la zone en pose plusieurs). Fini le
        /// « séparez par des virgules » : la valeur reste pourtant rangée
        /// ainsi (FieldKinds.ListItems / JoinOptions), rien ne change dans
        /// les .plot. La zone de saisie est la cible du focus et des
        /// [[liens]] (Ctrl+K) : le lien se pose dans l'élément en cours.</summary>
        private static Control ListEditor(string value, Action<string> onChanged)
        {
            var items = FieldKinds.ListItems(value);
            var stack = new StackPanel();
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
            var entry = new TextBox
            {
                Watermark = "Un élément, puis Entrée",
                [ToolTip.TipProperty] = "Entrée ou « + » ajoute l'élément dans la liste"};
            Action commit = delegate { onChanged(FieldKinds.JoinOptions(items)); };
            Action paint = null;
            paint = delegate
            {
                chips.Children.Clear();
                for (var i = 0; i < items.Count; i++)
                {
                    var index = i;
                    chips.Children.Add(Chip(items[i], delegate
                    {
                        if (index >= items.Count) return;
                        items.RemoveAt(index);
                        paint();
                        commit();
                        entry.Focus();
                    }));
                }
                chips.IsVisible = chips.Children.Count > 0;
            };
            Action add = delegate
            {
                var added = FieldKinds.ListItems(entry.Text);
                if (added.Count == 0) return;
                items.AddRange(added);
                entry.Text = "";
                paint();
                commit();
            };
            paint();
            stack.Children.Add(chips);
            var row = new DockPanel();
            var plus = Buttons.Icon("plus-bold", "Ajouter à la liste (Entrée)", Buttons.Compact, Buttons.Look.Calm);
            plus.Margin = new Thickness(4, 0, 0, 0);
            plus.Click += delegate { add(); };
            DockPanel.SetDock(plus, Dock.Right);
            row.Children.Add(plus);
            entry.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
                e.Handled = true;
                add();
            };
            row.Children.Add(entry);
            stack.Children.Add(row);
            stack.Tag = entry;
            return stack;
        }

        /// <summary>Un élément de liste en pastille ; les marques d'un
        /// [[lien]] n'y paraissent pas (07/10 soir), le texte du lien oui.
        /// Avec onRemove : une croix à droite du texte retire l'élément.</summary>
        public static Border Chip(string text, Action onRemove = null)
        {
            var label = new TextBlock { Text = Links.Strip(text), FontSize = 11, Foreground = Chrome.AccentStrong, VerticalAlignment = VerticalAlignment.Center };
            var chip = new Border
            {
                Background = Chrome.AccentTint,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 1, 8, 2),
                Margin = new Thickness(0, 0, 4, 4)
            };
            if (onRemove == null) { chip.Child = label; return chip; }
            var cross = new TextBlock
            {
                Text = "×",
                FontSize = 13,
                Foreground = Chrome.AccentStrong,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                [ToolTip.TipProperty] = "Retirer de la liste"
            };
            cross.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
            {
                if (!e.GetCurrentPoint(cross).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                onRemove();
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(label);
            row.Children.Add(cross);
            chip.Padding = new Thickness(8, 1, 6, 2);
            chip.Child = row;
            return chip;
        }

        // ------------------------------------------------------------ choix

        private static Control ChoiceEditor(string value, List<string> options, Action<string> onChanged)
        {
            var combo = new ComboBox { [ToolTip.TipProperty] = "Une valeur parmi les options du modèle" };
            combo.Items.Add("—");
            var selected = 0;
            if (options != null)
                foreach (var option in options)
                {
                    combo.Items.Add(option);
                    if (option == value) selected = combo.Items.Count - 1;
                }
            // Une valeur qui n'est plus dans les options (modèle édité) reste
            // proposée : rien ne se perd.
            if (value.Length > 0 && selected == 0)
            {
                combo.Items.Add(value);
                selected = combo.Items.Count - 1;
            }
            combo.SelectedIndex = selected;
            combo.SelectionChanged += delegate
            {
                if (combo.SelectedIndex < 0) return;
                onChanged(combo.SelectedIndex == 0 ? "" : (string)combo.SelectedItem);
            };
            return combo;
        }

        // --------------------------------------------- choix multiple (21/11)

        /// <summary>Une case par option du modèle ; la valeur est la suite des
        /// options cochées (« feu, glace »). Une valeur qui n'est plus dans
        /// les options garde sa case, cochée : rien ne se perd.</summary>
        private static Control MultiEditor(string value, List<string> options, Action<string> onChanged)
        {
            var chosen = FieldKinds.ListItems(value);
            var all = new List<string>();
            if (options != null) foreach (var option in options) if (!all.Contains(option)) all.Add(option);
            foreach (var kept in chosen) if (!all.Contains(kept)) all.Add(kept);
            var wrap = new WrapPanel { Tag = null };
            if (all.Count == 0)
            {
                wrap.Children.Add(new TextBlock { Text = "Aucune option : le bouton « … » du champ les définit.", FontSize = 12, Foreground = Chrome.SoftText });
                return wrap;
            }
            var boxes = new List<CheckBox>();
            foreach (var option in all)
            {
                var box = new CheckBox { Content = option, IsChecked = chosen.Contains(option), Margin = new Thickness(0, 0, 14, 0), MinHeight = 24, Padding = new Thickness(6, 0, 0, 0), FontSize = 12 };
                boxes.Add(box);
                box.IsCheckedChanged += delegate
                {
                    var now = new List<string>();
                    foreach (var other in boxes) if (other.IsChecked == true) now.Add((string)other.Content);
                    onChanged(FieldKinds.JoinOptions(now));
                };
                wrap.Children.Add(box);
            }
            return wrap;
        }

        // --------------------------------------------------- oui / non (21/11)

        /// <summary>Une case : cochée « oui », décochée « non ». Tant qu'on
        /// n'y a pas touché, le champ reste vide (pas renseigné).</summary>
        private static Control BoolEditor(string value, Action<string> onChanged)
        {
            var state = FieldKinds.BoolOf(value);
            var box = new CheckBox { IsChecked = state == true, Content = state == null ? "" : state.Value ? "Oui" : "Non", MinHeight = 24, Padding = new Thickness(6, 0, 0, 0), FontSize = 12, [ToolTip.TipProperty] = "Cocher pour oui, décocher pour non" };
            box.IsCheckedChanged += delegate
            {
                var yes = box.IsChecked == true;
                box.Content = yes ? "Oui" : "Non";
                onChanged(yes ? FieldKinds.Yes : FieldKinds.No);
            };
            return box;
        }

        // ----------------------------------------------------- couleur (21/11)

        /// <summary>Une pastille qui ouvre le sélecteur de couleur, et le code
        /// « #RRGGBB » à côté, que l'on peut aussi taper.</summary>
        private static Control ColorEditor(string value, Action<string> onChanged)
        {
            var row = new DockPanel();
            var swatch = new Button
            {
                Width = 28, Height = 24, MinHeight = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 0), Focusable = false,
                [ToolTip.TipProperty] = "Choisir la couleur", Tag = "field-color-swatch"
            };
            var box = new TextBox { Text = value, Watermark = "#RRGGBB", [ToolTip.TipProperty] = "Le code de la couleur : « #A1B2C3 »" };
            var normal = box.Foreground;
            Action paint = delegate
            {
                var hex = FieldKinds.ColorOf(box.Text);
                swatch.Background = hex == null ? Chrome.BarBgLight : new SolidColorBrush(Ink.Parse(hex).ToColor());
                box.Foreground = hex == null && (box.Text ?? "").Trim().Length > 0 ? Chrome.Warn : normal;
            };
            paint();
            box.TextChanged += delegate { paint(); onChanged(FieldKinds.ColorOf(box.Text) ?? (box.Text ?? "")); };
            swatch.Click += async delegate
            {
                var owner = Ui.OwnerOf(swatch);
                if (owner == null) return;
                var picked = await ColorDialog.Ask(owner);
                if (picked != null) box.Text = picked;
            };
            DockPanel.SetDock(swatch, Dock.Left);
            row.Children.Add(swatch);
            row.Children.Add(box);
            row.Tag = box;
            return row;
        }

        // ------------------------------------------------- coordonnées (21/11)

        /// <summary>Latitude et longitude, en degrés : « 48,85 » ou « 48,85 N »,
        /// « 2,35 » ou « 2,35 O ». Une saisie qui ne se lit pas est gardée
        /// telle quelle, en avertissement.</summary>
        private static Control CoordsEditor(string value, Action<string> onChanged)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            double latitude, longitude;
            var read = FieldKinds.TryCoords(value, out latitude, out longitude);
            var parts = (value ?? "").Split(';');
            var lat = new TextBox { Text = read ? latitude.ToString("0.######", fr) : parts.Length > 0 ? parts[0].Trim() : "", Watermark = "Latitude", [ToolTip.TipProperty] = "La latitude en degrés : de −90 (sud) à 90 (nord), ou « 33,9 S »", Tag = "field-coords-lat" };
            var lon = new TextBox { Text = read ? longitude.ToString("0.######", fr) : parts.Length > 1 ? parts[1].Trim() : "", Watermark = "Longitude", [ToolTip.TipProperty] = "La longitude en degrés : de −180 (ouest) à 180 (est), ou « 18,4 O »", Tag = "field-coords-lon" };
            var normal = lat.Foreground;
            Action changed = delegate
            {
                var a = (lat.Text ?? "").Trim();
                var b = (lon.Text ?? "").Trim();
                double la, lo;
                var ok = FieldKinds.TryCoords(a + ";" + b, out la, out lo);
                var empty = a.Length == 0 && b.Length == 0;
                lat.Foreground = lon.Foreground = ok || empty ? normal : Chrome.Warn;
                onChanged(empty ? "" : ok ? FieldKinds.CoordsValue(la, lo) : a + " ; " + b);
            };
            lat.TextChanged += delegate { changed(); };
            lon.TextChanged += delegate { changed(); };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
            grid.Children.Add(lat);
            Grid.SetColumn(lon, 2);
            grid.Children.Add(lon);
            grid.Tag = lat;
            return grid;
        }

        // ------------------------------------------------------ fiche liée

        private static Control SheetEditor(string value, Project project, BinderItem self,
            Action<string> onChanged, Action<BinderItem> navigate)
        {
            var row = new DockPanel();
            var sheets = new List<BinderItem>();
            if (project != null)
            {
                foreach (var item in project.AllItems())
                    if (item.Kind == ItemKind.Sheet && item != self
                        && item.RootCategory().CategoryKey != Project.KeyTrash)
                        sheets.Add(item);
                SheetLibraryView.SortByTitle(sheets);
            }
            var combo = new ComboBox { [ToolTip.TipProperty] = "La fiche liée — une fiche du projet" };
            combo.Items.Add("—");
            var selected = 0;
            foreach (var sheet in sheets)
            {
                var category = project.SheetCategoryOf(sheet);
                combo.Items.Add(category != null ? sheet.Title + "  (" + project.CategoryPath(category) + ")" : sheet.Title);
                if (sheet.Id == value) selected = combo.Items.Count - 1;
            }
            if (value.Length > 0 && selected == 0)
            {
                combo.Items.Add("(fiche disparue)");
                selected = combo.Items.Count - 1;
            }
            combo.SelectedIndex = selected;
            var open = new Button
            {
                Content = Icons.Make("arrow-up-right-bold", 11, Chrome.Ink),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(4, 0, 0, 0),
                [ToolTip.TipProperty] = "Ouvrir la fiche liée",
                Focusable = false,
                IsVisible = selected > 0 && selected <= sheets.Count ? true : false
            };
            open.Click += delegate
            {
                var index = combo.SelectedIndex;
                if (index < 1 || index > sheets.Count || navigate == null) return;
                navigate(sheets[index - 1]);
            };
            combo.SelectionChanged += delegate
            {
                var index = combo.SelectedIndex;
                if (index < 0) return;
                var target = index >= 1 && index <= sheets.Count ? sheets[index - 1] : null;
                open.IsVisible = target != null ? true : false;
                if (index > sheets.Count) return; // « (fiche disparue) » : on ne touche pas
                onChanged(target == null ? "" : target.Id);
            };
            DockPanel.SetDock(open, Dock.Right);
            row.Children.Add(open);
            row.Children.Add(combo);
            row.Tag = combo;
            return row;
        }
    }
}
