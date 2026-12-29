using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using Marabook.History;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>MainWindow, partie « table des matières » (2.1.0, 28/12/2026,
    /// Rémi : « pas paramétrables, visuellement pas folles, pas sélectionnables
    /// ou éditables proprement »). Tant qu'une table des matières est ouverte,
    /// le rail porte SON menu — l'icône des listes à puces, juste sous le
    /// Général — qui règle :
    /// — le format : titre, polices, tailles, interligne, espace entre les lignes ;
    /// — le signe qui sépare un titre de sa page (points, tirets, aucun…) ;
    /// — ce qui y figure, écrit par écrit, et les parties du livre ;
    /// — la mise à jour : d'office elle se fait SEULE dès que les pages
    ///   bougent ; débrayée, le panneau et l'onglet du rail disent d'un coup
    ///   d'œil ce qui a changé, et un bouton refait la table.
    /// La page elle-même se lit et se copie ; elle ne se tape plus (ce qu'on y
    /// écrivait était effacé à la fabrication suivante).</summary>
    public partial class MainWindow
    {
        private Border _tocHost;                                    // l'hôte du panneau, dans la colonne de droite
        private RightPanel _panelBeforeToc = RightPanel.Inspector;  // l'onglet à rendre quand on quitte la table
        private BinderItem _tocPanelItem;                           // la table que le panneau montre
        private bool _tocSyncing;                                   // le panneau se remplit : ses champs ne répondent pas
        private TocDrift _tocDrift = new TocDrift();                // ce qui sépare la page de la table à jour
        private DispatcherTimer _tocWatch;                          // la veille : les pages ont-elles bougé ?
        private Border _railTocBadge;                               // la pastille « à mettre à jour » de l'onglet
        private Border _tocStatusBox;
        private Control _tocStatusIcon;
        private Grid _tocStatusRow;
        private TextBlock _tocStatusText, _tocStatusHint;
        private StackPanel _tocChanges, _tocContents;
        private Button _tocUpdate;
        private string _tocContentsKey;                             // la liste des écrits telle qu'elle est bâtie

        /// <summary>Une table des matières est ouverte au centre : son menu du rail est là.</summary>
        private bool HasTocPanel
        {
            get
            {
                return _current != null && _inspected == null && _inspectedGroup == null && _inspectedCategory == null
                    && ExtraPages.IsTocPage(_current) && _editor != null && _editor.IsVisible && _editor.ShowsItem(_current);
            }
        }

        public bool HasTocPanelForProbe { get { return HasTocPanel; } }
        public Control TocPanelForProbe { get { return _tocHost; } }
        internal TocDrift TocDriftForProbe { get { return _tocDrift; } }
        internal bool TocBadgeShownForProbe { get { return _railTocBadge != null && _railTocBadge.IsVisible; } }
        internal void WatchTocForProbe() { WatchToc(); }
        internal void RebuildTocForProbe(BinderItem toc) { RebuildToc(toc); }

        /// <summary>Sonde : un réglage de la table, comme le panneau le pose.</summary>
        internal void SetTocForProbe(Action<TocSettings> change) { ApplyToc(change); if (_tocPanelItem != null) ShowTocPanel(_tocPanelItem, true); }

        private void BuildTocPanelHost(Grid grid)
        {
            _tocHost = new Border
            {
                [!Border.BackgroundProperty] = Skin.SidePanelBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                IsVisible = false
            };
            Grid.SetColumn(_tocHost, 4);
            grid.Children.Add(_tocHost);
            _tocWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            _tocWatch.Tick += delegate { WatchToc(); };
        }

        // ============================================================ la fabrication

        /// <summary>Les lignes que cette table devrait porter aujourd'hui, folios compris.</summary>
        private List<TocLine> TocLinesOf(BinderItem toc)
        {
            var book = toc.EnclosingBook();
            return ExtraPages.TocLines(book, ExtraPages.SettingsOf(toc), delegate(BinderItem text) { return ComputeFolioOffset(text) + 1; });
        }

        /// <summary>Refait la page d'après le livre et ses réglages. La table
        /// compte elle-même des pages : refaite, elle peut décaler les folios
        /// de ce qui la suit — on recommence jusqu'à ce qu'elle dise vrai.</summary>
        private void FillTocPage(BinderItem toc)
        {
            var book = toc.EnclosingBook();
            if (book == null || book.Book == null || toc.Document == null) return;
            ExtraPages.EnsureStyle(_project);
            var lines = ExtraPages.LinesFor(book.Book.Template, _project);
            for (var pass = 0; pass < 4; pass++)
            {
                ExtraPages.FillToc(toc.Document, toc, _project, TocLinesOf(toc), lines);
                _pageCountCache.Remove(toc.Id); // son nombre de pages a pu changer
                if (!ExtraPages.TocDriftOf(toc.Document, TocLinesOf(toc)).Any) break;
            }
        }

        /// <summary>La table refaite, et montrée telle si elle est à l'écran.</summary>
        private void RebuildToc(BinderItem toc)
        {
            if (toc == null || _project == null) return;
            FillTocPage(toc);
            if (_current == toc && _editor.ShowsItem(toc))
            {
                _editor.FolioOffset = ComputeFolioOffset(toc);
                _editor.Reload();
            }
            if (toc == _tocPanelItem) RefreshTocStatus();
        }

        /// <summary>On OUVRE une table : elle se refait si elle se met à jour
        /// seule, ou si elle date d'avant la 2.1.0 (ses points étaient comptés
        /// à la main). Débrayée, elle reste telle qu'on l'a laissée.</summary>
        private void PrepareTocForOpen(BinderItem toc)
        {
            var settings = ExtraPages.SettingsOf(toc);
            var legacy = ExtraPages.TocShown(toc.Document).Count == 0;
            if (settings.Auto || legacy) FillTocPage(toc);
            else ExtraPages.EnsureTocStyles(_project, toc);
        }

        /// <summary>La table est à l'écran : son panneau se bâtit, prend la
        /// colonne de droite si elle est ouverte (l'onglet d'avant est retenu),
        /// et la veille démarre.</summary>
        private void EnterToc(BinderItem toc)
        {
            if (_tocHost == null) return;
            ShowTocPanel(toc, false);
            // Rail verrouillé : rien ne s'ouvre tout seul — l'onglet est là, on y vient d'un clic.
            if (!AppSettings.RailLocked && AppSettings.RightPanel != RightPanel.Toc && AppSettings.RightPanel != RightPanel.None && DisplayedRightPanel() != RightPanel.None)
            {
                _panelBeforeToc = AppSettings.RightPanel;
                SetRightPanel(RightPanel.Toc);
            }
            _tocWatch.Start();
            UpdateRail();
        }

        /// <summary>La veille (toutes les 1,2 s tant qu'une table est ouverte) :
        /// les folios ont-ils bougé, un écrit est-il arrivé, parti, renommé ?
        /// En mise à jour automatique la table se refait aussitôt ; sinon le
        /// panneau et la pastille de l'onglet le disent.</summary>
        private void WatchToc()
        {
            if (!HasTocPanel) { _tocWatch.Stop(); _tocPanelItem = null; UpdateTocBadge(); return; }
            var toc = _current;
            if (toc != _tocPanelItem) ShowTocPanel(toc, false);
            var drift = ExtraPages.TocDriftOf(toc.Document, TocLinesOf(toc));
            if (drift.Any && ExtraPages.SettingsOf(toc).Auto)
            {
                RebuildToc(toc);
                return;
            }
            _tocDrift = drift;
            ShowTocStatus();
            RefreshTocContents(toc, false);
        }

        private void RefreshTocStatus()
        {
            if (_tocPanelItem == null) return;
            _tocDrift = ExtraPages.TocDriftOf(_tocPanelItem.Document, TocLinesOf(_tocPanelItem));
            ShowTocStatus();
        }

        /// <summary>Un réglage du panneau : posé, le projet est marqué modifié, la table se refait.</summary>
        private void ApplyToc(Action<TocSettings> change)
        {
            if (_tocSyncing || _tocPanelItem == null) return;
            var settings = ExtraPages.SettingsOf(_tocPanelItem);
            var before = settings.Signature();
            change(settings);
            settings.Clamp();
            if (settings.Signature() == before) return;
            MarkDirty();
            RebuildToc(_tocPanelItem);
        }

        /// <summary>Un écrit entre dans la table ou en sort — le réglage « Afficher
        /// dans la table des matières » de son chapitrage, en un cran d'annulation.</summary>
        private void SetInToc(BinderItem text, bool listed)
        {
            if (_tocSyncing || text == null || text.OffToc == !listed) return;
            var shell = this;
            var toc = _tocPanelItem;
            _history.Run(new DelegateAction(
                delegate { text.OffToc = !listed; shell.ChapteringChanged(text); shell.TocContentChanged(toc); },
                delegate { text.OffToc = listed; shell.ChapteringChanged(text); shell.TocContentChanged(toc); }));
        }

        private void TocContentChanged(BinderItem toc)
        {
            if (toc == null || toc != _tocPanelItem || !HasTocPanel) return;
            RebuildToc(toc); // cocher ou décocher ici est un geste SUR la table : elle suit, même débrayée
            RefreshTocContents(toc, true);
        }

        // ============================================================ l'état

        private void UpdateTocBadge()
        {
            if (_railTocBadge == null) return;
            _railTocBadge.IsVisible = HasTocPanel && _tocDrift != null && _tocDrift.Any;
        }

        /// <summary>L'état de la table, lisible d'un coup d'œil : à jour (vert),
        /// ou ce qui a changé, ligne à ligne, avec le bouton qui la refait.</summary>
        private void ShowTocStatus()
        {
            UpdateTocBadge();
            if (_tocStatusBox == null || _tocPanelItem == null) return;
            var stale = _tocDrift.Any;
            var auto = ExtraPages.SettingsOf(_tocPanelItem).Auto;
            var ink = stale ? Chrome.Warn : Chrome.Ok;
            _tocStatusBox.BorderBrush = ink;
            _tocStatusBox.Tag = stale ? "toc-status-stale" : "toc-status-fresh";
            _tocStatusRow.Children.Remove(_tocStatusIcon);
            _tocStatusIcon = (Control)Icons.Make(stale ? "warning-fill" : "check-square-bold", 16, ink);
            _tocStatusIcon.VerticalAlignment = VerticalAlignment.Center;
            _tocStatusIcon.Margin = new Thickness(0, 0, 8, 0);
            _tocStatusRow.Children.Add(_tocStatusIcon);
            _tocStatusText.Text = stale ? "À mettre à jour — " + _tocDrift.Headline.ToLowerInvariant() : _tocDrift.Headline;
            _tocStatusHint.Text = stale
                ? "Les pages du livre ont bougé depuis que cette table a été faite"
                : auto ? "Elle se refait toute seule dès que les pages bougent" : "Elle correspond aux pages du livre";
            _tocChanges.Children.Clear();
            var shown = 0;
            foreach (var change in _tocDrift.Changes)
            {
                if (shown == 6) { _tocChanges.Children.Add(TocNote("… et " + (_tocDrift.Changes.Count - shown) + " de plus")); break; }
                _tocChanges.Children.Add(new TextBlock { Text = "• " + change, Foreground = Chrome.Ink, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                shown++;
            }
            _tocChanges.IsVisible = stale;
            _tocUpdate.IsVisible = stale || !auto;
            _tocUpdate.IsEnabled = stale;
        }

        // ============================================================ le panneau

        private static TextBlock TocNote(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        }

        /// <summary>Une section du panneau : un filet, son titre, son corps.</summary>
        private static StackPanel TocSection(Panel host, string title)
        {
            host.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 14, 0, 8) });
            host.Children.Add(new TextBlock { Text = title, Foreground = Chrome.Ink, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
            var body = new StackPanel();
            host.Children.Add(body);
            return body;
        }

        private static string Pt(double px) { return (px * 0.75).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")); }

        /// <summary>Un champ chiffré sur sa ligne : le libellé à gauche, les flèches à droite.</summary>
        private SpinnerField TocSpin(Panel host, string tag, string label, double value, double minimum, double maximum, double step, string tooltip, Action<TocSettings, double> write)
        {
            var spin = new SpinnerField(value, minimum, maximum, step, tooltip) { Tag = tag, VerticalAlignment = VerticalAlignment.Center };
            spin.BoxWidth = 50;
            spin.ValueChanged += delegate(double now) { ApplyToc(delegate(TocSettings settings) { write(settings, now); }); };
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(spin, Dock.Right);
            row.Children.Add(spin);
            row.Children.Add(new TextBlock { Text = label, Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            host.Children.Add(row);
            return spin;
        }

        /// <summary>Un choix de police : la liste des polices, et « Du livre » pour revenir à celle du texte.</summary>
        private FontPicker TocFont(Panel host, string tag, string label, string current, string inherited, string tooltip, Action<TocSettings, string> write)
        {
            host.Children.Add(InspectorLabel(label, 8));
            var picker = new FontPicker { Tag = tag, HorizontalAlignment = HorizontalAlignment.Stretch, [ToolTip.TipProperty] = tooltip };
            picker.Select(current ?? inherited);
            picker.FontChosen += delegate(string name, bool preview)
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                ApplyToc(delegate(TocSettings settings) { write(settings, name); });
            };
            var reset = Buttons.Text("Du livre", "Reprendre la police du texte du livre (" + inherited + ")", Buttons.Bar, Buttons.Look.Outline);
            reset.Tag = tag + "-reset";
            reset.Margin = new Thickness(6, 0, 0, 0);
            reset.Click += delegate
            {
                ApplyToc(delegate(TocSettings settings) { write(settings, null); });
                picker.Select(inherited);
            };
            var row = new DockPanel();
            DockPanel.SetDock(reset, Dock.Right);
            row.Children.Add(reset);
            row.Children.Add(picker);
            host.Children.Add(row);
            return picker;
        }

        private CheckBox TocCheck(Panel host, string tag, string label, bool value, string tooltip, Action<TocSettings, bool> write)
        {
            var box = new CheckBox
            {
                Tag = tag,
                IsChecked = value,
                Margin = new Thickness(0, 4, 0, 0),
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, FontSize = 12 },
                [ToolTip.TipProperty] = tooltip
            };
            box.IsCheckedChanged += delegate { ApplyToc(delegate(TocSettings settings) { write(settings, box.IsChecked == true); }); };
            host.Children.Add(box);
            return box;
        }

        /// <summary>Le panneau montre cette table : rebâti quand on en change (ou sur demande), sinon son état suit.</summary>
        private void ShowTocPanel(BinderItem toc, bool force)
        {
            if (!force && toc == _tocPanelItem && _tocHost.Child != null) { RefreshTocStatus(); RefreshTocContents(toc, false); return; }
            _tocPanelItem = toc;
            _tocSyncing = true;
            try
            {
                _tocHost.Child = new ScrollViewer
                {
                    [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                    [ScrollViewer.HorizontalScrollBarVisibilityProperty] = ScrollBarVisibility.Disabled,
                    Content = BuildTocPanel(toc)
                };
            }
            finally { _tocSyncing = false; }
            RefreshTocStatus();
        }

        private StackPanel BuildTocPanel(BinderItem toc)
        {
            var settings = ExtraPages.SettingsOf(toc);
            var inherited = ExtraPages.EnsureStyle(_project).FontFamily;
            var panel = new StackPanel { Margin = new Thickness(14), Tag = "toc-panel" };
            panel.Children.Add(new TextBlock { Text = "Table des matières", Foreground = Chrome.Ink, FontSize = 15, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(TocNote("La page se fabrique d'après le livre : elle se règle ici, se lit et se copie au centre"));

            // — L'état, tout en haut : c'est lui qu'on doit voir d'un coup d'œil.
            _tocStatusText = new TextBlock { Foreground = Chrome.Ink, FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            _tocStatusHint = TocNote("");
            _tocChanges = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Tag = "toc-changes" };
            _tocStatusIcon = new Border();
            _tocStatusRow = new Grid();
            _tocStatusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _tocStatusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(_tocStatusText, 1);
            _tocStatusRow.Children.Add(_tocStatusText);
            _tocUpdate = Buttons.Text("Mettre à jour la table", "Refaire la table d'après les pages du livre telles qu'elles sont maintenant", Buttons.Bar, Buttons.Look.Primary);
            _tocUpdate.Tag = "toc-update";
            _tocUpdate.Margin = new Thickness(0, 8, 0, 0);
            _tocUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            _tocUpdate.Click += delegate { if (_tocPanelItem != null) RebuildToc(_tocPanelItem); };
            var status = new StackPanel();
            status.Children.Add(_tocStatusRow);
            status.Children.Add(_tocStatusHint);
            status.Children.Add(_tocChanges);
            status.Children.Add(_tocUpdate);
            _tocStatusBox = new Border
            {
                BorderThickness = new Thickness(3, 0, 0, 0),
                BorderBrush = Chrome.Ok,
                Background = Chrome.CardBg,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 12, 0, 0),
                Child = status
            };
            panel.Children.Add(_tocStatusBox);
            var auto = TocCheck(panel, "toc-auto", "Mettre à jour automatiquement", settings.Auto,
                "Cochée : la table se refait toute seule dès qu'une page bouge, qu'un écrit arrive, part ou change de nom. Décochée : elle reste telle quelle, ce panneau signale ce qui a changé et le bouton la refait. Dans les deux cas elle est refaite avant un export ou une impression",
                delegate(TocSettings now, bool value) { now.Auto = value; });
            auto.Margin = new Thickness(0, 8, 0, 0);

            // — Le titre de la page.
            var heading = TocSection(panel, "Titre");
            var title = new TextBox { Tag = "toc-title", Text = settings.Title, Watermark = "Pas de titre", [ToolTip.TipProperty] = "Le titre en tête de la page — vide, la table commence sans titre" };
            title.TextChanged += delegate { ApplyToc(delegate(TocSettings now) { now.Title = title.Text ?? ""; }); };
            title.Margin = new Thickness(0, 6, 0, 0);
            heading.Children.Add(title);
            TocCheck(heading, "toc-title-caps", "En capitales", settings.TitleCaps, "Le titre de la page en capitales", delegate(TocSettings now, bool value) { now.TitleCaps = value; });
            TocFont(heading, "toc-title-font", "Police du titre", settings.TitleFont, settings.Font ?? inherited, "La police du titre de la page", delegate(TocSettings now, string value) { now.TitleFont = value; });
            TocSpin(heading, "toc-title-size", "Taille (pt)", Math.Round(settings.TitleSize * 0.75 * 2) / 2, 6, 72, 0.5, "La taille du titre, en points",
                delegate(TocSettings now, double value) { now.TitleSize = value / 0.75; });

            // — Les lignes.
            var format = TocSection(panel, "Lignes");
            TocFont(format, "toc-font", "Police", settings.Font, inherited, "La police des lignes de la table", delegate(TocSettings now, string value) { now.Font = value; });
            TocSpin(format, "toc-size", "Taille (pt)", Math.Round(settings.Size * 0.75 * 2) / 2, 5, 36, 0.5, "La taille des lignes, en points",
                delegate(TocSettings now, double value) { now.Size = value / 0.75; });
            TocSpin(format, "toc-leading", "Interligne (%)", Math.Round(settings.Leading), 80, 300, 5, "La hauteur d'une ligne, en pourcentage de la taille — elle compte quand un titre long tient sur deux lignes",
                delegate(TocSettings now, double value) { now.Leading = value; });
            TocSpin(format, "toc-gap", "Espace entre les lignes (pt)", Math.Round(settings.Gap * 0.75 * 2) / 2, 0, 72, 0.5, "Le blanc entre deux lignes de la table, en points",
                delegate(TocSettings now, double value) { now.Gap = value / 0.75; });
            TocCheck(format, "toc-bold", "Titres en gras", settings.Bold, "Les titres des écrits en gras — le numéro de page reste maigre", delegate(TocSettings now, bool value) { now.Bold = value; });

            // — Le signe entre un titre et sa page.
            var leader = TocSection(panel, "Entre le titre et la page");
            var names = new List<string>();
            foreach (var each in TocSettings.Leaders) names.Add(TocSettings.LeaderName(each));
            var combo = new ComboBox
            {
                Tag = "toc-leader",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 6, 0, 0),
                ItemsSource = names,
                SelectedIndex = Math.Max(0, Array.IndexOf(TocSettings.Leaders, settings.Leader)),
                [ToolTip.TipProperty] = "Ce qui relie le titre d'un écrit à son numéro de page — le numéro se cale au bord droit, sauf « page après le titre »"
            };
            combo.SelectionChanged += delegate
            {
                if (combo.SelectedIndex < 0) return;
                var chosen = TocSettings.Leaders[combo.SelectedIndex];
                ApplyToc(delegate(TocSettings now) { now.Leader = chosen; });
            };
            leader.Children.Add(combo);

            // — Ce qui y figure.
            var content = TocSection(panel, "Contenu");
            TocCheck(content, "toc-parts", "Afficher les parties", settings.ShowParts,
                "Les dossiers du livre (ses parties) deviennent des intertitres de la table, leurs écrits en retrait dessous",
                delegate(TocSettings now, bool value) { now.ShowParts = value; });
            content.Children.Add(TocNote("Décochez un écrit pour le retirer de la table — c'est le réglage « Afficher dans la table des matières » de son chapitrage"));
            var all = Buttons.Text("Tout cocher", "Tous les écrits du livre figurent dans la table", Buttons.Bar, Buttons.Look.Outline);
            all.Tag = "toc-all";
            all.Click += delegate { SetAllInToc(true); };
            var none = Buttons.Text("Tout décocher", "Aucun écrit du livre ne figure dans la table", Buttons.Bar, Buttons.Look.Outline);
            none.Tag = "toc-none";
            none.Margin = new Thickness(6, 0, 0, 0);
            none.Click += delegate { SetAllInToc(false); };
            var both = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
            both.Children.Add(all);
            both.Children.Add(none);
            content.Children.Add(both);
            _tocContents = new StackPanel { Tag = "toc-contents" };
            content.Children.Add(_tocContents);
            _tocContentsKey = null;
            RefreshTocContents(toc, true);
            return panel;
        }

        /// <summary>Les écrits du livre que la table peut lister, dans l'ordre des pages (la table elle-même n'en est pas).</summary>
        private static List<BinderItem> TocCandidates(BinderItem toc)
        {
            var texts = new List<BinderItem>();
            var book = toc == null ? null : toc.EnclosingBook();
            if (book == null) return texts;
            var flow = new List<BinderItem>();
            BookFlow.Texts(book, flow);
            foreach (var text in flow)
                if (!text.IsToc) texts.Add(text);
            return texts;
        }

        /// <summary>La liste à cocher des écrits : rebâtie quand le livre a changé (un écrit de plus, de moins, renommé, déplacé, coché ailleurs).</summary>
        private void RefreshTocContents(BinderItem toc, bool force)
        {
            if (_tocContents == null) return;
            var book = toc.EnclosingBook();
            var texts = TocCandidates(toc);
            var key = new System.Text.StringBuilder();
            foreach (var text in texts)
                key.Append(text.Id).Append(text.OffToc ? '0' : '1').Append(text.Parent == book ? '.' : '>').Append(text.Title).Append('\u0001');
            if (!force && key.ToString() == _tocContentsKey) return;
            _tocContentsKey = key.ToString();
            var syncing = _tocSyncing;
            _tocSyncing = true;
            try
            {
                _tocContents.Children.Clear();
                BinderItem folder = null;
                foreach (var text in texts)
                {
                    var parent = text.Parent != null && text.Parent != book && text.Parent.Kind == ItemKind.Folder ? text.Parent : null;
                    if (parent != folder)
                    {
                        folder = parent;
                        if (folder != null)
                            _tocContents.Children.Add(new TextBlock { Text = folder.Title, Foreground = Chrome.SoftText, FontSize = 11, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                    }
                    var each = text;
                    var box = new CheckBox
                    {
                        Tag = "toc-item-" + text.Id,
                        IsChecked = !text.OffToc,
                        Margin = new Thickness(folder != null ? 12 : 0, 0, 0, 0),
                        Content = new TextBlock { Text = string.IsNullOrWhiteSpace(text.Title) ? "(sans titre)" : text.Title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }
                    };
                    box.IsCheckedChanged += delegate { SetInToc(each, box.IsChecked == true); };
                    _tocContents.Children.Add(box);
                }
                if (texts.Count == 0) _tocContents.Children.Add(TocNote("Ce livre n'a pas encore d'écrit"));
            }
            finally { _tocSyncing = syncing; }
        }

        /// <summary>« Tout cocher » / « Tout décocher » : tous les écrits du livre d'un coup, en un seul cran d'annulation.</summary>
        private void SetAllInToc(bool listed)
        {
            var toc = _tocPanelItem;
            if (toc == null) return;
            var changed = TocCandidates(toc).FindAll(delegate(BinderItem text) { return text.OffToc == listed; });
            if (changed.Count == 0) return;
            var shell = this;
            _history.Run(new DelegateAction(
                delegate { foreach (var text in changed) text.OffToc = !listed; shell.ChapteringChanged(changed[0]); shell.TocContentChanged(toc); },
                delegate { foreach (var text in changed) text.OffToc = listed; shell.ChapteringChanged(changed[0]); shell.TocContentChanged(toc); }));
        }
    }
}
