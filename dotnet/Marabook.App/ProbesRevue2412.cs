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

        private static async Task ProbeRevue2412(MainWindow shell)
        {
            Console.WriteLine("-- revue 2.0.0 (24/12) : le clavier reste dans la fenêtre ouverte");
            var project = shell.Project;
            var writings = project.Category(Project.KeyWritings);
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
                view.Focus();
                await Settle();
                var before = ProbeFlat(text);
                Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(shell, "z");
                await Settle();
                Check(ProbeFlat(text) != before, "le curseur dans l'écrit, une lettre tapée s'y écrit (témoin)");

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
                    var focused = window.FocusManager == null ? null : window.FocusManager.GetFocusedElement() as Visual;
                    Check(focused != null && (ReferenceEquals(focused, window) || window.IsVisualAncestorOf(focused)),
                        opener.Key + " : le focus est dans la fenêtre (" + (focused == null ? "rien" : focused.GetType().Name) + ")");
                    before = ProbeFlat(text);
                    ProbeKeyPress(window, Key.Z, RawInputModifiers.None);
                    Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(window, "z");
                    await Settle();
                    Check(ProbeFlat(text) == before, opener.Key + " : une lettre tapée ne change pas l'écrit derrière");
                    Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Key.Escape, RawInputModifiers.None); // (fermée, elle ne reçoit plus le relâchement)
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
                    var held = welcome.FocusManager == null ? null : welcome.FocusManager.GetFocusedElement() as Visual;
                    Check(held != null && (ReferenceEquals(held, welcome) || welcome.IsVisualAncestorOf(held)), "l'accueil : le focus est dans la fenêtre (" + (held == null ? "rien" : held.GetType().Name) + ")");
                    before = ProbeFlat(text);
                    ProbeKeyPress(welcome, Key.Z, RawInputModifiers.None);
                    Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(welcome, "z");
                    await Settle();
                    Check(ProbeFlat(text) == before, "l'accueil : une lettre tapée ne change pas l'écrit derrière");
                    // (Son voile retire le focus à l'éditeur dès l'ouverture : il n'y a rien à lui rendre.)
                    welcome.Close();
                    for (var i = 0; i < 3; i++) await Settle();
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
