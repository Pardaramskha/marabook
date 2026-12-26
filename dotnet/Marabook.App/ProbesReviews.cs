using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.App
{
    /// <summary>SONDE DES RELECTURES (02/12/2026, Rémi) — le premier jalon, joué de bout en bout À L'ÉCRAN :
    /// « Envoyer en relecture… » au clic droit, la page Relectures de la section Outils, la fenêtre
    /// d'envoi, le fichier .beta écrit ; le MODE RELECTURE (texte figé, remarque posée sur une sélection,
    /// fiche remplie, écrit coché lu, relecture rendue) ; le rapatriement ; les retours lus sur le texte
    /// envoyé ; le report sur un texte qui a bougé, annulable ; la bulle au nom du relecteur et son
    /// filtre ; le constructeur de fiche ; la fiche en PDF.
    /// MARABOOK_PROBE_ONLY=relectures la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeReviews(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- les relectures : envoyer, relire, rapatrier, reporter (2.0.0)");
            var added = new List<BinderItem>();
            var dir = Path.Combine(Path.GetTempPath(), "marabook-sonde-relectures-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var sheetsBefore = new List<ReviewSheet>(project.ReviewSheets);
            ReviewWindow reader = null, returnsWindow = null;
            SendReviewDialog dialog = null;
            try
            {
                shell.HideVeilForProbe();
                var writings = project.Category(Project.KeyWritings);
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Le Désert des arbres (sonde)", Book = new BookInfo() };
                book.Parent = writings; writings.Children.Add(book); added.Add(book);
                Func<string, string, BinderItem> text = delegate(string title, string body)
                {
                    var item = new BinderItem { Kind = ItemKind.Text, Title = title, Document = TextDocument.FromPlainText(body), Page = book.Book.Template.Clone() };
                    item.Parent = book; book.Children.Add(item);
                    return item;
                };
                var one = text("Chapitre un (relecture)", "Il pleuvait sur la ville depuis trois jours.\nPersonne ne s'en plaignait vraiment.\nMarthe ferma la fenêtre et retourna à sa table.");
                var two = text("Chapitre deux (relecture)", "Le lendemain, le soleil revint.\nMarthe sortit sans son manteau.");
                var three = text("Chapitre trois (relecture)", "Rien ne se passa ce jour-là.");
                shell.Binder.ExpandForProbe(book.Id);
                await Settle();

                // ================================================== le clic droit, la page de la Pile
                Check(MenuLabels(shell.Binder.BuildContextMenu(book)).Contains("Envoyer en relecture…") && MenuLabels(shell.Binder.BuildContextMenu(one)).Contains("Envoyer en relecture…"),
                    "clic droit sur un livre ou sur un écrit : « Envoyer en relecture… »");
                Check(MenuLabels(shell.Binder.BuildContextMenu(one, true)).Contains("Envoyer en relecture…"), "les tuiles du Tableau, qui offrent le menu de la Pile, l'ont aussi");
                Check(shell.BatchLabelsForProbe(new List<BinderItem> { one, two }).Contains("Envoyer en relecture…"), "…et une sélection de plusieurs écrits");
                var sheetItem = project.AllItems().FirstOrDefault(delegate(BinderItem each) { return each.Kind == ItemKind.Sheet; });
                Check(sheetItem == null || !MenuLabels(shell.Binder.BuildContextMenu(sheetItem)).Contains("Envoyer en relecture…"), "pas sur une fiche");
                shell.ShowReviews();
                for (var i = 0; i < 3; i++) await Settle();
                var page = shell.ReviewsForProbe;
                Check(page != null && page.IsVisible && shell.CurrentForProbe != null && shell.CurrentForProbe.Id == MainWindow.ReviewsItemId, "la page « Relectures » s'ouvre depuis la section Outils de la Pile");
                Check(page.SendingsForProbe.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return "reviews-empty".Equals(b.Tag); }), "sans envoi, elle dit comment commencer");
                Check(project.ReviewSheets.Count >= 2 && page.SheetListForProbe.ItemCount == project.ReviewSheets.Count, "le projet a ses fiches de relecture d'office (" + project.ReviewSheets.Count + ")");
                Shot(page, "relectures-page-vide.png");

                // ================================================== la fenêtre d'envoi
                List<BinderItem> preselected;
                BinderItem commonBook;
                var candidates = MainWindow.ReviewCandidates(new List<BinderItem> { book }, out preselected, out commonBook);
                Check(candidates.Count == 3 && preselected == null && commonBook == book, "un livre propose tous ses écrits, dans l'ordre, tous cochés");
                var fromText = MainWindow.ReviewCandidates(new List<BinderItem> { two }, out preselected, out commonBook);
                Check(fromText.Count == 3 && preselected != null && preselected.Count == 1 && preselected[0] == two, "un écrit d'un livre propose ceux du livre, lui seul coché");
                dialog = SendReviewDialog.BuildForProbe(project, candidates, null, book.Title);
                dialog.Show();
                for (var i = 0; i < 2; i++) await Settle();
                Check(dialog.BoxesForProbe.Count == 3 && dialog.CountForProbe.StartsWith("3 écrits") && dialog.CanSendForProbe && dialog.SheetForProbe.ItemCount == project.ReviewSheets.Count + 1,
                    "la fenêtre d'envoi : trois écrits cochés, leur compte de mots, les fiches du projet au choix (" + dialog.CountForProbe + ")");
                dialog.BoxesForProbe[2].IsChecked = false;
                dialog.DeadlineForProbe.Text = "15/01/2027";
                dialog.ReadersForProbe.Text = "Clara\nYannis";
                dialog.SheetForProbe.SelectedIndex = 1;
                dialog.MessageForProbe.Text = "Soyez francs, surtout sur le rythme.";
                await Settle();
                var built = dialog.ResultForProbe();
                Check(built.Items.Count == 2 && built.Deadline == "2027-01-15" && built.Readers.Count == 2 && built.Sheet == project.ReviewSheets[0] && built.MarkBeta,
                    "son choix : deux écrits, l'échéance lue, deux relecteurs nommés, la fiche");
                Shot(dialog, "relectures-envoyer.png");
                dialog.DeadlineForProbe.Text = "bientôt";
                await Settle();
                Check(!dialog.CanSendForProbe && dialog.ErrorForProbe.Contains("date"), "une échéance illisible est refusée, et dite");
                dialog.DeadlineForProbe.Text = "";
                foreach (var box in dialog.BoxesForProbe) box.IsChecked = false;
                await Settle();
                Check(!dialog.CanSendForProbe && dialog.ErrorForProbe.Contains("au moins un écrit"), "aucun écrit coché : pas d'envoi");
                dialog.Close();
                dialog = null;
                await Settle();

                // ================================================== envoyer pour de bon
                var betaPath = Path.Combine(dir, "envoi.beta");
                MainWindow.ReviewSilentForProbe = true;
                MainWindow.ReviewSavePathForProbe = delegate(string suggested) { return betaPath; };
                SendReviewDialog.AnswerForProbe = delegate(List<BinderItem> offered)
                {
                    return new SendReviewChoice
                    {
                        Title = "Le Désert — premier jet",
                        Items = new List<BinderItem> { one, two },
                        Sheet = project.ReviewSheets[0],
                        Message = "Soyez francs, surtout sur le rythme.",
                        Deadline = "2027-01-15",
                        MarkBeta = true
                    };
                };
                var snapshotsBefore = project.Snapshots.Count;
                await shell.SendToReviewForProbe(new List<BinderItem> { book });
                for (var i = 0; i < 3; i++) await Settle();
                var sending = project.ReviewSendings.LastOrDefault();
                Check(sending != null && sending.Title == "Le Désert — premier jet" && sending.Texts.Count == 2 && sending.Sheet != null && File.Exists(betaPath),
                    "l'envoi est retenu dans le projet, et le fichier .beta écrit");
                Check(project.Snapshots.Count == snapshotsBefore + 2 && SnapshotStore.Of(project, one.Id).Any(delegate(Snapshot s) { return s.Origin == SnapshotOrigin.Review; }),
                    "une version « Envoyé en relecture » par écrit parti");
                Check(one.Status == "beta" && two.Status == "beta" && three.Status != "beta", "les écrits envoyés passent à l'état « Bêta » — pas les autres");
                Check(shell.UndoForProbe() && one.Status != "beta" && project.ReviewSendings.Contains(sending), "Annuler rend leur état aux écrits ; l'envoi, lui, est parti");
                Check(page.SendingsForProbe.GetVisualDescendants().OfType<Border>().Count(delegate(Border b) { return "reviews-sending".Equals(b.Tag); }) == 1, "la page Relectures montre l'envoi");

                // ================================================== un fichier par relecteur
                var perReader = Path.Combine(dir, "par-relecteur");
                Directory.CreateDirectory(perReader);
                MainWindow.ReviewFolderForProbe = delegate { return perReader; };
                SendReviewDialog.AnswerForProbe = delegate(List<BinderItem> offered)
                {
                    return new SendReviewChoice { Title = "Le Désert — comité", Items = new List<BinderItem> { three }, AuthorHidden = true, Readers = new List<string> { "Clara", "Yannis" } };
                };
                await shell.SendToReviewForProbe(new List<BinderItem> { three });
                await Settle();
                var forClara = Path.Combine(perReader, "Le Désert — comité — pour Clara.beta");
                var forYannis = Path.Combine(perReader, "Le Désert — comité — pour Yannis.beta");
                Check(File.Exists(forClara) && File.Exists(forYannis) && Directory.GetFiles(perReader).Length == 2, "deux relecteurs nommés : un fichier chacun, à son nom");
                var claraPackage = File.Exists(forClara) ? BetaFile.Load(forClara) : null;
                Check(claraPackage != null && claraPackage.Reader == "Clara" && claraPackage.Author == "" && claraPackage.Sheet == null && claraPackage.Texts.Count == 1,
                    "…le sien la nomme d'avance ; auteur masqué, sans fiche, un seul écrit");
                var committee = project.ReviewSendings.LastOrDefault();
                Check(committee != null && committee != sending && committee.Readers.Count == 2 && three.Status != "beta", "l'envoi retient ses deux relecteurs ; « Bêta » décoché, l'état de l'écrit ne bouge pas");
                MainWindow.ReviewFolderForProbe = delegate { return null; };
                var sendingsBefore = project.ReviewSendings.Count;
                var versionsBefore = project.Snapshots.Count;
                await shell.SendToReviewForProbe(new List<BinderItem> { three });
                await Settle();
                Check(project.ReviewSendings.Count == sendingsBefore && project.Snapshots.Count == versionsBefore, "renoncer au moment de choisir le dossier : ni envoi ni version ne restent");
                SendReviewDialog.AnswerForProbe = null;

                // ================================================== le mode relecture
                reader = ReviewWindow.OpenReader(betaPath);
                reader.Show();
                for (var i = 0; i < 6; i++) await Settle();
                Check(reader.TitleForProbe == "Le Désert — premier jet" && reader.SubtitleForProbe.Contains("2 écrits") && reader.SubtitleForProbe.Contains("15 janvier 2027"),
                    "le relecteur ouvre le .beta : le titre, les écrits, l'échéance (" + reader.SubtitleForProbe + ")");
                Check(reader.ListForProbe.ItemCount == 2 && reader.CurrentForProbe != null && reader.CurrentForProbe.Id == one.Id && reader.SurfaceForProbe.ReadOnly,
                    "deux écrits, le premier ouvert — en lecture seule");
                Check(!ModalChrome.Applies(reader) && reader.SystemDecorations == SystemDecorations.Full && reader.CanResize, "c'est une vraie fenêtre : cadre du système, agrandissable, plein écran — pas un dialogue");
                reader.WindowState = WindowState.Maximized;
                await Settle();
                Check(reader.WindowState == WindowState.Maximized, "elle s'agrandit");
                reader.WindowState = WindowState.Normal;
                await Settle();
                Check(reader.GetVisualDescendants().OfType<GridSplitter>().Count() == 2, "deux poignées : la liste des écrits et le volet des remarques se redimensionnent");
                Check(reader.CurrentForProbe.Document != one.Document && reader.CurrentForProbe.Document.ToPlainText() == one.Document.ToPlainText(), "c'est une copie du texte, au caractère près");
                var before = reader.CurrentForProbe.Document.ToPlainText();
                reader.AnnotateForProbe(ReviewKinds.Typo);
                await Settle();
                Check(reader.Package.NoteCount == 0 && reader.StatusForProbe.Contains("Sélectionnez"), "annoter sans sélection : rien, et la fenêtre dit pourquoi");
                reader.SurfaceForProbe.SelectRange(0, 3, 11);
                await Settle();
                reader.AnnotateForProbe(ReviewKinds.Repetition);
                for (var i = 0; i < 3; i++) await Settle();
                var notes = reader.CurrentForProbe.Document.Annotations;
                Check(notes.Count == 1 && notes[0].Kind == ReviewKinds.Repetition && reader.CurrentForProbe.Document.AnnotatedText(notes[0].Id) == "pleuvait",
                    "un passage sélectionné, « Répétition » : la remarque est posée sur « pleuvait »");
                Check(reader.CurrentForProbe.Document.ToPlainText() == before, "…sans changer un caractère du texte");
                var cards = reader.NotesForProbe.GetVisualDescendants().OfType<Border>().Where(delegate(Border b) { return "review-note".Equals(b.Tag); }).ToList();
                var editor = reader.NotesForProbe.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(delegate(TextBox b) { return "review-note-text".Equals(b.Tag); });
                Check(cards.Count == 1 && editor != null, "sa carte s'ouvre à droite, prête à recevoir le commentaire");
                if (editor != null) editor.Text = "« pleuvait » revient deux fois dans la page.";
                await Settle();
                Check(notes[0].Text.StartsWith("« pleuvait »"), "le commentaire tapé est celui de la remarque");
                // La fiche : une note, la moyenne suit.
                reader.ShowFormForProbe(true);
                for (var i = 0; i < 2; i++) await Settle();
                var form = reader.FormForProbe;
                var header = reader.Package.Sheet.First(ReviewBlockKind.Header);
                Check(form.Sheet != null && reader.Package.Reading.Answers.Field(header.Fields[0].Id) == "Le Désert — premier jet", "la fiche jointe est là, son en-tête rempli seul");
                Check(form.GetVisualDescendants().OfType<TextBlock>().Count(delegate(TextBlock b) { return "review-field-computed".Equals(b.Tag); }) == 2
                    && form.GetVisualDescendants().OfType<TextBox>().Count(delegate(TextBox b) { return "review-field".Equals(b.Tag); }) == 3,
                    "« Signes » et « Pages estimées » se lisent, ils ne se modifient pas ; les trois autres champs de l'en-tête, si");
                var four = form.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(delegate(ToggleButton b) { return "review-score-4".Equals(b.Tag); });
                if (four != null) four.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Settle();
                var average = form.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock b) { return "review-average".Equals(b.Tag); });
                Check(four != null && average != null && average.Text == "4,0 / 5", "une note cliquée : la moyenne se calcule sur place (" + (average == null ? "?" : average.Text) + ")");
                Shot(reader, "relectures-mode-relecture-fiche.png");
                reader.ShowFormForProbe(false);
                reader.ReadBoxForProbe.IsChecked = true;
                for (var i = 0; i < 2; i++) await Settle();
                Check(reader.ProgressForProbe.StartsWith("1 écrit lu sur 2") && reader.ProgressForProbe.Contains("1 remarque"), "« J'ai lu cet écrit » : la progression suit (" + reader.ProgressForProbe + ")");
                Shot(reader, "relectures-mode-relecture.png");
                // Le second écrit, une remarque sans nature.
                reader.SelectForProbe(1);
                for (var i = 0; i < 4; i++) await Settle();
                Check(reader.CurrentForProbe.Id == two.Id && reader.ReadBoxForProbe.IsChecked != true, "un clic dans la liste : le second écrit, pas encore lu");
                reader.SurfaceForProbe.SelectRange(1, 0, 6);
                await Settle();
                reader.AnnotateForProbe("");
                for (var i = 0; i < 2; i++) await Settle();
                Check(reader.Package.NoteCount == 2, "deux remarques en tout");
                // Le marque-page : un seul, posé ou retiré d'un bouton.
                reader.SelectForProbe(0);
                for (var i = 0; i < 4; i++) await Settle();
                reader.SurfaceForProbe.SelectRange(2, 0, 0);
                await Settle();
                reader.ToggleBookmarkForProbe();
                for (var i = 0; i < 3; i++) await Settle();
                Check(reader.Package.Reading.HasBookmark && reader.Package.Reading.BookmarkItemId == one.Id && reader.Package.Reading.BookmarkParagraph == 2 && reader.BookmarkShownForProbe && reader.BookmarkButtonForProbe.IsChecked == true,
                    "« Marque-page » : un ruban dans la marge, au troisième paragraphe du premier écrit");
                Check(reader.ListForProbe.GetVisualDescendants().OfType<Control>().Count(delegate(Control c) { return "review-row-bookmark".Equals(c.Tag); }) == 1, "…et une épingle sur sa ligne, dans la liste");
                reader.SelectForProbe(1);
                for (var i = 0; i < 4; i++) await Settle();
                Check(!reader.BookmarkShownForProbe && reader.BookmarkButtonForProbe.IsChecked != true, "dans un autre écrit, pas de ruban : le bouton propose de le déplacer ici");
                reader.ToggleBookmarkForProbe();
                for (var i = 0; i < 3; i++) await Settle();
                Check(reader.Package.Reading.BookmarkItemId == two.Id && reader.BookmarkShownForProbe, "posé ailleurs, il se déplace : il n'y en a jamais qu'un");
                reader.ToggleBookmarkForProbe();
                for (var i = 0; i < 2; i++) await Settle();
                Check(!reader.Package.Reading.HasBookmark && !reader.BookmarkShownForProbe, "recliqué au même endroit, il s'en va");
                reader.SelectForProbe(0);
                for (var i = 0; i < 4; i++) await Settle();
                reader.SurfaceForProbe.SelectRange(2, 0, 0);
                await Settle();
                reader.ToggleBookmarkForProbe();
                for (var i = 0; i < 2; i++) await Settle();
                // La recherche (Ctrl+F).
                reader.SearchForProbe("marthe");
                for (var i = 0; i < 2; i++) await Settle();
                Check(reader.SearchShownForProbe && reader.SearchCountForProbe.EndsWith("1 occurrence"), "la recherche trouve « marthe » sans égard à la casse (" + reader.SearchCountForProbe + ")");
                reader.SearchForProbe("la");
                for (var i = 0; i < 2; i++) await Settle();
                var firstCount = reader.SearchCountForProbe;
                reader.StepSearchForProbe(1);
                await Settle();
                Check(firstCount.Contains(" sur ") && reader.SearchCountForProbe != firstCount, "« Suivant » passe d'une occurrence à l'autre (" + firstCount + " → " + reader.SearchCountForProbe + ")");
                reader.SearchForProbe("zzz");
                await Settle();
                Check(reader.SearchCountForProbe.StartsWith("Introuvable"), "un mot absent est dit introuvable");
                Shot(reader, "relectures-mode-relecture-outils.png");
                // L'enregistrement demandé se notifie.
                reader.SaveForProbe();
                await Settle();
                Check(reader.LastToastForProbe != null && reader.LastToastForProbe.StartsWith("Relecture enregistrée"), "« Enregistrer » glisse sa notification, comme dans Marabook");
                // Le thème, depuis la relecture.
                var darkBefore = Marabook.Settings.AppSettings.DarkTheme;
                var paperBefore = Marabook.Settings.AppSettings.WhitePaperInDark;
                reader.SetLookForProbe(true, true);
                for (var i = 0; i < 4; i++) await Settle();
                var noteCard = reader.NotesForProbe.GetVisualDescendants().OfType<Border>().FirstOrDefault(delegate(Border b) { return "review-note".Equals(b.Tag); });
                var cardColor = noteCard == null ? Avalonia.Media.Colors.White : ((Avalonia.Media.ISolidColorBrush)noteCard.Background).Color;
                Check(Marabook.Settings.AppSettings.DarkTheme && noteCard != null && cardColor.R + cardColor.G + cardColor.B < 300,
                    "« Affichage » passe au thème sombre : les cartes des remarques suivent, même avec les pages blanches (" + cardColor + ")");
                Shot(reader, "relectures-mode-relecture-sombre.png");
                reader.ShowFormForProbe(true);
                for (var i = 0; i < 2; i++) await Settle();
                Shot(reader, "relectures-mode-relecture-sombre-fiche.png");
                reader.ShowFormForProbe(false);
                reader.SetLookForProbe(darkBefore, paperBefore);
                for (var i = 0; i < 3; i++) await Settle();
                reader.SelectForProbe(1);
                for (var i = 0; i < 4; i++) await Settle();
                // Rendre.
                reader.Package.Reading.Reader = "Clara";
                var returnedPath = Path.Combine(dir, "rendu.beta");
                string asked = null, suggestedName = null;
                ReviewWindow.ChoiceForProbe = delegate(string question) { asked = question; return 0; };
                ReviewWindow.PickSaveForProbe = delegate(string suggested) { suggestedName = suggested; return returnedPath; };
                await reader.RenderForProbe();
                await Settle();
                Check(asked != null && asked.Contains("2 remarques") && asked.Contains("La fiche n'est pas complète"), "« Rendre ma relecture » dit ce qui manque à la fiche, sans bloquer");
                Check(suggestedName == "Le Désert — premier jet — relecture de Clara.beta" && File.Exists(returnedPath), "le fichier rendu prend un nom parlant (" + suggestedName + ")");
                var rendered = BetaFile.Load(returnedPath);
                Check(rendered.Reading.Rendered && rendered.Reading.Reader == "Clara" && rendered.NoteCount == 2 && rendered.Reading.ReadItems.Count == 1 && rendered.Reading.LastItemId == two.Id
                    && rendered.Reading.BookmarkItemId == one.Id && rendered.Reading.BookmarkParagraph == 2,
                    "il porte la relecture : rendue, au nom de Clara, deux remarques, un écrit lu, la place et le marque-page");
                Check(reader.LastToastForProbe.StartsWith("Relecture rendue"), "…et la fenêtre le notifie");
                Check(BetaFile.Load(betaPath).Reading.Rendered, "…le fichier d'origine aussi s'est enregistré tout seul");
                reader.Close();
                reader = null;
                await Settle();
                reader = ReviewWindow.OpenReader(returnedPath);
                reader.Show();
                for (var i = 0; i < 6; i++) await Settle();
                Check(reader.CurrentForProbe != null && reader.CurrentForProbe.Id == one.Id && reader.SurfaceForProbe.CaretParagraphIndex == 2 && reader.BookmarkShownForProbe,
                    "rouverte, la relecture tombe sur le marque-page — pas sur le dernier écrit ouvert");
                reader.Close();
                reader = null;
                await Settle();
                reader = ReviewWindow.OpenReader(forClara);
                reader.Show();
                for (var i = 0; i < 5; i++) await Settle();
                reader.ShowFormForProbe(true);
                await Settle();
                Check(reader.GetVisualDescendants().OfType<ToggleButton>().Any(delegate(ToggleButton b) { return "review-tab-form".Equals(b.Tag) && b.IsVisible && b.IsChecked == true; })
                    && reader.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return "review-no-sheet".Equals(b.Tag) && b.IsVisible; }),
                    "un envoi sans fiche : l'onglet de la fiche reste là, et dit qu'il n'y en a pas");
                reader.Close();
                reader = null;
                await Settle();

                // ================================================== rapatrier
                MainWindow.ReviewOpenPathsForProbe = delegate { return new[] { returnedPath, Path.Combine(dir, "absent.beta") }; };
                await shell.ImportReviewsForProbe();
                for (var i = 0; i < 3; i++) await Settle();
                var returns = ReviewFlow.ReturnsOf(project, sending.Id);
                Check(returns.Count == 1 && returns[0].Reader == "Clara" && returns[0].Notes.Count == 2 && returns[0].Rendered,
                    "le retour de Clara rejoint son envoi : deux remarques");
                Check(shell.LastReviewReportForProbe.StartsWith("1 relecture rapatriée") && shell.LastReviewReportForProbe.Contains("✗ absent.beta"), "le compte rendu dit ce qui est entré, et le fichier illisible");
                Check(page.SendingsForProbe.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return "reviews-waiting".Equals(b.Tag) && b.Text.Contains("Clara, Yannis"); }),
                    "l'envoi à relecteurs nommés dit de qui il attend encore un retour");
                Check(page.SendingsForProbe.GetVisualDescendants().OfType<Border>().Count(delegate(Border b) { return "reviews-return".Equals(b.Tag); }) == 1
                    && page.SendingsForProbe.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return "reviews-return-sheet".Equals(b.Tag) && b.Text.Contains("4,0 / 5"); }),
                    "la page montre le retour, la moyenne de sa fiche");
                Shot(page, "relectures-page-retours.png");
                Shot(shell, "relectures-page-dans-la-coquille.png");

                // ================================================== lire les retours sur le texte envoyé
                shell.OpenReturnsForProbe(sending, null);
                for (var i = 0; i < 6; i++) await Settle();
                returnsWindow = shell.LastReviewWindowForProbe;
                Check(returnsWindow != null && returnsWindow.AuthorMode && returnsWindow.ListForProbe.ItemCount == 2, "« Lire les retours » : le texte tel qu'il est parti, ses deux écrits");
                var posed = returnsWindow.CurrentForProbe.Document.Annotations;
                Check(posed.Count == 1 && posed[0].Author == "Clara" && posed[0].Kind == ReviewKinds.Repetition && returnsWindow.CurrentForProbe.Document.AnnotatedText(posed[0].Id) == "pleuvait",
                    "la remarque de Clara y tombe sur son passage, à son nom");
                Check(one.Document.Annotations.Count == 0, "…le texte courant, lui, n'a pas été touché");
                Shot(returnsWindow, "relectures-retours.png");
                returnsWindow.Close();
                returnsWindow = null;
                await Settle();

                // ================================================== reporter sur un texte qui a bougé
                one.Document.Paragraphs.Insert(0, new TextParagraph { Runs = { new TextRun { Text = "Un prologue ajouté depuis l'envoi." } } });
                shell.Binder.SelectItem(one.Id);
                for (var i = 0; i < 4; i++) await Settle();
                await shell.ReportReturnsForProbe(sending, returns, null);
                for (var i = 0; i < 4; i++) await Settle();
                var reported = one.Document.Annotations.FirstOrDefault(delegate(Annotation a) { return a.Author == "Clara"; });
                Check(reported != null && one.Document.AnnotatedText(reported.Id) == "pleuvait" && reported.Source == sending.Id && two.Document.Annotations.Count == 1,
                    "« Reporter sur le texte courant » : la remarque retrouve « pleuvait », un paragraphe plus bas ; l'autre écrit reçoit la sienne");
                Check(shell.LastReviewReportForProbe.Contains("2 posées sur leur passage"), "le bilan le dit (" + shell.LastReviewReportForProbe.Split('\n')[0] + ")");
                var filter = shell.Editor.AnnotationAuthorFilterForProbe;
                Check(filter != null && filter.IsVisible && filter.ItemCount == 3 && (string)filter.Items[2] == "Clara", "le ruban Révision propose de ne montrer que les bulles de Clara");
                var origin = shell.Editor.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(delegate(StackPanel p) { return "annotation-origin".Equals(p.Tag); });
                Check(origin != null && origin.Children.OfType<TextBlock>().Any(delegate(TextBlock b) { return b.Text == "Clara"; }), "la bulle de l'écrit porte le nom du relecteur et la nature de la remarque");
                Shot(shell.Editor, "relectures-bulle-relecteur.png");
                await shell.ReportReturnsForProbe(sending, returns, null);
                await Settle();
                Check(one.Document.Annotations.Count == 1 && shell.LastReviewReportForProbe.Contains("déjà reportées"), "reporter deux fois ne double rien");
                Check(shell.UndoForProbe() && one.Document.Annotations.Count == 0 && two.Document.Annotations.Count == 0, "Annuler retire les remarques reportées, des deux écrits d'un coup");
                for (var i = 0; i < 2; i++) await Settle();

                // ================================================== le constructeur de fiche
                shell.ShowReviews();
                for (var i = 0; i < 3; i++) await Settle();
                page.ShowSheetsForProbe(true);
                for (var i = 0; i < 2; i++) await Settle();
                var blocksBefore = page.SheetForProbe == null ? -1 : page.SheetForProbe.Blocks.Count;
                Check(page.SheetsShownForProbe && page.SheetForProbe == project.ReviewSheets[0]
                    && page.EditorForProbe.GetVisualDescendants().OfType<Border>().Count(delegate(Border b) { return "reviews-block".Equals(b.Tag); }) == blocksBefore,
                    "le volet « Fiches de relecture » : la première fiche, ses " + blocksBefore + " blocs à régler");
                Shot(page, "relectures-fiches.png");
                page.NewSheetForProbe(null);
                await Settle();
                page.AddBlockForProbe(ReviewBlockKind.Score);
                page.AddBlockForProbe(ReviewBlockKind.Average);
                for (var i = 0; i < 2; i++) await Settle();
                var made = page.SheetForProbe;
                Check(made != null && project.ReviewSheets.Contains(made) && made.Blocks.Count == 2 && made.Blocks[0].Kind == ReviewBlockKind.Score, "une fiche neuve, deux blocs ajoutés : elle est dans le projet");
                page.PreviewForProbeToggle(true);
                for (var i = 0; i < 2; i++) await Settle();
                Check(page.PreviewForProbe.GetVisualDescendants().OfType<ToggleButton>().Any(delegate(ToggleButton b) { return "review-score-5".Equals(b.Tag); }), "l'aperçu la montre telle que le relecteur la remplira");
                page.PreviewForProbeToggle(false);
                var loupePath = Path.Combine(dir, "fiche.loupe");
                LoupeFile.Save(project.ReviewSheets[0], loupePath);
                Check(LoupeFile.Load(loupePath).Blocks.Count == project.ReviewSheets[0].Blocks.Count, "une fiche s'écrit en .loupe et se relit");

                // ================================================== la fiche en PDF
                var blankPdf = Path.Combine(dir, "vierge.pdf");
                var filledPdf = Path.Combine(dir, "remplie.pdf");
                MainWindow.WriteSheetPdf(sending.Sheet, null, null, blankPdf);
                MainWindow.WriteSheetPdf(sending.Sheet, returns[0].Answers, "Clara", filledPdf);
                Check(File.Exists(blankPdf) && new FileInfo(blankPdf).Length > 2000 && File.Exists(filledPdf) && new FileInfo(filledPdf).Length > 2000,
                    "la fiche s'écrit en PDF, vierge et remplie (" + new FileInfo(blankPdf).Length + " et " + new FileInfo(filledPdf).Length + " octets)");
                var shots = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
                if (!string.IsNullOrEmpty(shots))
                {
                    try { File.Copy(blankPdf, Path.Combine(shots, "relectures-fiche-vierge.pdf"), true); File.Copy(filledPdf, Path.Combine(shots, "relectures-fiche-remplie.pdf"), true); File.Copy(returnedPath, Path.Combine(shots, "relectures-rendu.beta"), true); }
                    catch (Exception) { }
                }
            }
            finally
            {
                MainWindow.ReviewSilentForProbe = false;
                MainWindow.ReviewSavePathForProbe = null;
                MainWindow.ReviewFolderForProbe = null;
                MainWindow.ReviewOpenPathsForProbe = null;
                // LA RELECTURE SEULE (macOS, 03/12) : un .beta remis par le système sans projet ouvert.
                try
                {
                    var alonePath = Path.Combine(dir, "seule.beta");
                    if (File.Exists(Path.Combine(dir, "rendu.beta")))
                    {
                        File.Copy(Path.Combine(dir, "rendu.beta"), alonePath, true);
                        var quits = 0;
                        shell.ReviewOnlyQuitForProbe = delegate { quits++; };
                        var alone = shell.OpenReviewAlone(alonePath);
                        for (var i = 0; i < 4; i++) await Settle();
                        Check(alone != null && alone.IsVisible && shell.ReviewOnlyForProbe, "un .beta remis par le système sans projet ouvert : la relecture seule (coquille cachée hors sonde)");
                        Check(ReferenceEquals(shell.OpenReviewAlone(alonePath), alone), "…le même fichier redemandé ramène sa fenêtre, sans doublon");
                        if (alone != null) alone.Close();
                        for (var i = 0; i < 3; i++) await Settle();
                        Check(quits == 1, "…et la fermer quitte Marabook (" + quits + ")");
                        shell.LeaveReviewOnlyForProbe();
                        for (var i = 0; i < 4; i++) await Settle();
                        Check(shell.IsVisible && !shell.ReviewOnlyForProbe, "un projet qui arrive entre-temps rend la main à la coquille");
                    }
                }
                finally
                {
                    shell.ReviewOnlyQuitForProbe = null;
                    shell.LeaveReviewOnlyForProbe();
                }

                MainWindow.ReviewChoiceForProbe = null;
                SendReviewDialog.AnswerForProbe = null;
                ReviewWindow.ChoiceForProbe = null;
                ReviewWindow.PickSaveForProbe = null;
                if (dialog != null) dialog.Close();
                if (reader != null) reader.Close();
                if (returnsWindow != null) returnsWindow.Close();
                foreach (var sent in new List<ReviewSending>(project.ReviewSendings))
                    if (sent.Title == "Le Désert — premier jet" || sent.Title == "Le Désert — comité")
                    {
                        var ids = sent.Texts.Select(delegate(ReviewSentText t) { return t.SnapshotId; }).ToList();
                        ReviewFlow.RemoveSending(project, sent);
                        project.Snapshots.RemoveAll(delegate(Snapshot s) { return ids.Contains(s.Id); });
                    }
                project.ReviewSheets.Clear();
                project.ReviewSheets.AddRange(sheetsBefore);
                foreach (var item in added)
                {
                    project.Snapshots.RemoveAll(delegate(Snapshot s) { return item.Children.Any(delegate(BinderItem child) { return child.Id == s.ItemId; }); });
                    if (item.Parent != null) item.Parent.Children.Remove(item);
                }
                shell.Binder.Rebuild();
                var first = project.Category(Project.KeyWritings).Children.FirstOrDefault(delegate(BinderItem each) { return each.Kind == ItemKind.Text; });
                if (first != null) shell.Binder.SelectItem(first.Id);
                await Settle();
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
