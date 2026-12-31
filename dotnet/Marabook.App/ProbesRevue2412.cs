using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>SONDE DES CORRECTIFS DE LA REVUE 2.0.0 (24/12/2026) : le clavier
    /// reste dans la fenêtre ouverte (aide, Préférences, gestionnaire d'export).
    /// Les frappes passent par l'entrée brute de la fenêtre, comme celles du
    /// système — c'est ce que les sondes d'avant ne faisaient pas, et pourquoi
    /// elles n'avaient pas vu le défaut.
    /// MARABOOK_PROBE_ONLY=revue2412 la joue seule.</summary>
    public static partial class Probes
    {
        private static List<Window> ProbeOpenWindows()
        {
            return new List<Window>(((IClassicDesktopStyleApplicationLifetime)Application.Current.ApplicationLifetime).Windows);
        }

        private static string ProbeFlat(BinderItem text)
        {
            var parts = new List<string>();
            foreach (var paragraph in text.Document.Paragraphs) parts.Add(PivotEdit.FlatText(paragraph));
            return string.Join("\n", parts.ToArray());
        }

        /// <summary>Les boutons visibles de cette fenêtre qu'un lecteur d'écran ne saurait pas nommer :
        /// nom vide, ou nom de classe (« Avalonia.Controls.TextBlock »). Les pièces de gabarit des
        /// contrôles (flèches d'un ascenseur, d'une liste déroulante) ne comptent pas.</summary>
        private static List<string> ProbeUnnamedButtons(Window window)
        {
            var unnamed = new List<string>();
            foreach (var visual in window.GetVisualDescendants())
            {
                var button = visual as Button; // (une bascule est un bouton)
                if (button == null || !button.IsEffectivelyVisible) continue;
                if (button.TemplatedParent != null && !(button.TemplatedParent is Window)) continue;
                var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(button);
                var name = peer == null ? "" : peer.GetName() ?? "";
                if (name.Trim().Length == 0 || name.StartsWith("Avalonia.", StringComparison.Ordinal) || name.StartsWith("Marabook.", StringComparison.Ordinal))
                    unnamed.Add("« " + name + " » " + (button.Content == null ? "(vide)" : button.Content.GetType().Name) + (button.Tag == null ? "" : " #" + button.Tag)
                        + (button.Content is TextBlock ? " texte=« " + ((TextBlock)button.Content).Text + " » segments=" + (((TextBlock)button.Content).Inlines == null ? 0 : ((TextBlock)button.Content).Inlines.Count) : "") + " bulle=" + ToolTip.GetTip(button)
                        + " dans " + ProbeAncestors(button));
            }
            return unnamed;
        }

        private static string ProbeAncestors(Visual visual)
        {
            var chain = new List<string>();
            var up = visual.GetVisualParent();
            for (var i = 0; i < 6 && up != null; i++, up = up.GetVisualParent())
            {
                var control = up as Control;
                chain.Add(up.GetType().Name + (control != null && control.Tag != null ? "#" + control.Tag : ""));
            }
            // …et ce qui est écrit autour (deux crans plus haut) : de quoi reconnaître un toast ou un bandeau.
            var around = visual.GetVisualParent() == null ? null : visual.GetVisualParent().GetVisualParent();
            var near = around == null ? "" : string.Join(" / ", around.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock b) { return b.Text ?? ""; }).Where(delegate(string t) { return t.Length > 0; }).Take(3).ToArray());
            return string.Join(" < ", chain.ToArray()) + (near.Length == 0 ? "" : " [" + (near.Length > 90 ? near.Substring(0, 90) : near) + "]");
        }

        private static void ProbeButtonNames(Window window, string where)
        {
            var unnamed = ProbeUnnamedButtons(window);
            var shown = unnamed.Count > 6 ? unnamed.GetRange(0, 6) : unnamed;
            Check(unnamed.Count == 0, where + " : chaque bouton visible a un nom pour les lecteurs d'écran" + (unnamed.Count == 0 ? "" : " — " + unnamed.Count + " sans nom : " + string.Join(" | ", shown.ToArray())));
        }

        private static async Task ProbeRevue2412(MainWindow shell)
        {
            Console.WriteLine("-- revue 2.0.0 (24/12) : le clavier reste dans la fenêtre ouverte");
            var project = shell.Project;
            var writings = project.Category(Project.KeyWritings);
            // La démo garde le voile de l'accueil sur la coquille, et une sonde d'avant a pu laisser un accueil
            // ouvert : le voile se lève (l'éditeur doit pouvoir prendre le focus), l'accueil reste où il est.
            shell.HideVeilForProbe();
            await Settle();
            var text = SceneText("Écrit de la sonde de revue", "Un paragraphe.");
            text.Parent = writings;
            writings.Children.Add(text);
            try
            {
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id, true);
                for (var i = 0; i < 5; i++) await Settle();
                var view = shell.GetVisualDescendants().OfType<ComposedView>().FirstOrDefault(delegate(ComposedView v) { return v.IsEffectivelyVisible; });
                Check(view != null && shell.CurrentForProbe == text, "un écrit est ouvert dans l'éditeur");
                if (view == null) return;
                ProbeButtonNames(shell, "l'éditeur");
                Check(Buttons.TipName("Fermer (Échap)") == "Fermer" && Buttons.TipName("Gras (⌘B)") == "Gras" && Buttons.TipName("Disposer à nouveau (les nœuds épinglés ne bougent pas)") == "Disposer à nouveau (les nœuds épinglés ne bougent pas)"
                    && Buttons.TipName("Retirer cette couleur de la palette. Ce qui la porte déjà la garde.") == "Retirer cette couleur de la palette",
                    "le nom tiré d'une infobulle : sa première phrase, sans le raccourci");
                var renamed = Buttons.IconText("plus-bold", "Avant", "Une bulle", Buttons.Bar, Buttons.Look.Calm);
                var named = Avalonia.Automation.AutomationProperties.GetName(renamed);
                foreach (var block in ((Panel)renamed.Content).Children.OfType<TextBlock>()) block.Text = "Après";
                var icon = Buttons.Icon("plus-bold", "Ajouter (Entrée)", Buttons.Bar, Buttons.Look.Calm);
                Check(named == "Avant" && Avalonia.Automation.AutomationProperties.GetName(renamed) == "Après" && Avalonia.Automation.AutomationProperties.GetName(icon) == "Ajouter",
                    "un libellé qui change après coup : le nom suit ; une icône seule prend son infobulle (" + named + " → " + Avalonia.Automation.AutomationProperties.GetName(renamed) + ", " + Avalonia.Automation.AutomationProperties.GetName(icon) + ")");
                view.Focus();
                await Settle();
                var before = ProbeFlat(text);
                ProbeInput.Type(shell, "z");
                await Settle();
                Check(ProbeFlat(text) != before, "le curseur dans l'écrit, une lettre tapée s'y écrit (témoin)");

                // — « Annuler » et « Rétablir » du menu Édition suivent ce que Ctrl+Z ferait vraiment.
                // 25/12 — « Rétablir » se compare à ce que l'historique du PROJET tient encore : une sonde jouée avant
                // celle-ci (les sondes se jouent désormais par parties, dans un ordre libre) peut y avoir laissé un geste.
                var left = shell.ProjectRedoForProbe;
                var menu = shell.EditMenuOpenedForProbe();
                Check(menu[0] && menu[1] == left, "une lettre tapée dans l'écrit : « Annuler » est actif dans le menu Édition, « Rétablir » ne l'est pas (" + menu[0] + ", " + menu[1] + ")");
                shell.DoUndoForProbe();
                await Settle();
                menu = shell.EditMenuOpenedForProbe();
                Check(ProbeFlat(text) == before && menu[1], "…annulée, « Rétablir » le devient (" + menu[0] + ", " + menu[1] + ")");
                shell.DoRedoForProbe();
                await Settle();
                menu = shell.EditMenuOpenedForProbe();
                Check(ProbeFlat(text) != before && menu[0] && menu[1] == left, "…rétablie, c'est de nouveau « Annuler » (" + menu[0] + ", " + menu[1] + ")");

                // — Les quatre lignes de la revue, TAPÉES dans un écrit neuf (la majuscule automatique et le correcteur).
                var dialogue = SceneText("Dialogues de la sonde de revue", "");
                dialogue.Parent = writings;
                writings.Children.Add(dialogue);
                try
                {
                    shell.Binder.Rebuild();
                    shell.Binder.SelectItem(dialogue.Id, true);
                    for (var i = 0; i < 5; i++) await Settle();
                    var page = shell.GetVisualDescendants().OfType<ComposedView>().FirstOrDefault(delegate(ComposedView v) { return v.IsEffectivelyVisible; });
                    if (page != null) page.Focus();
                    await Settle();
                    var lines = new[] { "— Tu viens ? demanda-t-il.", "« Viens ! » dit-elle.", "Elle hesita… puis partit.", "Il dort ! puis il se lève." };
                    for (var n = 0; n < lines.Length; n++)
                    {
                        if (n > 0) ProbeKeyPress(shell, Key.Enter, RawInputModifiers.None);
                        foreach (var letter in lines[n]) ProbeInput.Type(shell, letter.ToString());
                        await Settle();
                    }
                    var typed = ProbeFlat(dialogue).Replace('\u00A0', ' ').Replace('\u202F', ' ');
                    Check(typed == "— Tu viens ? demanda-t-il.\n« Viens ! » dit-elle.\nElle hesita… puis partit.\nIl dort ! Puis il se lève.",
                        "tapées dans un écrit neuf : l'incise garde sa minuscule (tiret, guillemets, « … »), « Puis » prend sa capitale dans la narration (" + typed.Replace("\n", " ⏎ ") + ")");
                    // Le correcteur passe, « hesita… » se souligne : on ne l'attend que pour la photo (lot S, 30/12).
                    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS"))) await Task.Delay(2500);
                    for (var i = 0; i < 3; i++) await Settle();
                    Shot(page, "revue2412-dialogues.png");
                }
                finally
                {
                    writings.Children.Remove(dialogue);
                    shell.Binder.Rebuild();
                    shell.Binder.SelectItem(text.Id, true);
                    for (var i = 0; i < 5; i++) await Settle();
                }
                view = shell.GetVisualDescendants().OfType<ComposedView>().FirstOrDefault(delegate(ComposedView v) { return v.IsEffectivelyVisible; }) ?? view;

                // Un accueil resté ouvert d'une sonde d'avant se referme AVANT les fenêtres ci-dessous (25/12) : en fenêtre
                // visible, c'est à lui que le système rendait le focus quand l'aide se fermait, pas à l'éditeur.
                var kept = ProbeOpenWindows().OfType<WelcomeWindow>().FirstOrDefault(); // (resté d'une sonde d'avant)
                if (kept == null)
                {
                    // Jouée seule, aucune sonde n'a laissé d'accueil : la cible en ouvre un, pour que le contrôle
                    // de ses boutons se joue toujours (lot S, 30/12 : il ne se jouait que par chance d'ordre).
                    kept = new WelcomeWindow(shell, true);
                    kept.Show();
                    for (var i = 0; i < 3; i++) await Settle();
                }
                ProbeButtonNames(kept, "l'accueil resté ouvert");
                foreach (var old in ProbeOpenWindows().OfType<WelcomeWindow>()) old.Release();
                await Settle();
                var openers = new List<KeyValuePair<string, Action>>
                {
                    new KeyValuePair<string, Action>("l'aide", delegate { shell.OpenHelpTopic(MainWindow.HelpBookNow().Topics[0], 0); }),
                    new KeyValuePair<string, Action>("les Préférences", delegate { shell.OpenPreferencesForProbe(); }),
                    new KeyValuePair<string, Action>("le gestionnaire d'export", delegate { shell.OpenExportManagerForProbe(); })
                };
                foreach (var opener in openers)
                {
                    view.Focus();
                    await Settle();
                    var known = ProbeOpenWindows();
                    opener.Value();
                    for (var i = 0; i < 4; i++) await Settle();
                    var window = ProbeOpenWindows().FirstOrDefault(delegate(Window w) { return !known.Contains(w); });
                    Check(window != null, opener.Key + " : la fenêtre s'ouvre");
                    if (window == null) continue;
                    if (!(window is HelpWindow)) ProbeButtonNames(window, opener.Key);
                    var focused = window.FocusManager == null ? null : window.FocusManager.GetFocusedElement() as Visual;
                    Check(focused != null && (ReferenceEquals(focused, window) || window.IsVisualAncestorOf(focused)),
                        opener.Key + " : le focus est dans la fenêtre (" + (focused == null ? "rien" : focused.GetType().Name) + ")");
                    before = ProbeFlat(text);
                    ProbeKeyPress(window, Key.Z, RawInputModifiers.None);
                    ProbeInput.Type(window, "z");
                    await Settle();
                    Check(ProbeFlat(text) == before, opener.Key + " : une lettre tapée ne change pas l'écrit derrière");
                    ProbeInput.Down(window, Key.Escape, RawInputModifiers.None); // (fermée, elle ne reçoit plus le relâchement)
                    for (var i = 0; i < 3; i++) await Settle();
                    var closed = !ProbeOpenWindows().Contains(window);
                    Check(closed, opener.Key + " : Échap ferme la fenêtre");
                    if (!closed) { window.Close(); await Settle(); }
                    focused = shell.FocusManager == null ? null : shell.FocusManager.GetFocusedElement() as Visual;
                    Check(focused != null && (ReferenceEquals(focused, view) || view.IsVisualAncestorOf(focused)),
                        opener.Key + " : fermée, le focus revient à l'éditeur (" + (focused == null ? "rien" : focused.GetType().Name) + ")");
                }

                // L'accueil n'a pas l'habit des dialogues, mais il s'ouvre aussi par-dessus l'éditeur.
                view.Focus();
                await Settle();
                shell.ShowWelcome();
                for (var i = 0; i < 4; i++) await Settle();
                var welcome = ProbeOpenWindows().OfType<WelcomeWindow>().FirstOrDefault();
                Check(welcome != null, "l'accueil : la fenêtre s'ouvre");
                if (welcome != null)
                {
                    ProbeButtonNames(welcome, "l'accueil");
                    var held = welcome.FocusManager == null ? null : welcome.FocusManager.GetFocusedElement() as Visual;
                    Check(held != null && (ReferenceEquals(held, welcome) || welcome.IsVisualAncestorOf(held)), "l'accueil : le focus est dans la fenêtre (" + (held == null ? "rien" : held.GetType().Name) + ")");
                    before = ProbeFlat(text);
                    ProbeKeyPress(welcome, Key.Z, RawInputModifiers.None);
                    ProbeInput.Type(welcome, "z");
                    await Settle();
                    Check(ProbeFlat(text) == before, "l'accueil : une lettre tapée ne change pas l'écrit derrière");
                    // (Son voile retire le focus à l'éditeur dès l'ouverture : il n'y a rien à lui rendre.)
                    welcome.Release();
                    for (var i = 0; i < 3; i++) await Settle();
                    shell.HideVeilForProbe();
                }

                // — « Ouvrir le dossier » des rapports de plantage : par le système où l'on tourne, et il dit s'il échoue.
                var reports = CrashReportsDialog.ForProbe(shell);
                string asked = null;
                try
                {
                    CrashReportsDialog.OpenFolderForProbe = delegate(string path) { asked = path; };
                    ((Window)reports).Show(shell);
                    for (var i = 0; i < 3; i++) await Settle();
                    var open = reports.GetVisualDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return AutomationProperties.GetName(b) == "Ouvrir le dossier"; });
                    var tip = open == null ? null : ToolTip.GetTip(open) as string;
                    Check(open != null && tip != null && !tip.Contains("Explorateur"), "rapports de plantage : l'infobulle d'« Ouvrir le dossier » ne parle plus de l'Explorateur (" + tip + ")");
                    if (open != null) open.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    await Settle();
                    Check(asked != null && asked == Marabook.CrashReport.Folder && System.IO.Directory.Exists(asked), "…le bouton demande au système d'ouvrir le dossier des rapports, qui existe (" + (asked ?? "rien demandé") + ")");
                    CrashReportsDialog.OpenFolderForProbe = delegate(string path) { throw new InvalidOperationException("pas de gestionnaire de fichiers"); };
                    var known = ProbeOpenWindows();
                    if (open != null) open.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    for (var i = 0; i < 3; i++) await Settle();
                    var message = ProbeOpenWindows().FirstOrDefault(delegate(Window w) { return !known.Contains(w); });
                    var said = message == null ? "" : string.Join(" ", message.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock b) { return b.Text ?? ""; }).ToArray());
                    Check(message != null && said.Contains("pas de gestionnaire de fichiers"), "…et si l'ouverture échoue, un message le dit au lieu de ne rien faire");
                    if (message != null) { message.Close(); await Settle(); }
                }
                finally
                {
                    CrashReportsDialog.OpenFolderForProbe = null;
                    reports.Close();
                    await Settle();
                }

                // — La Pile sous chaque profil : une section qui n'a rien à montrer n'y paraît pas, titre compris.
                var profileBefore = AppSettings.Profile;
                var hiddenBefore = new List<string>(AppSettings.HiddenFeatures);
                var collapsedBefore = new List<string>(BinderView.CollapsedSections);
                try
                {
                    BinderView.CollapsedSections.Clear();
                    var titles = new HashSet<string> { "Écriture", "Encyclopédie", "Structure", "Univers", "Outils" };
                    foreach (var profile in new[] { null, Profiles.Writer, Profiles.Publisher, Profiles.Everything, Profiles.Custom })
                    {
                        if (profile == null) { AppSettings.Profile = null; Profiles.Notify(); } else Profiles.Choose(profile);
                        shell.Binder.Rebuild();
                        await Settle();
                        var rows = shell.Binder.TopRowsForProbe();
                        var empty = new List<string>();
                        for (var i = 0; i < rows.Count; i++)
                            if (titles.Contains(rows[i]) && (i == rows.Count - 1 || titles.Contains(rows[i + 1]) || rows[i + 1] == "—" || rows[i + 1] == "En construction")) empty.Add(rows[i]);
                        Check(empty.Count == 0 && !rows.Contains("En construction"),
                            "la Pile, profil « " + (profile ?? "aucun") + " » : aucune section vide, pas d'« En construction »" + (empty.Count == 0 ? "" : " — vide : " + string.Join(", ", empty.ToArray())) + " (" + string.Join(" | ", rows.ToArray()) + ")");
                        if (profile == Profiles.Publisher) Check(!rows.Contains("Structure") && !rows.Contains("Plans") && rows.Contains("Outils") && rows.Contains("Atelier"),
                            "…Éditeur·ice : les Plans masqués, la section Structure s'en va avec eux ; Outils garde ses entrées fixes");
                    }
                }
                finally
                {
                    AppSettings.Profile = profileBefore;
                    Profiles.LoadHidden(hiddenBefore);
                    Profiles.Notify();
                    BinderView.CollapsedSections.Clear();
                    foreach (var name in collapsedBefore) BinderView.CollapsedSections.Add(name);
                    shell.Binder.Rebuild();
                }
            }
            finally
            {
                foreach (var window in ProbeOpenWindows()) if (!(window is MainWindow)) window.Close();
                writings.Children.Remove(text);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
