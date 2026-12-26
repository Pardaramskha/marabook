using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>LE CENTRE D'AIDE (2.0.0, 21/12/2026, Rémi) — troisième page de la section Outils de la
    /// Pile. On y retrouve TOUTES les fenêtres d'aide (celles que F1 ouvre page par page), le
    /// tutoriel général à relancer, et la FAQ. Une recherche filtre les deux. Les aides se montrent
    /// au niveau du profil ; une case les montre toutes.</summary>
    public class HelpCenterView : DockPanel
    {
        public const string Icon = "info-bold"; // PROVISOIRE (TO-DO générale)

        /// <summary>Ce que la coquille fait pour la page.</summary>
        public Action TutorialRequested;
        public Action<HelpTopic, bool> TopicRequested; // le sujet, et « tous niveaux »

        private HelpBook _book;
        private readonly TextBox _search;
        private readonly CheckBox _everything;
        private readonly WrapPanel _tiles;
        private readonly StackPanel _faq;
        private readonly TextBlock _topicsHeading, _faqHeading, _empty;

        public HelpCenterView()
        {
            Skin.Ground(this);
            Tag = "help-center";

            var head = new StackPanel { Margin = new Thickness(28, 20, 28, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Icons.Make(Icon, 22, Chrome.Ink);
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(icon);
            titleRow.Children.Add(new TextBlock { Text = "Centre d'aide", FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(titleRow);
            head.Children.Add(new TextBlock
            {
                Inlines = HelpWindow.Inlines("Toutes les fenêtres d'aide de Marabook, au même endroit. N'importe où dans l'application, `F1` ouvre directement celle de la page où vous vous trouvez."),
                Foreground = Chrome.SoftText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                MaxWidth = 900,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var tutorial = Buttons.IconText("play-fill", "Lancer le tutoriel général", "Le tour d'horizon de Marabook, au niveau de votre choix", Buttons.Bar, Buttons.Look.Primary);
            tutorial.Tag = "help-center-tutorial";
            tutorial.Click += delegate { var h = TutorialRequested; if (h != null) h(); };
            actions.Children.Add(tutorial);
            _search = new TextBox { Watermark = "Chercher dans l'aide et la FAQ…", Width = 300, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Tag = "help-center-search" };
            _search.TextChanged += delegate { Rebuild(); };
            actions.Children.Add(Ui.WithClear(_search));
            _everything = new CheckBox { Content = "Montrer les aides de tous les niveaux", Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Chrome.Ink, Tag = "help-center-everything" };
            ToolTip.SetTip(_everything, "D'office, le Centre d'aide ne montre que les aides des fonctionnalités de votre niveau de difficulté");
            _everything.IsCheckedChanged += delegate { Rebuild(); };
            actions.Children.Add(_everything);
            head.Children.Add(actions);
            head.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 12, 0, 0) });
            SetDock(head, Dock.Top);
            Children.Add(head);

            var body = new StackPanel { Margin = new Thickness(28, 16, 28, 28) };
            _topicsHeading = Heading("Les fenêtres d'aide");
            body.Children.Add(_topicsHeading);
            _tiles = new WrapPanel { Margin = new Thickness(-6, 4, -6, 0) };
            body.Children.Add(_tiles);
            _faqHeading = Heading("Foire aux questions");
            _faqHeading.Margin = new Thickness(0, 22, 0, 6);
            body.Children.Add(_faqHeading);
            _faq = new StackPanel { Spacing = 6, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
            body.Children.Add(_faq);
            _empty = new TextBlock { Text = "Rien ne correspond à cette recherche. Essayez un autre mot — ou ouvrez un ticket sur GitHub, je compléterai l'aide.", Foreground = Chrome.SoftText, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 8, 0, 0) };
            body.Children.Add(_empty);
            Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        }

        private static TextBlock Heading(string text)
        {
            return new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Chrome.Ink, Margin = new Thickness(0, 0, 0, 6) };
        }

        public void Load(HelpBook book)
        {
            _book = book;
            Rebuild();
        }

        private int Level { get { return _everything.IsChecked == true ? 0 : HelpLevels.Of(AppSettings.Profile); } }

        private static bool Matches(string needle, params string[] hay)
        {
            if (needle.Length == 0) return true;
            foreach (var text in hay) if (TutorialParser.Fold(text ?? "").Contains(needle)) return true;
            return false;
        }

        private static bool Matches(string needle, HelpStep step)
        {
            if (Matches(needle, step.Title)) return true;
            foreach (var paragraph in step.Paragraphs) if (Matches(needle, paragraph)) return true;
            foreach (var item in step.Items) if (Matches(needle, item)) return true;
            return false;
        }

        private void Rebuild()
        {
            _tiles.Children.Clear();
            _faq.Children.Clear();
            if (_book == null) return;
            var needle = TutorialParser.Fold((_search.Text ?? "").Trim());
            var level = Level;
            foreach (var topic in _book.Topics)
            {
                if (topic.Key == HelpBook.TutorialKey) continue;
                var steps = level == 0 ? topic.Steps : topic.StepsFor(level);
                if (steps.Count == 0) continue;
                var hit = Matches(needle, topic.Title, topic.Summary);
                if (!hit) foreach (var step in steps) if (Matches(needle, step)) { hit = true; break; }
                if (hit) _tiles.Children.Add(Tile(topic, steps.Count, level == 0));
            }
            foreach (var section in _book.Faq)
            {
                var first = true;
                foreach (var question in section.Steps)
                {
                    if (level != 0 && !question.For(level)) continue;
                    if (!Matches(needle, question) && !Matches(needle, section.Title)) continue;
                    if (first)
                    {
                        _faq.Children.Add(new TextBlock { Text = section.Title, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Chrome.SoftText, Margin = new Thickness(0, _faq.Children.Count == 0 ? 0 : 10, 0, 2) });
                        first = false;
                    }
                    _faq.Children.Add(Question(question, needle.Length > 0));
                }
            }
            _topicsHeading.IsVisible = _tiles.Children.Count > 0;
            _faqHeading.IsVisible = _faq.Children.Count > 0;
            _empty.IsVisible = _tiles.Children.Count == 0 && _faq.Children.Count == 0;
        }

        private Control Tile(HelpTopic topic, int steps, bool everything)
        {
            var column = new StackPanel { Width = 262 };
            column.Children.Add(new TextBlock { Text = topic.Title, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap });
            if (topic.Summary.Length > 0)
                column.Children.Add(new TextBlock { Text = topic.Summary, FontSize = 12.5, LineHeight = 18, Foreground = Chrome.SoftText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            column.Children.Add(new TextBlock { Text = steps == 1 ? "1 étape" : steps + " étapes", FontSize = 11, Foreground = Chrome.SoftText, Margin = new Thickness(0, 8, 0, 0) });
            var button = new Button
            {
                Content = column,
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(6),
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Top,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Cursor = new Cursor(StandardCursorType.Hand),
                Tag = "help-topic-" + topic.Key
            };
            ToolTip.SetTip(button, "Ouvrir la fenêtre d'aide « " + topic.Title + " »");
            button.Click += delegate { var h = TopicRequested; if (h != null) h(topic, everything); };
            return button;
        }

        private static Control Question(HelpStep question, bool open)
        {
            var answer = new StackPanel { Spacing = 6, Margin = new Thickness(4, 2, 4, 6) };
            foreach (var paragraph in question.Paragraphs)
                answer.Children.Add(new TextBlock { Inlines = HelpWindow.Inlines(paragraph), Foreground = Chrome.Ink, FontSize = 13, LineHeight = 20, TextWrapping = TextWrapping.Wrap });
            return new Expander
            {
                Header = new TextBlock { Text = question.Title, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap },
                Content = answer,
                IsExpanded = open,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Tag = "help-question"
            };
        }

        // — Sonde.
        internal int TileCountForProbe { get { return _tiles.Children.Count; } }
        internal int QuestionCountForProbe { get { var n = 0; foreach (var child in _faq.Children) if (child is Expander) n++; return n; } }
        internal void SearchForProbe(string text) { _search.Text = text; Rebuild(); }
        internal void EverythingForProbe(bool on) { _everything.IsChecked = on; Rebuild(); }
        internal bool EmptyShownForProbe { get { return _empty.IsVisible; } }
        internal void OpenTopicForProbe(string key) { var topic = _book == null ? null : _book.Topic(key); var h = TopicRequested; if (topic != null && h != null) h(topic, true); }
    }
}
