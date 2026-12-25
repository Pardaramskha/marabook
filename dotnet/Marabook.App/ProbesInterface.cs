using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>SONDE DE L'INTERFACE ALLÉGÉE (2.0.0, 26/12/2026) : l'Univers qui se
    /// déverrouille à cinq personnages, la Pile qui se souvient de ses sections, le
    /// ruban rangé, les retours et les alertes accordés. Les critères se jouent par
    /// de vrais clics (ProbeInput) là où un bouton existe.
    /// MARABOOK_PROBE_ONLY=interface la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeInterface(MainWindow shell)
        {
            shell.HideVeilForProbe();
            await Settle();
            // Les essais ouvrent des projets neufs : celui de la sonde revient à la fin, pour les sondes qui suivent.
            var before = shell.Project;
            var back = Path.Combine(Path.GetTempPath(), "marabook-sonde-interface-retour-" + Guid.NewGuid().ToString("N"));
            try
            {
                await ProbeUniverseLock(shell);
                await ProbePileSections(shell);
            }
            finally
            {
                if (before != null && !ReferenceEquals(shell.Project, before))
                {
                    Directory.CreateDirectory(back);
                    await shell.CreateProjectAt(before, Path.Combine(back, "Sonde" + PlotFile.Extension));
                    for (var i = 0; i < 3; i++) await Settle();
                    try { Directory.Delete(back, true); } catch { }
                }
            }
        }

        private static Control ProbeTagged(Visual root, string tag)
        {
            foreach (var visual in root.GetVisualDescendants())
            {
                var control = visual as Control;
                if (control != null && control.IsEffectivelyVisible && Equals(control.Tag, tag)) return control;
            }
            return null;
        }

        private static SheetCategory ProbeCharacterCategory(Project project)
        {
            foreach (var category in project.SheetCategories)
                if (!category.IsSub && Achievements.IsCharacterCategory(category.Name)) return category;
            return null;
        }

        private static async Task ProbePileSections(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 2 : la Pile se souvient de ses sections");
            var before = AppSettings.PileCollapsed;
            var liveBefore = new List<string>(BinderView.CollapsedSections);
            try
            {
                // — toute première ouverture
                AppSettings.PileCollapsed = null;
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Count == 1 && BinderView.CollapsedSections.Contains("Outils") && !shell.Binder.TopRowsForProbe().Contains("Atelier"),
                    "toute première ouverture : Outils est repliée, les autres sections ouvertes");

                // — dépliée d'office pour montrer l'Atelier : rien ne s'enregistre
                shell.Binder.SelectItem(shell.Binder.AtelierItem.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(!BinderView.CollapsedSections.Contains("Outils") && AppSettings.PileCollapsed == null, "ouvrir l'Atelier déplie Outils sans rien enregistrer");
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Contains("Outils"), "…relancée, l'application la retrouve repliée");

                // — un clic sur le nom : ouverte, et elle le reste
                var name = ProbeTagged(shell.Binder, "section:Outils");
                Check(name != null && ProbeInput.Click(name), "le nom de la section Outils se clique");
                for (var i = 0; i < 2; i++) await Settle();
                Check(!BinderView.CollapsedSections.Contains("Outils") && AppSettings.PileCollapsed != null && AppSettings.PileCollapsed.Count == 0 && shell.Binder.TopRowsForProbe().Contains("Atelier"),
                    "un clic sur son nom l'ouvre, et l'état se range dans les réglages");
                AppSettings.PileCollapsed = null;
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(!BinderView.CollapsedSections.Contains("Outils") && shell.Binder.TopRowsForProbe().Contains("Atelier"), "j'ouvre Outils, je relance : elle est ouverte");

                // — un autre clic : fermée, et elle le reste
                name = ProbeTagged(shell.Binder, "section:Outils");
                Check(name != null && ProbeInput.Click(name), "le nom se clique à nouveau");
                for (var i = 0; i < 2; i++) await Settle();
                AppSettings.PileCollapsed = null;
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Contains("Outils") && !shell.Binder.TopRowsForProbe().Contains("Atelier"), "je la ferme, je relance : elle est fermée");

                // — le même mécanisme pour une autre section, et un nom inconnu ignoré
                name = ProbeTagged(shell.Binder, "section:Structure");
                Check(name != null && ProbeInput.Click(name), "le nom de la section Structure se clique");
                for (var i = 0; i < 2; i++) await Settle();
                AppSettings.PileCollapsed.Add("Section inconnue");
                AppSettings.Save();
                AppSettings.Load();
                BinderView.RestoreSections();
                shell.Binder.Rebuild();
                await Settle();
                Check(BinderView.CollapsedSections.Count == 2 && BinderView.CollapsedSections.Contains("Structure") && BinderView.CollapsedSections.Contains("Outils") && !shell.Binder.TopRowsForProbe().Contains("Plans"),
                    "Structure repliée d'un clic revient repliée, Outils aussi ; un nom de section inconnu est ignoré");
                Shot(shell.Binder, "interface-pile-sections");
            }
            finally
            {
                AppSettings.PileCollapsed = before;
                AppSettings.Save();
                BinderView.CollapsedSections.Clear();
                foreach (var kept in liveBefore) BinderView.CollapsedSections.Add(kept);
                shell.Binder.Rebuild();
                await Settle();
            }
        }

        private static async Task ProbeUniverseLock(MainWindow shell)
        {
            Console.WriteLine("-- interface, lot 1 : l'Univers se déverrouille à cinq personnages");
            var profileBefore = AppSettings.Profile;
            var hiddenBefore = new List<string>(AppSettings.HiddenFeatures);
            var unlockedBefore = AppSettings.UniverseUnlocked;
            var everythingBefore = AppSettings.EverythingUnlocked;
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-interface-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                AppSettings.UniverseUnlocked = false;
                AppSettings.EverythingUnlocked = false;
                Profiles.Choose(Profiles.Writer);
                var created = await shell.CreateProjectAt(Project.CreateNew(), Path.Combine(folder, "Univers" + PlotFile.Extension));
                for (var i = 0; i < 4; i++) await Settle();
                var project = shell.Project;
                var rows = shell.Binder.TopRowsForProbe();
                Check(created && rows.Contains("verrou:Univers") && !rows.Contains("Astrolabe") && !rows.Contains("Chronologie") && !rows.Contains("Cartes"),
                    "Écrivain·e, projet neuf : l'Univers tient en une ligne verrouillée, sans ses trois pages (" + string.Join(" | ", rows.ToArray()) + ")");

                // — un clic sur la ligne : l'écran verrouillé
                var line = ProbeTagged(shell.Binder, "section-lock:Univers");
                Check(line != null && ProbeInput.Click(line), "la ligne verrouillée se clique");
                for (var i = 0; i < 3; i++) await Settle();
                var screen = shell.UniverseLockForProbe;
                Check(screen.IsEffectivelyVisible && screen.TitleForProbe == "Univers verrouillé"
                    && screen.PhraseForProbe == "Créez cinq fiches de personnages pour ouvrir l'Astrolabe, la Chronologie et les Cartes." && screen.CountForProbe == "0 sur 5",
                    "…et ouvre l'écran verrouillé : cadenas, titre, phrase, compte (« " + screen.TitleForProbe + " », " + screen.CountForProbe + ")");
                Check(!shell.AstrolabeHubForProbe.IsVisible, "…à la place de la page, qui ne se montre pas");
                Shot(shell, "interface-univers-verrouille");

                // — « Aller aux Fiches »
                Check(ProbeInput.Click(screen.ButtonForProbe), "« Aller aux Fiches » se clique");
                for (var i = 0; i < 3; i++) await Settle();
                var library = shell.SheetLibraryForProbe;
                Check(library.IsEffectivelyVisible && !screen.IsVisible, "…et mène à la bibliothèque des fiches");

                // — quatre personnages : toujours fermé ; le cinquième ouvre, sous les yeux, avec un seul avis
                var character = ProbeCharacterCategory(project);
                var avis = shell.UniverseAvisForProbe;
                foreach (var name in new[] { "Alba", "Bren", "Corvin", "Dara" })
                {
                    library.CreateSheetIn(character, name);
                    for (var i = 0; i < 2; i++) await Settle();
                }
                shell.Binder.Rebuild();
                await Settle();
                Check(shell.Binder.UniverseLockRowForProbe && !AppSettings.UniverseUnlocked && shell.UniverseAvisForProbe == avis, "quatre personnages : l'Univers reste verrouillé, sans avis");
                shell.Binder.SelectItem(project.Category(Project.KeyTimelines).Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(screen.IsEffectivelyVisible && screen.CountForProbe == "4 sur 5", "la Chronologie demandée par la bande rend l'écran verrouillé, au compte « 4 sur 5 » (" + screen.CountForProbe + ")");
                library.CreateSheetIn(character, "Edel");
                for (var i = 0; i < 6; i++) await Settle();
                rows = shell.Binder.TopRowsForProbe();
                Check(AppSettings.UniverseUnlocked && !shell.Binder.UniverseLockRowForProbe && rows.Contains("Univers") && rows.Contains("Astrolabe") && rows.Contains("Chronologie") && rows.Contains("Cartes"),
                    "le cinquième personnage ouvre la section aussitôt : ses trois pages sont dans la Pile (" + string.Join(" | ", rows.ToArray()) + ")");
                Check(shell.UniverseAvisForProbe == avis + 1 && shell.ToastsForProbe >= 1, "…et un seul avis le dit (" + (shell.UniverseAvisForProbe - avis) + ")");
                library.CreateSheetIn(character, "Fenn");
                shell.Binder.Rebuild();
                for (var i = 0; i < 4; i++) await Settle();
                Check(shell.UniverseAvisForProbe == avis + 1, "un sixième personnage ne le redit pas");
                shell.Binder.SelectItem(project.Category(Project.KeyAstrolabe).Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(shell.AstrolabeHubForProbe.IsEffectivelyVisible && !screen.IsVisible, "l'Astrolabe s'ouvre");
                Shot(shell, "interface-univers-ouvert");

                // — acquis pour de bon : relu des réglages, vrai dans un projet neuf, sans redire l'avis
                AppSettings.UniverseUnlocked = false;
                AppSettings.Load();
                Profiles.Notify();
                Check(AppSettings.UniverseUnlocked, "l'ouverture est rangée dans les réglages de l'application : relue, elle tient");
                await shell.CreateProjectAt(Project.CreateNew(), Path.Combine(folder, "Suivant" + PlotFile.Extension));
                for (var i = 0; i < 4; i++) await Settle();
                project = shell.Project;
                Check(!shell.Binder.UniverseLockRowForProbe && shell.Binder.TopRowsForProbe().Contains("Astrolabe") && shell.UniverseAvisForProbe == avis + 1, "un projet neuf le trouve toujours ouvert, sans nouvel avis");

                // — les portes dérobées, l'Univers refermé pour l'essai
                AppSettings.UniverseUnlocked = false;
                Profiles.Notify();
                await Settle();
                Check(shell.Binder.UniverseLockRowForProbe, "(l'Univers refermé pour l'essai des portes)");
                foreach (var key in new[] { Project.KeyAstrolabe, Project.KeyTimelines, Project.KeyMaps })
                {
                    shell.Binder.SelectItem(project.Category(Project.KeyHome).Id, true);
                    for (var i = 0; i < 2; i++) await Settle();
                    shell.Binder.SelectItem(project.Category(key).Id, true);
                    for (var i = 0; i < 3; i++) await Settle();
                    Check(screen.IsEffectivelyVisible && !shell.AstrolabeHubForProbe.IsVisible, "la page « " + project.Category(key).Title + " » demandée par son nom (recherche rapide, onglet, historique) rend l'écran verrouillé");
                }
                // un monde dans le projet : l'Univers se montre dans CE projet, et la page demandée remplace l'écran
                project.Worlds.Add(new World { Name = "Monde de la sonde" });
                Profiles.Notify();
                for (var i = 0; i < 4; i++) await Settle();
                Check(!shell.Binder.UniverseLockRowForProbe && !screen.IsVisible && !AppSettings.UniverseUnlocked, "un projet qui contient un monde montre l'Univers, sans rien acquérir — et l'écran verrouillé s'efface");
                project.Worlds.Clear();
                Profiles.Notify();
                for (var i = 0; i < 4; i++) await Settle();
                Check(shell.Binder.UniverseLockRowForProbe && screen.IsEffectivelyVisible, "le monde retiré, la page ouverte redevient l'écran verrouillé");

                // — « Moi-même » hérite de l'état fermé : la section ne paraît pas, la porte rend l'écran « masqué »
                Profiles.Choose(Profiles.Custom);
                for (var i = 0; i < 4; i++) await Settle();
                rows = shell.Binder.TopRowsForProbe();
                Check(!rows.Contains("Univers") && !rows.Contains("verrou:Univers") && !rows.Contains("Astrolabe"), "« Moi-même », venu d'Écrivain·e fermé : la section Univers ne paraît pas");
                var masked = shell.UniverseHiddenForProbe;
                Check(masked.IsEffectivelyVisible && masked.TitleForProbe == "Univers masqué" && masked.CountForProbe == null, "…et la page ouverte devient l'écran « Univers masqué », qui renvoie aux Préférences (visible " + masked.IsVisible + ", verrou " + screen.IsVisible + ", courant " + (shell.CurrentForProbe == null ? "aucun" : shell.CurrentForProbe.Title) + ")");
                shell.Binder.SelectItem(project.Category(Project.KeyHome).Id, true);
                for (var i = 0; i < 2; i++) await Settle();
                shell.Binder.SelectItem(project.Category(Project.KeyMaps).Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                Check(masked.IsEffectivelyVisible, "une page de l'Univers masqué, demandée par la bande, y mène aussi");
                Profiles.SetHidden(Profiles.Universe, false);
                for (var i = 0; i < 4; i++) await Settle();
                Check(shell.Binder.TopRowsForProbe().Contains("Astrolabe") && !masked.IsVisible, "la case « Univers » cochée, la section revient et l'écran s'efface");

                // — les autres profils ne ferment rien
                foreach (var profile in new[] { Profiles.Publisher, Profiles.Everything })
                {
                    Profiles.Choose(profile);
                    for (var i = 0; i < 3; i++) await Settle();
                    Check(shell.Binder.TopRowsForProbe().Contains("Astrolabe") && !shell.Binder.UniverseLockRowForProbe, Profiles.Find(profile).Name + " : l'Univers est ouvert");
                }
                AppSettings.Profile = null;
                Profiles.Notify();
                await Settle();
                Check(shell.Binder.TopRowsForProbe().Contains("Astrolabe"), "sans profil choisi : ouvert");
            }
            finally
            {
                AppSettings.Profile = profileBefore;
                Profiles.LoadHidden(hiddenBefore);
                AppSettings.UniverseUnlocked = unlockedBefore;
                AppSettings.EverythingUnlocked = everythingBefore;
                AppSettings.Save();
                Profiles.Notify();
                shell.ClearToastsForProbe();
                await Settle();
                try { Directory.Delete(folder, true); } catch { }
            }
        }
    }
}
