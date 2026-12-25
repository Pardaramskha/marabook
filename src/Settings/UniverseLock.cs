using System;
using Marabook.Model;

namespace Marabook.Settings
{
    /// <summary>LE VERROU DE L'UNIVERS (2.0.0, 26/12/2026, Rémi) : en profil
    /// Écrivain·e, la section Univers de la Pile (Astrolabe, Chronologie, Cartes)
    /// reste fermée tant que l'auteur·ice n'a pas créé cinq fiches de personnages.
    /// L'ouverture est ACQUISE : elle se range dans les réglages de l'application
    /// (AppSettings.UniverseUnlocked) — supprimer une fiche ou commencer un autre
    /// projet ne referme rien. Un projet qui contient déjà un monde, un système
    /// temporel, une frise ou une carte montre l'Univers chez lui, quel que soit
    /// le compte. Caché, jamais cassé : rien ne s'écrit dans le projet.
    /// « Moi-même » a sa case « Univers » : décochée, la section ne paraît pas.
    /// Le compte des personnages sert aussi au verrou du Profiler.</summary>
    public static class UniverseLock
    {
        /// <summary>Le nombre de fiches de personnages qui ouvre l'Univers.</summary>
        public const int Needed = 5;

        public enum State
        {
            Open,    // la section et ses trois pages, comme toujours
            Locked,  // Écrivain·e : une ligne au cadenas, et l'écran verrouillé
            Hidden   // « Moi-même », case décochée : la section ne paraît pas
        }

        /// <summary>Les fiches d'une catégorie de personnages (sous-catégories
        /// comprises), hors Corbeille, dans ce projet.</summary>
        public static int CharacterCount(Project project)
        {
            if (project == null) return 0;
            var count = 0;
            foreach (var item in project.AllItems())
            {
                if (item.IsCategory || item.Kind != ItemKind.Sheet) continue;
                var root = item.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                var category = project.TopSheetCategoryOf(item);
                if (category != null && Achievements.IsCharacterCategory(category.Name)) count++;
            }
            return count;
        }

        /// <summary>Le projet se sert-il déjà de l'Univers ? Un monde, un système
        /// temporel, une frise ou une carte hors Corbeille. Un projet neuf n'a rien
        /// de tout cela : Marabook n'y pose que les trois racines, vides.</summary>
        public static bool UsedBy(Project project)
        {
            if (project == null) return false;
            if (project.Worlds.Count > 0 || project.TimeSystems.Count > 0) return true;
            foreach (var item in project.AllItems())
            {
                if (item.IsCategory || (item.Kind != ItemKind.Timeline && item.Kind != ItemKind.Map)) continue;
                var root = item.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                return true;
            }
            return false;
        }

        /// <summary>L'ouverture est-elle acquise ? Les cinq personnages l'ont donnée — ou le sésame, qui
        /// débloque tout ce qui se débloque dans l'application (AppSettings.EverythingUnlocked).</summary>
        public static bool Acquired { get { return AppSettings.UniverseUnlocked || AppSettings.EverythingUnlocked; } }

        /// <summary>L'état de l'Univers pour ce projet, sous le profil en cours.</summary>
        /// <summary>La fabrique des images d'aide montre l'écran verrouillé sans toucher aux réglages : un état
        /// imposé, le temps d'une photo. Nul partout ailleurs.</summary>
        public static State? Staged;

        public static State StateFor(Project project)
        {
            if (Staged.HasValue) return Staged.Value;
            var profile = AppSettings.Profile;
            if (profile == Profiles.Writer)
                return Acquired || UsedBy(project) ? State.Open : State.Locked;
            if (profile == Profiles.Custom)
                return AppSettings.HiddenFeatures.Contains(Profiles.Universe) ? State.Hidden : State.Open;
            return State.Open; // Éditeur·ice, Cinglé·e, aucun profil
        }

        public static bool IsOpen(Project project) { return StateFor(project) == State.Open; }

        /// <summary>La racine ou l'élément appartient-il à l'Univers ?</summary>
        public static bool Covers(BinderItem item)
        {
            if (item == null) return false;
            if (item.Kind == ItemKind.Timeline || item.Kind == ItemKind.Map) return true;
            var root = item.RootCategory();
            return root != null && IsUniverseKey(root.CategoryKey);
        }

        public static bool IsUniverseKey(string key)
        {
            return key == Project.KeyAstrolabe || key == Project.KeyTimelines || key == Project.KeyMaps;
        }

        /// <summary>« 3 sur 5 ».</summary>
        public static string CountText(Project project)
        {
            if (Staged.HasValue) return "3 sur " + Needed; // la photo de l'aide
            return Math.Min(CharacterCount(project), Needed) + " sur " + Needed;
        }

        /// <summary>Le cinquième personnage vient-il d'ouvrir l'Univers ? Seulement
        /// en Écrivain·e, une seule fois : rend vrai l'unique fois où l'ouverture
        /// s'acquiert (l'appelant enregistre les réglages et le dit).</summary>
        public static bool TryUnlock(Project project)
        {
            if (AppSettings.Profile != Profiles.Writer || Acquired) return false;
            if (CharacterCount(project) < Needed) return false;
            AppSettings.UniverseUnlocked = true;
            return true;
        }
    }
}
