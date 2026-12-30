using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « dialogue-norme » (2.2.0, lot 3) : le vérificateur des dialogues branché dans
    /// l'éditeur — la norme du profil, le niveau de la famille, la correction exacte depuis le panneau,
    /// « Corriger les N », et la passe des dialogues à la même norme.</summary>
    public static partial class Probes
    {
        private static int DialogueAlerts(EditorView editor, string rule)
        {
            return editor.FindingsForProbe.Count(delegate(Finding f) { return rule == null ? (f.RuleId ?? "").StartsWith("dialogue-", StringComparison.Ordinal) : f.RuleId == rule; });
        }

        private static async Task ProbeDialogueNorme(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- dialogues à la norme de la maison : vérificateur, niveaux, corrections (2.2.0, lot 3)");
            var editor = shell.Editor;
            var composed = shell.Composed;
            var writings = project.Category(Project.KeyWritings);
            var appBefore = AppSettings.AppCorrection;
            var projectProfile = project.ProofProfile;
            var railBefore = AppSettings.RightPanel;
            var proofBefore = AppSettings.ProofEnabled;
            BinderItem text = null;
            try
            {
                project.ProofProfile = null;
                AppSettings.ProjectCorrection = null;
                var profile = ProofProfile.SpellingOnly();
                profile.SetLevel(ProofFamily.Spelling, ProofLevel.None);
                profile.SetLevel(ProofFamily.Dialogue, ProofLevel.Fault);
                profile.Quote = DialogueQuote.Before;
                AppSettings.AppCorrection = profile;
                AppSettings.ProofEnabled = true;
                text = SceneText("Écrit des dialogues (sonde)",
                    "« Je descends au port, dit le passeur. »",
                    "Le vent tourna.",
                    "— Jamais ! Ricana-t-il.",
                    "— Assez ! Souffla-t-elle.",
                    "Le notaire répondit « Je n'ai rien signé. »");
                text.Parent = writings;
                writings.Children.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                await Settle();
                editor.RefreshProofing();
                shell.SetRightPanelPublic(RightPanel.Correction);
                await ProbeUntil(delegate { return DialogueAlerts(editor, null) == 4; }, 20000);
                await Settle();
                Check(DialogueAlerts(editor, DialogueProof.RuleLast) == 1 && DialogueAlerts(editor, DialogueProof.RuleCapital) == 2 && DialogueAlerts(editor, DialogueProof.RuleColon) == 1,
                    "norme « avant » : une dernière réplique, deux capitales d'incise, des deux-points (" + DialogueAlerts(editor, null) + " alertes de dialogue)");
                Check(editor.FindingsForProbe.All(delegate(Finding f) { return f.Level == ProofLevel.Fault; }) && editor.LevelCountForProbe(ProofLevel.Fault) == "4",
                    "…au niveau « Faute », celui de la famille des dialogues dans le profil");
                var groups = editor.GroupingForProbe.At(ProofLevel.Fault);
                var titles = string.Join(" | ", groups.Select(delegate(ProofGroup g) { return g.Title + " × " + g.Count; }).ToArray());
                Check(groups.Count == 3 && titles.Contains("Capitale en tête d'incise × 2") && titles.Contains("Dernière réplique avec incise × 1") && titles.Contains("Deux-points avant la réplique × 1"),
                    "le panneau nomme les règles, sans identifiant : " + titles);

                // ---- la correction exacte, une par une puis toutes
                var last = groups.First(delegate(ProofGroup g) { return g.Title.StartsWith("Dernière"); });
                editor.OpenGroupForProbe(last, 0);
                await Settle();
                editor.FixOpenForProbe();
                await ProbeUntil(delegate { return DialogueAlerts(editor, DialogueProof.RuleLast) == 0; }, 6000);
                Check(PivotEdit.FlatText(text.Document.Paragraphs[0]) == "« Je descends au port,\u00A0» dit le passeur.",
                    "« Corriger » pose la correction exacte : « " + PivotEdit.FlatText(text.Document.Paragraphs[0]).Replace('\u00A0', '~') + " »");
                await Settle();
                var capitals = editor.GroupingForProbe.At(ProofLevel.Fault).First(delegate(ProofGroup g) { return g.Title.StartsWith("Capitale"); });
                editor.OpenGroupForProbe(capitals, 0);
                await Settle();
                var depth = composed.UndoDepthForProbe;
                editor.FixAllOpenForProbe();
                await ProbeUntil(delegate { return DialogueAlerts(editor, DialogueProof.RuleCapital) == 0; }, 6000);
                Check(PivotEdit.FlatText(text.Document.Paragraphs[2]) == "— Jamais ! ricana-t-il." && PivotEdit.FlatText(text.Document.Paragraphs[3]) == "— Assez ! souffla-t-elle."
                    && composed.UndoDepthForProbe == depth + 1, "« Corriger les 2 » pose à chaque passage SA correction, en un cran d'annulation");
                composed.Undo();
                composed.Undo();
                await ProbeUntil(delegate { return DialogueAlerts(editor, null) == 4; }, 6000);
                Check(DialogueAlerts(editor, null) == 4, "deux annulations rendent le texte et ses quatre alertes");

                // ---- la norme et le niveau suivent le profil
                profile = AppSettings.AppCorrection.Clone();
                profile.Quote = DialogueQuote.After;
                AppSettings.AppCorrection = profile;
                editor.RefreshProofing();
                await ProbeUntil(delegate { return DialogueAlerts(editor, DialogueProof.RuleLast) == 0; }, 6000);
                Check(DialogueAlerts(editor, DialogueProof.RuleLast) == 0 && DialogueAlerts(editor, null) == 3, "norme « après » : la dernière réplique du texte devient juste");
                profile = profile.Clone();
                profile.Quote = DialogueQuote.None;
                profile.SetLevel(ProofFamily.Dialogue, ProofLevel.Verify);
                AppSettings.AppCorrection = profile;
                editor.RefreshProofing();
                await ProbeUntil(delegate { return editor.LevelCountForProbe(ProofLevel.Verify) == "3"; }, 6000);
                Check(editor.LevelCountForProbe(ProofLevel.Verify) == "3" && editor.LevelCountForProbe(ProofLevel.Fault) == "0", "la famille à « À vérifier » : ses alertes changent d'onglet");
                profile = profile.Clone();
                profile.SetLevel(ProofFamily.Dialogue, ProofLevel.None);
                AppSettings.AppCorrection = profile;
                editor.RefreshProofing();
                await ProbeUntil(delegate { return DialogueAlerts(editor, null) == 0; }, 6000);
                Check(DialogueAlerts(editor, null) == 0, "la famille à « Rien » : plus aucune alerte de dialogue");

                // ---- la passe des dialogues prend la même norme
                var before = DialoguePass.Run(text.Document, AppSettings.Typography, DialogueQuote.Before);
                var after = DialoguePass.Run(text.Document, AppSettings.Typography, DialogueQuote.After);
                var none = DialoguePass.Run(text.Document, AppSettings.Typography);
                // Sans choix, la passe ne fait que ce qu'elle faisait : ramener le bloc au tiret à la norme des guillemets.
                Check(before.Changes.Count == 4 && after.Changes.Count == 3 && none.Changes.Count == 2,
                    "la passe des dialogues : " + before.Changes.Count + " paragraphes à la norme « avant », " + after.Changes.Count + " à la norme « après », " + none.Changes.Count + " sans choix");
            }
            finally
            {
                AppSettings.AppCorrection = appBefore;
                project.ProofProfile = projectProfile;
                AppSettings.ProjectCorrection = projectProfile;
                AppSettings.ProofEnabled = proofBefore;
                if (text != null) writings.Children.Remove(text);
                shell.Binder.Rebuild();
                shell.SetRightPanelForProbe(railBefore);
                editor.RefreshProofing();
                await Settle();
            }
        }
    }
}
