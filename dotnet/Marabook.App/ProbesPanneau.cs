using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « panneau » (2.2.0, lot 2) : le panneau de correction du rail — changer de niveau, ouvrir
    /// un groupe, corriger un passage, corriger tous, annuler d'un seul geste, les cinq façons d'écarter, la
    /// fiche ouverte qui tient pendant les réponses différées, 2 500 alertes sans plafond.</summary>
    public static partial class Probes
    {
        private static List<Control> PanelTagged(EditorView editor, string tag)
        {
            return editor.CorrectionPanel.GetVisualDescendants().OfType<Control>().Where(delegate(Control c) { return tag.Equals(c.Tag); }).ToList();
        }

        private static async Task ProbePanneau(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- panneau de correction : niveaux, groupes, corriger, écarter (2.2.0, lot 2)");
            var editor = shell.Editor;
            var composed = shell.Composed;
            var writings = project.Category(Project.KeyWritings);
            var appBefore = AppSettings.AppCorrection;
            var projectProfile = project.ProofProfile;
            var railBefore = AppSettings.RightPanel;
            var darkBefore = AppSettings.DarkTheme;
            var proofBefore = AppSettings.ProofEnabled;
            var added = new List<BinderItem>();
            try
            {
                project.ProofProfile = null;
                AppSettings.ProjectCorrection = null;
                AppSettings.AppCorrection = ProofProfile.SpellingOnly(); // l'orthographe seule : des comptes exacts, sans attendre Grammalecte
                AppSettings.ProofEnabled = true;
                var text = SceneText("Écrit du panneau (sonde)",
                    "Le jardinnier arrosait les tomattes quand Zorvelle entra dans la serre.",
                    "Jardinnier depuis vingt ans, il salua Zorvelle sans lever les yeux.",
                    "Un jardinnier ne quitte pas ses tomattes pour si peu, pensa Zorvelle.");
                text.Parent = writings;
                writings.Children.Add(text);
                added.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                await Settle();
                editor.RefreshProofing();
                shell.SetRightPanelPublic(RightPanel.Correction);
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 30000);
                await Settle();
                var grouping = editor.GroupingForProbe;
                Check(editor.FindingCount == 8, "l'écrit d'essai relève huit mots inconnus (" + editor.FindingCount + ")");
                Check(grouping.Names == 1 && grouping.NameFindings.Count == 3 && editor.NamesBannerShownForProbe
                    && editor.NamesBannerTextForProbe == "1 nom inconnu fait 3 alertes à lui seul. Elles sont mises de côté.",
                    "le bandeau : « " + editor.NamesBannerTextForProbe + " »");
                Check(editor.LevelCountForProbe(ProofLevel.Fault) == "5" && editor.LevelCountForProbe(ProofLevel.Verify) == "0" && editor.LevelCountForProbe(ProofLevel.Style) == "0",
                    "les comptes des niveaux : 5 fautes, le nom inconnu n'y est pas");
                var cards = PanelTagged(editor, "corr-group");
                Check(cards.Count == 2 && PanelTagged(editor, "corr-open").Count == 0, "deux groupes, un par mot, aucun ouvert d'office (" + cards.Count + ")");
                Check(cards.All(delegate(Control c) { return !string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(c)) && c.Focusable; }), "chaque groupe se prend au clavier et porte un nom");
                Shot(shell, "panneau-1a-fautes.png");

                // ---- ouvrir un groupe, parcourir ses passages
                var gardener = grouping.At(ProofLevel.Fault).First(delegate(ProofGroup g) { return FrenchTokenizer.Fold(g.Title) == "jardinnier"; });
                Check(gardener.Count == 3, "« jardinnier » et « Jardinnier » font un seul groupe de trois passages");
                ((Button)cards[0]).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await ProbeUntil(delegate { return PanelTagged(editor, "corr-fix").Count == 1; }, 8000);
                Check(editor.PanelOpenKeyForProbe == gardener.Key && PanelTagged(editor, "corr-open").Count == 1 && PanelTagged(editor, "corr-group").Count == 1,
                    "un clic ouvre le groupe : une fiche ouverte, l'autre groupe fermé");
                int caretParagraph, caretOffset;
                composed.CaretLocation(out caretParagraph, out caretOffset);
                Check(caretParagraph == 0, "…et le texte montre le premier passage");
                Check(PanelTagged(editor, "corr-fix-all").Count == 1 && Buttons.NameOf((Button)PanelTagged(editor, "corr-fix-all")[0]) == "Corriger les 3",
                    "même correction partout : « Corriger les 3 » est offert");
                var passage = PanelTagged(editor, "corr-passage").OfType<TextBlock>().First();
                Check((passage.Inlines.Text ?? "").Contains("jardinnier jardinier"), "le passage montre l'ancien mot et le nouveau (« " + passage.Inlines.Text + " »)");
                ((Button)PanelTagged(editor, "corr-occurrence-next")[0]).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                composed.CaretLocation(out caretParagraph, out caretOffset);
                Check(editor.PanelOpenIndexForProbe == 1 && caretParagraph == 1, "« passage suivant » avance dans le groupe et dans le texte");
                await ProbeUntil(delegate { return PanelTagged(editor, "corr-fix").Count == 1; }, 8000); // le dictionnaire répond pour cette graphie
                await Settle();
                Shot(shell, "panneau-1b-groupe.png");

                // ---- la fiche ouverte tient quand une passe arrive sans rien changer
                var primary = editor.PanelPrimaryForProbe;
                primary.Focus();
                await Settle();
                var openBefore = PanelTagged(editor, "corr-open")[0];
                editor.RunCheckForProbe(); // une réponse différée : même contenu
                await Settle();
                Check(ReferenceEquals(PanelTagged(editor, "corr-open")[0], openBefore) && primary.IsFocused, "une passe sans changement ne refait pas la fiche ouverte : elle garde sa place et le clavier");

                // ---- corriger un passage : le suivant s'ouvre
                editor.FixOpenForProbe();
                await ProbeUntil(delegate { return editor.FindingCount == 7; }, 6000);
                await Settle();
                Check(PivotEdit.FlatText(text.Document.Paragraphs[1]).StartsWith("Jardinier depuis"), "« Corriger » remplace le passage, capitale gardée (« " + PivotEdit.FlatText(text.Document.Paragraphs[1]).Substring(0, 16) + "… »)");
                composed.CaretLocation(out caretParagraph, out caretOffset);
                Check(editor.PanelOpenKeyForProbe != null && caretParagraph == 2 && editor.PanelFootForProbe == "1 corrigée, 0 écartées",
                    "la fiche suivante s'ouvre, le texte défile, le pied compte (« " + editor.PanelFootForProbe + " »)");
                composed.Undo();
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 6000);
                Check(PivotEdit.FlatText(text.Document.Paragraphs[1]).StartsWith("Jardinnier"), "Ctrl+Z rend le passage");

                // ---- corriger les N : une seule annulation
                await Settle();
                gardener = editor.GroupingForProbe.At(ProofLevel.Fault).First(delegate(ProofGroup g) { return FrenchTokenizer.Fold(g.Title) == "jardinnier"; });
                editor.OpenGroupForProbe(gardener, 0);
                await ProbeUntil(delegate { return PanelTagged(editor, "corr-fix-all").Count == 1; }, 6000);
                var depth = composed.UndoDepthForProbe;
                editor.FixAllOpenForProbe();
                await ProbeUntil(delegate { return editor.FindingCount == 5; }, 6000);
                Check(!text.Document.ToPlainText().ToLowerInvariant().Contains("jardinnier") && PivotEdit.FlatText(text.Document.Paragraphs[1]).StartsWith("Jardinier")
                    && composed.UndoDepthForProbe == depth + 1, "« Corriger les 3 » corrige les trois passages en UN cran d'annulation");
                Check(editor.PanelOpenKeyForProbe != null && editor.GroupingForProbe.At(ProofLevel.Fault).Count == 1, "…et le groupe suivant s'ouvre");
                composed.Undo();
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 6000);
                Check(text.Document.ToPlainText().Split(new[] { "ardinnier" }, StringSplitOptions.None).Length == 4, "une seule annulation défait tout");
                composed.Redo();
                await ProbeUntil(delegate { return editor.FindingCount == 5; }, 6000);
                composed.Undo();
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 6000);
                Check(text.Document.ToPlainText().Split(new[] { "ardinnier" }, StringSplitOptions.None).Length == 4, "rétablir puis annuler encore : le texte est celui du départ");

                // ---- les cinq façons d'écarter
                await Settle();
                var tomato = editor.GroupingForProbe.At(ProofLevel.Fault).First(delegate(ProofGroup g) { return g.Title == "tomattes"; });
                var choices = editor.DismissChoicesForProbe(tomato.Findings[0]);
                Check(string.Join(" | ", choices.Select(delegate(DismissChoice c) { return c.Label; }).ToArray()) == "Ici seulement | Dans cet écrit | Dans tout le projet | Ajouter au dictionnaire"
                    && choices[3].Children.Count == 2, "un mot inconnu : ici, dans cet écrit, dans tout le projet, au dictionnaire");
                var ruleFinding = new Finding { ParagraphIndex = 0, Start = 3, Length = 10, Category = FindingCategory.Grammar, CheckerId = "grammar", RuleId = "sonde_regle", Message = "Règle d'essai.", Level = ProofLevel.Fault };
                Check(string.Join(" | ", editor.DismissChoicesForProbe(ruleFinding).Select(delegate(DismissChoice c) { return c.Label; }).ToArray()) == "Ici seulement | Dans cet écrit | Ne plus relever cette règle",
                    "une règle : ici, dans cet écrit, ne plus relever cette règle");
                choices[0].Run();
                await ProbeUntil(delegate { return editor.FindingCount == 7; }, 6000);
                Check(text.ProofHere.Count == 1 && editor.PanelFootForProbe.EndsWith("1 écartée"), "« Ici seulement » : un passage de moins, noté dans l'écrit (« " + editor.PanelFootForProbe + " »)");
                composed.Undo();
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 6000);
                tomato = editor.GroupingForProbe.At(ProofLevel.Fault).First(delegate(ProofGroup g) { return g.Title == "tomattes"; });
                editor.DismissChoicesForProbe(tomato.Findings[0])[1].Run();
                await ProbeUntil(delegate { return editor.FindingCount == 6; }, 6000);
                Check(text.ProofIgnored.Contains("tomattes") && !project.ProofIgnored.Contains("tomattes"), "« Dans cet écrit » : le mot se tait dans l'écrit, pas dans le projet");
                composed.Undo();
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 6000);
                tomato = editor.GroupingForProbe.At(ProofLevel.Fault).First(delegate(ProofGroup g) { return g.Title == "tomattes"; });
                editor.DismissChoicesForProbe(tomato.Findings[0])[2].Run();
                await ProbeUntil(delegate { return editor.FindingCount == 6; }, 6000);
                Check(project.ProofIgnored.Contains("tomattes"), "« Dans tout le projet » : le mot se tait dans le projet");
                composed.Undo();
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 6000);
                Check(!project.ProofIgnored.Contains("tomattes"), "…et chaque geste s'annule");
                editor.DismissChoicesForProbe(ruleFinding)[2].Run();
                await Settle();
                Check(project.IgnoredRules.Contains("sonde_regle"), "« Ne plus relever cette règle » l'inscrit au projet");
                composed.Undo();
                await Settle();
                Check(!project.IgnoredRules.Contains("sonde_regle"), "…et s'annule aussi");

                // ---- le bandeau : « Plus tard »
                var later = PanelTagged(editor, "corr-names-later").OfType<Button>().FirstOrDefault();
                if (later != null) later.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(!editor.NamesBannerShownForProbe && editor.LevelCountForProbe(ProofLevel.Fault) == "5", "« Plus tard » replie le bandeau ; les noms restent hors des Fautes");

                // ---- changer de niveau ; les traits des ondulés
                editor.SetPanelLevelForProbe(ProofLevel.Verify);
                await Settle();
                Check(editor.PanelEmptyForProbe == "Plus rien à relever à ce niveau." && PanelTagged(editor, "corr-group").Count == 0, "« À vérifier », vide : « Plus rien à relever à ce niveau. »");
                Shot(shell, "panneau-1c-a-verifier.png");
                editor.SetPanelLevelForProbe(ProofLevel.Fault);
                Check(ComposedRenderer.LevelStroke(ProofLevel.Fault) == "ondulé" && ComposedRenderer.LevelStroke(ProofLevel.Verify) == "tirets" && ComposedRenderer.LevelStroke(ProofLevel.Style) == "points"
                    && ComposedRenderer.LevelPen(ProofLevel.Verify).DashStyle != null && ComposedRenderer.LevelPen(ProofLevel.Fault).DashStyle == null
                    && !ReferenceEquals(ComposedRenderer.LevelPen(ProofLevel.Fault).Brush, ComposedRenderer.LevelPen(ProofLevel.Verify).Brush),
                    "les ondulés suivent les trois niveaux : la couleur ET le trait (ondulé, tirets, points)");
                AppSettings.AppCorrection = ProofProfile.SpellingOnly();
                AppSettings.AppCorrection.SetLevel(ProofFamily.Spelling, ProofLevel.None);
                editor.RefreshProofing();
                await Settle();
                Check(editor.PanelEmptyForProbe != null && editor.PanelEmptyForProbe.StartsWith("Rien n'est relevé"), "toutes les familles à « Rien » : le panneau le dit, il n'annonce pas un texte propre");
                AppSettings.DarkTheme = !darkBefore;
                shell.ApplyAppearanceForProbe();
                AppSettings.AppCorrection = ProofProfile.SpellingOnly();
                editor.RefreshProofing();
                await ProbeUntil(delegate { return editor.FindingCount == 8; }, 6000);
                await Settle();
                Shot(shell, "panneau-1a-fautes-autre-theme.png");
                AppSettings.DarkTheme = darkBefore;
                shell.ApplyAppearanceForProbe();
                await Settle();

                // ---- 2 500 alertes dans un écrit de 3 000 paragraphes
                var lines = new string[3000];
                for (var i = 0; i < 3000; i++)
                    lines[i] = i < 2500 ? "Le paragraphe " + i + " porte le mot zorvak" + Letters(i) + " au milieu de sa phrase." : "Le paragraphe " + i + " ne porte aucune faute.";
                var big = SceneText("Grand écrit du panneau (sonde)", lines);
                big.Parent = writings;
                writings.Children.Add(big);
                added.Add(big);
                shell.Binder.Rebuild();
                shell.SetRightPanelPublic(RightPanel.None);
                shell.Binder.SelectItem(big.Id);
                await Settle();
                editor.RefreshProofing();
                await ProbeUntil(delegate { return editor.FindingCount == 2500; }, 60000);
                Check(editor.FindingCount == 2500, "le grand écrit relève 2 500 alertes (" + editor.FindingCount + ")");
                var watch = Stopwatch.StartNew();
                shell.SetRightPanelPublic(RightPanel.Correction);
                editor.RefreshPanelForProbe();
                editor.CorrectionPanel.UpdateLayout();
                watch.Stop();
                Check(watch.ElapsedMilliseconds < 200, "avec 2 500 alertes, le panneau s'affiche en moins de 200 ms (" + watch.ElapsedMilliseconds + " ms)");
                await Settle();
                var realized = PanelTagged(editor, "corr-group").Count;
                Check(editor.LevelCountForProbe(ProofLevel.Fault) == "2500" && realized > 3 && realized < 200, "pas de plafond : 2 500 au compte, " + realized + " fiches seulement fabriquées (liste virtualisée)");
                var scroll = editor.PanelScrollForProbe;
                watch.Restart();
                scroll.Offset = new Vector(0, scroll.Extent.Height);
                scroll.UpdateLayout();
                watch.Stop();
                await Settle();
                var last = editor.GroupingForProbe.At(ProofLevel.Fault).Last();
                Check(PanelTagged(editor, "corr-group").Any(delegate(Control c) { return last.Title.Equals(ToolTip.GetTip(c) as string); }),
                    "la dernière alerte est accessible : défiler jusqu'en bas la montre (" + watch.ElapsedMilliseconds + " ms)");
                watch.Restart();
                editor.SetPanelLevelForProbe(ProofLevel.Style);
                editor.SetPanelLevelForProbe(ProofLevel.Fault);
                editor.CorrectionPanel.UpdateLayout();
                watch.Stop();
                Check(watch.ElapsedMilliseconds < 400, "changer de niveau, aller et retour : " + watch.ElapsedMilliseconds + " ms");
                // La frappe, panneau FERMÉ : le chemin d'avant le lot (aucune fiche à tenir à jour).
                shell.SetRightPanelPublic(RightPanel.None);
                await Settle();
                composed.PlaceCaretForProbe(0, 3);
                var restCost = await RestCost(); // le repos réel de cette machine, retranché plus bas
                watch.Restart();
                for (var i = 0; i < 10; i++) { composed.TypeText("a"); await Rest(); }
                watch.Stop();
                var closedStroke = Math.Max(0, (watch.ElapsedMilliseconds - 10 * restCost) / 10.0);
                for (var i = 0; i < 10; i++) composed.Undo();
                shell.SetRightPanelPublic(RightPanel.Correction);
                await Settle();
                // La frappe dans un paragraphe dont la fiche est ouverte.
                editor.OpenGroupForProbe(editor.GroupingForProbe.At(ProofLevel.Fault)[0], 0);
                await Settle();
                composed.PlaceCaretForProbe(0, 3);
                restCost = await RestCost();
                watch.Restart();
                for (var i = 0; i < 10; i++) { composed.TypeText("a"); await Rest(); }
                watch.Stop();
                var perStroke = Math.Max(0, (watch.ElapsedMilliseconds - 10 * restCost) / 10.0);
                Console.WriteLine("  [panneau] frappe sur 2 500 alertes : " + closedStroke.ToString("0") + " ms par touche panneau fermé, " + perStroke.ToString("0") + " ms panneau ouvert sur une fiche (repos déduit)");
                // Même règle que pour l'analyse du livre : sur une machine qui dépasse déjà 60 ms panneau fermé, le
                // panneau ouvert ne doit pas ralentir la frappe de plus de 10 %.
                Check(perStroke < 60 || (closedStroke >= 60 && perStroke <= closedStroke * 1.10), "la frappe reste sous 60 ms par touche, panneau ouvert sur 2 500 alertes (" + perStroke.ToString("0") + " ms ; fermé : " + closedStroke.ToString("0") + " ms)");
                await ProbeUntil(delegate { return editor.FindingCount >= 2500; }, 10000);
                Check(editor.PanelOpenKeyForProbe != null && PanelTagged(editor, "corr-open").Count == 1, "taper dans un paragraphe dont la fiche est ouverte ne la referme pas");
                for (var i = 0; i < 10; i++) composed.Undo();
                await Settle();
            }
            finally
            {
                AppSettings.AppCorrection = appBefore;
                project.ProofProfile = projectProfile;
                AppSettings.ProjectCorrection = projectProfile;
                AppSettings.ProofEnabled = proofBefore;
                AppSettings.DarkTheme = darkBefore;
                project.ProofIgnored.Remove("tomattes");
                foreach (var item in added) writings.Children.Remove(item);
                shell.Binder.Rebuild();
                shell.SetRightPanelForProbe(railBefore);
                editor.RefreshProofing();
                await Settle();
            }
        }

        /// <summary>Un suffixe de lettres pour un nombre : des mots inventés tous différents, sans chiffre.</summary>
        private static string Letters(int number)
        {
            var text = "";
            do { text = (char)('a' + number % 26) + text; number /= 26; } while (number > 0);
            return text;
        }
    }
}
