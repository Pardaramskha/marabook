using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « locutions » (2.2.0, lot 4) : les locutions et les petits signes branchés dans
    /// l'éditeur — le niveau de la famille, la correction exacte depuis le panneau, « Corriger les N »,
    /// la locution discutée qui reste « À vérifier ».</summary>
    public static partial class Probes
    {
        private static int LocutionAlerts(EditorView editor, string rule)
        {
            return editor.FindingsForProbe.Count(delegate(Finding f)
            {
                var id = f.RuleId ?? "";
                return rule == null ? id.StartsWith("locution-", StringComparison.Ordinal) || id.StartsWith("signe-", StringComparison.Ordinal) : id == rule;
            });
        }

        private static async Task ProbeLocutions(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- locutions et petits signes : vérificateur, niveaux, corrections (2.2.0, lot 4)");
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
                profile.SetLevel(ProofFamily.Locutions, ProofLevel.Fault);
                AppSettings.AppCorrection = profile;
                AppSettings.ProofEnabled = true;
                text = SceneText("Écrit des locutions (sonde)",
                    "Elle hocha de la tête sans répondre.",
                    "Le notaire hochait de la tête, lui aussi.",
                    "— Où va-il ? demanda-telle.",
                    "Autant pour moi, dit le facteur.",
                    "Nous nous retrouverons demain.");
                text.Parent = writings;
                writings.Children.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                await Settle();
                editor.RefreshProofing();
                shell.SetRightPanelPublic(RightPanel.Correction);
                await ProbeUntil(delegate { return LocutionAlerts(editor, null) == 5; }, 20000);
                await Settle();
                Check(LocutionAlerts(editor, "locution-la-tete") == 2 && LocutionAlerts(editor, SmallSigns.RuleEuphonic) == 2 && LocutionAlerts(editor, "locution-au-temps-pour-moi") == 1,
                    "deux locutions, deux « t » d'inversion, une locution discutée (" + LocutionAlerts(editor, null) + " alertes)");
                Check(editor.LevelCountForProbe(ProofLevel.Fault) == "4" && editor.LevelCountForProbe(ProofLevel.Verify) == "1",
                    "quatre « Fautes », et la locution discutée « À vérifier »");
                var groups = editor.GroupingForProbe.At(ProofLevel.Fault);
                var titles = string.Join(" | ", groups.Select(delegate(ProofGroup g) { return g.Title + " × " + g.Count; }).ToArray());
                Check(groups.Count == 2 && titles.Contains("× 2") && !titles.Contains("locution-") && !titles.Contains("signe-"),
                    "le panneau nomme les règles, sans identifiant : " + titles);

                var heads = groups.First(delegate(ProofGroup g) { return g.Findings[0].RuleId == "locution-la-tete"; });
                editor.OpenGroupForProbe(heads, 0);
                await Settle();
                var depth = composed.UndoDepthForProbe;
                editor.FixAllOpenForProbe();
                await ProbeUntil(delegate { return LocutionAlerts(editor, "locution-la-tete") == 0; }, 6000);
                Check(PivotEdit.FlatText(text.Document.Paragraphs[0]) == "Elle hocha la tête sans répondre."
                    && PivotEdit.FlatText(text.Document.Paragraphs[1]) == "Le notaire hochait la tête, lui aussi." && composed.UndoDepthForProbe == depth + 1,
                    "« Corriger les 2 » garde à chaque verbe sa conjugaison, en un cran d'annulation");
                await Settle();
                var signs = editor.GroupingForProbe.At(ProofLevel.Fault).First(delegate(ProofGroup g) { return g.Findings[0].RuleId == SmallSigns.RuleEuphonic; });
                editor.OpenGroupForProbe(signs, 0);
                await Settle();
                editor.FixAllOpenForProbe();
                await ProbeUntil(delegate { return LocutionAlerts(editor, SmallSigns.RuleEuphonic) == 0; }, 6000);
                Check(PivotEdit.FlatText(text.Document.Paragraphs[2]) == "— Où va-t-il ? demanda-t-elle.",
                    "les deux « t » d'inversion : « " + PivotEdit.FlatText(text.Document.Paragraphs[2]) + " »");

                profile = AppSettings.AppCorrection.Clone();
                profile.SetLevel(ProofFamily.Locutions, ProofLevel.None);
                AppSettings.AppCorrection = profile;
                editor.RefreshProofing();
                await ProbeUntil(delegate { return LocutionAlerts(editor, null) == 0; }, 6000);
                Check(LocutionAlerts(editor, null) == 0, "la famille à « Rien » : plus aucune alerte de locution");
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
