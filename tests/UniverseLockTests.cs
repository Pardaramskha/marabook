using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C112 — 2.0.0 (26/12) : l'Univers (Astrolabe, Chronologie, Cartes) se
    /// déverrouille à cinq fiches de personnages en profil Écrivain·e ; l'ouverture est
    /// acquise dans les réglages ; « Moi-même » a sa case ; les autres profils ne
    /// ferment rien.</summary>
    public static class UniverseLockTests
    {
        private static BinderItem AddSheet(Project project, SheetCategory category, string title, BinderItem into = null)
        {
            var parent = into ?? project.Category(Project.KeySheets);
            var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = title, CategoryId = category.Id, TemplateId = category.TemplateId, Parent = parent };
            parent.Children.Add(sheet);
            return sheet;
        }

        public static void Run(Harness t)
        {
            t.Suite("C112 — l'Univers verrouillé : compte des personnages, états par profil, ouverture acquise, réglages");
            var profileBefore = AppSettings.Profile;
            var hiddenBefore = new List<string>(AppSettings.HiddenFeatures);
            var unlockedBefore = AppSettings.UniverseUnlocked;
            var everythingBefore = AppSettings.EverythingUnlocked;
            var dir = Path.Combine(Path.GetTempPath(), "marabook-univers-" + Guid.NewGuid().ToString("N"));
            try
            {
                AppSettings.UniverseUnlocked = false;
                AppSettings.EverythingUnlocked = false;
                AppSettings.HiddenFeatures.Clear();

                // — le compte
                var project = Project.CreateNew();
                SheetCategory character = null, other = null;
                foreach (var category in project.SheetCategories)
                {
                    if (category.IsSub) continue;
                    if (character == null && Achievements.IsCharacterCategory(category.Name)) character = category;
                    else if (other == null && !Achievements.IsCharacterCategory(category.Name)) other = category;
                }
                t.Check(character != null && other != null, "un projet neuf a une catégorie de personnages et une autre");
                t.Equal(0, UniverseLock.CharacterCount(project), "projet neuf : aucun personnage");
                t.Equal(0, UniverseLock.CharacterCount(null), "sans projet : zéro");
                var sub = new SheetCategory { Name = "Antagonistes", ParentId = character.Id, TemplateId = character.TemplateId };
                project.SheetCategories.Add(sub);
                AddSheet(project, character, "Alba");
                AddSheet(project, character, "Bren");
                AddSheet(project, sub, "Corvin");
                AddSheet(project, other, "Mànis");
                t.Equal(3, UniverseLock.CharacterCount(project), "deux personnages et un d'une sous-catégorie comptent ; la fiche d'une autre catégorie non");
                var trashed = AddSheet(project, character, "Jeté", project.Category(Project.KeyTrash));
                t.Equal(3, UniverseLock.CharacterCount(project), "une fiche à la Corbeille ne compte pas");
                t.Equal("3 sur 5", UniverseLock.CountText(project), "le compte se dit « 3 sur 5 »");

                // — sans profil, Éditeur·ice, Cinglé·e : ouvert
                AppSettings.Profile = null;
                t.Check(UniverseLock.StateFor(project) == UniverseLock.State.Open && Profiles.Enabled(Profiles.Universe), "sans profil choisi, l'Univers est ouvert");
                AppSettings.Profile = Profiles.Publisher;
                t.Check(UniverseLock.StateFor(project) == UniverseLock.State.Open, "Éditeur·ice : ouvert");
                AppSettings.Profile = Profiles.Everything;
                t.Check(UniverseLock.StateFor(project) == UniverseLock.State.Open, "Cinglé·e : ouvert");
                t.Check(!UniverseLock.TryUnlock(project) && !AppSettings.UniverseUnlocked, "hors Écrivain·e, rien ne s'acquiert");

                // — Écrivain·e : verrouillé, puis ouvert à cinq
                AppSettings.Profile = Profiles.Writer;
                t.Check(UniverseLock.StateFor(project) == UniverseLock.State.Locked && !Profiles.Enabled(Profiles.Universe), "Écrivain·e, trois personnages : verrouillé");
                t.Check(Array.IndexOf(Profiles.HiddenBy(Profiles.Writer), Profiles.Universe) >= 0 && Profiles.HiddenBy(Profiles.Writer).Length == 11, "…et l'Univers compte parmi ce que le profil cache (onze fonctions)");
                t.Check(!UniverseLock.TryUnlock(project), "trois personnages n'ouvrent rien");
                AddSheet(project, character, "Dara");
                t.Check(!UniverseLock.TryUnlock(project) && UniverseLock.CountText(project) == "4 sur 5", "quatre non plus");
                var fifth = AddSheet(project, sub, "Edel");
                t.Check(UniverseLock.TryUnlock(project) && AppSettings.UniverseUnlocked, "le cinquième ouvre l'Univers");
                t.Check(!UniverseLock.TryUnlock(project), "…une seule fois");
                t.Check(UniverseLock.StateFor(project) == UniverseLock.State.Open && Profiles.Enabled(Profiles.Universe), "il est ouvert");
                t.Check(Profiles.HiddenBy(Profiles.Writer).Length == 10, "…et ne compte plus parmi ce que le profil cache (dix fonctions)");
                fifth.Parent.Children.Remove(fifth);
                t.Check(UniverseLock.StateFor(project) == UniverseLock.State.Open, "supprimer une fiche ne referme rien");
                t.Check(UniverseLock.StateFor(Project.CreateNew()) == UniverseLock.State.Open, "un autre projet, neuf, le trouve ouvert");
                AddSheet(project, character, "Six"); AddSheet(project, character, "Sept");
                t.Equal("5 sur 5", UniverseLock.CountText(project), "le compte affiché ne dépasse pas cinq");

                // — un projet qui se sert déjà de l'Univers le montre
                AppSettings.UniverseUnlocked = false;
                var fresh = Project.CreateNew();
                t.Check(!UniverseLock.UsedBy(fresh) && UniverseLock.StateFor(fresh) == UniverseLock.State.Locked, "un projet neuf ne contient rien de l'Univers : verrouillé");
                var withWorld = Project.CreateNew();
                withWorld.Worlds.Add(new World());
                t.Check(UniverseLock.UsedBy(withWorld) && UniverseLock.StateFor(withWorld) == UniverseLock.State.Open, "un monde : l'Univers se montre dans ce projet");
                var withSystem = Project.CreateNew();
                withSystem.TimeSystems.Add(new TimeSystem());
                t.Check(UniverseLock.StateFor(withSystem) == UniverseLock.State.Open, "un système temporel aussi");
                var withMap = Project.CreateNew();
                var maps = withMap.Category(Project.KeyMaps);
                var map = new BinderItem { Kind = ItemKind.Map, Title = "Carte", Parent = maps };
                maps.Children.Add(map);
                t.Check(UniverseLock.StateFor(withMap) == UniverseLock.State.Open, "une carte aussi");
                var withTimeline = Project.CreateNew();
                var timelines = withTimeline.Category(Project.KeyTimelines);
                var timeline = new BinderItem { Kind = ItemKind.Timeline, Title = "Frise", Parent = timelines };
                timelines.Children.Add(timeline);
                t.Check(UniverseLock.StateFor(withTimeline) == UniverseLock.State.Open, "une frise aussi");
                timelines.Children.Remove(timeline);
                var trash = withTimeline.Category(Project.KeyTrash);
                timeline.Parent = trash; trash.Children.Add(timeline);
                t.Check(UniverseLock.StateFor(withTimeline) == UniverseLock.State.Locked, "…mais pas une frise à la Corbeille");
                t.Check(!AppSettings.UniverseUnlocked, "se servir de l'Univers dans un projet n'acquiert rien pour les autres");

                // — ce que couvre le verrou
                t.Check(UniverseLock.Covers(fresh.Category(Project.KeyAstrolabe)) && UniverseLock.Covers(fresh.Category(Project.KeyTimelines)) && UniverseLock.Covers(fresh.Category(Project.KeyMaps))
                    && UniverseLock.Covers(map) && !UniverseLock.Covers(fresh.Category(Project.KeySheets)) && !UniverseLock.Covers(fresh.Category(Project.KeyWritings)) && !UniverseLock.Covers(null),
                    "le verrou couvre les trois racines, une carte, une frise — pas les Fiches ni les Écrits");

                // — le sésame débloque tout ce qui se débloque
                AppSettings.EverythingUnlocked = true;
                t.Check(UniverseLock.StateFor(fresh) == UniverseLock.State.Open && !UniverseLock.TryUnlock(project), "le sésame ouvre l'Univers sans rien acquérir de plus");
                AppSettings.EverythingUnlocked = false;

                // — « Moi-même » : la case, et l'état hérité d'Écrivain·e
                AppSettings.Profile = Profiles.Writer;
                Profiles.Choose(Profiles.Custom);
                t.Check(AppSettings.HiddenFeatures.Contains(Profiles.Universe) && UniverseLock.StateFor(fresh) == UniverseLock.State.Hidden, "venu d'Écrivain·e verrouillé, « Moi-même » a la case Univers décochée : masqué");
                t.Check(UniverseLock.StateFor(withWorld) == UniverseLock.State.Hidden, "…quel que soit le projet : c'est une case, pas un verrou");
                Profiles.SetHidden(Profiles.Universe, false);
                t.Check(UniverseLock.StateFor(fresh) == UniverseLock.State.Open, "la case cochée l'ouvre");
                AppSettings.UniverseUnlocked = true;
                Profiles.Choose(Profiles.Writer);
                Profiles.Choose(Profiles.Custom);
                t.Check(!AppSettings.HiddenFeatures.Contains(Profiles.Universe), "venu d'Écrivain·e ouvert, la case est cochée");
                t.Check(Profiles.FindFeature(Profiles.Universe) != null && Profiles.FindFeature(Profiles.Universe).Group == "Projet", "la case « Univers » est dans le groupe Projet");
                t.Check(Profiles.Find(Profiles.Writer).Perks[6] == "Un univers à déverrouiller", "la tuile de l'Écrivain·e annonce « Un univers à déverrouiller »");

                // — les réglages : l'ouverture s'écrit et se relit ; un ancien fichier la lit fermée
                Directory.CreateDirectory(dir);
                AppSettings.PathOverride = Path.Combine(dir, "settings.json");
                AppSettings.Profile = Profiles.Writer;
                AppSettings.UniverseUnlocked = true;
                AppSettings.Save();
                t.Check(File.ReadAllText(AppSettings.PathOverride).Contains("\"universeUnlocked\""), "l'ouverture s'écrit dans les réglages");
                AppSettings.UniverseUnlocked = false;
                AppSettings.Load();
                t.Check(AppSettings.UniverseUnlocked, "…et se relit");
                AppSettings.UniverseUnlocked = false;
                AppSettings.Save();
                t.Check(!File.ReadAllText(AppSettings.PathOverride).Contains("universeUnlocked"), "fermé, la clé ne s'écrit pas");
                AppSettings.UniverseUnlocked = true;
                AppSettings.Load();
                t.Check(!AppSettings.UniverseUnlocked, "un fichier de réglages sans la clé (ancien) se lit fermé");
            }
            finally
            {
                AppSettings.PathOverride = null;
                AppSettings.Profile = profileBefore;
                Profiles.LoadHidden(hiddenBefore);
                AppSettings.UniverseUnlocked = unlockedBefore;
                AppSettings.EverythingUnlocked = everythingBefore;
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
