using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « carnet » (2.2.0, lot 7) : le carnet de corrections — une alerte corrigée ou écartée
    /// dans le texte y entre, les remarques d'un relecteur aussi ; un relevé suit son passage et devient
    /// « fait » ; l'import montre avant d'écrire ; 1 000 lignes ; l'export par auteur ; l'âge des alertes.</summary>
    public static partial class Probes
    {
        private static async Task ProbeCarnet(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- carnet de corrections : relevés, états, import et export (2.2.0, lot 7)");
            var editor = shell.Editor;
            var page = shell.CorrectionPageForProbe;
            var writings = project.Category(Project.KeyWritings);
            var appBefore = AppSettings.AppCorrection;
            var projectProfile = project.ProofProfile;
            var railBefore = AppSettings.RightPanel;
            var proofBefore = AppSettings.ProofEnabled;
            var scopeBefore = project.ActiveScopeId;
            var bridgeBefore = editor.BookBridgeAllowed;
            var notebookBefore = new List<NotebookEntry>(project.Notebook);
            var seenBefore = new Dictionary<string, ProofSeen>(project.ProofSeen);
            var authorBefore = project.Author;
            BinderItem folder = null;
            ReviewSending sending = null;
            ReviewReturn back = null;
            try
            {
                project.ProofProfile = null;
                AppSettings.ProjectCorrection = null;
                AppSettings.AppCorrection = ProofProfile.SpellingOnly();
                AppSettings.ProofEnabled = true;
                editor.BookBridgeAllowed = false;
                project.Notebook.Clear();
                project.ProofSeen.Clear();
                project.Author = "Maud Ferrand";
                folder = new BinderItem { Kind = ItemKind.Folder, Title = "Recueil d'essai (sonde)", Parent = writings };
                writings.Children.Add(folder);
                var phare = SceneText("Le phare (sonde)",
                    "Orvelin portait la cote de mailles de son père.",
                    "Au marché, la cote du jour montait encore.",
                    "Elle hocha de la tête devant la maisno vide.",
                    "Un vent glaumeux montait du port.",
                    "Il parlait de tout et de rien, entre autre.");
                var digue = SceneText("La digue (sonde)", "La digue tenait bon sous la houle.", "Personne ne parla pendant que la marée descendait.");
                digue.Author = "Loïc Brun";
                foreach (var text in new[] { phare, digue }) { text.Parent = folder; folder.Children.Add(text); }
                project.ActiveScopeId = folder.Id;
                shell.Binder.Rebuild();

                // ---- une alerte corrigée dans le texte entre au carnet
                shell.Binder.SelectItem(phare.Id);
                await Settle();
                editor.RefreshProofing();
                await ProbeUntil(delegate { return editor.FindingsForProbe != null && editor.FindingsForProbe.Any(delegate(Finding f) { return f.Word == "maisno"; }); }, 6000);
                var typo = editor.FindingsForProbe.FirstOrDefault(delegate(Finding f) { return f.Word == "maisno"; });
                Check(typo != null, "le correcteur relève « maisno »");
                if (typo == null) return;
                shell.Composed.ApplySuggestion(typo, "maison");
                await Settle();
                var fixedEntry = project.Notebook.FirstOrDefault(delegate(NotebookEntry e) { return e.Passage == "maisno"; });
                Check(project.Notebook.Count == 1 && fixedEntry != null && fixedEntry.Proposal == "maison" && fixedEntry.State == NotebookEntry.Done && fixedEntry.Origin == "" && fixedEntry.Author == "Maud Ferrand"
                    && PivotEdit.FlatText(phare.Document.Paragraphs[2]).Contains("la maison vide"),
                    "une alerte corrigée dans le texte entre au carnet : « maisno » → « maison », fait, origine Correcteur");
                editor.RefreshProofing();
                await ProbeUntil(delegate { return editor.FindingsForProbe != null && editor.FindingsForProbe.Any(delegate(Finding f) { return f.Word == "glaumeux"; }) && !editor.FindingsForProbe.Any(delegate(Finding f) { return f.Word == "maisno"; }); }, 6000);
                var odd = editor.FindingsForProbe.FirstOrDefault(delegate(Finding f) { return f.Word == "glaumeux"; });
                Check(odd != null, "…puis « glaumeux »");
                if (odd == null) return;
                editor.IgnoreHereForProbe(odd);
                await Settle();
                var ignored = project.Notebook.FirstOrDefault(delegate(NotebookEntry e) { return e.Passage == "glaumeux"; });
                Check(project.Notebook.Count == 2 && ignored != null && ignored.State == NotebookEntry.Dismissed && ignored.Proposal == "", "une alerte écartée ici entre au carnet, « écarté »");

                // ---- tout ce qui vient d'un relecteur
                sending = ReviewFlow.Send(project, new List<BinderItem> { phare, digue }, "Premier jet (sonde)", null, "", "", false, null, null);
                back = new ReviewReturn { SendingId = sending.Id, Reader = "Jeanne" };
                back.Notes.Add(new ReviewNote { ItemId = phare.Id, Paragraph = 0, EndParagraph = 0, Start = 19, End = 23, Quote = "cote", Text = "cotte", Kind = ReviewKinds.Typo });
                back.Notes.Add(new ReviewNote { ItemId = digue.Id, Paragraph = 1, EndParagraph = 1, Start = 0, End = 18, Quote = "Personne ne parla ", Text = "Qui est là, au juste ?", Kind = ReviewKinds.Question });
                project.ReviewReturns.Add(back);
                shell.ShowCorrection(CorrectionPage.TabNotebook);
                await BookSettled(page, 25000);
                var cote = project.Notebook.FirstOrDefault(delegate(NotebookEntry e) { return e.Passage == "cote"; });
                var question = project.Notebook.FirstOrDefault(delegate(NotebookEntry e) { return e.Note.StartsWith("Qui est là", StringComparison.Ordinal); });
                Check(page.TabForProbe == CorrectionPage.TabNotebook && project.Notebook.Count == 4 && cote != null && cote.Origin == "Relecture de Jeanne" && cote.Proposal == "cotte" && cote.State == NotebookEntry.Todo
                    && question != null && question.Author == "Loïc Brun" && page.NavCountForProbe(CorrectionPage.TabNotebook) == "4",
                    "l'onglet « Carnet » : les deux remarques de Jeanne y sont, à faire, avec l'auteur de leur écrit");
                Check(page.TaggedForProbe("notebook-row") == 4, "une ligne par relevé (" + page.TaggedForProbe("notebook-row") + ")");
                Shot(shell, "correction-carnet");

                // ---- ouvrir un passage : le bon « cote », pas celui du marché
                var composed = shell.Composed;
                Check(page.OpenEntryForProbe(cote), "un relevé s'ouvre dans son écrit");
                await ProbeUntil(delegate { return shell.Binder.SelectedItem == phare && composed.SelectedPlainText() == "cote"; }, 6000);
                await Settle();
                Check(shell.Binder.SelectedItem == phare && composed.SelectedPlainText() == "cote" && composed.CaretParagraphForProbe == 0, "…sur « cote » du premier paragraphe, pas sur celui du marché");

                // ---- la correction tapée à la main : fait ; le texte retouché ailleurs : le relevé suit
                shell.ShowCorrection(CorrectionPage.TabNotebook);
                await BookSettled(page, 25000);
                phare.Document.Paragraphs[0] = ProbeLine("Ce soir-là, Orvelin portait la cotte de mailles de son père.");
                digue.Document.Paragraphs.Insert(0, ProbeLine("Un paragraphe ajouté depuis l'envoi."));
                page.RefreshNotebookForProbe();
                await Settle();
                Check(cote.State == NotebookEntry.Done && question.State == NotebookEntry.Todo, "la correction tapée à la main : « fait » ; un paragraphe ajouté avant l'autre relevé : toujours « à faire »");
                digue.Document.Paragraphs.RemoveAt(2);
                page.RefreshNotebookForProbe();
                await Settle();
                Check(question.State == NotebookEntry.Gone && !page.OpenEntryForProbe(question) && page.StatusForProbe.Contains("ne vise rien"), "le paragraphe supprimé : « passage disparu », et rien ne s'ouvre à côté — " + page.StatusForProbe);

                // ---- l'import montre avant d'écrire ; 1 000 lignes
                var table = new System.Text.StringBuilder("Écrit;Passage;Proposition;Note;Origine;État\r\n");
                for (var i = 0; i < 1000; i++)
                    table.Append(i % 2 == 0 ? "Le phare (sonde)" : "La digue (sonde)").Append(";").Append(i % 2 == 0 ? "marché" : "houle").Append(";;\"=remarque ").Append(i).Append("\";Relecture de Paul;à faire\r\n");
                table.Append("Le moulin (sonde);vent;;;Relecture de Paul;\r\n");
                var countBefore = project.Notebook.Count;
                page.ImportTextForProbe(table.ToString());
                await Settle();
                Check(page.ImportForProbe != null && page.ImportForProbe.Added.Count == 1000 && page.ImportForProbe.Rejected.Count == 1 && project.Notebook.Count == countBefore && page.TaggedForProbe("notebook-import-panel") == 1,
                    "l'import montre ce qu'il a compris avant d'écrire : " + page.ImportForProbe.Describe());
                var watch = Stopwatch.StartNew();
                page.ApplyImportForProbe();
                await Settle();
                var applied = watch.ElapsedMilliseconds;
                Check(project.Notebook.Count == countBefore + 1000 && page.ImportForProbe == null, "1 000 lignes écrites au carnet (" + applied + " ms)");
                watch.Restart();
                page.NotebookFilterForProbe(NotebookEntry.Todo, "Relecture de Paul", "Loïc Brun");
                await Settle();
                var filtered = watch.ElapsedMilliseconds;
                var rows = page.NotebookRowsForProbe();
                Check(rows.Count == 500 && rows.All(delegate(NotebookEntry e) { return e.Author == "Loïc Brun" && e.Passage == "houle"; }) && page.TaggedForProbe("notebook-row") == 200,
                    "filtre par état, origine et auteur : 500 lignes, 200 montrées (" + filtered + " ms)");
                watch.Restart();
                page.NotebookFilterForProbe(null, null, null);
                page.NotebookSortForProbe("state");
                await Settle();
                var sorted = watch.ElapsedMilliseconds;
                rows = page.NotebookRowsForProbe();
                Check(rows.Count == countBefore + 1000 && rows[0].State == NotebookEntry.Todo && rows[rows.Count - 1].State == NotebookEntry.Gone, "tri par état (" + sorted + " ms)");
                watch.Restart();
                var opened = page.OpenEntryForProbe(rows.First(delegate(NotebookEntry e) { return e.Passage == "houle"; }));
                await ProbeUntil(delegate { return shell.Binder.SelectedItem == digue && composed.SelectedPlainText() == "houle"; }, 6000);
                Check(opened && composed.SelectedPlainText() == "houle", "ouverture d'un passage parmi 1 000 lignes (" + watch.ElapsedMilliseconds + " ms)");
                Check(applied < 4000 && filtered < 2500 && sorted < 2500, "1 000 lignes : chaque geste reste sous quelques secondes");

                // ---- exporter puis réimporter : rien ne change ; l'export d'un auteur
                shell.ShowCorrection(CorrectionPage.TabNotebook);
                await BookSettled(page, 25000);
                page.ImportTextForProbe("\uFEFF" + page.ExportForProbe(false));
                await Settle();
                Check(page.ImportForProbe.Added.Count == 0 && page.ImportForProbe.Updated.Count == 0 && page.ImportForProbe.Unchanged == project.Notebook.Count,
                    "exporter puis réimporter : rien ne change, aucun doublon — " + page.ImportForProbe.Describe());
                page.NotebookFilterForProbe(null, null, "Loïc Brun");
                await Settle();
                var export = page.ExportForProbe(true);
                Check(export.Contains("La digue (sonde)") && !export.Contains("Le phare (sonde)") && !export.Contains("Maud Ferrand"), "l'export d'un auteur ne contient aucune ligne d'un autre");
                page.NotebookFilterForProbe(null, null, null);

                // ---- nouvelle, déjà signalée, manquée
                digue.Document.Paragraphs.Add(ProbeLine("Une ligne sans faute."));
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await BookSettled(page, 25000);
                Check(page.AlertsForProbe.Count > 0 && page.AlertsForProbe.All(delegate(BookAlert a) { return page.AgeForProbe(a) == null; }), "une alerte déjà vue à l'analyse d'avant ne porte aucune marque");
                var profile = ProofProfile.SpellingOnly();
                profile.SetLevel(ProofFamily.Locutions, ProofLevel.Fault);
                AppSettings.AppCorrection = profile;
                phare.Document.Paragraphs.Add(ProbeLine("Une ligne neuve, avec un mot inconu."));
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await BookSettled(page, 25000);
                var missed = page.FindingsForProbe.FirstOrDefault(delegate(BookAlert a) { return a.Finding.RuleId != null && a.Finding.RuleId.StartsWith("locution-", StringComparison.Ordinal); });
                var fresh = page.FindingsForProbe.FirstOrDefault(delegate(BookAlert a) { return a.Text == "inconu"; });
                Check(missed != null && page.AgeForProbe(missed) == AlertAge.Missed, "une règle rallumée sur un paragraphe inchangé : l'alerte est « manquée »");
                Check(fresh != null && page.AgeForProbe(fresh) == AlertAge.New && page.LeadForProbe.Contains("manquée") && page.LeadForProbe.Contains("nouvelle"), "un paragraphe neuf : l'alerte est « nouvelle » — " + page.LeadForProbe);
            }
            finally
            {
                page.CancelForProbe();
                page.NotebookFilterForProbe(null, null, null);
                page.NotebookSortForProbe("");
                editor.BookBridgeAllowed = bridgeBefore;
                AppSettings.AppCorrection = appBefore;
                project.ProofProfile = projectProfile;
                AppSettings.ProjectCorrection = projectProfile;
                AppSettings.ProofEnabled = proofBefore;
                project.ActiveScopeId = scopeBefore;
                project.Author = authorBefore;
                if (back != null) project.ReviewReturns.Remove(back);
                if (sending != null) ReviewFlow.RemoveSending(project, sending);
                project.Notebook.Clear();
                project.Notebook.AddRange(notebookBefore);
                project.ProofSeen.Clear();
                foreach (var pair in seenBefore) project.ProofSeen[pair.Key] = pair.Value;
                if (folder != null) writings.Children.Remove(folder);
                shell.Binder.Rebuild();
                shell.SetRightPanelForProbe(railBefore);
                editor.RefreshProofing();
                await Settle();
            }
        }
    }
}
