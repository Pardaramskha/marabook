using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>« CHAPITRAGE &amp; PAGINATION » (02/12/2026, Rémi) — la fenêtre qui remplace « Marquer comme
    /// page extra » : au clic droit sur un écrit d'un livre, ce que cet écrit fait dans la pagination, le
    /// chapitrage et les décomptes, réglage par réglage (Model/Chaptering.cs).
    ///
    /// À GAUCHE, LA LISTE DES ÉCRITS DU LIVRE (02/12, Rémi), dans l'ordre des pages : un aperçu — une
    /// pastille par réglage, pleine quand l'écrit y participe — et de quoi passer d'un écrit à l'autre
    /// sans refermer la fenêtre (clic ; Ctrl ou Maj pour en régler plusieurs d'un coup).
    ///
    /// À DROITE, les réglages de l'écrit choisi :
    ///  — quatre modèles tout faits en tête (Chapitre, Intertexte, Page de partie, Page hors récit) ;
    ///  — SIX CASES, TOUTES AU POSITIF (02/12, Rémi) : cochée = l'écrit y participe ;
    ///  — la place dans le livre ;
    ///  — au pied, CE QUE ÇA FAIT, en phrases, mis à jour à chaque coche.
    /// Sur plusieurs écrits à la fois : un réglage qui diffère de l'un à l'autre est en état « mixte »
    /// (case à trois états, « (inchangé) » pour la place) et n'est changé que si on y touche.
    ///
    /// La fenêtre ne modifie rien : chaque geste s'écrit dans des réglages EN ATTENTE (un jeu par écrit,
    /// gardé quand on passe à un autre) ; « Appliquer » rend ceux qui ont changé, l'appelant les pose
    /// (une seule action annulable).</summary>
    public class ChapteringDialog : Window
    {
        private readonly List<BinderItem> _all = new List<BinderItem>();   // les écrits du livre, dans l'ordre des pages
        private readonly List<BinderItem> _targets = new List<BinderItem>(); // ceux que l'on règle
        private readonly Dictionary<BinderItem, Chaptering> _pending = new Dictionary<BinderItem, Chaptering>();
        private readonly Dictionary<BinderItem, Row> _rows = new Dictionary<BinderItem, Row>();
        private readonly CheckBox _paginated, _folio, _chapter, _inToc, _story, _charts;
        private readonly ComboBox _place;
        private readonly TextBlock _heading, _lead, _changes;
        private readonly StackPanel _summary;
        private readonly ListBox _list;
        private bool _mixedPlace;
        private bool _choosingPlace; // Load appelé depuis le choix d'une place : la liste ne bouge pas sous le clic
        private const string MixedPlace = "(inchangé)";

        /// <summary>La ligne « (inchangé) » retirée APRÈS le clic qui a rendu la place commune.</summary>
        private void DropMixedRow()
        {
            if (_mixedPlace || _place.ItemCount <= PlaceTitles.Length) return;
            _syncing = true;
            try
            {
                var index = _place.SelectedIndex;
                _place.Items.RemoveAt(0);
                if (_place.SelectedIndex != index - 1) _place.SelectedIndex = Math.Max(0, index - 1);
            }
            finally { _syncing = false; }
        }
        private bool _accepted, _syncing;

        private static readonly string[] Places = { ExtraPages.SectionFront, null, ExtraPages.SectionBack, ExtraPages.SectionAnnex };
        private static readonly string[] PlaceTitles =
        {
            "Liminaire — avant le corps du texte",
            "Corps du texte",
            "Page de fin — après le corps du texte",
            "Annexe — tout à la fin"
        };

        /// <summary>Les colonnes de l'aperçu, dans l'ordre des cases : l'en-tête court, et ce que la pastille lit.</summary>
        private static readonly string[] Heads = { "Pages", "N°", "Chap.", "TdM", "Mots", "Graph." };
        private const double DotColumn = 40;

        private static bool Reads(Chaptering c, int column)
        {
            switch (column)
            {
                case 0: return !c.OffPagination;
                case 1: return !c.OffPagination && !c.NoFolio;
                case 2: return !c.OffStory && !c.NotChapter;
                case 3: return !c.OffToc;
                case 4: return !c.OffStory;
                default: return !c.OffCharts;
            }
        }

        /// <summary>Une ligne de la liste : le titre, la place, six pastilles.</summary>
        private sealed class Row
        {
            public ListBoxItem Item;
            public TextBlock Title, Place;
            public Ellipse[] Dots;
            public Ellipse Changed;
        }

        /// <summary>Sonde : la fenêtre ouverte, et la réponse à rendre sans l'ouvrir (écrits visés → réglages voulus).</summary>
        internal static ChapteringDialog OpenForProbe;
        internal static Func<List<BinderItem>, Chaptering> AnswerForProbe;
        internal CheckBox PaginatedForProbe { get { return _paginated; } }
        internal CheckBox FolioForProbe { get { return _folio; } }
        internal CheckBox ChapterForProbe { get { return _chapter; } }
        internal CheckBox InTocForProbe { get { return _inToc; } }
        internal CheckBox StoryForProbe { get { return _story; } }
        internal CheckBox ChartsForProbe { get { return _charts; } }
        internal ComboBox PlaceForProbe { get { return _place; } }
        internal ListBox ListForProbe { get { return _list; } }
        internal string HeadingForProbe { get { return _heading.Text; } }
        internal int SummaryLinesForProbe { get { return _summary.Children.Count; } }
        internal string ChangesForProbe { get { return _changes.Text; } }
        internal Chaptering ResultForProbe(BinderItem target) { return Pending(target).Clone(); }
        internal void SelectForProbe(params BinderItem[] items) { SelectRows(new List<BinderItem>(items)); }
        internal string DotsForProbe(BinderItem item)
        {
            Row row;
            if (!_rows.TryGetValue(item, out row)) return null;
            var text = "";
            foreach (var dot in row.Dots) text += dot.Fill != null && !ReferenceEquals(dot.Fill, Brushes.Transparent) ? "●" : "○";
            return text;
        }
        internal bool RowChangedForProbe(BinderItem item) { Row row; return _rows.TryGetValue(item, out row) && row.Changed.IsVisible; }

        private ChapteringDialog(List<BinderItem> targets)
        {
            var book = targets[0].EnclosingBook();
            if (book != null) BookFlow.Texts(book, _all);
            foreach (var target in targets) if (!_all.Contains(target)) _all.Add(target); // hors livre (ne devrait pas) : listé quand même

            Title = "Chapitrage & Pagination";
            Tag = "chaptering-dialog";
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SizeToContent = SizeToContent.Height;
            Width = 960;
            CanResize = false;
            ShowInTaskbar = false;
            Background = Chrome.RaisedBg;

            // ================================================== à droite : les réglages
            var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            _heading = new TextBlock { Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap };
            panel.Children.Add(_heading);
            _lead = Note("", 2, 0);
            panel.Children.Add(_lead);

            panel.Children.Add(Heading("Partir d'un modèle"));
            var presets = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            presets.Children.Add(Preset("Chapitre", "Tout compte, tout s'affiche : pagination, folio, chapitres, table des matières, mots.", delegate(Chaptering current) { return Chaptering.Chapter(); }));
            presets.Children.Add(Preset("Intertexte", "Un texte du récit qui n'est pas un chapitre : interlude, rupture, lettre entre deux chapitres. Seul le total de chapitres l'ignore.", delegate(Chaptering current) { return Chaptering.Interlude(); }));
            presets.Children.Add(Preset("Page de partie", "Un titre de partie ou une illustration intérieure : ses pages comptent sans numéro imprimé ; hors récit, mais listée dans la table des matières.", delegate(Chaptering current) { return Chaptering.Divider(); }));
            presets.Children.Add(Preset("Page hors récit", "Page de titre, dédicace, remerciements… : comptée sans numéro imprimé ; ni chapitre, ni table des matières, ni mots.", delegate(Chaptering current)
            {
                return Chaptering.Paratext(current.Place ?? ExtraPages.SectionFront); // elle garde sa place si elle en a une
            }));
            panel.Children.Add(presets);

            panel.Children.Add(Heading("Pagination"));
            _paginated = Option(panel, "chaptering-paginated", "Compter ses pages dans la pagination générale",
                "Décoché : ses pages ne font pas avancer la numérotation du livre, et ne portent pas de numéro.");
            _folio = Option(panel, "chaptering-folio", "Afficher le numéro de page sur ses pages",
                "Décoché : ses pages comptent, mais sans numéro imprimé — une page de titre, une dédicace.");

            panel.Children.Add(Heading("Chapitrage"));
            _chapter = Option(panel, "chaptering-chapter", "Compter comme un chapitre dans le total de chapitres du livre et les objectifs",
                "Décoché : un intertexte, une page de partie — le livre ne le compte pas parmi ses chapitres.");
            _inToc = Option(panel, "chaptering-toc", "Afficher dans la table des matières",
                "La page « Table des matières » du livre et le sommaire d'un EPUB.");

            panel.Children.Add(Heading("Dans Marabook seulement"));
            _story = Option(panel, "chaptering-story", "Compter ses mots dans les totaux et le suivre dans les outils du récit",
                "Décoché : hors récit — ses mots ne comptent ni dans le livre ni dans l'objectif de taille ; le plan, les scènes et les présences l'ignorent.");
            _charts = Option(panel, "chaptering-charts", "Tracer dans les graphiques de mots",
                "Décoché : écarté d'office — un texte bien plus court que les chapitres écrase l'échelle du graphique des statistiques.");

            panel.Children.Add(Heading("Place dans le livre"));
            _place = new ComboBox { Tag = "chaptering-place", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 0) };
            panel.Children.Add(_place);
            panel.Children.Add(Note("Dit ce qu'est l'écrit à l'export EPUB et dans la check-list de publication. Ne le déplace pas dans la Pile.", 4, 0));

            panel.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 14, 0, 10) });
            _summary = new StackPanel { Tag = "chaptering-summary" };
            panel.Children.Add(_summary);

            var foot = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(buttons, Dock.Right);
            var ok = Buttons.Text("Appliquer", null, Buttons.Bar, Buttons.Look.Primary);
            ok.MinWidth = 90;
            ok.IsDefault = true;
            ok.Tag = "chaptering-ok";
            ok.Click += delegate { _accepted = true; Close(); };
            var cancel = Buttons.Text("Annuler", null, Buttons.Bar, Buttons.Look.Outline);
            cancel.MinWidth = 80;
            cancel.IsCancel = true;
            cancel.Click += delegate { Close(); };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Dialogs.Arrange(buttons, ok);
            foot.Children.Add(buttons);
            _changes = new TextBlock { Tag = "chaptering-changes", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
            foot.Children.Add(_changes);
            panel.Children.Add(foot);

            // ================================================== à gauche : les écrits du livre
            var side = new DockPanel { Margin = new Thickness(14, 16, 0, 16) };
            var sideHead = new StackPanel();
            DockPanel.SetDock(sideHead, Dock.Top);
            sideHead.Children.Add(new TextBlock
            {
                Text = book == null ? "Écrits" : "Écrits de « " + (string.IsNullOrEmpty(book.Title) ? "(sans titre)" : book.Title) + " »",
                Foreground = Chrome.Ink,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            sideHead.Children.Add(Note("Dans l'ordre des pages. Cliquez un écrit pour le régler ; Ctrl ou Maj pour en régler plusieurs.", 2, 0));
            var heads = RowGrid();
            heads.Margin = new Thickness(8, 10, 8, 4);
            for (var c = 0; c < Heads.Length; c++)
            {
                var head = new TextBlock { Text = Heads[c], Foreground = Chrome.SoftText, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetColumn(head, c + 2);
                heads.Children.Add(head);
            }
            sideHead.Children.Add(heads);
            side.Children.Add(sideHead);
            var legend = Note("● l'écrit y participe   ○ non   • modifié, pas encore appliqué", 6, 0);
            DockPanel.SetDock(legend, Dock.Bottom);
            side.Children.Add(legend);
            _list = new ListBox
            {
                Tag = "chaptering-list",
                SelectionMode = SelectionMode.Multiple,
                Background = Chrome.FieldBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Padding = new Thickness(0)
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
            foreach (var item in _all) _list.Items.Add(BuildRow(item).Item);
            side.Children.Add(_list);

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(420) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(panel, 1);
            root.Children.Add(side);
            root.Children.Add(panel);
            Content = root;
            // La liste prend la hauteur des réglages — c'est eux qui donnent sa taille à la fenêtre, pas le
            // nombre d'écrits du livre : au-delà, elle défile.
            side.Height = 520;
            Ui.OnSizeChanged(panel, delegate { if (panel.Bounds.Height > 0 && Math.Abs(side.Height - (panel.Bounds.Height - 32)) > 0.5) side.Height = Math.Max(120, panel.Bounds.Height - 32); });

            var boxes = new[] { _paginated, _folio, _chapter, _inToc, _story, _charts };
            var writers = new Action<Chaptering, bool>[]
            {
                delegate(Chaptering c, bool on) { c.OffPagination = !on; },
                delegate(Chaptering c, bool on) { c.NoFolio = !on; },
                delegate(Chaptering c, bool on) { c.NotChapter = !on; },
                delegate(Chaptering c, bool on) { c.OffToc = !on; },
                delegate(Chaptering c, bool on) { c.OffStory = !on; if (!on) c.NotChapter = true; }, // hors récit, ce n'est pas un chapitre
                delegate(Chaptering c, bool on) { c.OffCharts = !on; }
            };
            for (var b = 0; b < boxes.Length; b++)
            {
                var box = boxes[b];
                var write = writers[b];
                box.IsCheckedChanged += delegate
                {
                    if (_syncing) return;
                    box.IsThreeState = false; // touché : plus « mixte »
                    if (box.IsChecked == null) return;
                    foreach (var target in _targets) write(Pending(target), box.IsChecked == true);
                    Load();
                };
            }
            _place.SelectionChanged += delegate
            {
                if (_syncing) return;
                var index = _place.SelectedIndex - (_place.ItemCount > PlaceTitles.Length ? 1 : 0);
                if (index < 0 || index >= Places.Length) return;
                foreach (var target in _targets) Pending(target).Place = Places[index];
                _choosingPlace = true;
                try { Load(); }
                finally { _choosingPlace = false; }
            };
            _list.SelectionChanged += delegate
            {
                if (_syncing) return;
                var chosen = new List<BinderItem>();
                foreach (var item in _all) if (_rows[item].Item.IsSelected) chosen.Add(item);
                if (chosen.Count == 0) { SelectRows(new List<BinderItem>(_targets)); return; } // jamais sans écrit à régler
                _targets.Clear();
                _targets.AddRange(chosen);
                Load();
            };

            SelectRows(targets);
            Opened += delegate
            {
                OpenForProbe = this;
                if (_targets.Count > 0) _rows[_targets[0]].Item.BringIntoView();
            };
            Closed += delegate { if (ReferenceEquals(OpenForProbe, this)) OpenForProbe = null; };
        }

        private static string TitleOf(BinderItem item)
        {
            return string.IsNullOrEmpty(item.Title) ? "(sans titre)" : item.Title;
        }

        private static TextBlock Heading(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 14, 0, 0) };
        }

        private static TextBlock Note(string text, double top, double left)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(left, top, 0, 0) };
        }

        /// <summary>Une case, son libellé qui passe à la ligne, et sa note en plus pâle dessous.</summary>
        private static CheckBox Option(Panel panel, string tag, string label, string note)
        {
            var box = new CheckBox
            {
                Tag = tag,
                Margin = new Thickness(0, 6, 0, 0),
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 }
            };
            panel.Children.Add(box);
            if (note != null) panel.Children.Add(Note(note, 1, 23));
            return box;
        }

        private Button Preset(string label, string note, Func<Chaptering, Chaptering> build)
        {
            var button = Buttons.Text(label, note, Buttons.Compact, Buttons.Look.Outline);
            button.Tag = "chaptering-preset";
            button.Margin = new Thickness(0, 4, 6, 0);
            button.Click += delegate
            {
                foreach (var target in new List<BinderItem>(_targets)) _pending[target] = build(Pending(target));
                Load();
            };
            return button;
        }

        /// <summary>Les colonnes d'une ligne : le témoin « modifié », le titre, puis une colonne par pastille.</summary>
        private static Grid RowGrid()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var c = 0; c < Heads.Length; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DotColumn) });
            return grid;
        }

        private Row BuildRow(BinderItem item)
        {
            var row = new Row { Dots = new Ellipse[Heads.Length] };
            var grid = RowGrid();
            row.Changed = new Ellipse { Width = 5, Height = 5, Fill = Chrome.Accent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
            grid.Children.Add(row.Changed);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            row.Title = new TextBlock { Text = TitleOf(item), Foreground = Chrome.Ink, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
            row.Place = new TextBlock { Foreground = Chrome.FaintText, FontSize = 10, FontStyle = FontStyle.Italic, TextTrimming = TextTrimming.CharacterEllipsis };
            texts.Children.Add(row.Title);
            texts.Children.Add(row.Place);
            Grid.SetColumn(texts, 1);
            grid.Children.Add(texts);
            for (var c = 0; c < Heads.Length; c++)
            {
                var dot = new Ellipse { Width = 8, Height = 8, StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(dot, c + 2);
                grid.Children.Add(dot);
                row.Dots[c] = dot;
            }
            row.Item = new ListBoxItem { Content = grid, Tag = item.Id, Padding = new Thickness(8, 4, 8, 4), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            _rows[item] = row;
            Paint(item);
            return row;
        }

        /// <summary>Repeint une ligne d'après les réglages en attente de son écrit.</summary>
        private void Paint(BinderItem item)
        {
            Row row;
            if (!_rows.TryGetValue(item, out row)) return;
            var pending = Pending(item);
            for (var c = 0; c < row.Dots.Length; c++)
            {
                var on = Reads(pending, c);
                row.Dots[c].Fill = on ? Chrome.Accent : Brushes.Transparent;
                row.Dots[c].Stroke = on ? Chrome.Accent : Chrome.BorderStrong;
            }
            var preset = pending.PresetName();
            var place = pending.Place == null ? null : ExtraPages.SectionLabel(pending.Place);
            // Sous le titre : ce qu'est l'écrit (le modèle reconnu, ou « réglages faits main ») et sa place.
            string label;
            if (preset == "Page hors récit" && place != null) label = place;
            else { label = preset ?? "Réglages faits main"; if (place != null) label += " · " + place; }
            row.Place.Text = label;
            row.Changed.IsVisible = !pending.Equals(Current(item));
        }

        /// <summary>Les réglages qu'a l'écrit aujourd'hui (une table des matières d'avant les sections
        /// n'avait pas de place écrite : liminaire).</summary>
        private static Chaptering Current(BinderItem item)
        {
            var current = Chaptering.Of(item);
            current.Place = ExtraPages.SectionOf(item);
            return current;
        }

        /// <summary>Les réglages EN ATTENTE d'un écrit : les siens tant qu'on n'y a pas touché.</summary>
        private Chaptering Pending(BinderItem item)
        {
            Chaptering pending;
            if (!_pending.TryGetValue(item, out pending)) { pending = Current(item); _pending[item] = pending; }
            return pending;
        }

        private void SelectRows(List<BinderItem> items)
        {
            _syncing = true;
            _targets.Clear();
            foreach (var item in _all)
            {
                var chosen = items.Contains(item);
                _rows[item].Item.IsSelected = chosen;
                if (chosen) _targets.Add(item);
            }
            if (_targets.Count == 0 && _all.Count > 0) { _targets.Add(_all[0]); _rows[_all[0]].Item.IsSelected = true; }
            _syncing = false;
            Load();
        }

        /// <summary>La valeur commune aux écrits réglés, ou null si elle diffère.</summary>
        private bool? Common(Func<Chaptering, bool> read)
        {
            var value = read(Pending(_targets[0]));
            foreach (var target in _targets) if (read(Pending(target)) != value) return null;
            return value;
        }

        /// <summary>Montre les réglages en attente des écrits choisis : les cases (commune ou « mixte »),
        /// leurs dépendances — hors pagination, pas de numéro à afficher ; hors récit, pas un chapitre :
        /// ces cases se grisent —, la place, le résumé, et les lignes de la liste.</summary>
        private void Load()
        {
            if (_targets.Count == 0) return;
            _syncing = true;
            _heading.Text = _targets.Count == 1 ? "« " + TitleOf(_targets[0]) + " »" : _targets.Count + " écrits";
            _lead.Text = _targets.Count == 1
                ? "Ce que cet écrit fait dans la pagination, le chapitrage et les décomptes de son livre. Cochée, une case l'y fait participer."
                : "Ce que ces écrits font dans leur livre. Un réglage qui diffère de l'un à l'autre reste tel quel tant que vous n'y touchez pas.";
            var values = new[]
            {
                Common(delegate(Chaptering c) { return !c.OffPagination; }),
                Common(delegate(Chaptering c) { return !c.OffPagination && !c.NoFolio; }),
                Common(delegate(Chaptering c) { return !c.OffStory && !c.NotChapter; }),
                Common(delegate(Chaptering c) { return !c.OffToc; }),
                Common(delegate(Chaptering c) { return !c.OffStory; }),
                Common(delegate(Chaptering c) { return !c.OffCharts; })
            };
            var boxes = new[] { _paginated, _folio, _chapter, _inToc, _story, _charts };
            for (var b = 0; b < boxes.Length; b++)
            {
                boxes[b].IsThreeState = values[b] == null;
                boxes[b].IsChecked = values[b];
            }
            _folio.IsEnabled = values[0] != false;
            _chapter.IsEnabled = values[4] != false;

            _mixedPlace = false;
            foreach (var target in _targets) if (Pending(target).Place != Pending(_targets[0]).Place) _mixedPlace = true;
            // LA LISTE NE SE VIDE JAMAIS (29/12, plantage du 28/12 chez Rémi) : Load est appelé PENDANT le
            // choix d'une place — vider la liste alors que la sélection s'y promène levait « Index was out
            // of range » dans Avalonia. Les quatre places restent ; « (inchangé) » s'ajoute ou s'ôte en tête
            // seulement quand l'état « mixte » change, ce qu'un choix dans la liste ne fait jamais en cours
            // de clic (il rend la place commune : la ligne est retirée au tour de boucle suivant).
            if (_place.ItemCount == 0) foreach (var title in PlaceTitles) _place.Items.Add(title);
            var hasMixedRow = _place.ItemCount > PlaceTitles.Length;
            if (_mixedPlace && !hasMixedRow) _place.Items.Insert(0, MixedPlace);
            else if (!_mixedPlace && hasMixedRow)
            {
                if (_choosingPlace) Avalonia.Threading.Dispatcher.UIThread.Post(DropMixedRow);
                else _place.Items.RemoveAt(0);
            }
            var offset = _place.ItemCount > PlaceTitles.Length ? 1 : 0;
            var wanted = _mixedPlace ? 0 : Array.IndexOf(Places, Pending(_targets[0]).Place) + offset;
            if (_place.SelectedIndex != wanted) _place.SelectedIndex = wanted;

            _summary.Children.Clear();
            if (_targets.Count == 1)
            {
                var result = Pending(_targets[0]);
                var preset = result.PresetName();
                _summary.Children.Add(new TextBlock
                {
                    Text = preset == null ? "Ce que ça fait" : "Ce que ça fait — " + preset.ToLowerInvariant(),
                    Foreground = Chrome.Ink,
                    FontWeight = FontWeight.SemiBold,
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 0, 2)
                });
                foreach (var line in result.Describe()) _summary.Children.Add(Note("• " + line, 2, 0));
            }
            else _summary.Children.Add(Note("Plusieurs écrits : seuls les réglages que vous touchez changent, pour tous à la fois.", 0, 0));

            foreach (var item in _all) Paint(item);
            var changed = Results().Count;
            _changes.Text = changed == 0 ? "Aucun changement."
                : changed == 1 ? "Un écrit modifié — rien n'est posé avant « Appliquer »."
                : changed + " écrits modifiés — rien n'est posé avant « Appliquer ».";
            _syncing = false;
        }

        /// <summary>Les écrits dont les réglages en attente diffèrent des leurs, dans l'ordre du livre.</summary>
        private List<KeyValuePair<BinderItem, Chaptering>> Results()
        {
            var results = new List<KeyValuePair<BinderItem, Chaptering>>();
            foreach (var item in _all)
            {
                Chaptering pending;
                if (_pending.TryGetValue(item, out pending) && !pending.Equals(Current(item)))
                    results.Add(new KeyValuePair<BinderItem, Chaptering>(item, pending.Clone()));
            }
            return results;
        }

        /// <summary>Ouvre la fenêtre sur ces écrits (ceux du livre du premier). Rend les réglages voulus de
        /// chaque écrit MODIFIÉ — visé au départ ou gagné par la liste — ou null si la fenêtre est annulée.</summary>
        /// <summary>La fabrique d'images de l'aide (23/12) : la fenêtre montrée sans bloquer, à refermer par Close() ; rien n'est écrit.</summary>
        internal static ChapteringDialog OpenForTutorial(Window owner, List<BinderItem> targets)
        {
            var dialog = new ChapteringDialog(targets);
            Dialogs.FitToScreen(dialog, owner);
            dialog.Show(owner);
            return dialog;
        }

        public static async Task<List<KeyValuePair<BinderItem, Chaptering>>> Ask(Window owner, List<BinderItem> targets)
        {
            if (targets == null || targets.Count == 0) return null;
            if (AnswerForProbe != null)
            {
                var answer = AnswerForProbe(targets);
                if (answer == null) return null;
                var forced = new List<KeyValuePair<BinderItem, Chaptering>>();
                foreach (var target in targets) forced.Add(new KeyValuePair<BinderItem, Chaptering>(target, answer.Clone()));
                return forced;
            }
            var dialog = new ChapteringDialog(targets);
            await Dialogs.ShowModal(dialog, owner);
            return dialog._accepted ? dialog.Results() : null;
        }

        /// <summary>Sonde : la fenêtre bâtie sans être montrée, pour en lire les cases, la liste et le résumé.</summary>
        internal static ChapteringDialog BuildForProbe(List<BinderItem> targets) { return new ChapteringDialog(targets); }
        internal List<KeyValuePair<BinderItem, Chaptering>> ResultsForProbe() { return Results(); }
    }
}
