using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Marabook.History;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>LES RELECTURES dans la coquille (2.0.0, 02/12/2026, Rémi) — bêta-lectures et comités de
    /// lecture, premier jalon : l'aller-retour.
    ///
    ///  — la page « Relectures », deuxième page de la section OUTILS de la Pile (une page comme
    ///    l'Atelier : un item synthétique, hors du projet) ;
    ///  — ENVOYER : « Envoyer en relecture… » (clic droit sur un livre ou un écrit, menu Fichier ›
    ///    Exporter, page Relectures) ouvre SendReviewDialog, enregistre l'envoi (une version par
    ///    écrit) et écrit le ou les fichiers .beta ;
    ///  — RAPATRIER : les .beta rendus rejoignent leur envoi (ReviewFlow.Store) ;
    ///  — LIRE les retours sur le texte envoyé (ReviewWindow), les REPORTER sur le texte courant,
    ///    en une seule action annulable ;
    ///  — OUVRIR un .beta reçu, comme relecteur (Fichier › Ouvrir une relecture…) ;
    ///  — les fiches : import / export .loupe, PDF vierge ou rempli.</summary>
    public partial class MainWindow
    {
        public const string ReviewsItemId = "reviews-page";
        public const string ReviewsKey = "reviews";
        private readonly BinderItem _reviewsItem = new BinderItem
        {
            Id = ReviewsItemId,
            Kind = ItemKind.Category,
            CategoryKey = ReviewsKey,
            Title = "Relectures",
            Icon = "svg:" + ReviewsView.Icon
        };
        private ReviewsView _reviewsView;
        private readonly List<ReviewWindow> _reviewWindows = new List<ReviewWindow>();

        private static bool IsReviewsItem(BinderItem item) { return item != null && item.IsCategory && item.CategoryKey == ReviewsKey; }

        // — Sonde.
        internal ReviewsView ReviewsForProbe { get { return _reviewsView; } }
        internal static Func<string, string> ReviewSavePathForProbe;      // nom proposé → chemin (null = annulé)
        internal static Func<string> ReviewFolderForProbe;
        internal static Func<string[]> ReviewOpenPathsForProbe;
        internal static Func<string, int> ReviewChoiceForProbe;           // texte de la question → bouton
        internal static bool ReviewSilentForProbe;                        // les comptes rendus ne s'affichent pas
        internal string LastReviewReportForProbe;
        internal ReviewWindow LastReviewWindowForProbe { get { return _reviewWindows.Count == 0 ? null : _reviewWindows[_reviewWindows.Count - 1]; } }
        internal void ShowReviews() { _binder.SelectItem(ReviewsItemId, true); }
        internal Task SendToReviewForProbe(List<BinderItem> seeds) { return SendToReview(seeds); }
        internal Task ImportReviewsForProbe() { return ImportReviews(); }
        internal Task ReportReturnsForProbe(ReviewSending sending, List<ReviewReturn> returns, string itemId) { return ReportReturns(sending, returns, itemId); }
        internal void OpenReturnsForProbe(ReviewSending sending, ReviewReturn filter) { OpenReturns(sending, filter); }

        private Control BuildReviewsView()
        {
            _reviewsView = new ReviewsView { IsVisible = false };
            _reviewsView.SendRequested = delegate { SendCurrentToReview(); };
            _reviewsView.ImportRequested = async delegate { await ImportReviews(); };
            _reviewsView.OpenRequested = OpenReturns;
            _reviewsView.ReportRequested = async delegate(ReviewSending sending) { await ReportReturns(sending, ReviewFlow.ReturnsOf(_project, sending.Id), null); };
            _reviewsView.ResendRequested = async delegate(ReviewSending sending) { await WriteBetaFiles(sending); };
            _reviewsView.RemoveSendingRequested = RemoveSending;
            _reviewsView.RemoveReturnRequested = RemoveReturn;
            _reviewsView.PdfRequested = async delegate(ReviewSheet sheet, ReviewAnswers answers, string reader) { await ExportSheetPdf(sheet, answers, reader); };
            _reviewsView.ExportSheetRequested = ExportReviewSheet;
            _reviewsView.ImportSheetRequested = ImportReviewSheet;
            _reviewsView.Changed = delegate { MarkDirty(); };
            _binder.ReviewsItem = _reviewsItem;
            return _reviewsView;
        }

        private void ShowReviewsCore()
        {
            _editor.Clear();
            _sheetView.Clear();
            _reviewsView.Load(_project);
            _reviewsView.IsVisible = true;
        }

        private void RefreshReviews()
        {
            if (_reviewsView != null && _reviewsView.IsVisible) _reviewsView.Refresh();
        }

        private async Task ReviewInfo(string text, MessageIcon icon)
        {
            LastReviewReportForProbe = text;
            if (ReviewSilentForProbe) return;
            await MessageDialog.Show(this, text, "Relectures", MessageButtons.OK, icon);
        }

        private async Task<int> ReviewChoice(string text, string[] labels, int primary, MessageIcon icon)
        {
            if (ReviewChoiceForProbe != null) return ReviewChoiceForProbe(text);
            return await MessageDialog.ShowChoices(this, text, "Relectures", icon, labels, primary);
        }

        // ============================================================ envoyer

        /// <summary>Les écrits que l'on peut envoyer à partir de ces éléments : pour un livre ou un
        /// dossier, tous ses écrits dans l'ordre des pages ; pour un écrit d'un livre, les écrits du
        /// livre (lui seul coché). Rend aussi le livre commun, s'il y en a un.</summary>
        internal static List<BinderItem> ReviewCandidates(IList<BinderItem> seeds, out List<BinderItem> preselected, out BinderItem book)
        {
            var candidates = new List<BinderItem>();
            preselected = null;
            book = null;
            if (seeds == null) return candidates;
            var texts = new List<BinderItem>();
            BinderItem container = null;
            foreach (var seed in seeds)
            {
                if (seed == null) continue;
                if (seed.Kind == ItemKind.Text) texts.Add(seed);
                else if (seed.Kind == ItemKind.Book || seed.Kind == ItemKind.Folder) { if (container == null) container = seed; }
            }
            if (container != null && texts.Count == 0)
            {
                BookFlow.Texts(container, candidates);
                book = container.Kind == ItemKind.Book ? container : container.EnclosingBook();
                return candidates;
            }
            if (texts.Count == 0) return candidates;
            book = texts[0].EnclosingBook();
            foreach (var text in texts) if (text.EnclosingBook() != book) book = null;
            if (book != null)
            {
                BookFlow.Texts(book, candidates);
                foreach (var text in texts) if (!candidates.Contains(text)) candidates.Add(text);
                preselected = texts;
            }
            else candidates.AddRange(texts);
            return candidates;
        }

        /// <summary>« Envoyer en relecture… » sur ce qui est ouvert.</summary>
        private async void SendCurrentToReview()
        {
            var seed = _current;
            if (seed == null || !(seed.Kind == ItemKind.Text || seed.Kind == ItemKind.Book || seed.Kind == ItemKind.Folder))
            {
                // Depuis la page Relectures (ou autre chose qu'un texte) : le livre actif du projet, s'il y en a un.
                seed = _project == null ? null : _project.ActiveScope();
                if (seed != null && seed.Kind != ItemKind.Book && seed.Kind != ItemKind.Folder) seed = null;
            }
            if (seed == null)
            {
                await ReviewInfo("Ouvrez d'abord le livre ou l'écrit à envoyer — ou clic droit sur lui dans la Pile, « Envoyer en relecture… ».", MessageIcon.Information);
                return;
            }
            await SendToReview(new List<BinderItem> { seed });
        }

        private async Task SendToReview(IList<BinderItem> seeds)
        {
            if (_project == null) return;
            if (_project.ReadOnlyNewerFormat)
            {
                await ReviewInfo("Ce projet est ouvert en lecture seule (il vient d'un Marabook plus récent) : un envoi ne pourrait pas y être retenu.", MessageIcon.Warning);
                return;
            }
            CommitActive();
            List<BinderItem> preselected;
            BinderItem book;
            var candidates = ReviewCandidates(seeds, out preselected, out book);
            if (candidates.Count == 0)
            {
                await ReviewInfo("Il n'y a aucun écrit à envoyer ici.", MessageIcon.Information);
                return;
            }
            var defaultTitle = book != null ? book.Title
                : candidates.Count == 1 ? candidates[0].Title
                : (seeds.Count > 0 && seeds[0] != null && seeds[0].Kind != ItemKind.Text ? seeds[0].Title : _project.Name);
            var choice = await SendReviewDialog.Ask(this, _project, candidates, preselected, defaultTitle);
            if (choice == null || choice.Items.Count == 0) return;

            var sending = ReviewFlow.Send(_project, choice.Items, choice.Title, choice.Sheet, choice.Message, choice.Deadline, choice.AuthorHidden, choice.Readers, book);
            if (!await WriteBetaFiles(sending))
            {
                // Rien n'est parti : l'envoi et ses versions ne laissent pas de trace.
                var ids = new List<string>();
                foreach (var text in sending.Texts) ids.Add(text.SnapshotId);
                ReviewFlow.RemoveSending(_project, sending);
                _project.Snapshots.RemoveAll(delegate(Snapshot s) { return ids.Contains(s.Id); });
                return;
            }
            MarkDirty();
            _versionsPanel.Refresh();
            if (choice.MarkBeta)
            {
                var actions = new List<IUndoableAction>();
                foreach (var item in choice.Items)
                {
                    if (item.Status == "beta") continue;
                    var target = item;
                    var before = item.Status;
                    actions.Add(new DelegateAction(delegate { target.Status = "beta"; }, delegate { target.Status = before; }));
                }
                if (actions.Count > 0)
                {
                    RunBatch(new CompositeAction(actions));
                    _binder.Rebuild();
                }
            }
            RefreshReviews();
        }

        /// <summary>Écrit le ou les .beta d'un envoi : un fichier pour tous, ou un par relecteur
        /// nommé (dans un dossier). Faux si l'auteur a renoncé ou si rien n'a pu s'écrire.</summary>
        private async Task<bool> WriteBetaFiles(ReviewSending sending)
        {
            var pages = 0;
            foreach (var sent in sending.Texts)
            {
                var item = _project.FindById(sent.ItemId);
                if (item != null) pages += PageCountOf(item);
            }
            try
            {
                if (sending.Readers.Count == 0)
                {
                    var suggested = BetaFile.SuggestedName(sending.Title, "", false);
                    var path = ReviewSavePathForProbe != null ? ReviewSavePathForProbe(suggested)
                        : await Ui.PickSaveFile(this, "Enregistrer le fichier de relecture", BetaFile.OpenFilter, suggested);
                    if (string.IsNullOrEmpty(path)) return false;
                    BetaFile.Save(BetaFile.Build(_project, sending, "", pages), path);
                    await ReviewInfo("Le fichier de relecture est écrit :\n\n" + path
                        + "\n\nTransmettez-le à vos relecteurs : ils l'ouvrent dans Marabook, annotent, puis vous le renvoient. « Rapatrier des relectures… » ramènera leurs retours dans ce projet.",
                        MessageIcon.Information);
                    return true;
                }
                var folder = ReviewFolderForProbe != null ? ReviewFolderForProbe()
                    : await Ui.PickFolder(this, "Le dossier où écrire un fichier de relecture par relecteur");
                if (string.IsNullOrEmpty(folder)) return false;
                var written = new List<string>();
                foreach (var reader in sending.Readers)
                {
                    var path = Path.Combine(folder, BetaFile.SuggestedName(sending.Title, reader, false));
                    BetaFile.Save(BetaFile.Build(_project, sending, reader, pages), path);
                    written.Add(Path.GetFileName(path));
                }
                await ReviewInfo(written.Count + " fichiers de relecture écrits dans\n" + folder + " :\n\n— " + string.Join("\n— ", written.ToArray())
                    + "\n\nChacun porte le nom de son relecteur.", MessageIcon.Information);
                return true;
            }
            catch (Exception error)
            {
                await ReviewInfo("Le fichier de relecture n'a pas pu être écrit :\n" + error.Message, MessageIcon.Error);
                return false;
            }
        }

        // ============================================================ rapatrier

        private async Task ImportReviews()
        {
            if (_project == null) return;
            var paths = ReviewOpenPathsForProbe != null ? ReviewOpenPathsForProbe()
                : await Ui.PickOpenFiles(this, "Rapatrier des relectures", BetaFile.OpenFilter);
            if (paths == null || paths.Length == 0) return;
            await ImportReviewFiles(paths);
        }

        private async Task ImportReviewFiles(string[] paths)
        {
            var lines = new List<string>();
            var stored = 0;
            ReviewSending last = null;
            foreach (var path in paths)
            {
                var name = Path.GetFileName(path);
                BetaPackage package;
                try { package = BetaFile.Load(path); }
                catch (Exception error)
                {
                    lines.Add("✗ " + name + " — illisible : " + error.Message);
                    continue;
                }
                var sending = ReviewFlow.FindSending(_project, package.SendingId);
                if (sending == null)
                {
                    lines.Add("✗ " + name + " — ne correspond à aucun envoi de ce projet (« " + package.Title + " »). Est-ce le bon projet ?");
                    continue;
                }
                var incoming = BetaFile.ToReturn(package);
                var replaced = ReviewFlow.Store(_project, incoming);
                stored++;
                last = sending;
                lines.Add("✓ " + incoming.DisplayReader + " — " + ReviewFlow.Describe(incoming)
                    + (replaced != null ? " (remplace son retour précédent)" : "")
                    + (package.NewerFormat ? " — fichier d'un Marabook plus récent, lu au mieux" : "")
                    + "  →  « " + sending.Title + " »");
            }
            if (stored > 0) MarkDirty();
            RefreshReviews();
            foreach (var window in new List<ReviewWindow>(_reviewWindows))
                if (window.AuthorMode && stored > 0) window.Close(); // leur contenu a changé : on les rouvrira à jour
            var text = (stored == 0 ? "Aucune relecture rapatriée." : stored == 1 ? "1 relecture rapatriée." : stored + " relectures rapatriées.")
                + "\n\n" + string.Join("\n", lines.ToArray());
            LastReviewReportForProbe = text;
            if (ReviewSilentForProbe) return;
            if (stored == 0 || last == null)
            {
                await MessageDialog.Show(this, text, "Relectures", MessageButtons.OK, MessageIcon.Warning);
                return;
            }
            var choice = await MessageDialog.ShowChoices(this, text + "\n\nLes remarques sont posées sur le texte tel qu'il est parti. Les reporter sur votre texte d'aujourd'hui est un second geste, quand vous voudrez.",
                "Relectures", MessageIcon.Information, new[] { "Lire les retours", "Fermer" }, 0);
            if (choice == 0) OpenReturns(last, null);
        }

        // ============================================================ lire, reporter

        private void OpenReturns(ReviewSending sending, ReviewReturn filter)
        {
            if (_project == null || sending == null) return;
            var window = ReviewWindow.OpenSending(_project, sending, filter);
            window.ReportRequested += async delegate(ReviewSending s, List<ReviewReturn> returns, string itemId) { await ReportReturns(s, returns, itemId); };
            TrackReviewWindow(window);
            window.Show(this);
        }

        private void TrackReviewWindow(ReviewWindow window)
        {
            _reviewWindows.Add(window);
            window.Closed += delegate { _reviewWindows.Remove(window); };
        }

        /// <summary>Reporte les remarques de ces retours sur le texte COURANT des écrits de l'envoi —
        /// tous, ou le seul « itemId » si l'auteur le préfère. Une seule action annulable.</summary>
        private async Task ReportReturns(ReviewSending sending, List<ReviewReturn> returns, string itemId)
        {
            if (_project == null || sending == null || returns == null || returns.Count == 0) return;
            var only = itemId;
            if (itemId != null && sending.Texts.Count > 1)
            {
                var sent = sending.Find(itemId);
                var choice = await ReviewChoice("Reporter les remarques sur le texte courant :",
                    new[] { "Tous les écrits de l'envoi", "« " + (sent == null ? "cet écrit" : sent.Title) + " » seulement", "Annuler" }, 0, MessageIcon.Question);
                if (choice < 0 || choice == 2) return;
                if (choice == 0) only = null;
            }
            CommitActive();
            var total = new ReviewReport();
            var actions = new List<IUndoableAction>();
            var shell = this;
            var missing = new List<string>();
            foreach (var sent in sending.Texts)
            {
                if (only != null && sent.ItemId != only) continue;
                var item = _project.FindById(sent.ItemId);
                var gone = item == null || item.Kind != ItemKind.Text || item.RootCategory() == _project.Trash;
                var merged = gone ? null : PivotEdit.Clone(item.Document);
                var report = new ReviewReport();
                foreach (var r in returns) report.Add(ReviewFlow.Report(merged, sent.ItemId, r, sending.Id));
                total.Add(report);
                if (gone) { if (report.Lost > 0) missing.Add(sent.Title); continue; }
                if (report.Placed + report.Fallback == 0) continue;
                var inner = new ReplaceDocumentAction(item, merged, "retours de relecture");
                var target = item;
                actions.Add(new DelegateAction(
                    delegate { inner.Do(); shell.AfterReviewReport(target); },
                    delegate { inner.Undo(); shell.AfterReviewReport(target); }));
            }
            if (actions.Count > 0) RunBatch(new CompositeAction(actions));
            var text = new StringBuilder();
            text.Append(total.Total == 0 ? "Aucune remarque à reporter." : total.Describe());
            if (missing.Count > 0) text.Append("\n\nÉcrit introuvable dans le projet (supprimé depuis l'envoi) : ").Append(string.Join(", ", missing.ToArray())).Append('.');
            if (actions.Count > 0)
            {
                text.Append("\n\nLes remarques sont maintenant des annotations de vos écrits, au nom de leur relecteur.");
                if (!AppSettings.ShowAnnotations) text.Append(" Les annotations sont masquées : onglet Révision › « Afficher les annotations ».");
                text.Append("\n").Append(Ui.ActionKeys("undo")).Append(" pour annuler.");
            }
            await ReviewInfo(text.ToString(), total.Lost > 0 ? MessageIcon.Warning : MessageIcon.Information);
        }

        private void AfterReviewReport(BinderItem item)
        {
            if (_current == item) ReloadCurrentView();
        }

        // ============================================================ retirer

        private async void RemoveSending(ReviewSending sending)
        {
            if (_project == null || sending == null) return;
            var returns = ReviewFlow.ReturnsOf(_project, sending.Id).Count;
            var choice = await ReviewChoice("Supprimer l'envoi « " + sending.Title + " »"
                + (returns == 0 ? " ?" : returns == 1 ? " et son retour ?" : " et ses " + returns + " retours ?")
                + "\n\nLes remarques déjà reportées sur vos textes y restent. La version « Envoyé en relecture » de chaque écrit devient une version ordinaire. Cela ne s'annule pas.",
                new[] { "Supprimer", "Annuler" }, 1, MessageIcon.Warning);
            if (choice != 0) return;
            foreach (var window in new List<ReviewWindow>(_reviewWindows))
                if (window.AuthorMode && window.Sending == sending) window.Close();
            ReviewFlow.RemoveSending(_project, sending);
            MarkDirty();
            _versionsPanel.Refresh();
            RefreshReviews();
        }

        private async void RemoveReturn(ReviewReturn r)
        {
            if (_project == null || r == null) return;
            var choice = await ReviewChoice("Retirer le retour de " + r.DisplayReader + " ?\n\nCe que vous avez déjà reporté sur vos textes y reste. Vous pourrez rapatrier son fichier de nouveau.",
                new[] { "Retirer", "Annuler" }, 1, MessageIcon.Question);
            if (choice != 0) return;
            foreach (var window in new List<ReviewWindow>(_reviewWindows))
                if (window.AuthorMode && window.Sending != null && window.Sending.Id == r.SendingId) window.Close();
            _project.ReviewReturns.Remove(r);
            MarkDirty();
            RefreshReviews();
        }

        // ============================================================ ouvrir un .beta, comme relecteur

        /// <summary>Fichier › Ouvrir une relecture… : le mode relecture, dans sa fenêtre.</summary>
        private async void OpenReviewFile()
        {
            var path = await Ui.PickOpenFile(this, "Ouvrir une relecture", BetaFile.OpenFilter);
            if (path != null) OpenReviewPath(path);
        }

        /// <summary>Ouvre un .beta en mode relecture, à côté de la fenêtre principale. Déjà ouvert : sa
        /// fenêtre revient devant.</summary>
        internal ReviewWindow OpenReviewPath(string path)
        {
            foreach (var open in _reviewWindows)
                if (!open.AuthorMode && string.Equals(open.PathForShell, path, StringComparison.OrdinalIgnoreCase)) { open.Activate(); return open; }
            ReviewWindow window;
            try { window = ReviewWindow.OpenReader(path); }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Cette relecture ne s'ouvre pas :\n" + error.Message, AppName, MessageButtons.OK, MessageIcon.Error);
                return null;
            }
            TrackReviewWindow(window);
            window.Show(this);
            return window;
        }

        // ============================================================ la relecture SEULE (macOS, 03/12)

        // Sous Windows et Linux, un .beta double-cliqué arrive sur la ligne de commande : App n'ouvre
        // alors QUE le mode relecture. Sous macOS, le Finder lance Marabook SANS argument, puis lui
        // remet le fichier par un événement — la coquille et son accueil sont déjà là. Tant qu'aucun
        // projet n'est ouvert (l'accueil, ou la coquille pas encore chargée), le résultat doit être le
        // même : la coquille se cache, l'accueil se retire, la relecture reste seule, et la fermer
        // quitte Marabook. Un projet ouvert : la relecture s'ouvre à côté de lui, comme avant.
        private bool _reviewOnly;          // la coquille est cachée derrière une relecture seule
        private string _pendingReviewAlone; // un .beta reçu avant le chargement de la coquille
        internal bool ReviewOnlyForProbe { get { return _reviewOnly; } }
        /// <summary>Sonde : ce qui remplace « quitter » quand la dernière relecture seule se ferme.</summary>
        internal Action ReviewOnlyQuitForProbe;

        /// <summary>Un .beta que le SYSTÈME demande d'ouvrir : seul si aucun projet n'est ouvert, à côté sinon.</summary>
        internal void OpenReviewFromSystem(string path)
        {
            if (_reviewOnly) { OpenReviewAlone(path); return; }
            var launchedWithProject = _launch != null && _launch.PlotPath != null;
            if (!IsLoaded)
            {
                if (_path == null && PendingOpen == null && !launchedWithProject) _pendingReviewAlone = path; // Loaded s'en charge, sans accueil
                else Loaded += delegate { OpenReviewPath(path); };
                return;
            }
            if (_path == null && _welcome != null) OpenReviewAlone(path);
            else OpenReviewPath(path);
        }

        /// <summary>Le .beta reçu avant le chargement (Loaded) : vrai s'il y en avait un — l'accueil ne se montre pas.</summary>
        private bool OpenPendingReviewAlone()
        {
            if (_pendingReviewAlone == null) return false;
            var path = _pendingReviewAlone;
            _pendingReviewAlone = null;
            if (_path != null) { OpenReviewPath(path); return false; }
            if (OpenReviewAlone(path) == null) return false; // illisible : l'accueil, et le message par-dessus
            return true;
        }

        /// <summary>Le mode relecture SEUL : la coquille cachée, l'accueil retiré. Illisible : on le dit, rien ne change.</summary>
        internal ReviewWindow OpenReviewAlone(string path)
        {
            foreach (var open in _reviewWindows)
                if (!open.AuthorMode && string.Equals(open.PathForShell, path, StringComparison.OrdinalIgnoreCase)) { open.Activate(); return open; }
            ReviewWindow window;
            try { window = ReviewWindow.OpenReader(path); }
            catch (Exception error)
            {
                var message = "Cette relecture ne s'ouvre pas :\n" + error.Message;
                if (IsVisible) Ui.Post(Avalonia.Threading.DispatcherPriority.Background, new Action(delegate { MessageDialog.Show(this, message, AppName, MessageButtons.OK, MessageIcon.Error); }));
                return null;
            }
            _reviewOnly = true;
            if (ReviewOnlyQuitForProbe == null) Hide(); // la sonde garde sa coquille : la cacher puis la remontrer sans écran dérègle les sondes suivantes
            if (_welcome != null) _welcome.Release();
            TrackReviewWindow(window);
            window.ShowInTaskbar = true;
            window.Closed += delegate
            {
                if (!_reviewOnly) return;
                foreach (var other in _reviewWindows) if (!other.AuthorMode) return; // une autre relecture seule reste ouverte
                var quit = ReviewOnlyQuitForProbe;
                if (quit != null) { quit(); return; }
                // La coquille est CACHÉE : sous macOS, la fermer ne suffit pas à finir le processus (il
                // restait dans le Dock, sans fenêtre). On la ferme — réglages écrits — puis on quitte l'application.
                QuitNow();
                Ui.Post(Avalonia.Threading.DispatcherPriority.Background, new Action(App.Exit));
            };
            window.Show();
            window.Activate();
            return window;
        }

        /// <summary>Un projet arrive pendant une relecture seule (un .plot double-cliqué) : la coquille revient.</summary>
        private void LeaveReviewOnly()
        {
            if (!_reviewOnly) return;
            _reviewOnly = false;
            if (!IsVisible) Show();
            Activate(); // la relecture avait pris le devant
        }
        internal void LeaveReviewOnlyForProbe() { LeaveReviewOnly(); }

        // ============================================================ les fiches : .loupe, PDF

        private async void ExportReviewSheet(ReviewSheet sheet)
        {
            if (sheet == null) return;
            var suggested = LoupeFile.SuggestedName(sheet);
            var path = ReviewSavePathForProbe != null ? ReviewSavePathForProbe(suggested)
                : await Ui.PickSaveFile(this, "Exporter la fiche de relecture", LoupeFile.OpenFilter, suggested);
            if (string.IsNullOrEmpty(path)) return;
            try { LoupeFile.Save(sheet, path); }
            catch (Exception error) { await ReviewInfo("La fiche n'a pas pu être écrite :\n" + error.Message, MessageIcon.Error); }
        }

        private async void ImportReviewSheet()
        {
            if (_project == null) return;
            var paths = ReviewOpenPathsForProbe != null ? ReviewOpenPathsForProbe()
                : await Ui.PickOpenFiles(this, "Importer des fiches de relecture", LoupeFile.OpenFilter);
            if (paths == null || paths.Length == 0) return;
            ReviewSheet last = null;
            var errors = new List<string>();
            foreach (var path in paths)
            {
                try
                {
                    last = LoupeFile.Load(path);
                    _project.ReviewSheets.Add(last);
                }
                catch (Exception error) { errors.Add(Path.GetFileName(path) + " — " + error.Message); }
            }
            if (last != null)
            {
                MarkDirty();
                _reviewsView.Added(last);
            }
            if (errors.Count > 0) await ReviewInfo("Fichier non importé :\n\n" + string.Join("\n", errors.ToArray()), MessageIcon.Warning);
        }

        /// <summary>La fiche en PDF : vierge (answers null) ou remplie par un relecteur.</summary>
        private async Task ExportSheetPdf(ReviewSheet sheet, ReviewAnswers answers, string reader)
        {
            if (sheet == null) return;
            var name = FileNames.Clean(sheet.Name + (answers == null ? " — vierge" : " — " + (string.IsNullOrWhiteSpace(reader) ? "remplie" : reader)), "Fiche de relecture") + ".pdf";
            var path = ReviewSavePathForProbe != null ? ReviewSavePathForProbe(name)
                : await Ui.PickSaveFile(this, "Enregistrer la fiche en PDF", "Document PDF (*.pdf)|*.pdf", name);
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                WriteSheetPdf(sheet, answers, reader, path);
            }
            catch (Exception error)
            {
                await ReviewInfo("Le PDF n'a pas pu être écrit :\n" + error.Message, MessageIcon.Error);
            }
        }

        /// <summary>La fiche en PDF (Print.SheetPdf) : vierge, elle est un formulaire à remplir ; remplie, ses réponses imprimées.</summary>
        internal static void WriteSheetPdf(ReviewSheet sheet, ReviewAnswers answers, string reader, string path)
        {
            SheetPdf.Write(path, sheet, answers, reader, null);
        }
    }
}
