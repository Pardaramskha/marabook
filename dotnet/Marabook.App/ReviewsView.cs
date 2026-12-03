using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LA PAGE « RELECTURES » (2.0.0, 02/12/2026, Rémi) — section Outils de la Pile, à côté de
    /// l'Atelier. Deux volets :
    ///
    ///  — ENVOIS ET RETOURS : chaque envoi en relecture du projet (un fichier .beta exporté), ses
    ///    retours rapatriés — qui, combien de remarques, de quelles natures, la moyenne et l'avis de
    ///    sa fiche —, et les gestes : lire les retours sur le texte envoyé, les reporter sur le texte
    ///    courant, réécrire le fichier, clore, supprimer.
    ///
    ///  — FICHES DE RELECTURE : les modèles du projet et leur constructeur — des blocs qu'on ajoute,
    ///    ordonne et règle (en-tête, texte libre, critère noté, moyenne, choix, signalements), un
    ///    aperçu, l'import et l'export en .loupe, la fiche vierge en PDF.
    ///
    /// La page n'écrit rien sur le disque et ne touche pas à l'historique : elle demande à la
    /// coquille (les délégués ci-dessous) ; les fiches, elles, se modifient en place et lèvent Changed.</summary>
    public class ReviewsView : DockPanel
    {
        public const string Icon = "file-magnifying-glass";

        private Project _project;
        private readonly ToggleButton _sendingsTab, _sheetsTab;
        private readonly StackPanel _sendings;
        private readonly Grid _sheetsPage;
        private readonly ScrollViewer _sendingsScroll;
        private readonly ListBox _sheetList;
        private readonly StackPanel _editor;
        private readonly ReviewSheetForm _preview;
        private readonly ScrollViewer _editorScroll, _previewScroll;
        private readonly ToggleButton _previewToggle;
        private readonly StackPanel _sheetActions;
        private ReviewSheet _sheet;
        private bool _loading;

        // ---- ce que la coquille fait pour la page
        public Action SendRequested;
        public Action ImportRequested;
        public Action<ReviewSending, ReviewReturn> OpenRequested;     // lire les retours (filtre facultatif)
        public Action<ReviewSending> ReportRequested;                 // reporter sur le texte courant
        public Action<ReviewSending> ResendRequested;                 // réécrire le fichier .beta
        public Action<ReviewSending> RemoveSendingRequested;
        public Action<ReviewReturn> RemoveReturnRequested;
        public Action<ReviewSheet, ReviewAnswers, string> PdfRequested; // fiche vierge (réponses nulles) ou remplie
        public Action<ReviewSheet> ExportSheetRequested;
        public Action ImportSheetRequested;
        /// <summary>Le projet a changé (une fiche éditée, un envoi clos) : à marquer « modifié ».</summary>
        public Action Changed;

        // ---- sonde
        internal StackPanel SendingsForProbe { get { return _sendings; } }
        internal ListBox SheetListForProbe { get { return _sheetList; } }
        internal StackPanel EditorForProbe { get { return _editor; } }
        internal ReviewSheetForm PreviewForProbe { get { return _preview; } }
        internal ReviewSheet SheetForProbe { get { return _sheet; } }
        internal bool SheetsShownForProbe { get { return _sheetsPage.IsVisible; } }
        internal void ShowSheetsForProbe(bool sheets) { ShowTab(sheets); }
        internal void AddBlockForProbe(string kind) { AddBlock(kind); }
        internal void NewSheetForProbe(ReviewSheet model) { NewSheet(model); }
        internal void PreviewForProbeToggle(bool on) { _previewToggle.IsChecked = on; TogglePreview(); }

        public ReviewsView()
        {
            Skin.Ground(this);
            Tag = "reviews";

            var head = new StackPanel { Margin = new Thickness(28, 20, 28, 0) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Icons.Make(Icon, 22, Chrome.Ink);
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(icon);
            titleRow.Children.Add(new TextBlock { Text = "Relectures", FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(titleRow);
            head.Children.Add(new TextBlock
            {
                Text = "Bêta-lectures et comités de lecture : envoyez un livre ou quelques écrits dans un fichier .beta, que vos relecteurs annotent dans Marabook sans pouvoir toucher au texte ; rapatriez leurs retours, lisez-les croisés, reportez sur votre texte ce que vous retenez.",
                Foreground = Chrome.SoftText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                MaxWidth = 900,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            _sendingsTab = Buttons.TextToggle("Envois et retours", null, Buttons.Bar, Buttons.Look.Outline);
            _sendingsTab.Tag = "reviews-tab-sendings";
            _sendingsTab.Click += delegate { ShowTab(false); };
            _sheetsTab = Buttons.TextToggle("Fiches de relecture", null, Buttons.Bar, Buttons.Look.Outline);
            _sheetsTab.Tag = "reviews-tab-sheets";
            _sheetsTab.Margin = new Thickness(6, 0, 0, 0);
            _sheetsTab.Click += delegate { ShowTab(true); };
            tabs.Children.Add(_sendingsTab);
            tabs.Children.Add(_sheetsTab);
            head.Children.Add(tabs);
            head.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 10, 0, 0) });
            SetDock(head, Dock.Top);
            Children.Add(head);

            var body = new Panel();

            // ================================================== envois et retours
            var sendingsPage = new StackPanel { Margin = new Thickness(28, 14, 28, 24), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
            var sendingTools = new StackPanel { Orientation = Orientation.Horizontal };
            var send = Buttons.IconText("plus-bold", "Envoyer en relecture…", "Écrire un fichier .beta à partir du livre ou de l'écrit ouvert", Buttons.Bar, Buttons.Look.Primary);
            send.Tag = "reviews-send";
            send.Click += delegate { if (SendRequested != null) SendRequested(); };
            sendingTools.Children.Add(send);
            var import = Buttons.IconText("file-arrow-down-bold", "Rapatrier des relectures…", "Ramener dans le projet les fichiers .beta que vos relecteurs vous ont rendus", Buttons.Bar, Buttons.Look.Outline);
            import.Tag = "reviews-import";
            import.Margin = new Thickness(6, 0, 0, 0);
            import.Click += delegate { if (ImportRequested != null) ImportRequested(); };
            sendingTools.Children.Add(import);
            sendingsPage.Children.Add(sendingTools);
            _sendings = new StackPanel { Margin = new Thickness(0, 14, 0, 0), Tag = "reviews-sendings" };
            sendingsPage.Children.Add(_sendings);
            _sendingsScroll = new ScrollViewer { Content = sendingsPage, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            body.Children.Add(_sendingsScroll);

            // ================================================== fiches de relecture
            _sheetsPage = new Grid { Margin = new Thickness(28, 14, 28, 16), IsVisible = false };
            _sheetsPage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            _sheetsPage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var sheetSide = new DockPanel { Margin = new Thickness(0, 0, 16, 0) };
            var sheetButtons = new StackPanel();
            SetDock(sheetButtons, Dock.Bottom);
            var newSheet = Buttons.NewMenu("Créer une fiche de relecture", Buttons.Bar,
                new Buttons.MenuEntry("file-dashed-bold", "Fiche vide", delegate { NewSheet(null); }, "Une fiche sans bloc, à construire"),
                new Buttons.MenuEntry("list-check", "Comité de lecture", delegate { NewSheet(ReviewSheet.Committee()); }, "Onze critères notés, un avis global"),
                new Buttons.MenuEntry("book-open-text-bold", "Bêta-lecture", delegate { NewSheet(ReviewSheet.BetaReading()); }, "Courte, tournée vers le ressenti du lecteur"));
            newSheet.Tag = "reviews-new-sheet";
            newSheet.Margin = new Thickness(0, 8, 0, 0);
            newSheet.HorizontalAlignment = HorizontalAlignment.Left;
            sheetButtons.Children.Add(newSheet);
            var importSheet = Buttons.IconText("file-arrow-down-bold", "Importer une fiche (.loupe)…", "Ajouter au projet un modèle de fiche reçu d'un relecteur ou d'un comité", Buttons.Bar, Buttons.Look.Outline);
            importSheet.Tag = "reviews-import-sheet";
            importSheet.Margin = new Thickness(0, 6, 0, 0);
            importSheet.HorizontalAlignment = HorizontalAlignment.Left;
            importSheet.Click += delegate { if (ImportSheetRequested != null) ImportSheetRequested(); };
            sheetButtons.Children.Add(importSheet);
            sheetSide.Children.Add(sheetButtons);
            _sheetList = new ListBox
            {
                Tag = "reviews-sheet-list",
                Background = Chrome.FieldBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Padding = new Thickness(0)
            };
            _sheetList.SelectionChanged += delegate
            {
                if (_loading || _project == null) return;
                var index = _sheetList.SelectedIndex;
                LoadSheet(index >= 0 && index < _project.ReviewSheets.Count ? _project.ReviewSheets[index] : null);
            };
            sheetSide.Children.Add(_sheetList);
            _sheetsPage.Children.Add(sheetSide);

            var sheetMain = new DockPanel();
            Grid.SetColumn(sheetMain, 1);
            _sheetActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            SetDock(_sheetActions, Dock.Top);
            _previewToggle = Buttons.TextToggle("Aperçu", "Voir la fiche telle que le relecteur la remplira", Buttons.Bar, Buttons.Look.Outline);
            _previewToggle.Tag = "reviews-preview";
            _previewToggle.Click += delegate { TogglePreview(); };
            _sheetActions.Children.Add(_previewToggle);
            _sheetActions.Children.Add(SheetAction("copy-simple-bold", "Dupliquer", "Une copie de cette fiche, à modifier sans toucher à l'original", "reviews-duplicate", delegate { if (_sheet != null) { var copy = _sheet.Fresh(); copy.Name = _sheet.Name + " (copie)"; foreach (var block in copy.Blocks) { block.Id = Guid.NewGuid().ToString("N"); foreach (var field in block.Fields) field.Id = Guid.NewGuid().ToString("N"); } AddSheet(copy); } }));
            _sheetActions.Children.Add(SheetAction("files-bold", "Exporter (.loupe)…", "Écrire ce modèle dans un fichier, pour le donner à un autre auteur ou à un comité", "reviews-export-sheet", delegate { if (_sheet != null && ExportSheetRequested != null) ExportSheetRequested(_sheet); }));
            _sheetActions.Children.Add(SheetAction("document-file", "Fiche vierge en PDF…", "La fiche à imprimer et à remplir à la main", "reviews-sheet-pdf", delegate { if (_sheet != null && PdfRequested != null) PdfRequested(_sheet, null, null); }));
            _sheetActions.Children.Add(SheetAction("trash-bold", "Supprimer", "Retirer cette fiche du projet — les envois déjà partis gardent la leur", "reviews-delete-sheet", delegate { DeleteSheet(); }));
            sheetMain.Children.Add(_sheetActions);
            var sheetBody = new Panel();
            _editor = new StackPanel { Tag = "reviews-editor", MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 12, 0) };
            _editorScroll = new ScrollViewer { Content = _editor, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            sheetBody.Children.Add(_editorScroll);
            _preview = new ReviewSheetForm { MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 12, 0) };
            _previewScroll = new ScrollViewer { Content = _preview, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
            sheetBody.Children.Add(_previewScroll);
            sheetMain.Children.Add(sheetBody);
            _sheetsPage.Children.Add(sheetMain);
            body.Children.Add(_sheetsPage);

            Children.Add(body);
            ShowTab(false);
        }

        private static Button SheetAction(string icon, string label, string tip, string tag, Action run)
        {
            var button = Buttons.IconText(icon, label, tip, Buttons.Bar, Buttons.Look.Outline);
            button.Tag = tag;
            button.Margin = new Thickness(6, 0, 0, 0);
            button.Click += delegate { run(); };
            return button;
        }

        // ============================================================ charger

        public void Load(Project project)
        {
            _project = project;
            _sheet = null;
            Refresh();
        }

        /// <summary>Rebâtit les deux volets depuis le projet (un envoi vient de partir, un retour d'arriver).</summary>
        public void Refresh()
        {
            RebuildSendings();
            RebuildSheetList();
        }

        private void ShowTab(bool sheets)
        {
            _sendingsTab.IsChecked = !sheets;
            _sheetsTab.IsChecked = sheets;
            _sendingsScroll.IsVisible = !sheets;
            _sheetsPage.IsVisible = sheets;
        }

        private void Touch()
        {
            if (Changed != null) Changed();
        }

        private static string Day(string date)
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(date) && DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                return parsed.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));
            return date ?? "";
        }

        // ============================================================ envois et retours

        private void RebuildSendings()
        {
            _sendings.Children.Clear();
            if (_project == null) return;
            if (_project.ReviewSendings.Count == 0)
            {
                _sendings.Children.Add(new TextBlock
                {
                    Tag = "reviews-empty",
                    Text = "Aucun envoi pour l'instant.\n\nOuvrez un livre ou un écrit, puis « Envoyer en relecture… » — ou clic droit sur lui dans la Pile. Marabook écrit un fichier .beta à transmettre à vos relecteurs ; quand ils vous le rendent, « Rapatrier des relectures… » ramène ici leurs remarques et leurs fiches.",
                    Foreground = Chrome.SoftText,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 640,
                    HorizontalAlignment = HorizontalAlignment.Left
                });
                return;
            }
            // Les plus récents d'abord.
            for (var i = _project.ReviewSendings.Count - 1; i >= 0; i--)
                _sendings.Children.Add(BuildSending(_project.ReviewSendings[i]));
        }

        private Control BuildSending(ReviewSending sending)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var returns = ReviewFlow.ReturnsOf(_project, sending.Id);
            var panel = new StackPanel();
            var head = new DockPanel();
            var state = new Border
            {
                Background = sending.Closed ? Chrome.BarBg : Chrome.AccentTint,
                BorderBrush = sending.Closed ? Chrome.Border : Chrome.AccentSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 1, 9, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = sending.Closed ? "Clos" : returns.Count == 0 ? "En attente des retours" : returns.Count == 1 ? "1 retour" : returns.Count + " retours",
                    FontSize = 11,
                    Foreground = sending.Closed ? Chrome.SoftText : Chrome.AccentStrong
                }
            };
            SetDock(state, Dock.Right);
            head.Children.Add(state);
            head.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(sending.Title) ? "(sans titre)" : sending.Title, Foreground = Chrome.Ink, FontSize = 16, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(head);
            var parts = new List<string>();
            parts.Add("envoyé le " + Day(sending.Date));
            parts.Add(sending.Texts.Count == 1 ? "1 écrit" : sending.Texts.Count + " écrits");
            parts.Add(sending.Words.ToString("N0", fr) + " mots");
            parts.Add(sending.Sheet == null ? "sans fiche" : "fiche « " + sending.Sheet.Name + " »");
            if (!string.IsNullOrEmpty(sending.Deadline)) parts.Add("à rendre avant le " + Day(sending.Deadline));
            if (sending.AuthorHidden) parts.Add("auteur masqué");
            panel.Children.Add(new TextBlock { Text = string.Join("  ·  ", parts.ToArray()), Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            if (sending.Readers.Count > 0)
            {
                var waiting = new List<string>();
                foreach (var reader in sending.Readers)
                    if (!returns.Exists(delegate(ReviewReturn r) { return string.Equals(r.DisplayReader, reader, StringComparison.CurrentCultureIgnoreCase); })) waiting.Add(reader);
                panel.Children.Add(new TextBlock
                {
                    Tag = "reviews-waiting",
                    Text = waiting.Count == 0 ? "Tous les relecteurs nommés ont rendu." : "Pas encore de retour de : " + string.Join(", ", waiting.ToArray()) + ".",
                    Foreground = Chrome.SoftText,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            foreach (var r in returns) panel.Children.Add(BuildReturn(sending, r));

            var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (returns.Count > 0)
            {
                actions.Children.Add(CardAction("Lire les retours", "Le texte tel qu'il est parti, les remarques de tous les relecteurs posées dessus", "reviews-open", true, delegate { if (OpenRequested != null) OpenRequested(sending, null); }));
                actions.Children.Add(CardAction("Reporter sur le texte courant…", "Poser ces remarques sur vos écrits d'aujourd'hui : chacune y cherche son passage (annulable)", "reviews-report", false, delegate { if (ReportRequested != null) ReportRequested(sending); }));
            }
            actions.Children.Add(CardAction("Réécrire le fichier…", "Écrire de nouveau le fichier .beta de cet envoi — le même texte, celui de la version d'envoi", "reviews-resend", false, delegate { if (ResendRequested != null) ResendRequested(sending); }));
            actions.Children.Add(CardAction(sending.Closed ? "Rouvrir" : "Clore", sending.Closed ? "Attendre de nouveau des retours pour cet envoi" : "Je n'attends plus de retour pour cet envoi", "reviews-close", false, delegate
            {
                sending.Closed = !sending.Closed;
                Touch();
                RebuildSendings();
            }));
            actions.Children.Add(CardAction("Supprimer l'envoi", "Retirer l'envoi et ses retours du projet. Ce que vous avez déjà reporté sur vos textes y reste.", "reviews-remove", false, delegate { if (RemoveSendingRequested != null) RemoveSendingRequested(sending); }));
            panel.Children.Add(actions);

            return new Border
            {
                Tag = "reviews-sending",
                MinWidth = 680,
                Background = Chrome.BarBgLight,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(8),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 12),
                Child = panel
            };
        }

        private static Button CardAction(string label, string tip, string tag, bool primary, Action run)
        {
            var button = Buttons.Text(label, tip, Buttons.Compact, primary ? Buttons.Look.Primary : Buttons.Look.Outline);
            button.Tag = tag;
            button.Margin = new Thickness(0, 4, 6, 0);
            button.Click += delegate { run(); };
            return button;
        }

        private Control BuildReturn(ReviewSending sending, ReviewReturn r)
        {
            var panel = new StackPanel();
            var head = new DockPanel();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            SetDock(buttons, Dock.Right);
            var read = Buttons.Text("Lire", "Ses remarques seules, sur le texte envoyé — et sa fiche", Buttons.Compact, Buttons.Look.Outline);
            read.Tag = "reviews-return-open";
            read.Click += delegate { if (OpenRequested != null) OpenRequested(sending, r); };
            buttons.Children.Add(read);
            if (sending.Sheet != null && r.Answers != null && !r.Answers.IsEmpty)
            {
                var pdf = Buttons.Text("Fiche en PDF…", "Sa fiche remplie, à imprimer ou à archiver", Buttons.Compact, Buttons.Look.Outline);
                pdf.Tag = "reviews-return-pdf";
                pdf.Margin = new Thickness(6, 0, 0, 0);
                pdf.Click += delegate { if (PdfRequested != null) PdfRequested(sending.Sheet, r.Answers, r.DisplayReader); };
                buttons.Children.Add(pdf);
            }
            var remove = Buttons.Text("Retirer", "Retirer ce retour du projet", Buttons.Compact, Buttons.Look.Calm);
            remove.Tag = "reviews-return-remove";
            remove.Margin = new Thickness(6, 0, 0, 0);
            remove.Click += delegate { if (RemoveReturnRequested != null) RemoveReturnRequested(r); };
            buttons.Children.Add(remove);
            head.Children.Add(buttons);
            var who = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            who.Children.Add(new TextBlock { Text = r.DisplayReader, Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold });
            who.Children.Add(new TextBlock
            {
                Text = "  —  " + ReviewFlow.Describe(r) + (r.Rendered && !string.IsNullOrEmpty(r.ReturnedAt) ? ", rendue le " + Day(r.ReturnedAt) : ""),
                Foreground = Chrome.SoftText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });
            head.Children.Add(who);
            panel.Children.Add(head);

            var chips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var pair in ReviewFlow.KindCounts(r.Notes))
            {
                var chip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
                chip.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.Parse(ReviewKinds.Color(pair.Key))), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 5, 0) });
                chip.Children.Add(new TextBlock { Text = (pair.Key.Length == 0 ? "Sans nature" : ReviewKinds.Label(pair.Key)) + " " + pair.Value, FontSize = 11, Foreground = Chrome.SoftText });
                chips.Children.Add(chip);
            }
            if (chips.Children.Count > 0) panel.Children.Add(chips);
            if (sending.Sheet != null && r.Answers != null && !r.Answers.IsEmpty)
            {
                var averageBlock = sending.Sheet.First(ReviewBlockKind.Average);
                var lines = new List<string>();
                var average = ReviewMath.AverageText(sending.Sheet, r.Answers, averageBlock == null ? 5 : averageBlock.Scale);
                if (average != "—") lines.Add("Moyenne " + average);
                var verdict = ReviewMath.Verdict(sending.Sheet, r.Answers);
                if (verdict.Length > 0) lines.Add(verdict);
                if (lines.Count > 0)
                    panel.Children.Add(new TextBlock { Tag = "reviews-return-sheet", Text = string.Join("  ·  ", lines.ToArray()), Foreground = Chrome.Ink, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
                var failed = ReviewMath.Disqualified(sending.Sheet, r.Answers);
                if (failed.Count > 0)
                {
                    var names = new List<string>();
                    foreach (var block in failed) names.Add(block.Title);
                    panel.Children.Add(new TextBlock { Text = "Disqualifiant : " + string.Join(", ", names.ToArray()), Foreground = Chrome.Danger, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                }
            }
            var readCount = 0;
            foreach (var text in sending.Texts) if (r.ReadItems.Contains(text.ItemId)) readCount++;
            if (sending.Texts.Count > 1)
                panel.Children.Add(new TextBlock
                {
                    Text = readCount == 0 ? "N'a coché aucun écrit comme lu." : readCount == sending.Texts.Count ? "A tout lu." : "A lu " + readCount + " écrit" + (readCount > 1 ? "s" : "") + " sur " + sending.Texts.Count + ".",
                    Foreground = Chrome.SoftText,
                    FontSize = 12,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            return new Border
            {
                Tag = "reviews-return",
                Background = Chrome.FieldBg, // jamais le « papier » : il reste blanc sous le thème sombre (02/12)
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Padding = new Thickness(12, 8, 12, 9),
                Margin = new Thickness(0, 10, 0, 0),
                Child = panel
            };
        }

        // ============================================================ fiches : la liste

        private void RebuildSheetList()
        {
            _loading = true;
            _sheetList.Items.Clear();
            if (_project != null)
                foreach (var sheet in _project.ReviewSheets)
                {
                    var row = new StackPanel { Margin = new Thickness(2, 3, 2, 3) };
                    row.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(sheet.Name) ? "(sans nom)" : sheet.Name, Foreground = Chrome.Ink, TextTrimming = TextTrimming.CharacterEllipsis });
                    row.Children.Add(new TextBlock { Text = sheet.Blocks.Count == 0 ? "vide" : sheet.Blocks.Count == 1 ? "1 bloc" : sheet.Blocks.Count + " blocs", Foreground = Chrome.SoftText, FontSize = 11 });
                    _sheetList.Items.Add(new ListBoxItem { Content = row, Tag = sheet.Id, Padding = new Thickness(8, 3, 8, 3) });
                }
            var keep = _project == null || _sheet == null ? -1 : _project.ReviewSheets.IndexOf(_sheet);
            if (keep < 0 && _project != null && _project.ReviewSheets.Count > 0) keep = 0;
            _sheetList.SelectedIndex = keep;
            _loading = false;
            LoadSheet(keep >= 0 ? _project.ReviewSheets[keep] : null);
        }

        private void AddSheet(ReviewSheet sheet)
        {
            if (_project == null || sheet == null) return;
            _project.ReviewSheets.Add(sheet);
            _sheet = sheet;
            Touch();
            RebuildSheetList();
        }

        private void NewSheet(ReviewSheet model)
        {
            AddSheet(model ?? new ReviewSheet { Name = "Nouvelle fiche" });
        }

        /// <summary>Une fiche importée d'un .loupe par la coquille : la voici dans la liste, choisie.</summary>
        public void Added(ReviewSheet sheet)
        {
            _sheet = sheet;
            ShowTab(true);
            RebuildSheetList();
        }

        private void DeleteSheet()
        {
            if (_project == null || _sheet == null) return;
            _project.ReviewSheets.Remove(_sheet);
            _sheet = null;
            Touch();
            RebuildSheetList();
        }

        private void TogglePreview()
        {
            var on = _previewToggle.IsChecked == true && _sheet != null;
            _previewScroll.IsVisible = on;
            _editorScroll.IsVisible = !on;
            if (on) _preview.Load(_sheet, new ReviewAnswers(), false);
        }

        // ============================================================ fiches : le constructeur

        private void LoadSheet(ReviewSheet sheet)
        {
            _sheet = sheet;
            _sheetActions.IsVisible = sheet != null;
            if (_previewToggle.IsChecked == true) { _previewToggle.IsChecked = false; TogglePreview(); }
            RebuildEditor();
        }

        private void RefreshSheetRow()
        {
            if (_project == null || _sheet == null) return;
            var index = _project.ReviewSheets.IndexOf(_sheet);
            if (index < 0 || index >= _sheetList.Items.Count) return;
            var item = _sheetList.Items[index] as ListBoxItem;
            var row = item == null ? null : item.Content as StackPanel;
            if (row == null || row.Children.Count < 2) return;
            ((TextBlock)row.Children[0]).Text = string.IsNullOrWhiteSpace(_sheet.Name) ? "(sans nom)" : _sheet.Name;
            ((TextBlock)row.Children[1]).Text = _sheet.Blocks.Count == 0 ? "vide" : _sheet.Blocks.Count == 1 ? "1 bloc" : _sheet.Blocks.Count + " blocs";
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock { Text = text, Foreground = Chrome.SoftText, FontSize = 12, Margin = new Thickness(0, 8, 0, 3) };
        }

        private TextBox Box(string value, string tag, bool multiline, Action<string> write)
        {
            var box = new TextBox { Text = value ?? "", Tag = tag, TextWrapping = TextWrapping.Wrap, AcceptsReturn = multiline };
            if (multiline) { box.MinHeight = 62; box.VerticalContentAlignment = VerticalAlignment.Top; }
            box.TextChanged += delegate
            {
                if (_loading) return;
                write(box.Text ?? "");
                Touch();
            };
            return box;
        }

        private void RebuildEditor()
        {
            _loading = true;
            _editor.Children.Clear();
            if (_sheet == null)
            {
                _editor.Children.Add(new TextBlock
                {
                    Text = "Aucune fiche de relecture dans ce projet. Créez-en une — vide, ou à partir d'un modèle — ou importez un fichier .loupe.",
                    Foreground = Chrome.SoftText,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 520,
                    HorizontalAlignment = HorizontalAlignment.Left
                });
                _loading = false;
                return;
            }
            var sheet = _sheet;
            _editor.Children.Add(Label("Nom de la fiche"));
            _editor.Children.Add(Box(sheet.Name, "reviews-sheet-name", false, delegate(string text) { sheet.Name = text; RefreshSheetRow(); }));
            _editor.Children.Add(Label("En deux mots (pour vous y retrouver)"));
            _editor.Children.Add(Box(sheet.Description, "reviews-sheet-description", false, delegate(string text) { sheet.Description = text; }));
            _editor.Children.Add(new TextBlock { Text = "Les blocs, dans l'ordre où le relecteur les remplit", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 18, 0, 6) });
            for (var i = 0; i < sheet.Blocks.Count; i++) _editor.Children.Add(BuildBlockEditor(sheet, sheet.Blocks[i], i));

            var add = Buttons.IconText("plus-bold", "Ajouter un bloc ▾", "Ajouter un bloc à la fin de la fiche", Buttons.Bar, Buttons.Look.Primary);
            add.Tag = "reviews-add-block";
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Margin = new Thickness(0, 4, 0, 20);
            add.Click += delegate
            {
                var menu = new ContextMenu { PlacementTarget = add, Placement = PlacementMode.Top };
                foreach (var kind in ReviewBlockKind.All)
                {
                    var k = kind;
                    var entry = new MenuItem { Header = ReviewBlockKind.Label(k), Tag = "add-block:" + k };
                    ToolTip.SetTip(entry, KindTip(k));
                    entry.Click += delegate { Avalonia.Threading.Dispatcher.UIThread.Post(delegate { AddBlock(k); }, Avalonia.Threading.DispatcherPriority.Background); };
                    menu.Items.Add(entry);
                }
                Ui.ShowMenu(menu, add);
            };
            _editor.Children.Add(add);
            _loading = false;
        }

        private static string KindTip(string kind)
        {
            switch (kind)
            {
                case ReviewBlockKind.Header: return "Des champs courts en tête de fiche : le manuscrit, l'auteur, la longueur — Marabook peut les remplir seul";
                case ReviewBlockKind.Score: return "Un critère noté, avec son commentaire ; il peut être disqualifiant";
                case ReviewBlockKind.Average: return "La moyenne des critères notés, calculée";
                case ReviewBlockKind.Choice: return "Un choix parmi plusieurs : l'avis global";
                case ReviewBlockKind.Flags: return "Des cases à cocher et un texte : les signalements";
                default: return "Une question, une réponse rédigée";
            }
        }

        private void AddBlock(string kind)
        {
            if (_sheet == null) return;
            var block = new ReviewBlock { Kind = kind, Title = ReviewBlockKind.Label(kind) };
            if (kind == ReviewBlockKind.Header)
            {
                block.Title = "Le manuscrit";
                block.Fields.Add(new ReviewField { Label = "Manuscrit", Source = ReviewField.SourceTitle });
                block.Fields.Add(new ReviewField { Label = "Auteur·ice", Source = ReviewField.SourceAuthor });
            }
            else if (kind == ReviewBlockKind.Choice) block.Options.AddRange(new[] { "Favorable", "Favorable sous conditions", "Défavorable" });
            else if (kind == ReviewBlockKind.Flags) block.Options.Add("Avertissements de contenu");
            else if (kind == ReviewBlockKind.Average) block.Title = "Moyenne";
            _sheet.Blocks.Add(block);
            Touch();
            RefreshSheetRow();
            RebuildEditor();
            Ui.Post(Avalonia.Threading.DispatcherPriority.Loaded, delegate { _editorScroll.ScrollToEnd(); });
        }

        private Control BuildBlockEditor(ReviewSheet sheet, ReviewBlock block, int index)
        {
            var panel = new StackPanel();
            var head = new DockPanel();
            var moves = new StackPanel { Orientation = Orientation.Horizontal };
            SetDock(moves, Dock.Right);
            var up = Buttons.Text("↑", "Monter ce bloc", Buttons.Compact, Buttons.Look.Calm);
            up.Tag = "reviews-block-up";
            up.IsEnabled = index > 0;
            up.Click += delegate { Move(sheet, block, -1); };
            var down = Buttons.Text("↓", "Descendre ce bloc", Buttons.Compact, Buttons.Look.Calm);
            down.Tag = "reviews-block-down";
            down.IsEnabled = index < sheet.Blocks.Count - 1;
            down.Click += delegate { Move(sheet, block, 1); };
            var remove = Buttons.Icon("x-bold", "Retirer ce bloc de la fiche", Buttons.Compact, Buttons.Look.Calm);
            remove.Tag = "reviews-block-remove";
            remove.Click += delegate
            {
                sheet.Blocks.Remove(block);
                Touch();
                RefreshSheetRow();
                RebuildEditor();
            };
            moves.Children.Add(up);
            moves.Children.Add(down);
            moves.Children.Add(remove);
            head.Children.Add(moves);
            head.Children.Add(new TextBlock { Text = ReviewBlockKind.Label(block.Kind).ToUpper(CultureInfo.CurrentCulture), Foreground = Chrome.FaintText, FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(head);

            panel.Children.Add(Label(block.Kind == ReviewBlockKind.Score ? "Le critère" : "Titre"));
            panel.Children.Add(Box(block.Title, "reviews-block-title", false, delegate(string text) { block.Title = text; }));
            if (block.Kind != ReviewBlockKind.Average)
            {
                panel.Children.Add(Label("Consigne (facultative)"));
                panel.Children.Add(Box(block.Hint, "reviews-block-hint", false, delegate(string text) { block.Hint = text; }));
            }

            switch (block.Kind)
            {
                case ReviewBlockKind.Text:
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                    row.Children.Add(new TextBlock { Text = "Longueur indicative :", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                    var lines = new ComboBox { Tag = "reviews-block-lines", MinWidth = 110 };
                    var choices = new[] { 1, 2, 3, 4, 6, 8, 12 };
                    foreach (var n in choices) lines.Items.Add(n == 1 ? "1 ligne" : n + " lignes");
                    lines.SelectedIndex = Math.Max(0, Array.FindLastIndex(choices, delegate(int n) { return n <= Math.Max(1, block.Lines); }));
                    lines.SelectionChanged += delegate { if (_loading || lines.SelectedIndex < 0) return; block.Lines = choices[lines.SelectedIndex]; Touch(); };
                    row.Children.Add(lines);
                    panel.Children.Add(row);
                    break;
                }
                case ReviewBlockKind.Score:
                case ReviewBlockKind.Average:
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                    row.Children.Add(new TextBlock { Text = block.Kind == ReviewBlockKind.Average ? "Ramenée sur :" : "Noté sur :", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                    var scale = new ComboBox { Tag = "reviews-block-scale", MinWidth = 80 };
                    var scales = new[] { 3, 4, 5, 6, 10, 20 };
                    foreach (var n in scales) scale.Items.Add(n.ToString());
                    scale.SelectedIndex = Math.Max(0, Array.FindLastIndex(scales, delegate(int n) { return n <= ReviewBlock.ClampScale(block.Scale); }));
                    scale.SelectionChanged += delegate { if (_loading || scale.SelectedIndex < 0) return; block.Scale = scales[scale.SelectedIndex]; Touch(); };
                    row.Children.Add(scale);
                    panel.Children.Add(row);
                    if (block.Kind == ReviewBlockKind.Score)
                    {
                        var disqualifying = new CheckBox { Tag = "reviews-block-disqualifying", IsChecked = block.Disqualifying, Margin = new Thickness(0, 8, 0, 0), Content = new TextBlock { Text = "Critère disqualifiant", TextWrapping = TextWrapping.Wrap } };
                        ToolTip.SetTip(disqualifying, "Sa note la plus basse est relevée à part, quelle que soit la moyenne : hors ligne éditoriale, invendable…");
                        disqualifying.IsCheckedChanged += delegate { if (_loading) return; block.Disqualifying = disqualifying.IsChecked == true; Touch(); };
                        panel.Children.Add(disqualifying);
                        var comment = new CheckBox { Tag = "reviews-block-comment", IsChecked = block.WithComment, Margin = new Thickness(0, 4, 0, 0), Content = new TextBlock { Text = "Avec un commentaire sous la note", TextWrapping = TextWrapping.Wrap } };
                        comment.IsCheckedChanged += delegate { if (_loading) return; block.WithComment = comment.IsChecked == true; Touch(); };
                        panel.Children.Add(comment);
                    }
                    break;
                }
                case ReviewBlockKind.Choice:
                case ReviewBlockKind.Flags:
                    panel.Children.Add(Label(block.Kind == ReviewBlockKind.Choice ? "Les choix, un par ligne" : "Les cases à cocher, une par ligne"));
                    panel.Children.Add(Box(string.Join("\n", block.Options.ToArray()), "reviews-block-options", true, delegate(string text)
                    {
                        block.Options.Clear();
                        foreach (var line in text.Replace("\r", "").Split('\n'))
                            if (line.Trim().Length > 0) block.Options.Add(line.Trim());
                    }));
                    break;
                case ReviewBlockKind.Header:
                    panel.Children.Add(Label("Les champs"));
                    foreach (var field in block.Fields) panel.Children.Add(BuildFieldEditor(block, field));
                    var addField = Buttons.IconText("plus-bold", "Ajouter un champ", null, Buttons.Compact, Buttons.Look.Outline);
                    addField.Tag = "reviews-field-add";
                    addField.HorizontalAlignment = HorizontalAlignment.Left;
                    addField.Margin = new Thickness(0, 6, 0, 0);
                    addField.Click += delegate
                    {
                        block.Fields.Add(new ReviewField { Label = "Champ" });
                        Touch();
                        RebuildEditor();
                    };
                    panel.Children.Add(addField);
                    break;
            }

            return new Border
            {
                Tag = "reviews-block",
                Background = Chrome.BarBgLight,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(6),
                Padding = new Thickness(14, 10, 14, 12),
                Margin = new Thickness(0, 0, 0, 10),
                Child = panel
            };
        }

        private Control BuildFieldEditor(ReviewBlock block, ReviewField field)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = Box(field.Label, "reviews-field-label", false, delegate(string text) { field.Label = text; });
            row.Children.Add(label);
            var source = new ComboBox { Tag = "reviews-field-source", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(6, 0, 0, 0) };
            ToolTip.SetTip(source, "Ce que Marabook inscrit seul dans ce champ au moment de l'envoi");
            foreach (var s in ReviewField.Sources) source.Items.Add(ReviewField.SourceLabel(s));
            source.SelectedIndex = Math.Max(0, Array.IndexOf(ReviewField.Sources, field.Source ?? ""));
            source.SelectionChanged += delegate { if (_loading || source.SelectedIndex < 0) return; field.Source = ReviewField.Sources[source.SelectedIndex]; Touch(); };
            Grid.SetColumn(source, 1);
            row.Children.Add(source);
            var remove = Buttons.Icon("x-bold", "Retirer ce champ", Buttons.Compact, Buttons.Look.Calm);
            remove.Margin = new Thickness(4, 0, 0, 0);
            remove.Click += delegate
            {
                block.Fields.Remove(field);
                Touch();
                RebuildEditor();
            };
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
            return row;
        }

        private void Move(ReviewSheet sheet, ReviewBlock block, int step)
        {
            var index = sheet.Blocks.IndexOf(block);
            var target = index + step;
            if (index < 0 || target < 0 || target >= sheet.Blocks.Count) return;
            sheet.Blocks.RemoveAt(index);
            sheet.Blocks.Insert(target, block);
            Touch();
            RebuildEditor();
        }
    }
}
