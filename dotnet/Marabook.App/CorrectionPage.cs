using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Une ligne des « Écartés » : ce que l'auteur a tu, sa portée, et le geste qui le remet.</summary>
    public sealed class DismissedEntry
    {
        public const string ScopeHere = "Dans un passage";
        public const string ScopeItem = "Dans tout un écrit";
        public const string ScopeProject = "Dans ce projet";
        public const string ScopeEverywhere = "Dans tous les projets";
        public static readonly string[] Scopes = { ScopeHere, ScopeItem, ScopeProject, ScopeEverywhere };

        public string Scope = "";
        public string Label = "";
        public string Detail = "";
        public Action Restore;
    }

    /// <summary>LA PAGE « CORRECTION » (2.2.0, lot 5) : tout le livre d'un coup. Une colonne — Relevés, Noms
    /// inconnus, Écartés, et le lien vers les réglages — et, à droite, l'onglet choisi. L'analyse du livre
    /// tourne en fond (BookProof) : elle s'annule, dit où elle en est, et ne relit que les écrits modifiés.
    /// La page n'écrit dans le projet que sur un geste de l'auteur (enseigner, corriger, remettre).</summary>
    public class CorrectionPage : DockPanel
    {
        public const string TabFindings = "releves", TabNames = "noms", TabDismissed = "ecartes", TabSettings = "reglages";
        private const int MaxGroups = 200, MaxPassages = 60, MaxNames = 300;

        /// <summary>Les réglages de correction (lot 1), devenus un onglet de la page.</summary>
        public readonly CorrectionView Settings;

        // ---- ce que la coquille fournit
        /// <summary>Les écrits du livre, dans l'ordre de la Pile.</summary>
        public Func<List<BinderItem>> Texts;
        /// <summary>La chaîne de correction de l'analyse, bâtie sur le fil de l'interface.</summary>
        public Func<CheckerHost> BuildHost;
        public Func<StyleSheet> StyleSheetOf;
        /// <summary>La frappe en attente rejoint le document avant qu'on le lise.</summary>
        public Action Flush;
        public Action<BinderItem, BookAlert> OpenAlert;
        /// <summary>Ces mots rejoignent le dictionnaire du projet.</summary>
        public Action<IList<string>> Teach;
        /// <summary>Le texte de cet écrit a été remplacé : la coquille le recharge s'il est ouvert.</summary>
        public Action<BinderItem> ItemChanged;
        public Action<BinderItem, ProofSpot> RestoreSpot;
        /// <summary>Un écarté remis : (le projet a changé, les réglages ont changé).</summary>
        public Action<bool, bool> Restored;
        public Func<string, string> RuleName;

        private Project _project;
        private readonly BookProof _book = new BookProof();
        private List<BookAlert> _alerts;
        private List<UnknownName> _names = new List<UnknownName>();
        private List<BookAlert> _findings = new List<BookAlert>();
        private readonly HashSet<string> _toFix = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _checked = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _unchecked = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _openGroups = new HashSet<string>(StringComparer.Ordinal);
        private string _fixing; // le mot dont la correction est dépliée
        private CancellationTokenSource _run;
        private string _signature;
        private string _tab = TabFindings;
        private ProofLevel _level = ProofLevel.Fault;
        private int _textCount;
        private bool _interrupted;

        // Le dernier remplacement dans le livre, pour l'annuler d'un geste.
        private sealed class Undone { public BinderItem Item; public TextDocument Before; public string AfterStamp = ""; }
        private List<Undone> _lastReplace;
        private string _lastReplaceLabel;

        private readonly TextBlock _subtitle;
        private readonly Dictionary<string, Button> _nav = new Dictionary<string, Button>();
        private readonly Dictionary<string, TextBlock> _navCount = new Dictionary<string, TextBlock>();
        private readonly Border _progressRow;
        private readonly ProgressBar _progress;
        private readonly TextBlock _progressText;
        private readonly DockPanel _bookPane;
        private readonly TextBlock _title, _lead, _status, _foot;
        private readonly StackPanel _tools, _levels, _rows;
        private readonly Button _undo;
        private readonly ScrollViewer _scroll;

        // ---- sonde
        internal string TabForProbe { get { return _tab; } }
        internal bool RunningForProbe { get { return _run != null; } }
        internal long LastMsForProbe;
        internal int LastReusedForProbe, LastTextsForProbe;
        internal List<BookAlert> AlertsForProbe { get { return _alerts; } }
        internal List<UnknownName> NamesForProbe { get { return _names; } }
        internal List<BookAlert> FindingsForProbe { get { return _findings; } }
        internal string NavCountForProbe(string tab) { return _navCount[tab].Text; }
        internal string StatusForProbe { get { return _status.Text; } }
        internal string LeadForProbe { get { return _lead.Text; } }
        internal int RowsForProbe { get { return _rows.Children.Count; } }
        internal bool IsCheckedForProbe(UnknownName name) { return IsChecked(name); }
        internal void TeachCheckedForProbe() { TeachChecked(); }
        internal void TeachForProbe(UnknownName name) { TeachWords(new List<UnknownName> { name }); }
        internal void ToFixForProbe(UnknownName name) { MarkToFix(name); }
        internal int ReplaceForProbe(UnknownName name) { return ReplaceEverywhere(name); }
        internal bool UndoReplaceForProbe() { return UndoReplace(); }
        internal void CancelForProbe() { Cancel(); }
        internal void OpenFirstForProbe() { if (_findings.Count > 0 && OpenAlert != null) Open(_findings[0]); }
        internal bool RestoreFirstForProbe()
        {
            var entries = Dismissed();
            if (entries.Count == 0) return false;
            entries[0].Restore();
            return true;
        }

        public CorrectionPage(CorrectionView settings)
        {
            Settings = settings;
            Skin.Ground(this);
            Tag = "correction-book";

            // ---- la colonne
            var column = new DockPanel { Width = 236, Margin = new Thickness(0) };
            var bottom = new StackPanel { Margin = new Thickness(14, 0, 14, 16) };
            bottom.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 0, 0, 8) });
            var settingsLink = NavButton(TabSettings, "Réglages de correction", false);
            bottom.Children.Add(settingsLink);
            SetDock(bottom, Dock.Bottom);
            column.Children.Add(bottom);
            var top = new StackPanel { Margin = new Thickness(14, 20, 14, 0) };
            top.Children.Add(new TextBlock { Text = "Correction", FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, Margin = new Thickness(8, 0, 0, 2) });
            _subtitle = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(8, 0, 0, 14), TextWrapping = TextWrapping.Wrap, Tag = "book-subtitle" };
            top.Children.Add(_subtitle);
            top.Children.Add(NavButton(TabFindings, "Relevés", true));
            top.Children.Add(NavButton(TabNames, "Noms inconnus", true));
            top.Children.Add(NavButton(TabDismissed, "Écartés", true));
            column.Children.Add(top);
            var columnBorder = new Border { Child = column, BorderBrush = Chrome.Border, BorderThickness = new Thickness(0, 0, 1, 0) };
            Skin.Bar(columnBorder);
            SetDock(columnBorder, Dock.Left);
            Children.Add(columnBorder);

            // ---- les onglets du livre
            _bookPane = new DockPanel();
            var head = new DockPanel { Margin = new Thickness(28, 20, 28, 0) };
            _tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            SetDock(_tools, Dock.Right);
            head.Children.Add(_tools);
            var titles = new StackPanel();
            _title = new TextBlock { FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, Tag = "book-title" };
            _lead = new TextBlock { Foreground = Chrome.SoftText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 16, 0), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left, Tag = "book-lead" };
            titles.Children.Add(_title);
            titles.Children.Add(_lead);
            head.Children.Add(titles);
            SetDock(head, Dock.Top);
            _bookPane.Children.Add(head);

            _progress = new ProgressBar { Minimum = 0, Maximum = 1, Height = 6, MinWidth = 180, VerticalAlignment = VerticalAlignment.Center };
            _progressText = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0), Tag = "book-progress" };
            var cancel = Buttons.Text("Annuler", "Arrêter l'analyse ; ce qui est déjà lu est gardé", Buttons.Compact, Buttons.Look.Outline);
            cancel.Tag = "book-cancel";
            cancel.Click += delegate { Cancel(); };
            var progressLine = new StackPanel { Orientation = Orientation.Horizontal };
            progressLine.Children.Add(_progress);
            progressLine.Children.Add(_progressText);
            progressLine.Children.Add(cancel);
            _progressRow = new Border { Child = progressLine, Margin = new Thickness(28, 12, 28, 0), IsVisible = false };
            SetDock(_progressRow, Dock.Top);
            _bookPane.Children.Add(_progressRow);

            var statusLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, 10, 28, 0) };
            _status = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Tag = "book-status" };
            _undo = Buttons.Text("Annuler ce remplacement", "Rendre aux écrits le texte d'avant ce remplacement", Buttons.Compact, Buttons.Look.Outline);
            _undo.Tag = "book-undo";
            _undo.Margin = new Thickness(10, 0, 0, 0);
            _undo.IsVisible = false;
            _undo.Click += delegate { UndoReplace(); };
            statusLine.Children.Add(_status);
            statusLine.Children.Add(_undo);
            SetDock(statusLine, Dock.Top);
            _bookPane.Children.Add(statusLine);

            _levels = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, 12, 28, 0) };
            SetDock(_levels, Dock.Top);
            _bookPane.Children.Add(_levels);

            _foot = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28, 8, 28, 16), Tag = "book-foot" };
            SetDock(_foot, Dock.Bottom);
            _bookPane.Children.Add(_foot);

            _rows = new StackPanel { Tag = "book-rows" };
            var card = new Border
            {
                Background = Chrome.RaisedBg, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1), CornerRadius = Skin.Corner(8),
                Child = _rows, Margin = new Thickness(28, 12, 28, 8), VerticalAlignment = VerticalAlignment.Top
            };
            _scroll = new ScrollViewer { Content = card, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            _bookPane.Children.Add(_scroll);

            var content = new Panel();
            content.Children.Add(_bookPane);
            Settings.IsVisible = false;
            content.Children.Add(Settings);
            Children.Add(content);
            ShowTab(_tab, false);
        }

        private Button NavButton(string tab, string label, bool counted)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var text = new TextBlock { Text = label, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center };
            grid.Children.Add(text);
            var count = new TextBlock { Foreground = Chrome.SoftText, VerticalAlignment = VerticalAlignment.Center, Text = "" };
            Grid.SetColumn(count, 1);
            grid.Children.Add(count);
            var button = new Button
            {
                Content = grid, Tag = "book-nav-" + tab, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 1, 0, 1), CornerRadius = Skin.Corner(6)
            };
            Avalonia.Automation.AutomationProperties.SetName(button, label);
            button.Click += delegate { ShowTab(tab, true); };
            _nav[tab] = button;
            if (counted) _navCount[tab] = count;
            return button;
        }

        // ------------------------------------------------------------ ouverture, onglets

        /// <summary>La page s'ouvre sur le projet. Un autre projet : l'analyse en cours s'arrête, tout s'oublie.</summary>
        public void Load(Project project)
        {
            if (!ReferenceEquals(project, _project))
            {
                Cancel();
                _book.Invalidate();
                _alerts = null;
                _names = new List<UnknownName>();
                _findings = new List<BookAlert>();
                _toFix.Clear();
                _checked.Clear();
                _unchecked.Clear();
                _openGroups.Clear();
                _lastReplace = null;
                _signature = null;
                _fixing = null;
            }
            _project = project;
            Settings.Load(project);
            ShowTab(_tab, true);
        }

        /// <summary>La page se cache (un autre écran) : l'analyse continue en fond, elle ne gêne pas la frappe.
        /// Fermer le projet ou Marabook : Stop().</summary>
        public void Stop()
        {
            Cancel();
        }

        public void ShowTab(string tab) { ShowTab(tab, true); }

        internal void ShowTab(string tab, bool analyze)
        {
            _tab = tab;
            foreach (var pair in _nav)
            {
                var on = pair.Key == tab;
                pair.Value.Background = on ? Chrome.AccentTint : Brushes.Transparent;
                pair.Value.BorderBrush = on ? Chrome.AccentSoft : Brushes.Transparent;
                var grid = pair.Value.Content as Grid;
                if (grid != null)
                    foreach (var child in grid.Children)
                    {
                        var block = child as TextBlock;
                        if (block != null) block.FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
                    }
            }
            Settings.IsVisible = tab == TabSettings;
            _bookPane.IsVisible = tab != TabSettings;
            if (tab == TabSettings) { Settings.Refresh(); return; }
            Rebuild();
            if (analyze && tab != TabDismissed) Analyze();
        }

        // ------------------------------------------------------------ l'analyse

        /// <summary>Tout ce qui change le verdict sans toucher au texte : le profil, les dictionnaires, les
        /// écartés du projet et de l'application. Un changement : tout est à relire.</summary>
        private string Signature()
        {
            var text = new StringBuilder();
            var profile = AppSettings.EffectiveCorrection;
            foreach (var pair in profile.ToJson()) text.Append(pair.Key).Append('=').Append(Flat(pair.Value)).Append(';');
            text.Append(AppSettings.SpellEnabled).Append(AppSettings.GrammarEnabled).Append(AppSettings.TypographyEnabled).Append(AppSettings.StyleEnabled)
                .Append(AppSettings.FamiliarEnabled).Append(AppSettings.NeologismsEnabled).Append(AppSettings.StyleRepetitions).Append(AppSettings.StyleDialogue)
                .Append(AppSettings.StyleAdverbs).Append(AppSettings.StyleDullVerbs).Append(AppSettings.RepetitionRadius);
            if (_project != null)
            {
                text.Append("|p:").Append(string.Join(",", _project.ProofIgnored.ToArray()));
                text.Append("|r:").Append(string.Join(",", _project.IgnoredRules.ToArray()));
                text.Append("|l:");
                foreach (var entry in _project.Lexicon) text.Append(entry.Word).Append(',');
            }
            text.Append("|g:").Append(string.Join(",", AppSettings.ProofIgnored.ToArray())).Append("|L:");
            foreach (var entry in AppSettings.Lexicon) text.Append(entry.Word).Append(',');
            return ProofSpot.AnchorOf(text.ToString());
        }

        private static string Flat(object value)
        {
            if (value == null) return "";
            var map = value as System.Collections.IDictionary;
            if (map != null)
            {
                var keys = new List<string>();
                foreach (var key in map.Keys) keys.Add(key + ":" + Flat(map[key]));
                keys.Sort(StringComparer.Ordinal);
                return "{" + string.Join(",", keys.ToArray()) + "}";
            }
            var list = value as System.Collections.IEnumerable;
            if (list != null && !(value is string))
            {
                var parts = new List<string>();
                foreach (var item in list) parts.Add(Flat(item));
                return "[" + string.Join(",", parts.ToArray()) + "]";
            }
            return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Lance (ou relance) l'analyse du livre. Sans changement, elle ne relit rien.</summary>
        public void Analyze()
        {
            if (_project == null || Texts == null || BuildHost == null) { Rebuild(); return; }
            Cancel();
            if (Flush != null) Flush();
            var signature = Signature();
            if (signature != _signature)
            {
                _book.Invalidate();
                _signature = signature;
            }
            var items = Texts();
            _textCount = items.Count;
            var texts = new List<BookText>();
            foreach (var item in items)
            {
                var stamp = BookProof.StampOf(item.Document, item.ProofIgnored, item.ProofHere);
                texts.Add(new BookText
                {
                    Id = item.Id, Title = item.Title ?? "", Stamp = stamp,
                    Document = _book.Has(item.Id, stamp) ? null : PivotEdit.Clone(item.Document),
                    ItemIgnored = new List<string>(item.ProofIgnored), ItemHere = new List<ProofSpot>(item.ProofHere)
                });
            }
            var host = BuildHost();
            var styles = StyleSheetOf != null ? StyleSheetOf() : null;
            var run = new CancellationTokenSource();
            _run = run;
            _interrupted = false;
            _progress.Maximum = Math.Max(1, texts.Count);
            _progress.Value = 0;
            _progressText.Text = "Analyse du livre…";
            _progressRow.IsVisible = true;
            var watch = Stopwatch.StartNew();
            var last = 0;
            Task.Run(delegate
            {
                BookProofResult result;
                try
                {
                    result = _book.Run(texts, host, styles, delegate(int done, int total)
                    {
                        // Dix nouvelles par seconde au plus : la progression ne noie pas le fil de l'interface.
                        var now = Environment.TickCount;
                        if (done < total && now - last < 100) return;
                        last = now;
                        Ui.Post(DispatcherPriority.Background, delegate
                        {
                            if (!ReferenceEquals(_run, run)) return;
                            _progress.Value = done;
                            _progressText.Text = "Analyse du livre : " + done + " écrit" + (done > 1 ? "s" : "") + " sur " + total;
                        });
                    }, run.Token);
                }
                catch (Exception)
                {
                    // Jamais un point de panne : une analyse qui échoue se tait, la page garde ce qu'elle avait.
                    result = new BookProofResult { Cancelled = true };
                }
                Ui.Post(DispatcherPriority.Background, delegate
                {
                    if (!ReferenceEquals(_run, run)) return; // une autre analyse a pris la suite
                    _run = null;
                    run.Dispose();
                    _progressRow.IsVisible = false;
                    LastMsForProbe = watch.ElapsedMilliseconds;
                    LastReusedForProbe = result.Reused;
                    LastTextsForProbe = result.Texts;
                    _interrupted = result.Cancelled;
                    _alerts = result.Alerts;
                    Rebuild();
                });
            });
        }

        private void Cancel()
        {
            var run = _run;
            if (run == null) return;
            _run = null;
            try { run.Cancel(); } catch (ObjectDisposedException) { }
            _progressRow.IsVisible = false;
            _interrupted = true;
        }

        // ------------------------------------------------------------ rendu

        private static string Plural(int n, string one, string many) { return n + " " + (n > 1 ? many : one); }

        private void Rebuild()
        {
            var writings = Texts != null && _project != null ? Texts().Count : 0;
            _subtitle.Text = _project == null ? "Aucun projet ouvert" : "Tout le livre, " + Plural(writings, "écrit", "écrits");
            if (_alerts != null)
            {
                var taught = new List<string>();
                if (_project != null) foreach (var entry in _project.Lexicon) taught.Add(entry.Word);
                foreach (var entry in AppSettings.Lexicon) taught.Add(entry.Word);
                _names = BookProof.Names(_alerts, _toFix, taught);
                _findings = BookProof.Findings(_alerts, _names);
                // Un mot rangé « à corriger » est une faute, quel que soit le niveau de l'orthographe.
                foreach (var alert in _findings)
                    if (alert.Finding.Category == FindingCategory.Spelling && _toFix.Contains(BookProof.NameKey(alert.Finding.Word)))
                        alert.Finding.Level = ProofLevel.Fault;
            }
            var dismissed = Dismissed();
            _navCount[TabFindings].Text = _alerts == null ? "" : _findings.Count.ToString();
            _navCount[TabNames].Text = _alerts == null ? "" : _names.Count.ToString();
            _navCount[TabDismissed].Text = dismissed.Count.ToString();
            _undo.IsVisible = _lastReplace != null && _tab != TabDismissed;
            if (_tab == TabSettings) return;
            _rows.Children.Clear();
            _tools.Children.Clear();
            _levels.Children.Clear();
            _levels.IsVisible = _tab == TabFindings;
            _foot.Text = "";
            if (_tab == TabFindings) BuildFindings();
            else if (_tab == TabNames) BuildNames();
            else BuildDismissed(dismissed);
        }

        private bool Waiting()
        {
            if (_project == null)
            {
                _lead.Text = "Ouvrez un projet : la page lit tous ses écrits.";
                return true;
            }
            if (_alerts == null)
            {
                _lead.Text = _run != null ? "Lecture du livre en cours…" : "Le livre n'a pas encore été lu.";
                return true;
            }
            return false;
        }

        private Button Rerun()
        {
            var again = Buttons.Text("Relire le livre", "Relancer l'analyse ; seuls les écrits modifiés sont relus", Buttons.Bar, Buttons.Look.Outline);
            again.Tag = "book-rerun";
            again.Click += delegate { Analyze(); };
            return again;
        }

        // ---- Relevés

        private static readonly ProofLevel[] Levels = { ProofLevel.Fault, ProofLevel.Verify, ProofLevel.Style };
        private static readonly string[] LevelNames = { "Fautes", "À vérifier", "Style" };

        private void BuildFindings()
        {
            _title.Text = "Relevés";
            _tools.Children.Add(Rerun());
            if (Waiting()) return;
            _lead.Text = Plural(_findings.Count, "alerte", "alertes") + " dans " + Plural(_textCount, "écrit", "écrits")
                + ", regroupées comme au panneau. Un passage s'ouvre dans son écrit." + (_interrupted ? " L'analyse a été interrompue : le relevé est partiel." : "");
            for (var i = 0; i < Levels.Length; i++)
            {
                var level = Levels[i];
                var count = 0;
                foreach (var alert in _findings) if (alert.Finding.Level == level) count++;
                var tab = Buttons.TextToggle(LevelNames[i] + "  " + count, null, Buttons.Bar, Buttons.Look.Outline);
                tab.Tag = "book-level-" + i;
                tab.IsChecked = level == _level;
                tab.Margin = new Thickness(0, 0, 6, 0);
                tab.Click += delegate { _level = level; Rebuild(); };
                _levels.Children.Add(tab);
            }
            var groups = BookProof.Groups(_findings, _level, delegate(Finding finding)
            {
                return ProofGroups.RuleTitle(finding.RuleId);
            });
            if (groups.Count == 0)
            {
                _rows.Children.Add(Empty(_findings.Count == 0 ? "Rien à relever dans ce livre." : "Rien à ce niveau."));
                return;
            }
            var shown = 0;
            foreach (var group in groups)
            {
                if (shown++ >= MaxGroups) break;
                _rows.Children.Add(GroupRow(group, shown == 1));
            }
            if (groups.Count > MaxGroups)
                _foot.Text = "Les " + MaxGroups + " groupes les plus nombreux sont montrés, sur " + groups.Count + ". Les autres apparaîtront à mesure que ceux-ci seront traités.";
        }

        private Control Empty(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, Margin = new Thickness(18, 16, 18, 16), Tag = "book-empty", TextWrapping = TextWrapping.Wrap };
        }

        private Control GroupRow(BookProof.Group group, bool first)
        {
            var panel = new StackPanel();
            if (!first) panel.Children.Add(new Border { Height = 1, Background = Chrome.Border });
            var open = _openGroups.Contains(group.Key);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = ProofLevels.Brush(group.Level), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            grid.Children.Add(dot);
            var title = new TextBlock { Text = group.Title, Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(title, 1);
            grid.Children.Add(title);
            var count = new TextBlock { Text = "× " + group.Alerts.Count, Foreground = Chrome.SoftText, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(count, 2);
            grid.Children.Add(count);
            var header = new Button
            {
                Content = grid, Tag = "book-group", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(18, 10, 18, 10)
            };
            Avalonia.Automation.AutomationProperties.SetName(header, group.Title + ", " + Plural(group.Alerts.Count, "passage", "passages"));
            ToolTip.SetTip(header, open ? "Replier les passages" : "Montrer les passages");
            header.Click += delegate
            {
                if (!_openGroups.Remove(group.Key)) _openGroups.Add(group.Key);
                Rebuild();
            };
            panel.Children.Add(header);
            if (!open) return panel;
            var first1 = group.Alerts[0].Finding;
            if (!string.IsNullOrEmpty(first1.Detail) || !string.IsNullOrEmpty(first1.Message))
                panel.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(first1.Detail) ? first1.Message : first1.Detail, Foreground = Chrome.SoftText, FontSize = 12,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(36, 0, 18, 6)
                });
            var passages = 0;
            foreach (var alert in group.Alerts)
            {
                if (passages++ >= MaxPassages) break;
                panel.Children.Add(Passage(alert, new Thickness(36, 0, 18, 0)));
            }
            if (group.Alerts.Count > MaxPassages)
                panel.Children.Add(new TextBlock { Text = "… et " + (group.Alerts.Count - MaxPassages) + " autres passages.", Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(36, 4, 18, 8) });
            panel.Children.Add(new Border { Height = 6 });
            return panel;
        }

        /// <summary>Un passage : le titre de l'écrit, puis la phrase, le texte visé en gras. Un clic l'ouvre.</summary>
        private Button Passage(BookAlert alert, Thickness margin)
        {
            var block = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Chrome.Ink };
            block.Inlines.Add(new Run { Text = alert.ItemTitle + " — ", Foreground = Chrome.SoftText });
            var excerpt = alert.Excerpt ?? "";
            var at = Math.Min(Math.Max(0, alert.ExcerptStart), excerpt.Length);
            var length = Math.Min(alert.Text.Length, excerpt.Length - at);
            block.Inlines.Add(new Run { Text = excerpt.Substring(0, at) });
            block.Inlines.Add(new Run { Text = excerpt.Substring(at, length), FontWeight = FontWeight.Bold });
            block.Inlines.Add(new Run { Text = excerpt.Substring(at + length) });
            var button = new Button
            {
                Content = block, Tag = "book-passage", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(6, 4, 6, 4), Margin = margin
            };
            Avalonia.Automation.AutomationProperties.SetName(button, alert.ItemTitle + " : " + excerpt);
            ToolTip.SetTip(button, "Ouvrir ce passage dans « " + alert.ItemTitle + " »");
            button.Click += delegate { Open(alert); };
            return button;
        }

        private void Open(BookAlert alert)
        {
            if (OpenAlert == null || Texts == null) return;
            foreach (var item in Texts())
                if (item.Id == alert.ItemId) { OpenAlert(item, alert); return; }
        }

        // ---- Noms inconnus

        private bool IsChecked(UnknownName name)
        {
            var key = BookProof.NameKey(name.Word);
            if (name.Neighbour != null) return _checked.Contains(key); // jamais d'office
            return _checked.Contains(key) || (name.Suggested && !_unchecked.Contains(key));
        }

        private void SetChecked(UnknownName name, bool on)
        {
            var key = BookProof.NameKey(name.Word);
            if (on) { _checked.Add(key); _unchecked.Remove(key); }
            else { _checked.Remove(key); _unchecked.Add(key); }
        }

        private List<UnknownName> CheckedNames()
        {
            var list = new List<UnknownName>();
            foreach (var name in _names) if (IsChecked(name)) list.Add(name);
            return list;
        }

        private void BuildNames()
        {
            _title.Text = "Noms inconnus";
            if (Waiting()) { _tools.Children.Add(Rerun()); return; }
            var alerts = 0;
            foreach (var name in _names) alerts += name.Count;
            _lead.Text = _names.Count == 0
                ? "Aucun nom inconnu : le dictionnaire et le vôtre connaissent tous les noms de ce livre."
                : Plural(_names.Count, "mot que le dictionnaire ne connaît pas", "mots que le dictionnaire ne connaît pas") + ", pour " + Plural(alerts, "alerte", "alertes")
                    + ". Un mot enseigné rejoint le dictionnaire du projet.";
            if (_names.Count == 0)
            {
                _tools.Children.Add(Rerun());
                _rows.Children.Add(Empty("Rien à enseigner."));
                return;
            }
            var chosen = CheckedNames();
            var allOn = chosen.Count == _names.Count;
            var all = Buttons.Text(allOn ? "Tout décocher" : "Tout cocher", allOn ? "Décocher tous les mots" : "Cocher tous les mots, y compris ceux qui ressemblent à un autre", Buttons.Bar, Buttons.Look.Outline);
            all.Tag = "book-check-all";
            all.Click += delegate
            {
                foreach (var name in _names) SetChecked(name, !allOn);
                Rebuild();
            };
            _tools.Children.Add(all);
            var teach = Buttons.Text(chosen.Count == 0 ? "Enseigner les mots cochés" : "Enseigner " + (chosen.Count == 1 ? "le mot coché" : "les " + chosen.Count + " mots cochés"),
                "Ajouter les mots cochés au dictionnaire du projet : leurs alertes disparaissent de tout le livre", Buttons.Bar, Buttons.Look.Primary);
            teach.Tag = "book-teach-checked";
            teach.Margin = new Thickness(8, 0, 0, 0);
            teach.IsEnabled = chosen.Count > 0;
            teach.Click += delegate { TeachChecked(); };
            _tools.Children.Add(teach);

            var head = NameGrid();
            head.Margin = new Thickness(18, 10, 18, 10);
            AddCell(head, 0, new TextBlock { Text = "Mot", Foreground = Chrome.SoftText, FontSize = 12 });
            AddCell(head, 1, new TextBlock { Text = "Fois", Foreground = Chrome.SoftText, FontSize = 12 });
            AddCell(head, 2, new TextBlock { Text = "Premier passage", Foreground = Chrome.SoftText, FontSize = 12 });
            AddCell(head, 3, new TextBlock { Text = "Décision", Foreground = Chrome.SoftText, FontSize = 12 });
            _rows.Children.Add(head);
            var shown = 0;
            foreach (var name in _names)
            {
                if (shown++ >= MaxNames) break;
                _rows.Children.Add(new Border { Height = 1, Background = Chrome.Border });
                _rows.Children.Add(NameRow(name));
            }
            _foot.Text = "Classés par nombre d'alertes. Un nom presque identique à un autre est proposé à la correction, jamais à l'enseignement."
                + (_names.Count > MaxNames ? " Les " + MaxNames + " premiers sont montrés, sur " + _names.Count + "." : "");
        }

        private static Grid NameGrid()
        {
            return new Grid { ColumnDefinitions = new ColumnDefinitions("240,60,*,Auto") };
        }

        private static void AddCell(Grid grid, int column, Control control)
        {
            Grid.SetColumn(control, column);
            grid.Children.Add(control);
        }

        private Control NameRow(UnknownName name)
        {
            var panel = new StackPanel { Tag = "book-name-row" };
            var grid = NameGrid();
            grid.Margin = new Thickness(18, 8, 18, 8);
            var word = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var box = new CheckBox { Content = new TextBlock { Text = name.Word, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink }, IsChecked = IsChecked(name), Tag = "book-name-check" };
            Avalonia.Automation.AutomationProperties.SetName(box, "Enseigner « " + name.Word + " »");
            box.IsCheckedChanged += delegate { SetChecked(name, box.IsChecked == true); Rebuild(); };
            word.Children.Add(box);
            if (name.Neighbour != null)
                word.Children.Add(new TextBlock { Text = "proche de « " + name.Neighbour + " »", Foreground = Chrome.Warn, FontSize = 12, Margin = new Thickness(28, 0, 0, 0), Tag = "book-name-neighbour" });
            AddCell(grid, 0, word);
            AddCell(grid, 1, new TextBlock { Text = name.Count.ToString(), Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            AddCell(grid, 2, Passage(name.First, new Thickness(0, 0, 12, 0)));
            var decision = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var teach = Buttons.Text("Enseigner", "Ajouter « " + name.Word + " » au dictionnaire du projet", Buttons.Compact, name.Neighbour == null ? Buttons.Look.Primary : Buttons.Look.Outline);
            teach.Tag = "book-name-teach";
            teach.Click += delegate { TeachWords(new List<UnknownName> { name }); };
            if (name.Neighbour != null)
            {
                var fix = Buttons.Text("Corriger", "Voir les passages, puis remplacer « " + name.Word + " » par « " + name.Neighbour + " » dans tout le livre", Buttons.Compact, Buttons.Look.Primary);
                fix.Tag = "book-name-fix";
                fix.Click += delegate { _fixing = _fixing == BookProof.NameKey(name.Word) ? null : BookProof.NameKey(name.Word); Rebuild(); };
                decision.Children.Add(fix);
                teach.Margin = new Thickness(6, 0, 0, 0);
                decision.Children.Add(teach);
            }
            else
            {
                decision.Children.Add(teach);
                var toFix = Buttons.Text("À corriger", "Ce mot est une faute : le ranger dans les Relevés, au niveau « Faute »", Buttons.Compact, Buttons.Look.Outline);
                toFix.Tag = "book-name-tofix";
                toFix.Margin = new Thickness(6, 0, 0, 0);
                toFix.Click += delegate { MarkToFix(name); };
                decision.Children.Add(toFix);
            }
            AddCell(grid, 3, decision);
            panel.Children.Add(grid);
            if (name.Neighbour != null && _fixing == BookProof.NameKey(name.Word))
            {
                // La correction dépliée : les passages d'abord, le geste ensuite.
                var passages = 0;
                foreach (var alert in name.Alerts)
                {
                    if (passages++ >= MaxPassages) break;
                    panel.Children.Add(Passage(alert, new Thickness(40, 0, 18, 0)));
                }
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(46, 6, 18, 12) };
                var replace = Buttons.Text("Remplacer par « " + name.Neighbour + " » dans " + (name.Count == 1 ? "ce passage" : "ces " + name.Count + " passages"),
                    "Le remplacement touche aussi les écrits fermés ; « Annuler ce remplacement » rend le texte d'avant", Buttons.Compact, Buttons.Look.Primary);
                replace.Tag = "book-name-replace";
                replace.Click += delegate { ReplaceEverywhere(name); };
                var back = Buttons.Text("Laisser", null, Buttons.Compact, Buttons.Look.Outline);
                back.Margin = new Thickness(6, 0, 0, 0);
                back.Click += delegate { _fixing = null; Rebuild(); };
                line.Children.Add(replace);
                line.Children.Add(back);
                panel.Children.Add(line);
            }
            return panel;
        }

        private void TeachChecked()
        {
            TeachWords(CheckedNames());
        }

        /// <summary>Enseigner : les mots rejoignent le dictionnaire du projet, leurs alertes quittent la page
        /// sans relire le livre (le cache les oublie), et l'éditeur se rafraîchit.</summary>
        private void TeachWords(List<UnknownName> names)
        {
            if (names.Count == 0 || Teach == null || _alerts == null) return;
            var words = new List<string>();
            var gone = new HashSet<BookAlert>();
            foreach (var name in names)
            {
                words.Add(name.Word);
                foreach (var alert in name.Alerts) gone.Add(alert);
                _checked.Remove(BookProof.NameKey(name.Word));
            }
            Teach(words);
            _book.Forget(delegate(BookAlert alert) { return gone.Contains(alert); });
            _alerts.RemoveAll(delegate(BookAlert alert) { return gone.Contains(alert); });
            _signature = Signature(); // le dictionnaire a changé, et la page en a déjà tenu compte
            _status.Text = names.Count == 1 ? "« " + names[0].Word + " » est enseigné." : names.Count + " mots sont enseignés.";
            Rebuild();
        }

        private void MarkToFix(UnknownName name)
        {
            _toFix.Add(BookProof.NameKey(name.Word));
            _status.Text = "« " + name.Word + " » est rangé dans les Relevés, au niveau « Faute ».";
            Rebuild();
        }

        /// <summary>Corriger dans tout le livre : chaque graphie relevée du mot est remplacée par son voisin,
        /// écrits fermés compris. Le texte d'avant est gardé : « Annuler ce remplacement » le rend, écrit par
        /// écrit, tant que l'écrit n'a pas été modifié depuis.</summary>
        private int ReplaceEverywhere(UnknownName name)
        {
            if (name.Neighbour == null || Texts == null) return 0;
            if (Flush != null) Flush();
            var forms = new List<string>();
            foreach (var alert in name.Alerts)
                if (alert.Text.Length > 0 && !forms.Contains(alert.Text)) forms.Add(alert.Text);
            var record = new List<Undone>();
            var total = 0;
            foreach (var item in Texts())
            {
                var before = PivotEdit.Clone(item.Document);
                var count = 0;
                foreach (var form in forms)
                    count += BookProof.ReplaceWord(item.Document, form, Locutions.Dress(form, name.Neighbour));
                if (count == 0) continue;
                total += count;
                record.Add(new Undone { Item = item, Before = before, AfterStamp = BookProof.StampOf(item.Document, null, null) });
                if (ItemChanged != null) ItemChanged(item);
            }
            _fixing = null;
            if (total == 0)
            {
                _status.Text = "Aucun passage à remplacer : le texte a changé depuis l'analyse.";
                Analyze();
                return 0;
            }
            _lastReplace = record;
            _lastReplaceLabel = "« " + name.Word + " » → « " + name.Neighbour + " »";
            _status.Text = _lastReplaceLabel + " : " + Plural(total, "passage remplacé", "passages remplacés") + " dans " + Plural(record.Count, "écrit", "écrits") + ".";
            Analyze();
            return total;
        }

        private bool UndoReplace()
        {
            if (_lastReplace == null) return false;
            if (Flush != null) Flush();
            var restored = 0;
            var skipped = 0;
            foreach (var entry in _lastReplace)
            {
                if (BookProof.StampOf(entry.Item.Document, null, null) != entry.AfterStamp) { skipped++; continue; }
                entry.Item.Document = entry.Before;
                restored++;
                if (ItemChanged != null) ItemChanged(entry.Item);
            }
            _status.Text = _lastReplaceLabel + " : remplacement annulé dans " + Plural(restored, "écrit", "écrits")
                + (skipped > 0 ? " ; " + Plural(skipped, "écrit modifié depuis est laissé tel quel", "écrits modifiés depuis sont laissés tels quels") : "") + ".";
            _lastReplace = null;
            Analyze();
            return restored > 0;
        }

        // ---- Écartés

        /// <summary>Tout ce que l'auteur a tu, de la portée la plus étroite à la plus large.</summary>
        internal List<DismissedEntry> Dismissed() { return Dismissed(_project); }

        internal List<DismissedEntry> Dismissed(Project _project)
        {
            var entries = new List<DismissedEntry>();
            if (_project == null) return entries;
            var items = new List<BinderItem>();
            foreach (var item in _project.AllItems())
            {
                if (item.IsCategory || item.IsDescendantOf(_project.Trash)) continue;
                if (item.ProofHere.Count > 0 || item.ProofIgnored.Count > 0) items.Add(item);
            }
            foreach (var item in items)
                foreach (var spot in new List<ProofSpot>(item.ProofHere))
                {
                    var itemRef = item;
                    var spotRef = spot;
                    var shown = spot.Word.Length > 0 ? spot.Word : spot.Excerpt;
                    var at = item.Document != null ? spot.ParagraphIn(item.Document) : -1;
                    entries.Add(new DismissedEntry
                    {
                        Scope = DismissedEntry.ScopeHere,
                        Label = "« " + shown + " »" + (at >= 0 ? " — paragraphe " + (at + 1) : " — le passage a changé depuis"),
                        Detail = "Dans « " + item.Title + " »" + (string.IsNullOrEmpty(spot.Message) ? "" : " · " + spot.Message),
                        Restore = delegate
                        {
                            if (RestoreSpot != null) RestoreSpot(itemRef, spotRef); else itemRef.ProofHere.Remove(spotRef);
                            AfterRestore(true, false);
                        }
                    });
                }
            foreach (var item in items)
                foreach (var key in new List<string>(item.ProofIgnored))
                {
                    var itemRef = item;
                    var keyRef = key;
                    var isRule = key.StartsWith(CheckerHost.RulePrefix, StringComparison.Ordinal);
                    entries.Add(new DismissedEntry
                    {
                        Scope = DismissedEntry.ScopeItem,
                        Label = isRule ? Rule(key.Substring(CheckerHost.RulePrefix.Length)) : "« " + key + " »",
                        Detail = "Dans « " + item.Title + " » · " + (isRule ? "une règle" : "un mot"),
                        Restore = delegate { itemRef.ProofIgnored.Remove(keyRef); AfterRestore(true, false); }
                    });
                }
            foreach (var word in new List<string>(_project.ProofIgnored))
            {
                var wordRef = word;
                entries.Add(new DismissedEntry
                {
                    Scope = DismissedEntry.ScopeProject, Label = "« " + word + " »", Detail = "Un mot",
                    Restore = delegate { _project.ProofIgnored.Remove(wordRef); AfterRestore(true, false); }
                });
            }
            foreach (var rule in new List<string>(_project.IgnoredRules))
            {
                var ruleRef = rule;
                entries.Add(new DismissedEntry
                {
                    Scope = DismissedEntry.ScopeProject, Label = Rule(rule), Detail = "Une règle",
                    Restore = delegate { _project.IgnoredRules.Remove(ruleRef); AfterRestore(true, false); }
                });
            }
            foreach (var word in new List<string>(AppSettings.ProofIgnored))
            {
                var wordRef = word;
                entries.Add(new DismissedEntry
                {
                    Scope = DismissedEntry.ScopeEverywhere, Label = "« " + word + " »", Detail = "Un mot",
                    Restore = delegate { AppSettings.ProofIgnored.Remove(wordRef); AfterRestore(false, true); }
                });
            }
            return entries;
        }

        private string Rule(string ruleId) { return RuleName != null ? RuleName(ruleId) : ruleId; }

        private void AfterRestore(bool project, bool settings)
        {
            if (Restored != null) Restored(project, settings);
            if (_tab == TabDismissed) Rebuild();
        }

        private void BuildDismissed(List<DismissedEntry> entries)
        {
            _title.Text = "Écartés";
            _lead.Text = _project == null ? "Ouvrez un projet." : entries.Count == 0
                ? "Rien n'est écarté : Marabook relève tout ce que le profil de correction demande."
                : Plural(entries.Count, "alerte ou règle écartée", "alertes ou règles écartées") + ", de la portée la plus étroite à la plus large. « Remettre » la fait revenir.";
            if (entries.Count == 0)
            {
                _rows.Children.Add(Empty("Rien à remettre."));
                return;
            }
            var first = true;
            foreach (var scope in DismissedEntry.Scopes)
            {
                var some = false;
                foreach (var entry in entries)
                {
                    if (entry.Scope != scope) continue;
                    if (!some)
                    {
                        if (!first) _rows.Children.Add(new Border { Height = 1, Background = Chrome.Border });
                        _rows.Children.Add(new TextBlock { Text = scope, Tag = "dismissed-scope", Foreground = Chrome.SoftText, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(18, 12, 18, 4) });
                        some = true;
                        first = false;
                    }
                    var entryRef = entry;
                    var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(18, 4, 18, 6), Tag = "dismissed-row" };
                    var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    texts.Children.Add(new TextBlock { Text = entry.Label, Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap });
                    if (!string.IsNullOrEmpty(entry.Detail))
                        texts.Children.Add(new TextBlock { Text = entry.Detail, Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                    grid.Children.Add(texts);
                    var restore = Buttons.Text("Remettre", "Ne plus écarter : l'alerte revient", Buttons.Compact, Buttons.Look.Outline);
                    restore.Tag = "dismissed-restore";
                    Avalonia.Automation.AutomationProperties.SetName(restore, "Remettre " + entry.Label);
                    restore.Click += delegate { entryRef.Restore(); };
                    Grid.SetColumn(restore, 1);
                    grid.Children.Add(restore);
                    _rows.Children.Add(grid);
                }
            }
        }

        /// <summary>Les lignes « Écartés » à l'écran (sonde).</summary>
        internal int DismissedRowsForProbe
        {
            get
            {
                var n = 0;
                foreach (var child in _rows.Children) if ("dismissed-row".Equals(child.Tag)) n++;
                return n;
            }
        }
    }
}
