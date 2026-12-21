using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C21 — les succès (12/09/2026, liste complète du soir) : le
    /// catalogue (ids uniques, noms), les conditions mesurables, la mesure
    /// des faits sur un projet synthétique, le livre « fini à 100 % », le
    /// livre minimaliste, les paliers (cinq, vingt, cinquante, l'Empereur
    /// seulement quand tout le reste est acquis), la page blanche, la série
    /// de jours d'usage, la migration des anciens ids.</summary>
    public static class AchievementTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C21 — les succès");
            Catalog(t);
            Conditions(t);
            GatherProject(t);
            BookComplete(t);
            Minimalist(t);
            Tiers(t);
            BlankPage(t);
            UsageStreak(t);
            Fixture(t);
            SkinSecrets(t);
        }

        /// <summary>Les trois succès secrets qui débloquent un skin (25/11/2026) : leurs conditions, le
        /// verrou des skins, et le sésame.</summary>
        private static void SkinSecrets(Harness t)
        {
            // « Crétin des alpes » est passé chez les secrets (26/11/2026, Rémi) : hors du total et des paliers.
            var cretin = Achievements.Find(Achievements.Cretin);
            t.Check(cretin != null && cretin.Secret && Array.IndexOf(Achievements.Secrets, cretin) >= 0 && Array.IndexOf(Achievements.All, cretin) < 0, "« Crétin des alpes » est un succès secret : il ne compte plus dans le total");
            foreach (var id in new[] { Achievements.FireKeeper, Achievements.WhiteWood, Achievements.Sworn })
            {
                var secret = Achievements.Find(id);
                t.Check(secret != null && secret.Secret && secret.Reward == "Vous avez débloqué un skin Marabook !" && Skins.UnlockedBy(secret.UnlocksSkin) == id && Array.IndexOf(Achievements.All, secret) < 0,
                    "« " + (secret == null ? id : secret.Name) + " » est un succès secret, hors du compte, qui débloque son skin");
            }
            // Gardien du Feu : une temporalité originale, sur PLUS de dix mille ans.
            var project = Project.CreateNew();
            var root = project.Category(Project.KeyTimelines);
            var ours = TimeSystem.Gregorian();
            var eras = TimeSystem.Gregorian();
            eras.Name = "Les Âges";
            eras.Months[0].Name = "Givrier";
            project.TimeSystems.Add(ours);
            project.TimeSystems.Add(eras);
            var frieze = new BinderItem { Kind = ItemKind.Timeline, Title = "Histoire", Timeline = new TimelineInfo { SystemId = ours.Id } };
            frieze.Timeline.Events.Add(new TimelineEvent { Title = "Aube", Start = new TimePoint(-9000) });
            frieze.Timeline.Events.Add(new TimelineEvent { Title = "Soir", Start = new TimePoint(2000) });
            root.Children.Add(frieze);
            var none = new List<string>();
            t.Check(!Achievements.IsOriginalSystem(ours) && Achievements.IsOriginalSystem(eras), "le calendrier de notre monde n'est pas une temporalité originale ; un mois renommé en fait une");
            t.Check(Achievements.TimelineYears(project, frieze) == 11000 && !Achievements.SecretsEarned(Achievements.Gather(project, null, null, null, DateTime.Now), none).Contains(Achievements.FireKeeper),
                "onze mille ans dans notre calendrier : pas de Gardien du Feu");
            frieze.Timeline.SystemId = eras.Id;
            t.Check(Achievements.SecretsEarned(Achievements.Gather(project, null, null, null, DateTime.Now), none).Contains(Achievements.FireKeeper), "…dans une temporalité originale : Gardien du Feu");
            frieze.Timeline.Events[0].Start = new TimePoint(-8000);
            t.Check(Achievements.TimelineYears(project, frieze) == 10000 && !Achievements.Gather(project, null, null, null, DateTime.Now).LongOriginalTimeline, "dix mille ans tout rond ne suffisent pas (« plus de »)");
            frieze.Timeline.From = new TimePoint(0);
            frieze.Timeline.To = new TimePoint(10001);
            t.Check(Achievements.Gather(project, null, null, null, DateTime.Now).LongOriginalTimeline, "…un fragment de 10 001 ans, si");

            // Les cinq succès des frises (2.0.0, 21/12).
            {
                var p2 = Project.CreateNew();
                var lane = p2.Category(Project.KeyTimelines);
                Func<AchievementFacts> facts = delegate { return Achievements.Gather(p2, null, null, null, DateTime.Now); };
                t.Check(!Achievements.Holds("reste-bien-propre", facts()), "ni temporalité ni frise : pas de « Reste bien propre »");
                var calendar = TimeSystem.Gregorian();
                p2.TimeSystems.Add(calendar);
                t.Check(!Achievements.Holds("reste-bien-propre", facts()), "…une temporalité seule ne suffit pas");
                var line = new BinderItem { Kind = ItemKind.Timeline, Title = "Frise", Timeline = new TimelineInfo { SystemId = calendar.Id } };
                lane.Children.Add(line);
                p2.RelinkParents();
                t.Check(Achievements.Holds("reste-bien-propre", facts()), "…une temporalité et une frise : « Reste bien propre »");
                for (var e = 0; e < 20; e++) line.Timeline.Events.Add(new TimelineEvent { Title = "E" + e, Start = new TimePoint(e) });
                line.Timeline.Events.Add(new TimelineEvent { Title = "Naissance", TypeId = TimelineInfo.BirthTypeId, Start = new TimePoint(30) });
                line.Timeline.Events.Add(new TimelineEvent { Title = "Décès", TypeId = TimelineInfo.DeathTypeId, Start = new TimePoint(31) });
                t.Check(facts().OwnEvents == 20 && !Achievements.Holds("archeos", facts()), "vingt événements, plus une naissance et un décès : pas encore « Les archéo »");
                line.Timeline.Events.Add(new TimelineEvent { Title = "E21", Start = new TimePoint(40) });
                t.Check(Achievements.Holds("archeos", facts()), "…le vingt et unième le donne");
                t.Check(!Achievements.Holds("weekend-man", facts()) && !Achievements.HasCustomWeekDays(calendar), "la semaine de notre monde : pas de « Weekend-man »");
                calendar.WeekDays[6] = "repos";
                t.Check(Achievements.Holds("weekend-man", facts()), "…un jour renommé : « Weekend-man »");
                calendar.WeekDays.Clear();
                t.Check(!Achievements.Holds("weekend-man", facts()), "…une semaine vidée ne compte pas");
                for (var n = 0; n < 3; n++)
                {
                    p2.TimeSystems.Add(TimeSystem.Gregorian());
                    lane.Children.Add(new BinderItem { Kind = ItemKind.Timeline, Title = "Frise " + n, Timeline = new TimelineInfo() });
                }
                p2.RelinkParents();
                t.Check(!Achievements.Holds("multiverse-of-madness", facts()) && !Achievements.Holds("mister-frises", facts()), "quatre temporalités, quatre frises : ni « Multiverse of madness » ni « Mister frises »");
                p2.TimeSystems.Add(TimeSystem.Gregorian());
                lane.Children.Add(new BinderItem { Kind = ItemKind.Timeline, Title = "Cinquième", Timeline = new TimelineInfo() });
                p2.RelinkParents();
                t.Check(Achievements.Holds("multiverse-of-madness", facts()) && Achievements.Holds("mister-frises", facts()), "…la cinquième de chaque les donne");
            }

            // Faiseur de Bois Blanc : un plan relié à un livre, autant de colonnes que de chapitres prévus.
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Le livre", Book = new BookInfo { ChapterGoal = 3 } };
            project.Category(Project.KeyWritings).Children.Add(book);
            var plan = new BinderItem { Kind = ItemKind.Plan, Title = "Le plan", Plan = new PlanInfo { LinkedItemId = book.Id } };
            plan.Plan.Columns.Add(new PlanColumn());
            plan.Plan.Columns.Add(new PlanColumn());
            project.Category(Project.KeyPlans).Children.Add(plan);
            t.Check(!Achievements.Gather(project, null, null, null, DateTime.Now).PlanMatchesBook, "deux colonnes pour trois chapitres prévus : pas encore");
            plan.Plan.Columns.Add(new PlanColumn());
            t.Check(Achievements.Gather(project, null, null, null, DateTime.Now).PlanMatchesBook, "trois colonnes pour trois chapitres prévus : Faiseur de Bois Blanc");
            book.Book.ChapterGoal = 0;
            t.Check(!Achievements.Gather(project, null, null, null, DateTime.Now).PlanMatchesBook, "sans chapitres prévus, rien à égaler");
            book.Book.ChapterGoal = 3;
            plan.Plan.LinkedItemId = null;
            t.Check(!Achievements.Gather(project, null, null, null, DateTime.Now).PlanMatchesBook, "un plan relié à rien ne compte pas");

            // Assermenté : un livre fini, dix personnages fichés qui n'y apparaissent pas.
            var full = AchievementFixture.Build();
            var novel = AchievementFixture.Find(full, "Roman fini (trois parties)");
            var absent = Achievements.CharactersAbsentFrom(full, novel);
            t.Check(absent >= 10 && Achievements.Gather(full, null, null, null, DateTime.Now).FinishedBookWithoutTen, "le roman fini du projet « tout succès » ignore " + absent + " personnages fichés : Assermenté");
            t.Check(!Achievements.Gather(full, null, null, null, DateTime.Now, new List<string> { Achievements.Sworn }).FinishedBookWithoutTen, "…déjà obtenu, le livre n'est plus relu");
            t.Check(!Achievements.Gather(AchievementFixture.BuildWithoutCharacters(), null, null, null, DateTime.Now).FinishedBookWithoutTen, "sans personnages fichés, pas d'Assermenté");

            // Le verrou des skins, et le sésame.
            var earned = new List<string>();
            t.Check(Skins.Locked(Skins.MuseumFire, earned, false) && Skins.Locked(Skins.MuseumWood, earned, false) && Skins.Locked(Skins.MuseumOath, earned, false), "sans succès, les trois skins sont verrouillés");
            t.Check(Skins.Locked(Skins.MuseumAscent, earned, false) && !Skins.Locked(Skins.MuseumAscent, new List<string> { Achievements.World }, false), "…« Ascension » aussi : c'est « S'offrir un monde » qui l'ouvre");
            t.Check(!Skins.Locked(Skins.Modern, earned, false) && !Skins.Locked(Skins.Eden, earned, false), "…les autres restent libres");
            t.Check(Skins.IsDevAscension("dev-ascension") && Skins.IsDevAscension(" DEV-Ascension ") && !Skins.IsDevAscension("dev-ascensions"), "le code de mise au point « dev-ascension » se lit sans casse, seul");
            WorldOffered(t);
            earned.Add(Achievements.WhiteWood);
            t.Check(!Skins.Locked(Skins.MuseumWood, earned, false) && Skins.Locked(Skins.MuseumFire, earned, false), "un succès ouvre son skin, et lui seul");
            t.Check(!Skins.Locked(Skins.MuseumFire, new List<string>(), true) && !Skins.Locked(Skins.MuseumOath, null, true), "le sésame les ouvre tous");
            t.Check(Skins.IsSesame("Je veux un monde meilleur") && Skins.IsSesame("  je veux un monde meilleur. ") && Skins.IsSesame("JE VEUX  UN MONDE MEILLEUR !"), "le sésame se dit sans casse ni ponctuation finale");
            t.Check(!Skins.IsSesame("Je veux un monde") && !Skins.IsSesame("Je veux un monde meilleur demain") && !Skins.IsSesame(""), "…mais tout entier, et seul");
        }

        /// <summary>Le projet « tout succès » (22/09) : d'un coup, tous les
        /// succès mesurables sur le projet, rien d'autre, et il survit à
        /// l'aller-retour par le .plot (c'est le fichier remis à Rémi).</summary>
        private static void Fixture(Harness t)
        {
            var project = AchievementFixture.Build();
            var earned = EarnedOn(project);
            var missing = new List<string>();
            foreach (var id in AchievementFixture.ExpectedOnOpen) if (!earned.Contains(id)) missing.Add(id);
            t.Check(missing.Count == 0, "le projet « tout succès » gagne ses " + AchievementFixture.ExpectedOnOpen.Length + " succès d'un coup"
                + (missing.Count > 0 ? " — manquent : " + string.Join(", ", missing.ToArray()) : ""));
            var unexpected = new List<string>();
            foreach (var id in earned)
                if (Array.IndexOf(AchievementFixture.ExpectedOnOpen, id) < 0 && !Achievements.IsTier(id)) unexpected.Add(id);
            t.Check(unexpected.Count == 0, "…et rien d'autre" + (unexpected.Count > 0 ? " — en trop : " + string.Join(", ", unexpected.ToArray()) : ""));
            t.Check(earned.Contains("petit-nerd") && earned.Contains("poisson-panerd") && !earned.Contains("nerdinator"),
                "quarante d'un coup : Petit nerd et Poisson panerd tombent, pas Nerdinator");
            var complete = AchievementFixture.Find(project, "Livre complet (à publier en PDF)");
            var minimal = AchievementFixture.Find(project, "Livre minimaliste (à publier en PDF)");
            t.Check(Achievements.IsBookComplete(project, complete) && Achievements.IsMinimalist(minimal),
                "le livre complet est complet, le minimaliste est minimaliste (à publier en PDF pour les gagner)");
            var sixth = AchievementFixture.Find(project, AchievementFixture.SixthBook);
            t.Equal(5, Achievements.ChapterCount(sixth), "le sixième livre a ses cinq chapitres pour la boulette");
            var withoutCharacters = EarnedOn(AchievementFixture.BuildWithoutCharacters());
            t.Check(withoutCharacters.Contains("une-vie-a-peindre") && !withoutCharacters.Contains("profiler"), "le projet sans personnage : une vie à peindre");

            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c21-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "succes.plot");
                AchievementFixture.Save(project, path);
                var loaded = PlotFile.Load(path);
                var again = EarnedOn(loaded);
                var lost = new List<string>();
                foreach (var id in AchievementFixture.ExpectedOnOpen) if (!again.Contains(id)) lost.Add(id);
                t.Check(lost.Count == 0, "relu depuis le .plot, rien ne se perd" + (lost.Count > 0 ? " — perdus : " + string.Join(", ", lost.ToArray()) : ""));
                t.Equal(10, SnapshotStore.Of(loaded, AchievementFixture.Find(loaded, "Écrit à dix versions").Id).Count, "les dix versions sont dans le .plot");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        /// <summary>Les succès qu'un projet gagne à froid, le pavé compté à 120 pages.</summary>
        private static List<string> EarnedOn(Project project)
        {
            var facts = Achievements.Gather(project,
                delegate(BinderItem item) { return item.Title == AchievementFixture.BigTextTitle ? 120 : 1; },
                null, new Dictionary<string, string>(), DateTime.Now);
            return Achievements.Earned(facts, new List<string>());
        }

        private static void Catalog(Harness t)
        {
            var ids = new HashSet<string>();
            var duplicates = 0;
            foreach (var achievement in Achievements.All)
            {
                if (!ids.Add(achievement.Id)) duplicates++;
                if (string.IsNullOrEmpty(achievement.Name) || string.IsNullOrEmpty(achievement.Description)) duplicates++;
            }
            t.Equal(73, Achievements.All.Length, "soixante-treize succès, paliers compris (« Tour du proprio » du tutoriel, 29/10 ; « Crétin des alpes » passé chez les secrets, 26/11 ; les cinq des frises, 21/12)");
            t.Equal(0, duplicates, "ids uniques, noms et descriptions remplis");
            t.Check(Achievements.Find(Achievements.Emperor) != null && Achievements.Find("inconnu") == null, "Find retrouve un id, ignore l'inconnu");
            var curious = Achievements.Find(Achievements.Curious);
            t.Check(curious != null && curious.Secret && Array.IndexOf(Achievements.All, curious) < 0 && Achievements.Secrets.Length >= 1 && !string.IsNullOrEmpty(curious.Description),
                "le succès secret « Il suffit d'être curieux » (31/10) se retrouve par Find, hors de All (ni compte ni paliers)");
            t.Check(Achievements.IsTier("petit-nerd") && Achievements.IsTier(Achievements.Emperor) && !Achievements.IsTier("yolo"), "les paliers se reconnaissent");
            string renamed;
            t.Check(Achievements.RenamedIds.TryGetValue("roi-des-nerds", out renamed) && renamed == Achievements.Emperor, "l'ancien Roi devient l'Empereur");
        }

        private static void Conditions(Harness t)
        {
            var f = new AchievementFacts { FinishedBookParts = -1 };
            t.Check(!Achievements.Holds("ne-quelque-part", f), "zéro mot : rien");
            f.TotalWords = 1;
            t.Check(Achievements.Holds("ne-quelque-part", f) && !Achievements.Holds("clavier-chaud", f), "un mot : né quelque part, pas encore chaud");
            f.TotalWords = 10000000;
            t.Check(Achievements.Holds("time-to-stop", f) && Achievements.Holds("mitrailleur", f), "dix millions : tout l'escalier des mots");
            f.DoneTexts = 100;
            t.Check(Achievements.Holds("overachiever", f) && Achievements.Holds("check-check-check", f), "cent terminés : overachiever");
            f.MaxPlanColumns = 29; f.MaxPlanBricks = 99;
            t.Check(!Achievements.Holds("psychorigide", f), "29 colonnes et 99 briques : pas psychorigide");
            f.MaxPlanBricks = 100;
            t.Check(Achievements.Holds("psychorigide", f), "100 briques suffisent");
            f.MaxAnnotations = 100;
            t.Check(!Achievements.Holds("fouille-merde", f), "100 annotations : il en faut PLUS de 100");
            f.Plans = 6; f.Sheets = 99;
            t.Check(!Achievements.Holds("maitre-planificateur", f), "six plans mais 99 fiches : non");
            f.Sheets = 100;
            t.Check(Achievements.Holds("maitre-planificateur", f) && Achievements.Holds("pas-de-petit-detail", f), "six plans et cent fiches : oui");
            f.Sheets = 11; f.CharacterSheets = 0;
            t.Check(Achievements.Holds("une-vie-a-peindre", f), "onze fiches, aucun personnage : une vie à peindre");
            f.CharacterSheets = 1;
            t.Check(!Achievements.Holds("une-vie-a-peindre", f), "…un seul personnage et c'est fini");
            f.PlotBytes = 1024L * 1024 * 1024 - 1;
            t.Check(!Achievements.Holds("damn-boi", f), "un octet sous le gigaoctet : non");
            f.PlotBytes++;
            t.Check(Achievements.Holds("damn-boi", f), "le gigaoctet atteint : oui");
            f.Books = 5;
            t.Check(!Achievements.Holds("sanderson", f), "cinq livres : il en faut plus de cinq");
            t.Check(!Achievements.Holds("debut-de-la-fin", f), "aucun livre fini (-1) : pas de début de la fin");
            f.FinishedBookParts = 0;
            t.Check(Achievements.Holds("debut-de-la-fin", f) && !Achievements.Holds("flashbacks-philo", f), "livre fini sans partie : début de la fin, pas de flashbacks");
            f.FinishedBookParts = 3;
            t.Check(Achievements.Holds("flashbacks-philo", f), "trois parties : flashbacks de la philo");
            f.DirtyHours = 2; f.OpenHours = 8;
            t.Check(!Achievements.Holds("vivre-dangereusement", f) && !Achievements.Holds("pensez-a-vous-etirer", f), "deux heures pile, huit heures pile : pas encore");
            f.DirtyHours = 2.01; f.OpenHours = 8.01;
            t.Check(Achievements.Holds("vivre-dangereusement", f) && Achievements.Holds("pensez-a-vous-etirer", f), "…juste après : oui");
            f.ShortcutsChanged = 10; f.WordsAtMaxZoom = 100; f.WordsInCalm = 5000; f.LexiconEntries = 200;
            t.Check(Achievements.Holds("picky-eater", f) && Achievements.Holds("besoin-de-lunettes", f)
                && Achievements.Holds("inner-peace", f) && Achievements.Holds("tolkienniste", f), "raccourcis, zoom, calme, dictionnaire à 200");
            t.Check(!Achievements.Holds(Achievements.Yolo, f) && !Achievements.Holds(Achievements.GenZ, f) && !Achievements.Holds(Achievements.Completionist, f)
                && !Achievements.Holds(Achievements.FirstProject, f) && !Achievements.Holds(Achievements.About, f),
                "les succès à événement n'ont pas de condition mesurable");
            t.Check(!Achievements.Holds("petit-nerd", f) && !Achievements.Holds(Achievements.Emperor, f), "les paliers non plus");
        }

        private static BinderItem Text(string title, string status, string body)
        {
            var item = new BinderItem { Kind = ItemKind.Text, Title = title, Status = status };
            item.Document = TextDocument.FromPlainText(body);
            return item;
        }

        private static void GatherProject(Harness t)
        {
            var project = Project.CreateNew();
            project.Author = "Rémi";
            var writings = project.Category(Project.KeyWritings);
            writings.Children.Clear();
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Roman", Book = new BookInfo(), ImageId = "img" };
            var part = new BinderItem { Kind = ItemKind.Folder, Title = "Partie I" };
            part.Children.Add(Text("I", "done", new string('a', 80000)));
            book.Children.Add(part);
            book.Children.Add(Text("II", "done", new string('b', 80000)));
            var extra = Text("Titre", "draft", "x"); Chaptering.Legacy(null).ApplyTo(extra);
            book.Children.Add(extra);
            writings.Children.Add(book);
            var beta = new BinderItem { Kind = ItemKind.Book, Title = "Bêta", Book = new BookInfo { ChapterGoal = 2, BleedMm = 5 } };
            beta.Book.Template.PageWidthMm += 30;
            beta.Children.Add(Text("b1", "beta", "un"));
            beta.Children.Add(Text("b2", "beta", "deux"));
            writings.Children.Add(beta);
            var deep1 = new BinderItem { Kind = ItemKind.Folder, Title = "1" };
            var deep2 = new BinderItem { Kind = ItemKind.Folder, Title = "2" };
            var deep3 = new BinderItem { Kind = ItemKind.Folder, Title = "3" };
            deep2.Children.Add(deep3); deep1.Children.Add(deep2); writings.Children.Add(deep1);
            var pinned = Text("Épinglé", "todo", "mots"); pinned.Pinned = true;
            writings.Children.Add(pinned);
            project.Category(Project.KeyResearch).Children.Add(new BinderItem { Kind = ItemKind.Media, Title = "photo", MediaExtension = ".png", MediaBytes = new byte[] { 1 } });
            var plan = new BinderItem { Kind = ItemKind.Plan, Title = "Plan", Plan = new PlanInfo() };
            for (var i = 0; i < 3; i++) plan.Plan.Columns.Add(new PlanColumn { Title = "C" + i });
            plan.Plan.Columns[0].Entries.Add(new PlanEntry());
            project.Category(Project.KeyPlans).Children.Add(plan);
            var category = project.SheetCategories[0]; // Personnage
            var sheets = project.Category(Project.KeySheets);
            sheets.Children.Add(new BinderItem { Kind = ItemKind.Sheet, Title = "Keira", CategoryId = category.Id, TemplateId = category.TemplateId });
            sheets.Children.Add(new BinderItem { Kind = ItemKind.Sheet, Title = "rémi", CategoryId = category.Id, TemplateId = category.TemplateId });
            sheets.Children.Add(new BinderItem { Kind = ItemKind.Sheet, Title = "Lieu", CategoryId = project.SheetCategories[1].Id });
            var full = new BinderItem { Kind = ItemKind.Sheet, Title = "Encyclopédique", CategoryId = project.SheetCategories[1].Id };
            for (var i = 0; i < 51; i++) full.FreeInfo.Add(new InfoEntry { Title = "Champ " + i, Value = "valeur" });
            sheets.Children.Add(full);
            project.Lexicon.Add(LexiconEntry.Simple("Keira"));
            project.Journal.Add("2026-09-10", 21000);
            project.Journal.Add("2026-09-11", 4);
            project.RelinkParents();

            var facts = Achievements.Gather(project, null, null, null, new DateTime(2026, 9, 12));
            t.Equal(2, facts.Books, "deux livres");
            t.Check(facts.BookWithImage, "…dont un illustré");
            t.Equal(2, facts.DoneTexts, "deux écrits terminés, la page extra ne compte pas");
            t.Equal(1, facts.FinishedBookParts, "le livre fini (160 000 signes) a une partie");
            t.Check(facts.BetaBook, "le livre bêta : quota de 2 atteint, tout en bêta");
            t.Check(facts.OddBook, "…et hors format avec un fond perdu de 5 mm : sniffeur de papier");
            t.Equal(3, facts.MaxFolderDepth, "trois dossiers imbriqués");
            t.Equal(1, facts.Pinned, "une épingle");
            t.Equal(1, facts.ResearchItems, "un élément de recherche");
            t.Equal(1, facts.Plans, "un plan");
            t.Equal(3, facts.MaxPlanColumns, "trois colonnes");
            t.Equal(1, facts.MaxPlanBricks, "une brique");
            t.Equal(4, facts.Sheets, "quatre fiches");
            t.Equal(2, facts.CharacterSheets, "dont deux personnages");
            t.Check(facts.GodComplex, "« rémi » porte le nom de l'auteur : Doppelgänger");
            t.Check(facts.FullSheet, "51 champs tous remplis : toujours plus");
            t.Equal(1, facts.LexiconEntries, "une entrée de dictionnaire");
            t.Equal(21004, facts.TotalWords, "mots du journal");
            t.Equal(21000, facts.MaxDayWords, "le meilleur jour");
            t.Check(Achievements.IsCharacterCategory("Personnages") && !Achievements.IsCharacterCategory("Lieu"), "la catégorie Personnage se reconnaît au nom");
            t.Equal(2, Achievements.ChapterCount(book), "deux chapitres dans le roman (page extra exclue)");
            t.Equal(2, Achievements.CountAll(deep1.Children), "CountAll compte les descendants (dossier 2 et dossier 3)");

            full.FreeInfo[0].Value = "";
            t.Check(!Achievements.IsFullSheet(project, full), "un champ vidé : plus « toujours plus »");

            var earned = Achievements.Earned(facts, new List<string>());
            t.Check(earned.Contains("ne-quelque-part") && earned.Contains("clavier-chaud") && earned.Contains("speedrunner")
                && earned.Contains("dans-deux-mois") && earned.Contains("et-d-un") && earned.Contains("debut-de-la-fin")
                && earned.Contains("chirurgien") && earned.Contains("illustrateur") && earned.Contains("profiler")
                && earned.Contains("cartographieur") && earned.Contains("archiviste-debutant") && earned.Contains("chercheur-debutant")
                && earned.Contains("gros-beta") && earned.Contains("sniffeur-de-papier") && earned.Contains("doppleganger") && earned.Contains("toujours-plus"),
                "les succès du projet synthétique tombent d'un coup");
            t.Check(earned.Contains("petit-nerd") && !earned.Contains("poisson-panerd"), "plus de cinq d'un coup : Petit nerd, pas Poisson panerd (moins de vingt)");
            t.Check(!earned.Contains(Achievements.Emperor) && !earned.Contains("masochiste"), "…ni l'Empereur ni ceux qui manquent");
            var already = new List<string> { "ne-quelque-part" };
            t.Check(!Achievements.Earned(facts, already).Contains("ne-quelque-part"), "un succès acquis n'est pas regagné");
        }

        private static void BookComplete(Harness t)
        {
            var project = Project.CreateNew();
            project.Author = "Rémi";
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Roman", Book = new BookInfo() };
            book.Children.Add(Text("I", "done", "un"));
            t.Check(!Achievements.IsBookComplete(project, book), "sans liminaire, TdM, gabarit ni métadonnées : incomplet");
            var extra = Text("Préface", "draft", "p"); Chaptering.Legacy(null).ApplyTo(extra);
            var toc = Text("Sommaire", "draft", ""); toc.IsToc = true;
            book.Children.Add(extra);
            book.Children.Add(toc);
            book.Children.Add(new BinderItem { Kind = ItemKind.PageTemplate, Title = "Gabarit" });
            var info = book.Book;
            info.Isbn = "978"; info.Publisher = "Éd."; info.Year = "2026"; info.Genre = "Fantasy"; info.Audience = "Adultes";
            info.Themes.Add("famille"); info.Pitch = "Accroche"; info.BackCover = "Quatrième";
            t.Check(Achievements.IsBookComplete(project, book), "tout rempli : complet (auteur du projet)");
            book.Children.Add(Text("II", "draft", "deux"));
            t.Check(!Achievements.IsBookComplete(project, book), "un écrit non terminé : incomplet");
        }

        private static void Minimalist(Harness t)
        {
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Sobre", Book = new BookInfo() };
            book.Children.Add(Text("I", null, "un"));
            t.Check(Achievements.IsMinimalist(book), "ni couleur, ni objectif, ni état : minimaliste");
            book.Children[0].Status = "draft";
            t.Check(!Achievements.IsMinimalist(book), "un état posé : non");
            book.Children[0].Status = null;
            book.Children[0].CardColor = "#FF0000";
            t.Check(!Achievements.IsMinimalist(book), "une couleur de carte : non");
            book.Children[0].CardColor = null;
            book.Book.ChapterGoal = 3;
            t.Check(!Achievements.IsMinimalist(book), "un objectif de chapitres : non");
        }

        private static void Tiers(Harness t)
        {
            var facts = new AchievementFacts { FinishedBookParts = -1 };
            var four = new List<string> { "yolo", "gen-zer", "profiler", "et-d-un" };
            t.Equal(0, Achievements.Earned(facts, four).Count, "quatre acquis : aucun palier");
            four.Add("sanderson");
            var earned = Achievements.Earned(facts, four);
            t.Check(earned.Count == 1 && earned[0] == "petit-nerd", "cinq acquis : Petit nerd");
            var nineteen = new List<string>();
            foreach (var achievement in Achievements.All)
                if (!Achievements.IsTier(achievement.Id) && nineteen.Count < 19) nineteen.Add(achievement.Id);
            earned = Achievements.Earned(facts, nineteen);
            t.Check(earned.Contains("petit-nerd") && earned.Contains("poisson-panerd") && !earned.Contains("nerdinator"),
                "dix-neuf acquis + Petit nerd = vingt : Poisson panerd tombe dans la foulée");
            var all = new List<string>();
            foreach (var achievement in Achievements.All)
                if (achievement.Id != Achievements.Emperor) all.Add(achievement.Id);
            earned = Achievements.Earned(facts, all);
            t.Check(earned.Count == 1 && earned[0] == Achievements.Emperor, "tous les autres acquis : l'Empereur");
            all.Remove(Achievements.Yolo);
            t.Equal(0, Achievements.Earned(facts, all).Count, "il manque Yolo (événement) : pas d'Empereur");
        }

        /// <summary>« S'offrir un monde » : les onze conditions, une à une.</summary>
        private static void WorldOffered(Harness t)
        {
            var world = Achievements.Find(Achievements.World);
            t.Check(world != null && world.Secret && world.Name == "S'offrir un monde" && world.Reward == Achievements.SkinReward && world.UnlocksSkin == Skins.MuseumAscent, "« S'offrir un monde » est un succès secret qui débloque « Ascension »");
            var project = AchievementFixture.Build();
            var book = AchievementFixture.Find(project, "Livre complet (à publier en PDF)");
            var bare = new Achievements.WorldCheck();
            var all = Achievements.WorldMissing(project, book, bare);
            t.Check(all.Contains("être en mode Cinglé·e") && all.Count >= 5, "un livre ordinaire, hors du mode Cinglé·e, est loin du compte (" + all.Count + " conditions manquent)");
            // On remplit tout, puis on retire une condition à la fois.
            var good = new Achievements.WorldCheck { Everything = true, Pages = 151, ChecklistProblems = 0, SpellingLeft = 0, LexiconEntries = 30 };
            book.ImageId = project.AddImage(new byte[] { 1, 2, 3 }, ".png");
            var story = new List<BinderItem>();
            foreach (var item in book.Children) if (item.Kind == ItemKind.Text && item.IsStory) story.Add(item);
            var names = new System.Text.StringBuilder();
            for (var i = 1; i <= 15; i++) names.Append("Personnage ").Append(i).Append(" entre. ");
            if (story.Count > 0) story[0].Document = TextDocument.FromPlainText(story[0].Document.ToPlainText() + " " + names);
            if (project.TimeSystems.Count == 0) project.TimeSystems.Add(TimeSystem.Gregorian());
            if (project.Worlds.Count == 0) project.Worlds.Add(new World());
            var frieze = new BinderItem { Kind = ItemKind.Timeline, Title = "Frise", Timeline = new TimelineInfo { SystemId = project.TimeSystems[0].Id } };
            frieze.Timeline.Events.Add(new TimelineEvent { Title = "Le livre", Start = new TimePoint(1200), End = new TimePoint(1203), LinkKind = "book", LinkId = book.Id });
            project.Category(Project.KeyTimelines).Children.Add(frieze);
            var left = Achievements.WorldMissing(project, book, good);
            t.Check(left.Count == 0, "toutes les conditions remplies : rien ne manque" + (left.Count > 0 ? " — reste : " + string.Join(" ; ", left.ToArray()) : ""));
            t.Check(Achievements.CharactersNamedIn(project, book) >= 15 && Achievements.BookSpanOnTimeline(project, book), "…quinze personnages fichés y sont nommés, et sa durée est posée sur une frise");
            Func<Action<Achievements.WorldCheck>, List<string>> with = delegate(Action<Achievements.WorldCheck> change)
            {
                var check = new Achievements.WorldCheck { Everything = true, Pages = 151, ChecklistProblems = 0, SpellingLeft = 0, LexiconEntries = 30 };
                change(check);
                return Achievements.WorldMissing(project, book, check);
            };
            t.Check(with(delegate(Achievements.WorldCheck c) { c.Everything = false; }).Count == 1, "hors du mode Cinglé·e : une condition manque");
            t.Check(with(delegate(Achievements.WorldCheck c) { c.Pages = 150; }).Count == 1, "150 pages tout rond ne suffisent pas (« dépassant »)");
            t.Check(with(delegate(Achievements.WorldCheck c) { c.ChecklistProblems = 1; }).Count == 1, "une ligne de la check-list pas au vert : non");
            t.Check(with(delegate(Achievements.WorldCheck c) { c.SpellingLeft = 1; }).Count == 1, "une faute d'orthographe restante : non");
            t.Check(with(delegate(Achievements.WorldCheck c) { c.LexiconEntries = 29; }).Count == 1, "29 entrées au dictionnaire : non");
            frieze.Timeline.Events[0].End = null;
            t.Check(Achievements.WorldMissing(project, book, good).Count == 1, "une brique ponctuelle n'est pas une durée");
            frieze.Timeline.Events[0].End = new TimePoint(1203);
            frieze.Timeline.Events[0].LinkId = "ailleurs";
            t.Check(Achievements.WorldMissing(project, book, good).Count == 1, "une durée liée à autre chose que le livre ne compte pas");
            frieze.Timeline.Events[0].LinkId = book.Id;
            var cover = book.ImageId;
            book.ImageId = null;
            t.Check(Achievements.WorldMissing(project, book, good).Count == 1, "sans couverture : non");
            book.ImageId = cover;
            var isbn = book.Book.Isbn;
            book.Book.Isbn = "";
            t.Check(Achievements.WorldMissing(project, book, good).Count == 1, "un champ d'édition vide : non");
            book.Book.Isbn = isbn;
            if (story.Count > 0)
            {
                story[0].Status = "beta";
                t.Check(Achievements.WorldMissing(project, book, good).Count == 1, "un chapitre pas terminé : non");
                story[0].Status = "done";
            }
            project.Worlds.Clear();
            t.Check(Achievements.WorldMissing(project, book, good).Count == 1, "sans monde : non");
        }

        private static void BlankPage(Harness t)
        {
            var project = Project.CreateNew();
            var writings = project.Category(Project.KeyWritings);
            writings.Children.Clear();
            var blank = Text("Vierge", null, "");
            var written = Text("Écrit", null, "des mots");
            writings.Children.Add(blank);
            writings.Children.Add(written);
            project.RelinkParents();
            var since = new Dictionary<string, string>();
            var day = new DateTime(2026, 9, 12);
            var facts = Achievements.Gather(project, null, null, since, day);
            t.Check(since.ContainsKey(blank.Id) && since[blank.Id] == "2026-09-12" && !since.ContainsKey(written.Id), "l'écrit vierge est daté, l'autre non");
            t.Check(!facts.BlankSevenDays, "le jour même : rien");
            facts = Achievements.Gather(project, null, null, since, day.AddDays(6));
            t.Check(!facts.BlankSevenDays, "six jours : pas encore");
            facts = Achievements.Gather(project, null, null, since, day.AddDays(7));
            t.Check(facts.BlankSevenDays, "sept jours vierge : page blanche");
            blank.Document = TextDocument.FromPlainText("enfin");
            facts = Achievements.Gather(project, null, null, since, day.AddDays(8));
            t.Check(!facts.BlankSevenDays && !since.ContainsKey(blank.Id), "écrit : sort du suivi");
            since["fantome"] = "2026-01-01";
            Achievements.Gather(project, null, null, since, day);
            t.Check(!since.ContainsKey("fantome"), "un id disparu est purgé");
        }

        private static void UsageStreak(Harness t)
        {
            var savedDay = AppSettings.UsageLastDay;
            var savedStreak = AppSettings.UsageStreak;
            try
            {
                AppSettings.UsageLastDay = null;
                AppSettings.UsageStreak = 0;
                var day = new DateTime(2026, 9, 12, 10, 0, 0);
                AppSettings.NoteUsage(day);
                t.Equal(1, AppSettings.UsageStreak, "premier jour : série de un");
                AppSettings.NoteUsage(day.AddHours(5));
                t.Equal(1, AppSettings.UsageStreak, "le même jour ne compte pas deux fois");
                AppSettings.NoteUsage(day.AddDays(1));
                t.Equal(2, AppSettings.UsageStreak, "le lendemain prolonge");
                AppSettings.NoteUsage(day.AddDays(3));
                t.Equal(1, AppSettings.UsageStreak, "un jour sauté : la série repart");
            }
            finally
            {
                AppSettings.UsageLastDay = savedDay;
                AppSettings.UsageStreak = savedStreak;
            }
        }
    }
}
