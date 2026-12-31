using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « reglages » (2.2.0, lot 1) : la page « Réglages de correction » — elle s'ouvre sans
    /// modifier le projet, un niveau changé vaut aussitôt dans l'écrit, un profil se choisit et s'enregistre,
    /// le projet peut avoir le sien, et le ruban, le panneau et les Préférences y mènent.</summary>
    public static partial class Probes
    {
        private static async Task ProbeReglages(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- réglages de correction : la page, les profils, les niveaux (2.2.0, lot 1)");
            var appBefore = AppSettings.AppCorrection;
            var savedBefore = new List<ProofProfile>(AppSettings.CorrectionProfiles);
            var projectBefore = project.ProofProfile;
            BinderItem text = null;
            var writings = project.Category(Project.KeyWritings);
            try
            {
                AppSettings.AppCorrection = AppSettings.DefaultCorrection();
                project.ProofProfile = null;
                AppSettings.ProjectCorrection = null;
                text = SceneText("Écrit des réglages (sonde)", "Le jardinnier arrose les tomattes du potager.", "Elle marche lentement, vraiment lentement, sur le quai.");
                text.Parent = writings;
                writings.Children.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                await Settle();
                shell.Editor.RefreshProofing();
                await Settle();
                Check(shell.Editor.SpellingFindingCount == 2, "au départ, deux mots inconnus sont relevés dans l'écrit (" + shell.Editor.SpellingFindingCount + ")");

                // ---- le ruban mène à la page ; l'ouvrir ne modifie rien
                var dirtyBefore = shell.DirtyForProbe;
                var ribbon = shell.Editor.GetVisualDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "corr-ribbon-settings".Equals(b.Tag); });
                if (ribbon != null) ribbon.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else shell.ShowCorrection();
                await Settle();
                var page = shell.CorrectionForProbe;
                Check(page != null && page.IsVisible && shell.CurrentForProbe != null && shell.CurrentForProbe.Id == MainWindow.CorrectionItemId, "« Réglages de correction » ouvre la page, dans la section Outils de la Pile");
                Check(shell.DirtyForProbe == dirtyBefore, "ouvrir la page ne modifie pas le projet");
                Check(project.ProofProfile == null && page.OwnForProbe.IsChecked == false && page.ScopeForProbe.Contains("suit les réglages de Marabook"), "un projet sans profil suit les réglages de Marabook, et la page le dit");
                var radios = page.GetVisualDescendants().OfType<RadioButton>().Where(delegate(RadioButton r) { return r.Tag is string && ((string)r.Tag).StartsWith("correction-level-"); }).ToList();
                Check(radios.Count == 6 * 4 + 2 * 2, "huit familles : six à quatre niveaux, deux à « Style » ou « Rien » (" + radios.Count + " boutons)");
                Check(radios.All(delegate(RadioButton r) { return !string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(r)); }), "chaque bouton porte un nom pour les lecteurs d'écran");
                Check(((IEnumerable<string>)page.ProfilesForProbe.ItemsSource).First() == "Mes réglages" && page.ProfilesForProbe.SelectedIndex == 0, "les options d'avant la 2.2 sont là, sous le nom « Mes réglages »");
                Shot(shell, "reglages-1-page.png");

                // ---- un niveau changé vaut aussitôt
                page.SetLevelForProbe(ProofFamily.Spelling, ProofLevel.None);
                await Settle();
                shell.Binder.SelectItem(text.Id);
                await Settle();
                await Settle();
                Check(shell.Editor.SpellingFindingCount == 0, "orthographe à « Rien » : plus un mot inconnu relevé dans l'écrit, sans relancer Marabook");
                Check(shell.DirtyForProbe == dirtyBefore, "régler Marabook (pas le projet) ne modifie pas le projet");
                shell.ShowCorrection();
                await Settle();
                Check(shell.CurrentForProbe.Id == MainWindow.CorrectionItemId, "la page se rouvre");
                var none = radios.Count == 0 ? null : page.GetVisualDescendants().OfType<RadioButton>().FirstOrDefault(delegate(RadioButton r) { return ("correction-level-" + ProofFamily.Spelling + "-" + ProofLevel.None).Equals(r.Tag); });
                Check(none != null && none.IsChecked == true, "…et montre le niveau choisi");

                // ---- choisir un profil d'office
                page.ChooseForProbe(ProofProfile.RomanId);
                await Settle();
                Check(AppSettings.AppCorrection.Id == ProofProfile.RomanId && AppSettings.AppCorrection.StyleOn && AppSettings.SpellEnabled, "choisir « Roman » pose ses réglages");
                Check((string)page.ProfilesForProbe.SelectedItem == "Roman", "…et la liste le montre");
                page.SetQuoteForProbe(DialogueQuote.After);
                await Settle();
                Check(((IEnumerable<string>)page.ProfilesForProbe.ItemsSource).First() == "Roman (modifié)", "un réglage changé : « Roman (modifié) »");
                page.SaveAsForProbe("Maison de la sonde");
                await Settle();
                Check(AppSettings.CorrectionProfiles.Count == savedBefore.Count + 1 && (string)page.ProfilesForProbe.SelectedItem == "Maison de la sonde", "« Enregistrer sous… » garde le profil sous son nom");
                shell.Binder.SelectItem(text.Id);
                await Settle();
                await Settle();
                Check(shell.Editor.SpellingFindingCount == 2 && shell.Editor.FindingCount > 2, "le profil vaut dans l'écrit : l'orthographe revient, le style s'ajoute (" + shell.Editor.FindingCount + " signalements)");

                // ---- le projet prend ses propres réglages
                shell.ShowCorrection();
                await Settle();
                page.OwnForProbe.IsChecked = true;
                await Settle();
                Check(project.ProofProfile != null && shell.DirtyForProbe && page.ScopeForProbe.Contains("ceux de ce projet"), "« Ce projet a ses propres réglages » : le profil entre dans le projet, qui se sait modifié");
                page.SetLevelForProbe(ProofFamily.StyleMarks, ProofLevel.None);
                await Settle();
                Check(!project.ProofProfile.StyleOn && AppSettings.AppCorrection.StyleOn, "un réglage du projet ne touche pas à ceux de Marabook");
                page.OwnForProbe.IsChecked = false;
                await Settle();
                Check(project.ProofProfile == null && AppSettings.StyleEnabled, "décoché : le projet suit de nouveau Marabook");

                // ---- les répétitions (30/12) : le rayon d'office, la liste des mots courants que l'auteur modifie
                var radiusBox = page.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(delegate(TextBox b) { return "correction-radius".Equals(b.Tag); });
                var commonBox = page.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(delegate(TextBox b) { return "correction-common-words".Equals(b.Tag); });
                Check(radiusBox != null && radiusBox.Text == "40", "le rayon des répétitions vaut 40 d'office (" + (radiusBox == null ? "absent" : radiusBox.Text) + ")");
                Check(commonBox != null && (commonBox.Text ?? "").StartsWith("plus, tout") && page.ProfileForProbe.CommonWords.Count == ProofProfile.DefaultCommonWords.Length,
                    "la liste des mots courants est montrée, celle d'office au départ");
                page.SetCommonWordsForProbe("plus, bien");
                await Settle();
                commonBox = page.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(delegate(TextBox b) { return "correction-common-words".Equals(b.Tag); });
                var resetCommon = page.GetVisualDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "correction-common-reset".Equals(b.Tag); });
                Check(AppSettings.EffectiveCorrection.CommonWords.Count == 2 && commonBox != null && commonBox.Text == "plus, bien" && resetCommon != null && resetCommon.IsEnabled,
                    "l'auteur change la liste : le profil la garde, « Liste d'origine » s'allume");
                Shot(shell, "reglages-repetitions.png");
                if (resetCommon != null) resetCommon.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(AppSettings.EffectiveCorrection.CommonWords.Count == ProofProfile.DefaultCommonWords.Length, "« Liste d'origine » remet la liste livrée");

                // ---- les réglages fins : recherche, et une règle typographique qui se décoche
                page.SetLevelForProbe(ProofFamily.Typography, ProofLevel.Verify);
                page.SearchFineForProbe("insécable");
                await Settle();
                Check(page.FineShownForProbe == 2, "la recherche des réglages fins retient « insécable » (" + page.FineShownForProbe + " lignes)");
                page.SearchFineForProbe("zzz");
                Check(page.FineShownForProbe == 0, "…et dit quand rien ne porte ce nom");
                page.SearchFineForProbe("");
                var fold = page.GetVisualDescendants().OfType<Expander>().FirstOrDefault(delegate(Expander e) { return "correction-fine-fold".Equals(e.Tag); });
                Check(fold != null && !fold.IsExpanded, "les réglages fins de Grammalecte sont repliés à l'ouverture");
                if (fold != null) fold.IsExpanded = true;
                await Settle();
                var nbsp = page.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(delegate(CheckBox c) { return "correction-fine-nbsp".Equals(c.Tag); });
                Check(nbsp != null && nbsp.IsEnabled && nbsp.IsChecked == true, "typographie relevée : la règle fine « nbsp » est cochée");
                if (nbsp != null) nbsp.IsChecked = false;
                await Settle();
                bool kept;
                Check(AppSettings.AppCorrection.GrammarOptions.TryGetValue("nbsp", out kept) && !kept
                    && false.Equals(Correction.Grammalecte.GrammalecteOptions.Effective(AppSettings.AppCorrection.EffectiveGrammarOptions(), true, true)["nbsp"]),
                    "…et se décoche vraiment : elle n'est plus envoyée à Grammalecte");
                Shot(shell, "reglages-2-fins.png");

                // ---- les Préférences y mènent
                var prefs = new PreferencesDialog(shell, project);
                var asked = false;
                prefs.CorrectionRequested += delegate { asked = true; };
                prefs.Show(shell);
                await Settle();
                foreach (var entry in prefs.Tabs.Items)
                {
                    var tab = entry as TabItem;
                    if (tab != null && "Correction".Equals(tab.Header as string)) prefs.Tabs.SelectedItem = tab;
                }
                await Settle();
                var open = prefs.GetVisualDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "prefs-open-correction".Equals(b.Tag); });
                Check(open != null && !prefs.GetVisualDescendants().OfType<CheckBox>().Any(delegate(CheckBox c) { return (c.Content as string ?? "").Contains("Grammalecte"); }),
                    "Préférences › Correction : un bouton vers la page, plus de cases de grammaire");
                if (open != null) open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(asked && !prefs.IsVisible, "…il ferme les Préférences et demande la page");
                if (prefs.IsVisible) prefs.Close();
            }
            finally
            {
                AppSettings.AppCorrection = appBefore;
                AppSettings.CorrectionProfiles = savedBefore;
                project.ProofProfile = projectBefore;
                AppSettings.ProjectCorrection = projectBefore;
                AppSettings.Save();
                if (text != null) { writings.Children.Remove(text); shell.Binder.Rebuild(); }
                shell.Editor.RefreshProofing();
                await Settle();
            }
        }
    }
}
