using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LA FICHE DE RELECTURE À L'ÉCRAN (2.0.0, 02/12/2026) — un modèle (ReviewSheet) et ses réponses
    /// (ReviewAnswers), bloc par bloc : en-tête, textes libres, critères notés et leur commentaire,
    /// moyenne calculée, choix, signalements. Trois emplois, un seul dessin :
    ///  — le relecteur la REMPLIT (mode relecture) ;
    ///  — l'auteur la LIT, remplie, dans un retour (lecture seule) ;
    ///  — le constructeur de fiche l'APERÇOIT, vide.
    /// Chaque geste écrit aussitôt dans les réponses données et lève Changed ; la moyenne et le relevé
    /// des critères disqualifiants se recalculent sur place.</summary>
    public class ReviewSheetForm : StackPanel
    {
        private ReviewSheet _sheet;
        private ReviewAnswers _answers;
        private bool _readOnly;
        private bool _loading;
        private readonly List<Action> _averages = new List<Action>();
        private static int _groups;

        /// <summary>Une réponse a changé.</summary>
        public event Action Changed;

        public ReviewSheet Sheet { get { return _sheet; } }
        public ReviewAnswers Answers { get { return _answers; } }

        public ReviewSheetForm()
        {
            Tag = "review-form";
        }

        public void Load(ReviewSheet sheet, ReviewAnswers answers, bool readOnly)
        {
            Load(sheet, answers, readOnly, false);
        }

        private bool _lockComputed;

        /// <summary>lockComputed (le mode relecture) : les champs d'en-tête que Marabook compte lui-même
        /// — signes, mots, pages — se lisent, ils ne se modifient pas.</summary>
        public void Load(ReviewSheet sheet, ReviewAnswers answers, bool readOnly, bool lockComputed)
        {
            _lockComputed = lockComputed;
            _sheet = sheet;
            _answers = answers ?? new ReviewAnswers();
            _readOnly = readOnly;
            _loading = true;
            _averages.Clear();
            Children.Clear();
            if (sheet != null)
                foreach (var block in sheet.Blocks) Children.Add(BuildBlock(block));
            _loading = false;
            RefreshAverages();
        }

        private void Touch()
        {
            if (_loading) return;
            RefreshAverages();
            var handler = Changed;
            if (handler != null) handler();
        }

        private void RefreshAverages()
        {
            foreach (var refresh in _averages) refresh();
        }

        // ------------------------------------------------------------ les pièces

        private static TextBlock Title(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        }

        private static TextBlock Hint(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
        }

        /// <summary>Un champ de saisie — ou, en lecture seule, son texte (« — » s'il est vide).</summary>
        private Control Field(string value, int lines, string tag, Action<string> write)
        {
            if (_readOnly)
                return new SelectableTextBlock
                {
                    Tag = tag,
                    Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
                    Foreground = string.IsNullOrWhiteSpace(value) ? Chrome.FaintText : Chrome.Ink,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                };
            var box = new TextBox
            {
                Tag = tag,
                Text = value ?? "",
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = lines > 1,
                MinHeight = lines > 1 ? Math.Min(lines, 12) * 19 + 12 : 0,
                VerticalContentAlignment = lines > 1 ? VerticalAlignment.Top : VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            box.TextChanged += delegate
            {
                if (_loading) return;
                write(box.Text ?? "");
                Touch();
            };
            return box;
        }

        private Control BuildBlock(ReviewBlock block)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 16), Tag = "review-block" };
            switch (block.Kind)
            {
                case ReviewBlockKind.Header: BuildHeader(panel, block); break;
                case ReviewBlockKind.Score: BuildScore(panel, block); break;
                case ReviewBlockKind.Average: BuildAverage(panel, block); break;
                case ReviewBlockKind.Choice: BuildChoice(panel, block); break;
                case ReviewBlockKind.Flags: BuildFlags(panel, block); break;
                default: BuildText(panel, block); break;
            }
            return panel;
        }

        private void BuildHeader(StackPanel panel, ReviewBlock block)
        {
            if (!string.IsNullOrEmpty(block.Title)) panel.Children.Add(Title(block.Title));
            if (!string.IsNullOrEmpty(block.Hint)) panel.Children.Add(Hint(block.Hint));
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var i = 0; i < block.Fields.Count; i++)
            {
                var field = block.Fields[i];
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new TextBlock { Text = field.Label, Foreground = Chrome.SoftText, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 0) };
                Grid.SetRow(label, i);
                grid.Children.Add(label);
                var id = field.Id;
                Control input;
                if (_lockComputed && !_readOnly && ReviewField.IsComputed(field.Source))
                {
                    input = new TextBlock { Tag = "review-field-computed", Text = _answers.Field(id), Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 1) };
                    ToolTip.SetTip(input, "Compté par Marabook sur le texte envoyé");
                }
                else input = Field(_answers.Field(id), 1, "review-field", delegate(string text) { _answers.Fields[id] = text; });
                Grid.SetRow(input, i);
                Grid.SetColumn(input, 1);
                grid.Children.Add(input);
            }
            panel.Children.Add(grid);
        }

        private void BuildText(StackPanel panel, ReviewBlock block)
        {
            panel.Children.Add(Title(block.Title));
            if (!string.IsNullOrEmpty(block.Hint)) panel.Children.Add(Hint(block.Hint));
            var id = block.Id;
            var answer = _answers.Of(id);
            panel.Children.Add(Field(answer == null ? "" : answer.Text, Math.Max(1, block.Lines), "review-text", delegate(string text) { _answers.Ensure(id).Text = text; }));
        }

        private void BuildScore(StackPanel panel, ReviewBlock block)
        {
            var id = block.Id;
            var scale = ReviewBlock.ClampScale(block.Scale);
            var answer = _answers.Of(id);
            var head = new DockPanel();
            var picker = BuildScorePicker(block, scale, answer == null ? 0 : answer.Score);
            DockPanel.SetDock(picker, Dock.Right);
            head.Children.Add(picker);
            var title = Title(block.Title);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(0, 0, 10, 0);
            head.Children.Add(title);
            panel.Children.Add(head);
            // Sous le titre, pas à côté : dans un volet étroit, la pastille passait sous les notes.
            if (block.Disqualifying)
                panel.Children.Add(new Border
                {
                    Tag = "review-disqualifying",
                    Background = Chrome.AccentTint,
                    BorderBrush = Chrome.AccentSoft,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(7, 0, 7, 1),
                    Margin = new Thickness(0, 3, 0, 1),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock { Text = "disqualifiant", FontSize = 11, Foreground = Chrome.AccentStrong },
                    [ToolTip.TipProperty] = "Sa note la plus basse l'emporte sur la moyenne : elle est relevée à part."
                });
            if (!string.IsNullOrEmpty(block.Hint)) panel.Children.Add(Hint(block.Hint));
            if (block.WithComment)
            {
                var comment = Field(answer == null ? "" : answer.Text, 2, "review-comment", delegate(string text) { _answers.Ensure(id).Text = text; });
                var box = comment as TextBox;
                if (box != null) box.Watermark = "Commentaire";
                panel.Children.Add(comment);
            }
        }

        /// <summary>La note : une rangée de bascules 1…N (recliquer la note choisie l'efface) ; au-delà
        /// de 10, une liste déroulante.</summary>
        private Control BuildScorePicker(ReviewBlock block, int scale, int score)
        {
            var id = block.Id;
            if (scale > 10)
            {
                var combo = new ComboBox { Tag = "review-score", MinWidth = 84, IsEnabled = !_readOnly };
                combo.Items.Add("—");
                for (var n = 1; n <= scale; n++) combo.Items.Add(n + " / " + scale);
                combo.SelectedIndex = Math.Max(0, Math.Min(scale, score));
                combo.SelectionChanged += delegate
                {
                    if (_loading) return;
                    _answers.Ensure(id).Score = Math.Max(0, combo.SelectedIndex);
                    Touch();
                };
                return combo;
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, Tag = "review-score" };
            var buttons = new List<ToggleButton>();
            for (var n = 1; n <= scale; n++)
            {
                var value = n;
                var button = Buttons.TextToggle(n.ToString(), null, Buttons.Compact, Buttons.Look.Outline);
                button.Tag = "review-score-" + n;
                button.MinWidth = Buttons.Compact;
                button.Padding = new Thickness(0);
                button.Margin = new Thickness(n == 1 ? 0 : 3, 0, 0, 0);
                button.IsChecked = score == n;
                button.IsHitTestVisible = !_readOnly;
                button.Focusable = !_readOnly;
                button.Click += delegate
                {
                    var answer = _answers.Ensure(id);
                    answer.Score = answer.Score == value ? 0 : value;
                    _loading = true;
                    for (var k = 0; k < buttons.Count; k++) buttons[k].IsChecked = answer.Score == k + 1;
                    _loading = false;
                    Touch();
                };
                buttons.Add(button);
                row.Children.Add(button);
            }
            row.Children.Add(new TextBlock { Text = "/ " + scale, Foreground = Chrome.SoftText, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            return row;
        }

        private void BuildAverage(StackPanel panel, ReviewBlock block)
        {
            var scale = ReviewBlock.ClampScale(block.Scale);
            var card = new Border
            {
                Background = Chrome.BarBgLight,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Padding = new Thickness(12, 8, 12, 9)
            };
            var stack = new StackPanel();
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Title(string.IsNullOrEmpty(block.Title) ? "Moyenne" : block.Title));
            var value = new TextBlock { Tag = "review-average", Foreground = Chrome.AccentStrong, FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(value);
            var count = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(count);
            stack.Children.Add(line);
            var alert = new TextBlock { Tag = "review-disqualified", Foreground = Chrome.Danger, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), IsVisible = false };
            stack.Children.Add(alert);
            card.Child = stack;
            panel.Children.Add(card);
            _averages.Add(delegate
            {
                value.Text = ReviewMath.AverageText(_sheet, _answers, scale);
                int total;
                var scored = ReviewMath.Scored(_sheet, _answers, out total);
                count.Text = total == 0 ? "aucun critère noté dans cette fiche"
                    : scored == total ? "tous les critères sont notés"
                    : scored + " critère" + (scored > 1 ? "s notés" : " noté") + " sur " + total;
                var failed = ReviewMath.Disqualified(_sheet, _answers);
                alert.IsVisible = failed.Count > 0;
                if (failed.Count > 0)
                {
                    var names = new List<string>();
                    foreach (var f in failed) names.Add("« " + f.Title + " »");
                    alert.Text = (failed.Count > 1 ? "Critères disqualifiants à la note la plus basse : " : "Critère disqualifiant à la note la plus basse : ")
                        + string.Join(", ", names.ToArray()) + " — il l'emporte sur la moyenne.";
                }
            });
        }

        private void BuildChoice(StackPanel panel, ReviewBlock block)
        {
            panel.Children.Add(Title(block.Title));
            if (!string.IsNullOrEmpty(block.Hint)) panel.Children.Add(Hint(block.Hint));
            var id = block.Id;
            var answer = _answers.Of(id);
            var group = "review-choice-" + (++_groups);
            for (var i = 0; i < block.Options.Count; i++)
            {
                var index = i;
                var radio = new RadioButton
                {
                    Tag = "review-choice",
                    GroupName = group,
                    Content = new TextBlock { Text = block.Options[i], TextWrapping = TextWrapping.Wrap },
                    IsChecked = answer != null && answer.Choice == i,
                    IsHitTestVisible = !_readOnly,
                    Focusable = !_readOnly,
                    Margin = new Thickness(0, 5, 0, 0)
                };
                radio.IsCheckedChanged += delegate
                {
                    if (_loading || radio.IsChecked != true) return;
                    _answers.Ensure(id).Choice = index;
                    Touch();
                };
                panel.Children.Add(radio);
            }
        }

        private void BuildFlags(StackPanel panel, ReviewBlock block)
        {
            panel.Children.Add(Title(block.Title));
            if (!string.IsNullOrEmpty(block.Hint)) panel.Children.Add(Hint(block.Hint));
            var id = block.Id;
            var answer = _answers.Of(id);
            for (var i = 0; i < block.Options.Count; i++)
            {
                var index = i;
                var box = new CheckBox
                {
                    Tag = "review-flag",
                    Content = new TextBlock { Text = block.Options[i], TextWrapping = TextWrapping.Wrap },
                    IsChecked = answer != null && answer.Flags.Contains(i),
                    IsHitTestVisible = !_readOnly,
                    Focusable = !_readOnly,
                    Margin = new Thickness(0, 5, 0, 0)
                };
                box.IsCheckedChanged += delegate
                {
                    if (_loading) return;
                    var flags = _answers.Ensure(id).Flags;
                    if (box.IsChecked == true) { if (!flags.Contains(index)) flags.Add(index); }
                    else flags.Remove(index);
                    Touch();
                };
                panel.Children.Add(box);
            }
            var details = Field(answer == null ? "" : answer.Text, 3, "review-flags-text", delegate(string text) { _answers.Ensure(id).Text = text; });
            var detailsBox = details as TextBox;
            if (detailsBox != null) detailsBox.Watermark = "Précisions";
            if (!_readOnly || (answer != null && !string.IsNullOrWhiteSpace(answer.Text))) panel.Children.Add(details);
        }
    }
}
