using System;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;

namespace Marabook.App
{
    /// <summary>LE MENU DE L'APPLICATION SUR MAC (26/12/2026, Rémi). La barre du système affichait « About
    /// Avalonia », « Hide Marabook », « Hide Others », « Show All » et « Quit », en anglais. Il dit maintenant :
    /// À propos de Marabook, Services, Masquer Marabook, Masquer les autres, Tout afficher, Quitter Marabook —
    /// et RIEN DE PLUS : Fichier, Édition et les Préférences restent dans la fenêtre.
    /// « About Avalonia » vient d'un menu par défaut, posé seulement si l'application n'en a pas : le nôtre le
    /// remplace. Avalonia ajoute ensuite ses éléments anglais DANS CE MÊME MENU : on change leur libellé après
    /// coup et l'on garde leur action — « Quitter » passe donc toujours par la fermeture de la fenêtre et son
    /// avertissement de travail non enregistré. Aucun appel natif. Rien ne change sous Windows et Linux.</summary>
    public static class MacAppMenu
    {
        public const string About = "À propos de Marabook";

        public static void Install(Application app)
        {
            if (app == null || !AppPlatform.IsMac) return;
            var menu = new NativeMenu();
            var about = new NativeMenuItem(About);
            about.Click += delegate { ShowAbout(); };
            menu.Add(about);
            var changes = menu.Items as INotifyCollectionChanged;
            if (changes != null)
                changes.CollectionChanged += delegate { Dispatcher.UIThread.Post(delegate { Localize(menu); }, DispatcherPriority.Background); };
            NativeMenu.SetMenu(app, menu);
        }

        /// <summary>Les éléments qu'Avalonia a ajoutés, dans notre langue. Sans effet sur ce qui l'est déjà.</summary>
        public static void Localize(NativeMenu menu)
        {
            if (menu == null) return;
            var name = Marabook.Model.AppInfo.Name;
            foreach (var entry in menu.Items)
            {
                var item = entry as NativeMenuItem;
                if (item == null || item.Header == null) continue;
                var header = item.Header;
                if (header == "Hide Others")
                {
                    item.Header = "Masquer les autres";
                    item.Gesture = new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt); // ⌥⌘H, le raccourci de macOS (Avalonia posait ⌥⌘Q)
                }
                else if (header.StartsWith("Hide ", StringComparison.Ordinal)) item.Header = "Masquer " + name;
                else if (header == "Show All") item.Header = "Tout afficher";
                else if (header == "Quit" || header.StartsWith("Quit ", StringComparison.Ordinal)) item.Header = "Quitter " + name;
                else if (header.StartsWith("About ", StringComparison.Ordinal)) item.Header = About;
            }
        }

        private static void ShowAbout()
        {
            var desktop = Application.Current == null ? null : Application.Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop == null) return;
            var shell = desktop.MainWindow as MainWindow;
            if (shell != null) { shell.ShowAboutFromSystemMenu(); return; }
            if (desktop.MainWindow != null) AboutDialog.Show(desktop.MainWindow); // une relecture seule, l'accueil
        }
    }
}
