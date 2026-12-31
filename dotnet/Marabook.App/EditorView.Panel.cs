using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LE PANNEAU DE CORRECTION du rail (2.2.0, lot 2). Trois niveaux et leur compte ; un bandeau pour
    /// les noms inconnus, mis de côté ; un groupe par ligne (un mot, une règle), UNE fiche ouverte ; deux
    /// gestes — « Corriger » et « Ignorer » (les autres portées sous « ⋮ ») ; en pied, ce qui a été corrigé et écarté. Corriger ou écarter
    /// ouvre la fiche suivante et fait défiler le texte.
    ///
    /// Le regroupement vit dans le cœur (ProofGroups) ; ici, on ne fait que l'afficher. La liste est
    /// VIRTUALISÉE : pas de plafond, la dernière alerte est accessible.</summary>
    public partial class EditorView
    {
        private ProofLevel _panelLevel = ProofLevel.Fault;
        private string _panelOpenKey;
        private int _panelOpenIndex;
        private ProofGrouping _grouping = new ProofGrouping();
        private ItemsControl _panelList;
        private ScrollViewer _panelScroll;
        private readonly ToggleButton[] _levelTabs = new ToggleButton[3];
        private readonly TextBlock[] _levelCounts = new TextBlock[3];
        private Border _namesBanner;
        private TextBlock _namesText, _panelEmpty, _panelFoot;
        private ContentControl _panelStatus;
        private Control _panelPrimary; // le bouton principal de la fiche ouverte : il reprend le clavier après une reconstruction
        private string _panelSignature;
        // « Plus tard » : pour l'écrit et la session.
        private readonly HashSet<BinderItem> _namesLater = new HashSet<BinderItem>();
        // Corrigées et écartées, par écrit, pendant la session.
        private readonly Dictionary<BinderItem, int[]> _panelTally = new Dictionary<BinderItem, int[]>();
        // Le parcours : après un geste, la fiche suivante s'ouvre à la passe d'après.
        private int _checkRuns, _advanceRun = -1, _advanceParagraph, _advanceOffset;
        private bool _advanceFocus;

        private static readonly ProofLevel[] PanelLevels = { ProofLevel.Fault, ProofLevel.Verify, ProofLevel.Style };
        private static readonly string[] PanelLevelNames = { "Fautes", "À vérifier", "Style" };

        /// <summary>« Les passer en revue » : la coquille ouvre la revue des noms inconnus.</summary>
        public Action UnknownNamesRequested;
        /// <summary>« Voir tout le livre » : la coquille ouvre la page Correction.</summary>
        public Action WholeBookRequested;

        // ---- sonde
        internal ProofGrouping GroupingForProbe { get { return _grouping; } }
        internal ProofLevel PanelLevelForProbe { get { return _panelLevel; } }
        internal void SetPanelLevelForProbe(ProofLevel level) { SetPanelLevel(level); }
        internal void OpenGroupForProbe(ProofGroup group, int index) { OpenGroup(group, index, false); }
        internal string PanelOpenKeyForProbe { get { return _panelOpenKey; } }
        internal int PanelOpenIndexForProbe { get { return _panelOpenIndex; } }
        internal string PanelFootForProbe { get { return _panelFoot == null ? null : _panelFoot.Text; } }
        internal string PanelEmptyForProbe { get { return _panelEmpty != null && _panelEmpty.IsVisible ? _panelEmpty.Text : null; } }
        internal bool NamesBannerShownForProbe { get { return _namesBanner != null && _namesBanner.IsVisible; } }
        internal string NamesBannerTextForProbe { get { return _namesText == null ? null : _namesText.Inlines.Text ?? ""; } }
        internal string LevelCountForProbe(ProofLevel level) { return _levelCounts[Array.IndexOf(PanelLevels, level)].Text; }
        internal void FixOpenForProbe() { var f = OpenFinding(); if (f != null) FixOne(f, FirstFix(f)); }
        internal void FixAllOpenForProbe() { var g = OpenGroupNow(); if (g != null) FixAll(g); }
        internal List<DismissChoice> DismissChoicesForProbe(Finding finding) { return DismissChoicesOf(finding); }
        internal ScrollViewer PanelScrollForProbe { get { return _panelScroll; } }
        internal Control PanelPrimaryForProbe { get { return _panelPrimary; } }
        internal void RefreshPanelForProbe() { RefreshPanel(true); }
        internal Control FindingRowForProbe(Finding finding)
        {
            var group = _grouping.GroupOf(finding) ?? new ProofGroup { Key = "sonde", Title = finding.Word, Level = finding.Level, Findings = new List<Finding> { finding } };
            return BuildOpenCard(group, finding);
        }

        /// <summary>Les boutons de Marabook ne prennent pas le clavier (il reste au texte). Ceux du panneau, si :
        /// tout le panneau se parcourt à la tabulation, et « Corriger » s'actionne à l'Entrée.</summary>
        private static void Keyed(Control button)
        {
            button.Focusable = true;
            button.IsTabStop = true;
        }

        private void BuildCorrectionBar()
        {
            _corrBar = new Border
            {
                [!Border.BackgroundProperty] = Skin.SidePanelBinding,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(12, 10, 12, 8)
            };
            var panel = new DockPanel();

            // — L'en-tête : le titre, la portée, les réglages.
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var settings = Buttons.Icon("gear-six-bold", "Réglages de correction", Buttons.Compact, Buttons.Look.Calm);
            settings.Tag = "corr-options";
            Keyed(settings);
            settings.Click += delegate { if (CorrectionSettingsRequested != null) CorrectionSettingsRequested(); };
            DockPanel.SetDock(settings, Dock.Right);
            head.Children.Add(settings);
            var scope = Buttons.Text("Cet écrit ▾", "Le panneau montre l'écrit ouvert", Buttons.Compact, Buttons.Look.Outline);
            scope.Tag = "corr-scope";
            Keyed(scope);
            scope.Margin = new Thickness(0, 0, 4, 0);
            var scopeMenu = new ContextMenu();
            var here = new MenuItem { Header = "Cet écrit", Icon = Icons.Check(12, Chrome.Ink) };
            var book = new MenuItem { Header = "Tout le livre" };
            book.Click += delegate { if (WholeBookRequested != null) WholeBookRequested(); };
            scopeMenu.Items.Add(here);
            scopeMenu.Items.Add(book);
            scope.Click += delegate { scopeMenu.Open(scope); };
            DockPanel.SetDock(scope, Dock.Right);
            head.Children.Add(scope);
            head.Children.Add(new TextBlock { Text = "Correction", Foreground = Chrome.Ink, FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(head, Dock.Top);
            panel.Children.Add(head);

            // — Les trois niveaux, avec leur compte.
            var tabs = new UniformGrid { Columns = 3 };
            for (var i = 0; i < PanelLevels.Length; i++)
            {
                var level = PanelLevels[i];
                _levelCounts[i] = new TextBlock { Text = "0", FontSize = 17, FontWeight = FontWeight.Bold, Foreground = ProofLevels.Brush(level), HorizontalAlignment = HorizontalAlignment.Center };
                var content = new StackPanel();
                content.Children.Add(_levelCounts[i]);
                content.Children.Add(new TextBlock { Text = PanelLevelNames[i], FontSize = 12, Foreground = Chrome.Ink, HorizontalAlignment = HorizontalAlignment.Center });
                var tab = Buttons.TextToggle(PanelLevelNames[i], null, 50, Buttons.Look.Outline);
                tab.Content = content;
                tab.HorizontalAlignment = HorizontalAlignment.Stretch;
                tab.HorizontalContentAlignment = HorizontalAlignment.Center;
                tab.Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0);
                tab.Tag = "corr-level-" + level;
                Keyed(tab);
                tab.Click += delegate { SetPanelLevel(level); };
                _levelTabs[i] = tab;
                tabs.Children.Add(tab);
            }
            DockPanel.SetDock(tabs, Dock.Top);
            panel.Children.Add(tabs);
            var rule = new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 8, 0, 6) };
            DockPanel.SetDock(rule, Dock.Top);
            panel.Children.Add(rule);

            // — L'état de Grammalecte, discret.
            _panelStatus = new ContentControl();
            DockPanel.SetDock(_panelStatus, Dock.Top);
            panel.Children.Add(_panelStatus);

            // — Le bandeau des noms inconnus.
            _namesText = new TextBlock { Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            var review = Buttons.Text("Les passer en revue", "Voir ces noms d'un coup, et les enseigner au dictionnaire du projet", Buttons.Compact, Buttons.Look.Primary);
            review.Tag = "corr-names-review";
            Keyed(review);
            review.Click += delegate { if (UnknownNamesRequested != null) UnknownNamesRequested(); };
            var later = Buttons.Text("Plus tard", "Replier ce bandeau pour cet écrit, jusqu'à la fermeture", Buttons.Compact, Buttons.Look.Calm);
            later.Tag = "corr-names-later";
            Keyed(later);
            later.Margin = new Thickness(6, 0, 0, 0);
            later.Click += delegate { if (_item != null) _namesLater.Add(_item); RefreshPanel(true); };
            var bannerButtons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            bannerButtons.Children.Add(review);
            bannerButtons.Children.Add(later);
            var bannerBody = new StackPanel();
            bannerBody.Children.Add(_namesText);
            bannerBody.Children.Add(bannerButtons);
            _namesBanner = new Border
            {
                Background = Chrome.AccentTint, BorderBrush = Chrome.AccentSoft, BorderThickness = new Thickness(1), CornerRadius = Skin.Corner(8),
                Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8), Child = bannerBody, IsVisible = false, Tag = "corr-names"
            };
            DockPanel.SetDock(_namesBanner, Dock.Top);
            panel.Children.Add(_namesBanner);

            // — Le pied : ce qui a été fait, et le chemin vers le livre.
            // Deux lignes : dans un rail étroit, le compte et le lien ne tiennent pas côte à côte.
            var foot = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var whole = Buttons.Text("Voir tout le livre", "Ouvrir la page Correction : tout le livre d'un coup", Buttons.Compact, Buttons.Look.Calm);
            whole.Tag = "corr-whole-book";
            Keyed(whole);
            whole.Click += delegate { if (WholeBookRequested != null) WholeBookRequested(); };
            whole.HorizontalAlignment = HorizontalAlignment.Right;
            _panelFoot = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Tag = "corr-foot" };
            foot.Children.Add(_panelFoot);
            foot.Children.Add(whole);
            var footRule = new Border { Height = 1, Background = Chrome.Border };
            DockPanel.SetDock(foot, Dock.Bottom);
            DockPanel.SetDock(footRule, Dock.Bottom);
            panel.Children.Add(foot);
            panel.Children.Add(footRule);

            // — Les groupes : une liste virtualisée, sans plafond.
            _panelEmpty = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4, 0, 6), IsVisible = false, Tag = "corr-empty" };
            DockPanel.SetDock(_panelEmpty, Dock.Top);
            panel.Children.Add(_panelEmpty);
            _panelList = new ItemsControl
            {
                Tag = "corr-groups",
                ItemsPanel = new FuncTemplate<Panel>(delegate { return new VirtualizingStackPanel(); }),
                ItemTemplate = new FuncDataTemplate<ProofGroup>(delegate(ProofGroup group, INameScope scope2) { return BuildGroupCard(group); }, false)
            };
            _panelScroll = new ScrollViewer
            {
                [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _panelList
            };
            panel.Children.Add(_panelScroll);
            _corrBar.Child = panel;
            // Le clavier dans le panneau : annuler et rétablir valent comme dans le texte ; Échap y retourne.
            _corrBar.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (!ComposedActive) return;
                var control = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
                if (control && e.Key == Key.Z && (e.KeyModifiers & KeyModifiers.Shift) == 0) { _composed.Undo(); e.Handled = true; }
                else if (control && (e.Key == Key.Y || (e.Key == Key.Z && (e.KeyModifiers & KeyModifiers.Shift) != 0))) { _composed.Redo(); e.Handled = true; }
                else if (e.Key == Key.Escape) { _composed.Focus(); e.Handled = true; }
            };
        }

        // ---- reconstruire ------------------------------------------------------------------------------------

        private void RebuildCorrectionPanel()
        {
            var changed = FindingsChanged;
            if (changed != null) changed();
            _grouping = ProofGroups.Build(_findings, _item == null ? null : _item.Document);
            if (_panelList == null) return;
            // Le parcours : le geste d'avant attendait cette passe pour ouvrir la fiche suivante.
            if (_advanceRun >= 0 && _checkRuns > _advanceRun)
            {
                _advanceRun = -1;
                var next = ProofGroups.Next(_grouping.FindingsAt(_panelLevel), _advanceParagraph, _advanceOffset, 1);
                var group = next == null ? null : _grouping.GroupOf(next);
                if (group != null)
                {
                    _panelOpenKey = group.Key;
                    _panelOpenIndex = group.Findings.IndexOf(next);
                    if (ComposedActive) _composed.ShowFinding(next);
                }
                else _panelOpenKey = null;
                RefreshPanel(true);
                if (_advanceFocus) FocusPrimary();
                return;
            }
            RefreshPanel(false);
        }

        private List<ProofGroup> ShownGroups() { return _grouping.At(_panelLevel); }

        private ProofGroup OpenGroupNow()
        {
            if (_panelOpenKey == null) return null;
            foreach (var group in ShownGroups()) if (group.Key == _panelOpenKey) return group;
            return null;
        }

        private Finding OpenFinding()
        {
            var group = OpenGroupNow();
            if (group == null || group.Count == 0) return null;
            if (_panelOpenIndex >= group.Count) _panelOpenIndex = group.Count - 1;
            if (_panelOpenIndex < 0) _panelOpenIndex = 0;
            return group.Findings[_panelOpenIndex];
        }

        /// <summary>Met le panneau à jour. Si rien de ce qu'il montre n'a changé (une réponse de Grammalecte
        /// pour un autre niveau, une passe sans effet), la liste n'est PAS refaite : la fiche ouverte ne se
        /// referme pas, ne bouge pas, garde le clavier. Refaite, elle retrouve sa place et son clavier.</summary>
        private void RefreshPanel(bool force)
        {
            if (_panelList == null) return;
            for (var i = 0; i < PanelLevels.Length; i++)
            {
                _levelCounts[i].Text = _grouping.CountAt(PanelLevels[i]).ToString();
                _levelTabs[i].IsChecked = PanelLevels[i] == _panelLevel;
            }
            _panelStatus.Content = BuildGrammarStatusLine();
            var names = _grouping.Names;
            _namesBanner.IsVisible = names > 0 && (_item == null || !_namesLater.Contains(_item));
            if (_namesBanner.IsVisible)
            {
                _namesText.Inlines.Clear();
                _namesText.Inlines.Add(new Run { Text = names == 1 ? "1 nom inconnu" : names + " noms inconnus", FontWeight = FontWeight.Bold });
                var alerts = _grouping.NameFindings.Count;
                _namesText.Inlines.Add(new Run
                {
                    Text = names == 1 ? (alerts == 1 ? " fait 1 alerte à lui seul. Elle est mise de côté." : " fait " + alerts + " alertes à lui seul. Elles sont mises de côté.")
                        : " font " + alerts + " alertes à eux seuls. Elles sont mises de côté."
                });
            }
            int[] tally;
            if (_item == null || !_panelTally.TryGetValue(_item, out tally)) tally = new int[2];
            _panelFoot.Text = (tally[0] == 1 ? "1 corrigée" : tally[0] + " corrigées") + ", " + (tally[1] == 1 ? "1 écartée" : tally[1] + " écartées");

            var groups = ShownGroups();
            if (OpenGroupNow() == null) _panelOpenKey = null;
            var open = OpenFinding();
            var signature = new System.Text.StringBuilder();
            signature.Append((int)_panelLevel).Append('|').Append(_panelOpenKey).Append('|').Append(_panelOpenIndex).Append('|');
            if (open != null) signature.Append(open.ParagraphIndex).Append(':').Append(open.Start).Append(':').Append(SuggestionsFor(open, 3, false).Count).Append('|');
            foreach (var group in groups) signature.Append(group.Key).Append('×').Append(group.Count).Append(';');
            var text = signature.ToString();
            if (!force && text == _panelSignature) return;
            _panelSignature = text;

            _panelEmpty.IsVisible = groups.Count == 0;
            if (groups.Count == 0)
                _panelEmpty.Text = !Settings.AppSettings.ProofEnabled ? "La vérification est désactivée (bouton « Vérifier », onglet Correction)."
                    : Settings.AppSettings.EffectiveCorrection.NothingOn ? "Rien n'est relevé : toutes les familles sont à « Rien » dans les réglages de correction."
                    : "Plus rien à relever à ce niveau.";

            // La place et le clavier de la fiche ouverte survivent à la reconstruction.
            var hadFocus = PanelHasFocus();
            var offset = _panelScroll.Offset;
            var before = OpenCardTop();
            _panelPrimary = null;
            _panelList.ItemsSource = groups;
            if (before.HasValue || hadFocus || offset.Y > 0)
            {
                _panelScroll.UpdateLayout();
                _panelScroll.Offset = offset;
                _panelScroll.UpdateLayout();
                var after = OpenCardTop();
                if (before.HasValue && after.HasValue && Math.Abs(after.Value - before.Value) > 0.5)
                    _panelScroll.Offset = new Vector(offset.X, Math.Max(0, _panelScroll.Offset.Y + after.Value - before.Value));
                if (hadFocus) FocusPrimary();
            }
        }

        private bool PanelHasFocus()
        {
            var top = TopLevel.GetTopLevel(_corrBar);
            var focused = top == null || top.FocusManager == null ? null : top.FocusManager.GetFocusedElement() as Visual;
            return focused != null && (ReferenceEquals(focused, _corrBar) || _corrBar.IsVisualAncestorOf(focused));
        }

        private void FocusPrimary()
        {
            Dispatcher.UIThread.Post(delegate
            {
                var target = _panelPrimary;
                if (target != null && target.IsEffectivelyVisible) target.Focus();
            }, DispatcherPriority.Input);
        }

        /// <summary>L'ordonnée de la fiche ouverte dans la zone visible du panneau, si elle est réalisée.</summary>
        private double? OpenCardTop()
        {
            if (_panelOpenKey == null || _panelList == null) return null;
            foreach (var visual in _panelList.GetVisualDescendants())
            {
                var card = visual as Border;
                if (card == null || !"corr-open".Equals(card.Tag)) continue;
                var point = card.TranslatePoint(new Point(0, 0), _panelScroll);
                return point.HasValue ? point.Value.Y : (double?)null;
            }
            return null;
        }

        private void SetPanelLevel(ProofLevel level)
        {
            if (_panelLevel != level)
            {
                _panelLevel = level;
                _panelOpenKey = null;
                if (_panelScroll != null) _panelScroll.Offset = new Vector(0, 0);
            }
            RefreshPanel(true);
        }

        private void OpenGroup(ProofGroup group, int index, bool focus)
        {
            _panelOpenKey = group.Key;
            _panelOpenIndex = Math.Max(0, Math.Min(index, group.Count - 1));
            if (ComposedActive && group.Count > 0) _composed.ShowFinding(group.Findings[_panelOpenIndex]);
            RefreshPanel(true);
            if (focus) FocusPrimary();
        }

        // ---- les fiches --------------------------------------------------------------------------------------

        private Control BuildGroupCard(ProofGroup group)
        {
            if (group == null) return new Border();
            if (group.Key == _panelOpenKey)
            {
                if (_panelOpenIndex >= group.Count) _panelOpenIndex = group.Count - 1;
                return BuildOpenCard(group, group.Findings[Math.Max(0, _panelOpenIndex)]);
            }
            var row = new DockPanel();
            if (group.Count > 1)
            {
                var count = new TextBlock { Text = "× " + group.Count, Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(count, Dock.Right);
                row.Children.Add(count);
            }
            row.Children.Add(new TextBlock { Text = group.Title, Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var closed = new Button
            {
                Content = row,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Chrome.CardBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(8),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 6),
                Tag = "corr-group"
            };
            Avalonia.Automation.AutomationProperties.SetName(closed, group.Title + (group.Count > 1 ? ", " + group.Count + " passages" : ""));
            ToolTip.SetTip(closed, Ui.WrappedTip(group.Title));
            closed.Click += delegate { OpenGroup(group, 0, true); };
            return closed;
        }

        private string FirstFix(Finding finding)
        {
            var suggestions = SuggestionsFor(finding, 3, true);
            if (suggestions.Count == 0) return null;
            return finding.Suggests == SuggestionSource.Synonyms ? Correction.Typography.KeepCase(finding.Word, suggestions[0]) : suggestions[0];
        }

        /// <summary>La correction d'un passage pour « Corriger les N ». Un groupe d'orthographe est UN mot, à la
        /// capitale près : la proposition du dictionnaire pour l'un vaut pour tous (le dictionnaire n'a peut-être
        /// encore répondu que pour la graphie ouverte). La capitale de chaque passage est rendue à l'application.</summary>
        private string FixForAll(Finding finding)
        {
            var suggestions = SuggestionsFor(finding, 1, false);
            if (suggestions.Count > 0) return suggestions[0];
            if (finding.Category != FindingCategory.Spelling) return null;
            var group = _grouping.GroupOf(finding);
            if (group == null) return null;
            foreach (var other in group.Findings)
            {
                var known = SuggestionsFor(other, 1, false);
                if (known.Count == 0) continue;
                var fix = known[0];
                // Proposée pour « Jardinnier », posée sur « jardinnier » : sans la capitale de l'autre passage.
                if (char.IsUpper(other.Word[0]) && !char.IsUpper(finding.Word[0]) && char.IsUpper(fix[0])) fix = char.ToLowerInvariant(fix[0]) + fix.Substring(1);
                return fix;
            }
            return null;
        }

        private Control BuildOpenCard(ProofGroup group, Finding finding)
        {
            var body = new StackPanel();
            var head = new DockPanel();
            if (group.Count > 1)
            {
                var count = new TextBlock { Text = "× " + group.Count, Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(count, Dock.Right);
                head.Children.Add(count);
            }
            head.Children.Add(new TextBlock { Text = group.Title, Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            body.Children.Add(head);
            if (!string.IsNullOrWhiteSpace(finding.Message))
            {
                var message = new TextBlock { Text = finding.Message, Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0), Tag = "corr-message" };
                if (!string.IsNullOrEmpty(finding.Detail)) ToolTip.SetTip(message, Ui.WrappedTip(finding.Detail));
                body.Children.Add(message);
            }

            // Le passage : ce qui part, barré ; ce qui vient, en gras.
            var suggestions = SuggestionsFor(finding, 3, true);
            var synonyms = finding.Suggests == SuggestionSource.Synonyms;
            var fix = suggestions.Count == 0 ? null : synonyms ? Correction.Typography.KeepCase(finding.Word, suggestions[0]) : suggestions[0];
            body.Children.Add(BuildPassage(finding, fix));

            if (group.Count > 1)
            {
                var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                var index = group.Findings.IndexOf(finding);
                var previous = Buttons.Icon("caret-left-bold", "Passage précédent de ce groupe", Buttons.Compact, Buttons.Look.Calm);
                previous.Tag = "corr-occurrence-previous";
                Keyed(previous);
                previous.Click += delegate { OpenGroup(group, (index - 1 + group.Count) % group.Count, false); };
                var next = Buttons.Icon("caret-right-bold", "Passage suivant de ce groupe", Buttons.Compact, Buttons.Look.Calm);
                next.Tag = "corr-occurrence-next";
                Keyed(next);
                next.Click += delegate { OpenGroup(group, (index + 1) % group.Count, false); };
                nav.Children.Add(previous);
                nav.Children.Add(new TextBlock { Text = (index + 1) + " sur " + group.Count, Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) });
                nav.Children.Add(next);
                body.Children.Add(nav);
            }

            var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Control primary = null;
            if (fix != null)
            {
                var unseen = Ui.UnseenSuggestion(fix);
                var correct = Buttons.Text("Corriger", unseen != null ? "Corriger : " + unseen : "Remplacer par « " + fix + " »", Buttons.Compact, Buttons.Look.Primary);
                correct.Tag = "corr-fix";
                Keyed(correct);
                correct.Margin = new Thickness(0, 0, 6, 4);
                correct.Click += delegate { FixOne(finding, fix); };
                actions.Children.Add(correct);
                primary = correct;
                // Les autres propositions, quand il y en a : un clic les pose à la place.
                for (var i = 1; i < suggestions.Count && i < 3; i++)
                {
                    var other = synonyms ? Correction.Typography.KeepCase(finding.Word, suggestions[i]) : suggestions[i];
                    var shown = Ui.UnseenSuggestion(other);
                    var alternative = Buttons.Text(shown != null ? "✓" : other, shown != null ? "Corriger : " + shown : "Remplacer par « " + other + " »", Buttons.Compact, Buttons.Look.Outline);
                    alternative.Tag = "corr-fix-other";
                    Keyed(alternative);
                    alternative.Margin = new Thickness(0, 0, 6, 4);
                    alternative.Click += delegate { FixOne(finding, other); };
                    actions.Children.Add(alternative);
                }
                if (ProofGroups.CanFixAll(group, FixForAll))
                {
                    var all = Buttons.Text("Corriger les " + group.Count, "Corriger les " + group.Count + " passages ; une seule annulation défait tout", Buttons.Compact, Buttons.Look.Outline);
                    all.Tag = "corr-fix-all";
                    Keyed(all);
                    all.Margin = new Thickness(0, 0, 6, 4);
                    all.Click += delegate { FixAll(group); };
                    actions.Children.Add(all);
                }
            }
            // « Ignorer » (31/12/2026, Rémi) : le geste courant — ce passage seulement — en bouton ; les autres
            // portées (cet écrit, le projet, la règle, le dictionnaire) sous « ⋮ », plus de menu déroulant.
            var dismiss = Buttons.Text("Ignorer", "Ne plus relever ce passage", Buttons.Compact, Buttons.Look.Outline);
            dismiss.Tag = "corr-dismiss";
            Keyed(dismiss);
            dismiss.Margin = new Thickness(0, 0, 2, 4);
            dismiss.Click += delegate
            {
                var choices = DismissChoicesOf(finding);
                if (choices.Count > 0 && choices[0].Run != null) choices[0].Run();
            };
            actions.Children.Add(dismiss);
            if (DismissChoicesOf(finding).Count > 1)
            {
                var more = Buttons.Icon("dots-three-vertical-bold", "Ignorer plus largement", Buttons.Compact, Buttons.Look.Calm);
                more.Tag = "corr-more";
                Avalonia.Automation.AutomationProperties.SetName(more, "Autres façons d'ignorer");
                Keyed(more);
                more.Margin = new Thickness(0, 0, 0, 4);
                more.Click += delegate
                {
                    var menu = new ContextMenu();
                    var choices = DismissChoicesOf(finding);
                    for (var i = 1; i < choices.Count; i++) menu.Items.Add(ComposedView.DismissItem(choices[i], true));
                    menu.Open(more);
                };
                actions.Children.Add(more);
            }
            if (primary == null) primary = dismiss;
            body.Children.Add(actions);
            _panelPrimary = primary;

            var card = new Border
            {
                Child = body,
                Background = Chrome.CardBg,
                BorderBrush = Chrome.Accent,
                BorderThickness = new Thickness(1.5),
                CornerRadius = Skin.Corner(8),
                Padding = new Thickness(11, 9, 11, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Tag = "corr-open"
            };
            return card;
        }

        /// <summary>Le passage d'une alerte, avec un peu de son entourage : l'ancien texte barré, la correction en gras.</summary>
        private Control BuildPassage(Finding finding, string fix)
        {
            var block = new TextBlock { Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Tag = "corr-passage" };
            var text = ParagraphTextOf(finding);
            if (text == null || finding.Start < 0 || finding.End > text.Length || finding.Length <= 0)
            {
                block.Inlines.Add(new Run { Text = finding.Word });
                return block;
            }
            var from = Math.Max(0, finding.Start - 28);
            if (from > 0) { var space = text.IndexOf(' ', from); if (space >= 0 && space < finding.Start) from = space + 1; }
            var to = Math.Min(text.Length, finding.End + 28);
            if (to < text.Length) { var space = text.LastIndexOf(' ', to); if (space > finding.End) to = space; }
            block.Inlines.Add(new Run { Text = (from > 0 ? "… " : "") + text.Substring(from, finding.Start - from) });
            var old = text.Substring(finding.Start, finding.Length);
            if (fix != null)
            {
                block.Inlines.Add(new Run { Text = old, Foreground = Chrome.Danger, TextDecorations = TextDecorations.Strikethrough });
                var unseen = Ui.UnseenSuggestion(fix);
                block.Inlines.Add(new Run { Text = " " + (unseen != null ? "(" + unseen + ")" : fix), Foreground = Chrome.Ok, FontWeight = FontWeight.Bold });
            }
            else block.Inlines.Add(new Run { Text = old, Foreground = ProofLevels.Brush(finding.Level), FontWeight = FontWeight.Bold });
            block.Inlines.Add(new Run { Text = text.Substring(finding.End, to - finding.End) + (to < text.Length ? " …" : "") });
            return block;
        }

        // ---- les gestes --------------------------------------------------------------------------------------

        private void Tally(int index, int count)
        {
            if (_item == null || count <= 0) return;
            int[] tally;
            if (!_panelTally.TryGetValue(_item, out tally)) { tally = new int[2]; _panelTally[_item] = tally; }
            tally[index] += count;
        }

        /// <summary>Le geste est fait : à la prochaine passe, la fiche suivante s'ouvre.</summary>
        private void AdvanceFrom(Finding finding)
        {
            _advanceRun = _checkRuns;
            _advanceParagraph = finding.ParagraphIndex;
            _advanceOffset = finding.Start;
            _advanceFocus = PanelHasFocus();
            _panelSignature = null;
        }

        private void FixOne(Finding finding, string fix)
        {
            if (fix == null || !ComposedActive) return;
            Tally(0, 1);
            AdvanceFrom(finding);
            _composed.ApplySuggestion(finding, fix);
            RunCheck();
        }

        private void FixAll(ProofGroup group)
        {
            if (!ComposedActive || _item == null) return;
            var replacements = ProofGroups.Replacements(group, _item.Document, FixForAll);
            if (replacements.Count == 0) return;
            AdvanceFrom(replacements[replacements.Count - 1].ParagraphIndex == group.Findings[0].ParagraphIndex ? group.Findings[0] : group.Findings[0]);
            // Chaque passage corrigé d'un coup entre au carnet, comme s'il l'avait été un à un.
            var flat = ProofNotebook.Flat(_item.Document);
            if (_project != null && _item.Kind == ItemKind.Text)
                foreach (var replacement in replacements)
                {
                    if (Ui.UnseenSuggestion(replacement.Text) != null) continue;
                    var entry = ProofNotebook.Record(_project, _item, flat, replacement.ParagraphIndex, replacement.Start, replacement.Length, replacement.Text, group.Findings[0].RuleId, "");
                    if (entry != null) entry.Author = _project.AuthorOf(_item);
                }
            Tally(0, _composed.ApplyReplacements(replacements));
            RunCheck();
        }

        /// <summary>LES FAÇONS D'ÉCARTER une alerte — une seule liste, pour le panneau ET le clic droit dans le
        /// texte : les mêmes mots, dans le même ordre.</summary>
        private List<DismissChoice> DismissChoicesOf(Finding finding)
        {
            var choices = new List<DismissChoice>();
            choices.Add(new DismissChoice("Ici seulement", delegate { Dismiss(finding, delegate { IgnoreHere(finding); }); }));
            if (CheckerHost.ItemKey(finding) != null)
                choices.Add(new DismissChoice("Dans cet écrit", delegate { Dismiss(finding, delegate { IgnoreInItem(finding); }); }) { Long = "Ignorer dans cet écrit" });
            // Un indice de style ne propose pas d'écarter LE MOT dans le projet : cela tairait aussi son orthographe.
            if (finding.Word.Length > 0 && finding.CheckerId != "style")
                choices.Add(new DismissChoice("Dans tout le projet", delegate { Dismiss(finding, delegate { IgnoreInProject(finding); }); }) { Long = "Ignorer dans tout le projet" });
            // Une règle se tait ; « orthographe », « familier » et « néologisme » sont des vérificateurs entiers : ils se règlent, ils ne s'écartent pas.
            if (finding.RuleId.Length > 0 && finding.Category != FindingCategory.Spelling && finding.Category != FindingCategory.Familiar && finding.Category != FindingCategory.Neologism)
                choices.Add(new DismissChoice("Ne plus relever cette règle", delegate { Dismiss(finding, delegate { IgnoreRule(finding); }); }));
            if (finding.CheckerId == "spelling" && finding.Word.Length > 0)
            {
                var learn = new DismissChoice("Ajouter au dictionnaire", null);
                learn.Children.Add(new DismissChoice("De ce projet", delegate { AdvanceFrom(finding); var _ = LearnFinding(finding, true); }));
                learn.Children.Add(new DismissChoice("De tous les projets", delegate { AdvanceFrom(finding); var _ = LearnFinding(finding, false); }));
                choices.Add(learn);
            }
            return choices;
        }

        private void Dismiss(Finding finding, Action how)
        {
            var before = _findings.Count;
            AdvanceFrom(finding);
            how(); // relance la passe : la fiche suivante s'ouvre
            Tally(1, Math.Max(1, before - _findings.Count));
            RefreshPanel(true);
        }

        /// <summary>Alerte suivante ou précédente depuis le caret, AU NIVEAU CHOISI dans le panneau ; s'il n'y
        /// a rien à ce niveau, parmi toutes. Boucle en bout de course.</summary>
        private void NavigateFinding(int direction)
        {
            if (_findings.Count == 0 || !ComposedActive) return;
            int paragraph, offset;
            _composed.CaretLocation(out paragraph, out offset);
            var ordered = _grouping.FindingsAt(_panelLevel);
            if (ordered.Count == 0) ordered = _findings;
            var target = ProofGroups.Next(ordered, paragraph, direction > 0 ? offset + 1 : offset, direction);
            if (target == null) return;
            _composed.GoToFinding(target);
            var group = _grouping.GroupOf(target);
            if (group != null && group.Level == _panelLevel)
            {
                _panelOpenKey = group.Key;
                _panelOpenIndex = group.Findings.IndexOf(target);
                RefreshPanel(true);
            }
        }
    }
}
