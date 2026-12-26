using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>Ce que l'auteur a choisi d'envoyer.</summary>
    public sealed class SendReviewChoice
    {
        public string Title = "";
        public List<BinderItem> Items = new List<BinderItem>();
        public ReviewSheet Sheet;                 // null = sans fiche
        public string Message = "";
        public string Deadline = "";              // "yyyy-MM-dd" ou ""
        public bool AuthorHidden;
        public List<string> Readers = new List<string>(); // vide = un fichier pour tous
        public bool MarkBeta;
    }

    /// <summary>« ENVOYER EN RELECTURE… » (2.0.0, 02/12/2026, Rémi) — ce qui part dans un fichier .beta :
    /// les écrits (ceux d'un livre, cochés un à un), la fiche de relecture jointe ou non, le mot aux
    /// relecteurs, l'échéance, l'anonymat de l'auteur, et — si l'on veut un fichier par relecteur —
    /// leurs noms. La fenêtre ne fait rien : elle rend le choix, l'appelant écrit le ou les fichiers.
    /// Rien d'autre que ces écrits ne part : la fenêtre le dit.</summary>
    public class SendReviewDialog : Window
    {
        private readonly List<BinderItem> _candidates;
        private readonly List<CheckBox> _boxes = new List<CheckBox>();
        private readonly List<ReviewSheet> _sheets;
        private readonly TextBox _title, _message, _deadline, _readers;
        private readonly ComboBox _sheet;
        private readonly CheckBox _hidden, _beta;
        private readonly TextBlock _count, _error;
        private readonly Button _ok;
        private bool _accepted;

        internal static Func<List<BinderItem>, SendReviewChoice> AnswerForProbe;
        internal TextBox TitleForProbe { get { return _title; } }
        internal TextBox DeadlineForProbe { get { return _deadline; } }
        internal TextBox ReadersForProbe { get { return _readers; } }
        internal TextBox MessageForProbe { get { return _message; } }
        internal ComboBox SheetForProbe { get { return _sheet; } }
        internal CheckBox HiddenForProbe { get { return _hidden; } }
        internal List<CheckBox> BoxesForProbe { get { return _boxes; } }
        internal string CountForProbe { get { return _count.Text; } }
        internal string ErrorForProbe { get { return _error.IsVisible ? _error.Text : ""; } }
        internal bool CanSendForProbe { get { return _ok.IsEnabled; } }
        internal SendReviewChoice ResultForProbe() { return Result(); }

        private SendReviewDialog(Project project, List<BinderItem> candidates, List<BinderItem> preselected, string defaultTitle)
        {
            _candidates = candidates;
            _sheets = new List<ReviewSheet>(project.ReviewSheets);

            Title = "Envoyer en relecture";
            Tag = "send-review-dialog";
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SizeToContent = SizeToContent.Height;
            Width = 880;
            CanResize = false;
            ShowInTaskbar = false;
            Background = Chrome.RaisedBg;

            // ================================================== à droite : les réglages
            var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            panel.Children.Add(new TextBlock { Text = "Envoyer en relecture", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, FontSize = 15 });
            panel.Children.Add(Note("Marabook écrit un fichier .beta : vos relecteurs l'ouvrent dans Marabook, annotent le texte — qu'ils ne peuvent pas modifier — et vous le renvoient.", 2));

            panel.Children.Add(Heading("Titre de l'envoi"));
            _title = new TextBox { Tag = "send-review-title", Text = defaultTitle ?? "", Margin = new Thickness(0, 4, 0, 0) };
            panel.Children.Add(_title);

            panel.Children.Add(Heading("Fiche de relecture"));
            _sheet = new ComboBox { Tag = "send-review-sheet", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 0) };
            _sheet.Items.Add("Sans fiche — des remarques sur le texte seulement");
            foreach (var sheet in _sheets) _sheet.Items.Add(sheet.Name);
            _sheet.SelectedIndex = 0;
            panel.Children.Add(_sheet);
            panel.Children.Add(Note("Les fiches se règlent dans Outils › Relectures. Celle qui part est figée : la modifier ensuite ne change pas cet envoi.", 3));

            panel.Children.Add(Heading("Un mot pour vos relecteurs"));
            _message = new TextBox
            {
                Tag = "send-review-message",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 76,
                MaxHeight = 150,
                VerticalContentAlignment = VerticalAlignment.Top,
                Watermark = "Ce que vous attendez de cette relecture, ce sur quoi vous doutez…",
                Margin = new Thickness(0, 4, 0, 0)
            };
            panel.Children.Add(_message);

            var row = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var deadlineStack = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            deadlineStack.Children.Add(new TextBlock { Text = "À rendre avant le", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold });
            _deadline = new TextBox { Tag = "send-review-deadline", Watermark = "jj/mm/aaaa", Margin = new Thickness(0, 4, 0, 0) };
            ToolTip.SetTip(_deadline, "Facultatif. Affiché à vos relecteurs en tête de leur fenêtre.");
            deadlineStack.Children.Add(_deadline);
            row.Children.Add(deadlineStack);
            var readersStack = new StackPanel();
            Grid.SetColumn(readersStack, 1);
            readersStack.Children.Add(new TextBlock { Text = "Un fichier par relecteur", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold });
            _readers = new TextBox
            {
                Tag = "send-review-readers",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 56,
                MaxHeight = 96,
                VerticalContentAlignment = VerticalAlignment.Top,
                Watermark = "Un nom par ligne — vide : un seul fichier pour tous",
                Margin = new Thickness(0, 4, 0, 0)
            };
            ToolTip.SetTip(_readers, "Chaque relecteur nommé reçoit son propre fichier, à son nom. Vide : un seul fichier, que vous envoyez à qui vous voulez.");
            readersStack.Children.Add(_readers);
            row.Children.Add(readersStack);
            panel.Children.Add(row);

            _hidden = new CheckBox { Tag = "send-review-hidden", Margin = new Thickness(0, 12, 0, 0), Content = new TextBlock { Text = "Ne pas faire figurer mon nom dans le fichier", TextWrapping = TextWrapping.Wrap } };
            ToolTip.SetTip(_hidden, "Pour une lecture à l'aveugle : le relecteur ne voit ni votre nom ni celui du projet — seulement le titre de l'envoi.");
            panel.Children.Add(_hidden);
            _beta = new CheckBox { Tag = "send-review-beta", Margin = new Thickness(0, 6, 0, 0), IsChecked = true, Content = new TextBlock { Text = "Passer ces écrits à l'état « Bêta »", TextWrapping = TextWrapping.Wrap } };
            panel.Children.Add(_beta);

            panel.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 14, 0, 10) });
            panel.Children.Add(Note("Ne partent que les écrits cochés, tels qu'ils sont en ce moment — sans vos annotations, vos notes, vos fiches ni vos versions. Marabook en garde une version « Envoyé en relecture » : c'est sur elle que les retours viendront se poser.", 0));
            _error = new TextBlock { Tag = "send-review-error", Foreground = Chrome.Danger, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), IsVisible = false };
            panel.Children.Add(_error);

            var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(buttons, Dock.Right);
            _ok = Buttons.Text("Envoyer…", "Choisir où écrire le fichier de relecture", Buttons.Bar, Buttons.Look.Primary);
            _ok.MinWidth = 100;
            _ok.IsDefault = true;
            _ok.Tag = "send-review-ok";
            _ok.Click += delegate { if (Validate(true)) { _accepted = true; Close(); } };
            var cancel = Buttons.Text("Annuler", null, Buttons.Bar, Buttons.Look.Outline);
            cancel.MinWidth = 80;
            cancel.IsCancel = true;
            cancel.Click += delegate { Close(); };
            buttons.Children.Add(_ok);
            buttons.Children.Add(cancel);
            Dialogs.Arrange(buttons, _ok);
            foot.Children.Add(buttons);
            _count = new TextBlock { Tag = "send-review-count", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
            foot.Children.Add(_count);
            panel.Children.Add(foot);

            // ================================================== à gauche : les écrits
            var side = new DockPanel { Margin = new Thickness(14, 16, 0, 16) };
            var sideHead = new StackPanel();
            DockPanel.SetDock(sideHead, Dock.Top);
            sideHead.Children.Add(new TextBlock { Text = "Les écrits qui partent", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold });
            var all = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
            var checkAll = Buttons.Text("Tout cocher", null, Buttons.Compact, Buttons.Look.Outline);
            checkAll.Click += delegate { foreach (var box in _boxes) box.IsChecked = true; };
            var checkNone = Buttons.Text("Tout décocher", null, Buttons.Compact, Buttons.Look.Outline);
            checkNone.Margin = new Thickness(6, 0, 0, 0);
            checkNone.Click += delegate { foreach (var box in _boxes) box.IsChecked = false; };
            all.Children.Add(checkAll);
            all.Children.Add(checkNone);
            sideHead.Children.Add(all);
            side.Children.Add(sideHead);
            var list = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
            foreach (var item in candidates)
            {
                var words = Correction.TextStats.Compute(item.Document.ToPlainText()).Words;
                var line = new DockPanel();
                var wordsText = new TextBlock { Text = words.ToString("N0", CultureInfo.GetCultureInfo("fr-FR")) + " mots", Foreground = Chrome.SoftText, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(wordsText, Dock.Right);
                line.Children.Add(wordsText);
                line.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(item.Title) ? "(sans titre)" : item.Title, TextTrimming = TextTrimming.CharacterEllipsis });
                var box = new CheckBox
                {
                    Tag = "send-review-item",
                    Content = line,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    IsChecked = preselected == null || preselected.Contains(item),
                    Margin = new Thickness(0, 2, 0, 2)
                };
                box.IsCheckedChanged += delegate { Validate(false); };
                _boxes.Add(box);
                list.Children.Add(box);
            }
            side.Children.Add(new Border
            {
                Background = Chrome.FieldBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Child = new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }
            });

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(panel, 1);
            root.Children.Add(side);
            root.Children.Add(panel);
            Content = root;
            side.Height = 480;
            Ui.OnSizeChanged(panel, delegate { if (panel.Bounds.Height > 0 && Math.Abs(side.Height - (panel.Bounds.Height - 32)) > 0.5) side.Height = Math.Max(160, panel.Bounds.Height - 32); });

            _title.TextChanged += delegate { Validate(false); };
            _deadline.TextChanged += delegate { Validate(false); };
            Validate(false);
            Opened += delegate { _title.Focus(); _title.SelectAll(); };
        }

        private static TextBlock Heading(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 14, 0, 0) };
        }

        private static TextBlock Note(string text, double top)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
        }

        /// <summary>« 15/01/2027 », « 15/1/27 », « 2027-01-15 » → « 2027-01-15 » ; "" si vide ; null si illisible.</summary>
        internal static string ParseDeadline(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return "";
            DateTime date;
            var formats = new[] { "d/M/yyyy", "d/M/yy", "d-M-yyyy", "d.M.yyyy", "yyyy-M-d", "d MMMM yyyy" };
            if (DateTime.TryParseExact(text, formats, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out date))
                return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return null;
        }

        private bool Validate(bool final)
        {
            var chosen = 0;
            var words = 0;
            for (var i = 0; i < _boxes.Count; i++)
                if (_boxes[i].IsChecked == true)
                {
                    chosen++;
                    words += Correction.TextStats.Compute(_candidates[i].Document.ToPlainText()).Words;
                }
            _count.Text = chosen == 0 ? "Aucun écrit coché."
                : (chosen == 1 ? "1 écrit" : chosen + " écrits") + ", " + words.ToString("N0", CultureInfo.GetCultureInfo("fr-FR")) + " mots.";
            string error = null;
            if (chosen == 0) error = "Cochez au moins un écrit.";
            else if ((_title.Text ?? "").Trim().Length == 0) error = "Donnez un titre à l'envoi : c'est lui que vos relecteurs verront.";
            else if (ParseDeadline(_deadline.Text) == null) error = "L'échéance ne se lit pas comme une date (jj/mm/aaaa).";
            _error.Text = error ?? "";
            _error.IsVisible = error != null && (final || chosen == 0 || ParseDeadline(_deadline.Text) == null);
            _ok.IsEnabled = error == null;
            return error == null;
        }

        private SendReviewChoice Result()
        {
            var choice = new SendReviewChoice
            {
                Title = (_title.Text ?? "").Trim(),
                Message = (_message.Text ?? "").Trim(),
                Deadline = ParseDeadline(_deadline.Text) ?? "",
                AuthorHidden = _hidden.IsChecked == true,
                MarkBeta = _beta.IsChecked == true,
                Sheet = _sheet.SelectedIndex > 0 && _sheet.SelectedIndex - 1 < _sheets.Count ? _sheets[_sheet.SelectedIndex - 1] : null
            };
            for (var i = 0; i < _boxes.Count; i++) if (_boxes[i].IsChecked == true) choice.Items.Add(_candidates[i]);
            foreach (var line in (_readers.Text ?? "").Replace("\r", "").Split('\n', ';'))
            {
                var name = line.Trim();
                if (name.Length > 0 && !choice.Readers.Contains(name)) choice.Readers.Add(name);
            }
            return choice;
        }

        /// <summary>Ouvre la fenêtre : « candidates » sont les écrits proposés (dans l'ordre du livre),
        /// « preselected » ceux qui arrivent cochés (null = tous). Rend le choix, ou null si annulé.</summary>
        public static async Task<SendReviewChoice> Ask(Window owner, Project project, List<BinderItem> candidates, List<BinderItem> preselected, string defaultTitle)
        {
            if (project == null || candidates == null || candidates.Count == 0) return null;
            if (AnswerForProbe != null) return AnswerForProbe(candidates);
            var dialog = new SendReviewDialog(project, candidates, preselected, defaultTitle);
            await Dialogs.ShowModal(dialog, owner);
            return dialog._accepted ? dialog.Result() : null;
        }

        internal static SendReviewDialog BuildForProbe(Project project, List<BinderItem> candidates, List<BinderItem> preselected, string defaultTitle)
        {
            return new SendReviewDialog(project, candidates, preselected, defaultTitle);
        }
    }
}
