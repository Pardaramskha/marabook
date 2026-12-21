using System;
using System.Collections.Generic;
using System.Globalization;

namespace Marabook.Model
{
    /// <summary>Un succès (12/09/2026) : identité stable (le nom de fichier
    /// de son image, assets/achievements/&lt;Id&gt;.png), nom, description.
    /// Les succès sont GLOBAUX à l'utilisateur (settings.json), à la manière
    /// de Steam : une condition remplie une fois reste acquise.</summary>
    public class Achievement
    {
        public string Id, Name, Description;
        public string ModuleId; // succès apporté par un module (DLC) : son image vit dans son dossier
        public bool Secret;     // un succès SECRET (31/10) : le nom se voit, la description seulement une fois obtenu
        /// <summary>Ce que le succès DÉBLOQUE (25/11/2026, Rémi) : une ligne en gras sous sa description
        /// (« Vous avez débloqué un skin Marabook ! »), et le skin qu'il ouvre (Skins.UnlockedBy).</summary>
        public string Reward, UnlocksSkin;

        public Achievement(string id, string name, string description)
        {
            Id = id;
            Name = name;
            Description = description;
        }
    }

    /// <summary>Les faits mesurés sur lesquels les conditions se lisent —
    /// remplis par Achievements.Gather (projet) et par la fenêtre (réglages,
    /// taille du fichier, pages, temps). Un modèle pur, testable.</summary>
    public class AchievementFacts
    {
        public int TotalWords;         // journal : mots nets consignés
        public int MaxDayWords;        // journal : meilleur jour
        public int Books;
        public int DoneTexts;          // écrits « terminé »
        public bool BetaBook;          // quota de chapitres rempli, tous « bêta »
        public int FinishedBookParts;  // parties du livre fini qui en a le plus
        public int ResearchItems;      // éléments sous Recherche
        public int MaxBookPages;
        public int Plans;
        public int MaxPlanColumns, MaxPlanBricks;
        public bool BlankSevenDays;    // un écrit vierge depuis sept jours
        public int MaxAnnotations;     // sur un seul écrit
        public int MaxFootnotes;       // sur un seul écrit
        public bool AllProofOptions;   // orthographe + grammaire + typographie + style
        public int MaxDocPages;
        public int LexiconEntries;     // projet + tous les projets
        public int CharacterSheets;    // fiches d'une catégorie « Personnage »
        public int Sheets;             // toutes catégories
        public int SheetCategories;
        public int MaxGenealogy;       // fiches liées dans un arbre
        public bool FullSheet;         // une fiche de plus de 50 champs, tous remplis
        public bool GodComplex;        // une fiche personnage au nom de l'auteur
        public int TimeSystems;        // les temporalités du projet (2.0.0, 21/12)
        public int TimelineCount;      // les frises, hors corbeille
        public int OwnEvents;          // les événements posés à la main sur les frises : ni naissances ni décès
        public bool CustomWeekDays;    // une temporalité aux jours de la semaine renommés ou recomptés
        public bool LongOriginalTimeline; // une frise d'une temporalité originale, sur plus de dix mille ans
        public bool PlanMatchesBook;      // un plan relié à un livre : autant de colonnes que de chapitres prévus
        public bool FinishedBookWithoutTen; // un livre fini où dix personnages fichés n'apparaissent pas
        public int PermanentlyDeleted; // compteur global (corbeille vidée)
        public int MaxFolderDepth;     // dossiers imbriqués, livres exclus
        public int ShortcutsChanged;   // raccourcis réattribués
        public bool AccentChanged;
        public int UsageStreak;        // jours consécutifs d'ouverture
        public int Pinned;
        public long PlotBytes;         // dernier enregistrement
        public double DirtyHours;      // heures depuis la dernière sauvegarde manuelle, projet modifié
        public int MaxSnapshots;       // sur un seul écrit
        public bool BookWithImage;
        public int MaxTemplatesApplied; // gabarits distincts appliqués dans un livre (≥ 4 créés)
        public HashSet<string> ModuleHolds; // succès de modules (DLC) dont la règle tient (Modules.Holding)
        public bool OddBook;           // format hors défaut ET fond perdu différent
        public int WordsAtMaxZoom;     // mots écrits à 300 %
        public double OpenHours;       // heures depuis le lancement
        public int WordsInCalm;        // mots écrits en mode calme
    }

    public static class Achievements
    {
        // Les paliers : ils se comptent sur les autres succès.
        public const string Emperor = "empereur-des-nerds";
        // Succès à ÉVÉNEMENT : la fenêtre les débloque au moment du geste,
        // aucune condition mesurable ne les porte.
        public const string FirstProject = "belle-aventure";
        public const string Completionist = "completionniste";
        public const string GenZ = "gen-zer";
        public const string DeepClean = "nettoyage-en-profondeur";
        public const string Blunder = "ooh-la-boulette";
        public const string Yolo = "yolo";
        public const string Minimalist = "minimaliste";
        public const string Cretin = "cretin-des-alpes";
        public const string About = "enfin-quelqu-un";
        public const string OldSchool = "a-l-ancienne";
        public const string Tutorial = "tour-du-proprio"; // le tutoriel terminé (1.1.0, 29/10) — débloqué au retour à l'accueil
        // Les succès SECRETS (31/10, Rémi) : à part, sous les autres, le nom
        // affiché mais pas la description tant qu'ils ne sont pas obtenus ;
        // hors du compte et des paliers (All ne les contient pas).
        public const string Curious = "il-suffit-d-etre-curieux"; // se gagne OU se perd au clic sur sa ligne
        public const string GodComplex = "complexe-de-dieu"; // le nom d'auteur des Préférences est celui de l'auteur de Marabook (1/11 — merci Orteil)
        // « Doppelgänger » (01/12/2026, Rémi) : le succès CLASSIQUE d'une fiche au nom de l'auteur portait le nom ET
        // l'identifiant du secret — l'un débloquait l'autre. Il a désormais les siens ; AppSettings trie les anciens.
        public const string Doppelganger = "doppleganger";
        public static readonly Achievement[] Secrets =
        {
            new Achievement(Curious, "Il suffit d'être curieux", "Cliquez sur ce succès. C'est pas si difficile, hein ?") { Secret = true },
            new Achievement(GodComplex, "Complexe de Dieu", "Ah, vous vous croyez malins, hein ?") { Secret = true },
            // Passé chez les secrets (26/11/2026, Rémi) : il est facile de le rater — il ne compte donc plus dans le total ni les paliers.
            new Achievement(Cretin, "Crétin des alpes", "Recherchez une fiche alors que vous n'en avez pas encore créée.") { Secret = true },
            // Les trois succès qui DÉBLOQUENT un skin de la série « Museum » (25/11/2026, Rémi).
            new Achievement(FireKeeper, "Gardien du Feu", "Créez une frise avec une temporalité originale s'étendant sur plus de dix mille ans.") { Secret = true, Reward = SkinReward, UnlocksSkin = Skins.MuseumFire },
            new Achievement(WhiteWood, "Faiseur de Bois Blanc", "Vous avez créé un plan lié à un livre comprenant autant de colonnes que votre livre a de chapitres prévus.") { Secret = true, Reward = SkinReward, UnlocksSkin = Skins.MuseumWood },
            new Achievement(Sworn, "Assermenté", "Vous venez de terminer un livre, et au moins dix personnages déjà fichés n'y sont pas apparus. Ce n'est que le début.") { Secret = true, Reward = SkinReward, UnlocksSkin = Skins.MuseumOath },
            // LE DERNIER (26/11/2026, Rémi) : il débloque « Ascension ». Il ne se mesure pas au fil de l'eau : la
            // fenêtre le donne à l'export du livre qui remplit toutes ses conditions (WorldMissing).
            new Achievement(World, "S'offrir un monde", "Vous avez réussi à aller plus loin que bien des gens") { Secret = true, Reward = SkinReward, UnlocksSkin = Skins.MuseumAscent }
        };

        public const string World = "s-offrir-un-monde";
        /// <summary>Les seuils de « S'offrir un monde » : pages du livre (strictement plus), personnages nommés, entrées du dictionnaire.</summary>
        public const int WorldPages = 150, WorldCharacters = 15, WorldLexicon = 30;

        /// <summary>Ce que la fenêtre mesure pour « S'offrir un monde », et que le modèle ne sait pas mesurer seul.</summary>
        public sealed class WorldCheck
        {
            public bool Everything;       // le profil « Cinglé·e »
            public int Pages;             // les pages du livre entier
            public int ChecklistProblems; // les lignes de la check-list d'édition qui ne sont pas au vert
            public int SpellingLeft;      // les mots encore inconnus dans tout le livre (ni corrigés, ni appris, ni ignorés)
            public int LexiconEntries;    // les entrées personnalisées du dictionnaire (projet et global)
        }

        /// <summary>« S'OFFRIR UN MONDE » : ce qui MANQUE encore à ce livre, en clair (liste vide = toutes les
        /// conditions sont remplies). Onze conditions, qui prennent toute l'application :
        /// le profil Cinglé·e ; tout le livre terminé ; ses informations d'édition et commerciales remplies ;
        /// une couverture ; la check-list d'édition au vert ; des pages liminaires et plus de 150 pages ;
        /// au moins 15 personnages fichés nommés dans le livre ; au moins 30 entrées au dictionnaire ; plus une
        /// faute d'orthographe ; une temporalité, un monde et une frise ; et, sur une frise, la durée du livre.</summary>
        public static List<string> WorldMissing(Project project, BinderItem book, WorldCheck check)
        {
            var missing = new List<string>();
            if (project == null || book == null || book.Kind != ItemKind.Book || book.Book == null || check == null) { missing.Add("un livre"); return missing; }
            if (!check.Everything) missing.Add("être en mode Cinglé·e");
            int texts = 0, notDone = 0, extras = 0;
            foreach (var item in Descendants(book))
            {
                if (item.Kind != ItemKind.Text) continue;
                if (!item.IsStory) { extras++; continue; }
                texts++;
                if (item.Status != "done") notDone++;
            }
            if (texts == 0 || notDone > 0) missing.Add("tout le contenu du livre marqué comme terminé");
            var info = book.Book;
            var author = Filled(info.AuthorOverride) || Filled(project.Author);
            if (!(author && Filled(info.Isbn) && Filled(info.Publisher) && Filled(info.Year) && Filled(info.Genre) && Filled(info.Audience)
                && info.Themes.Count > 0 && Filled(info.Pitch) && Filled(info.BackCover)))
                missing.Add("toutes les informations d'édition et commerciales du livre");
            if (book.ImageId == null || project.FindImage(book.ImageId) == null) missing.Add("une couverture importée pour le livre");
            if (check.ChecklistProblems > 0) missing.Add("toute la check-list d'édition au vert");
            if (extras == 0 || check.Pages <= WorldPages) missing.Add("des pages liminaires et plus de " + WorldPages + " pages");
            if (CharactersNamedIn(project, book) < WorldCharacters) missing.Add("au moins " + WorldCharacters + " personnages fichés nommés dans le livre");
            if (check.LexiconEntries < WorldLexicon) missing.Add("au moins " + WorldLexicon + " entrées personnalisées au dictionnaire");
            if (check.SpellingLeft > 0) missing.Add("plus aucune erreur d'orthographe dans tout le livre");
            if (project.TimeSystems.Count == 0 || project.Worlds.Count == 0 || Timelines.All(project).Count == 0) missing.Add("une temporalité, un monde et une frise");
            if (!BookSpanOnTimeline(project, book)) missing.Add("la durée du livre posée sur une frise, liée au livre");
            return missing;
        }

        /// <summary>Les personnages fichés (hors Corbeille) dont un nom apparaît dans les écrits du livre.</summary>
        public static int CharactersNamedIn(Project project, BinderItem book)
        {
            if (project == null || book == null) return 0;
            var text = new System.Text.StringBuilder();
            foreach (var item in Descendants(book))
                if (item.Kind == ItemKind.Text && item.Document != null) text.Append(item.Document.ToPlainText()).Append('\n');
            var whole = text.ToString();
            var named = 0;
            foreach (var sheet in project.AllItems())
            {
                if (sheet.Kind != ItemKind.Sheet || sheet.IsCategory) continue;
                var root = sheet.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                var category = project.TopSheetCategoryOf(sheet);
                if (category == null || !IsCharacterCategory(category.Name)) continue;
                var names = Presence.NamesOf(sheet, project.TemplateOf(sheet));
                if (names.Count > 0 && Presence.CountIn(whole, names) > 0) named++;
            }
            return named;
        }

        /// <summary>Vrai quand une frise porte une brique SUR LA DURÉE (un début et une fin) liée à ce livre.</summary>
        public static bool BookSpanOnTimeline(Project project, BinderItem book)
        {
            if (project == null || book == null) return false;
            foreach (var timeline in Timelines.All(project))
            {
                if (timeline.Timeline == null) continue;
                foreach (var entry in timeline.Timeline.Events)
                {
                    if (entry == null || !entry.IsSpan || entry.IsPending) continue;
                    foreach (var link in Timelines.LinksOf(entry)) if (link.Id == book.Id) return true;
                }
            }
            return false;
        }

        public const string FireKeeper = "gardien-du-feu", WhiteWood = "faiseur-de-bois-blanc", Sworn = "assermente";
        public const string SkinReward = "Vous avez débloqué un skin Marabook !";
        /// <summary>Une frise « s'étend sur plus de dix mille ans » au-delà de ce nombre d'années.</summary>
        public const long FireKeeperYears = 10000;
        /// <summary>…et « Assermenté » veut au moins ce nombre de personnages fichés absents du livre fini.</summary>
        public const int SwornAbsent = 10;

        /// <summary>Les succès SECRETS à condition mesurable (les trois qui débloquent un skin) dont la
        /// condition tient et qui manquent encore. Les autres secrets se gagnent par un geste.</summary>
        public static List<string> SecretsEarned(AchievementFacts facts, ICollection<string> unlocked)
        {
            var earned = new List<string>();
            foreach (var id in new[] { FireKeeper, WhiteWood, Sworn })
                if (!unlocked.Contains(id) && Holds(id, facts)) earned.Add(id);
            return earned;
        }

        /// <summary>« Complexe de Dieu » : ce nom d'auteur, accents et casse pliés.</summary>
        public static bool IsGodName(string author)
        {
            return string.Equals(Correction.FrenchTokenizer.Fold((author ?? "").Trim()), Correction.FrenchTokenizer.Fold("Rémi Escamilla"), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Les succès de Marabook, puis ceux des modules installés
        /// (DLC, 22/09) intercalés AVANT les paliers de fin (« Obtenez cinq
        /// succès… ») — l'Empereur les exige aussi.</summary>
        public static Achievement[] All
        {
            get
            {
                if (_all == null)
                {
                    var list = new List<Achievement>();
                    var placed = false; // une seule fois, avant le PREMIER palier (« Petit nerd »)
                    foreach (var achievement in Builtin)
                    {
                        if (!placed && IsTier(achievement.Id)) { AddModules(list); placed = true; }
                        list.Add(achievement);
                    }
                    if (!placed) AddModules(list); // sans palier (impossible) : en queue
                    _all = list.ToArray();
                }
                return _all;
            }
        }

        private static Achievement[] _all;
        private static List<Achievement> _module = new List<Achievement>();

        /// <summary>Les succès de module, chacun une fois : un identifiant déjà
        /// pris (par Marabook ou par un autre module) est ignoré.</summary>
        private static void AddModules(List<Achievement> list)
        {
            foreach (var extra in _module)
            {
                var taken = false;
                foreach (var known in list) if (known.Id == extra.Id) { taken = true; break; }
                if (!taken) list.Add(extra);
            }
        }

        /// <summary>Les succès obtenus qui existent encore : ceux d'un module
        /// retiré restent dans les réglages (il peut revenir) mais ne comptent
        /// plus — ni dans le compteur, ni pour les paliers.</summary>
        public static int CountKnown(ICollection<string> unlocked)
        {
            var count = 0;
            foreach (var achievement in All) if (unlocked.Contains(achievement.Id)) count++;
            return count;
        }

        /// <summary>Les modules (ré)installés : leurs succès remplacent les précédents.</summary>
        public static void SetModuleAchievements(List<Achievement> achievements)
        {
            _module = achievements ?? new List<Achievement>();
            _all = null;
        }

        public static readonly Achievement[] Builtin =
        {
            new Achievement(FirstProject, "Le début d'une belle aventure", "Créez votre premier projet."),
            new Achievement(Tutorial, "Tour du proprio", "Terminez le tutoriel."),

            new Achievement("ne-quelque-part", "Être né quelque part", "Écrivez votre premier mot."),
            new Achievement("clavier-chaud", "Faites chauffer le clavier", "Écrivez 5 000 mots."),
            new Achievement("canal-carpien", "Attention au canal carpien", "Écrivez 150 000 mots."),
            new Achievement("mitrailleur", "Mitrailleur", "Écrivez 500 000 mots."),
            new Achievement("toucher-de-l-herbe", "Et sinon, vous touchez de l'herbe ?", "Écrivez 1 000 000 de mots."),
            new Achievement("time-to-stop", "It's time to stop, okay ?", "Écrivez 10 000 000 de mots."),
            new Achievement("dans-deux-mois", "Promis, il sera fini dans deux mois", "Créez votre premier fichier livre."),
            new Achievement("et-d-un", "Et d'un !", "Estampillez votre premier écrit comme « terminé »."),
            new Achievement("check-check-check", "Check check check", "Estampillez votre vingtième chapitre comme « terminé »."),
            new Achievement("overachiever", "Overachiever", "Estampillez votre centième document comme « terminé »."),
            new Achievement("gros-beta", "Gros bêta", "Ayez un livre avec votre quota de chapitres rempli, chaque chapitre estampillé « bêta »."),
            new Achievement("deux-heures-max", "Non mais ça se lit en deux heures max, promis !", "Atteignez 1 000 pages de texte sur un seul livre."),
            new Achievement("flashbacks-philo", "Flashbacks de la philo", "Votre livre terminé contient trois parties."),
            new Achievement("debut-de-la-fin", "Le début de la fin", "Finissez votre premier livre : tous les documents marqués comme terminés, 150 000 signes au moins."),
            new Achievement(Completionist, "Complétionniste", "Créez un PDF d'un livre fini à 100 % : pages liminaires, sommaire, ISBN, gabarits, informations d'auteur, métadonnées et édition du livre remplies, tous les documents marqués terminés."),
            new Achievement(GenZ, "Gen Zer", "Créez un EPUB pour économiser du papier."),

            new Achievement("chercheur-debutant", "Chercheur débutant", "Épinglez votre premier élément dans le tableau de recherche."),
            new Achievement("c-est-simple", "Je vous jure c'est simple !", "Épinglez votre trentième élément sur le tableau de recherche."),

            new Achievement("cartographieur", "Cartographieur", "Créez votre premier plan."),
            new Achievement("psychorigide", "Psychorigide", "Créez un plan avec au moins 30 colonnes ou 100 briques."),

            // Les frises et les temporalités (2.0.0, 21/12, Rémi).
            new Achievement("reste-bien-propre", "Reste bien propre", "Créez un système temporel et une frise chronologique."),
            new Achievement("archeos", "Les archéo n'ont qu'à bien se tenir", "Créez plus de vingt événements chronologiques qui ne soient pas des naissances ou des décès."),
            new Achievement("multiverse-of-madness", "Multiverse of madness", "Créez cinq systèmes temporels différents."),
            new Achievement("mister-frises", "Mister frises", "Créez cinq frises."),
            new Achievement("weekend-man", "Weekend-man", "Créez des jours personnalisés pour votre système temporel."),

            new Achievement("page-blanche", "Page blanche", "Créez un document et gardez-le vierge pendant au moins sept jours consécutifs."),
            new Achievement("fouille-merde", "Fouille-merde", "Créez plus de 100 annotations sur un seul document."),
            new Achievement("probleme-de-worldbuilding", "Peut-être un problème de worldbuilding", "Ayez plus de vingt notes de bas de page sur un seul document."),
            new Achievement(DeepClean, "Nettoyage en profondeur", "Sur un document avec plus de cent erreurs orthographiques, corrigez-en l'entièreté."),
            new Achievement("sur-stimulation", "Sur-stimulation", "Activez toutes les options de soulignage du correcteur simultanément."),
            new Achievement("aristote", "Ça va Aristote ?", "Un document dépasse les cent pages. Psychopathe."),

            new Achievement("archiviste-debutant", "Archiviste débutant", "Créez votre première entrée du dictionnaire."),
            new Achievement("academicien", "Académicien", "Créez votre cinquantième entrée dans le dictionnaire."),
            new Achievement("tolkienniste", "Tolkienniste", "Créez votre deux-centième entrée dans le dictionnaire."),

            new Achievement("profiler", "Profiler", "Créez une fiche de personnage."),
            new Achievement("liberticide", "Liberticide", "Créez votre trentième fiche de personnage."),
            new Achievement("fier-parent", "Fier parent", "Créez votre centième fiche de personnage."),
            new Achievement("une-vie-a-peindre", "Une vie à peindre", "Ayez plus de dix fiches dont aucune de personnage."),
            new Achievement("pas-de-petit-detail", "Y'a pas de petit détail", "Créez votre centième fiche, toutes catégories confondues."),
            new Achievement("maitre-planificateur", "Maître planificateur", "Totalisez six plans et au moins cent fiches, toutes catégories confondues."),
            new Achievement("genealogiste", "Généalogiste", "Dans les fiches de personnages, atteignez un arbre généalogique à plus de vingt personnages ayant chacun·e leur fiche."),
            new Achievement("jamais-content", "Jamais content", "Créez dix catégories de fiches."),
            new Achievement("toujours-plus", "Toujours plus !", "Remplissez intégralement une fiche qui contient plus de 50 champs au total."),
            new Achievement(Doppelganger, "Doppelgänger", "Créez une fiche personnage qui porte le même nom que l'auteur d'un document ou d'un livre."),

            new Achievement("terre-brulee", "Terre brûlée", "Supprimez définitivement un élément."),
            new Achievement("masochiste", "Masochiste", "Supprimez définitivement votre vingtième élément."),
            new Achievement(Blunder, "Ooh la boulette !", "Envoyez à la corbeille un livre contenant au moins cinq chapitres. Vous pouvez toujours l'annuler, pleurez pas !"),

            new Achievement("chirurgien", "Chirurgien de l'écriture", "Atteignez une arborescence d'au moins trois sous-dossiers (livres exclus)."),

            new Achievement("picky-eater", "Picky eater", "Changez l'attribution de dix raccourcis."),
            new Achievement("pimp-my-write", "Pimp my write", "Changez la couleur d'accent de l'app. Elle est belle, eh ?"),

            new Achievement("speedrunner", "Speedrunner", "Écrivez 20 000 mots en l'espace de 24 heures."),
            new Achievement("autre-addiction", "Une autre forme d'addiction", "Utilisez le logiciel pendant 31 jours consécutifs."),

            new Achievement("accessible", "Le tout c'est que ce soit accessible !", "Épinglez dix éléments ou plus à l'écran d'accueil."),

            new Achievement("damn-boi", "Damn boi, he thicc!", "Votre fichier .plot dépasse le giga de poids."),
            new Achievement("vivre-dangereusement", "Vivre dangereusement", "Passez plus de deux heures d'écriture sans sauvegarder manuellement votre fichier."),

            new Achievement(Yolo, "Yolo", "Cliquez sur « Tout remplacer » sur une recherche qui a plus de cent occurrences. Ça se verra bien à la relecture, pas vrai ?"),

            new Achievement("incertitude", "Incertitude", "Cumulez dix versions différentes d'un seul écrit."),

            new Achievement("illustrateur", "Illustrateur", "Attachez une image à un livre. Il est mieux comme ça, hein ?"),
            new Achievement("pointilliste", "Pointilliste", "Sur un seul livre, créez et appliquez au moins quatre gabarits."),
            new Achievement("sniffeur-de-papier", "Sniffeur de papier", "Créez un livre hors-format de marges et de taille avec un fond perdu différent de celui par défaut. L'originalité a du bon."),

            new Achievement("sanderson", "Sanderson serait fier", "Ayez plus de cinq livres dans un seul projet."),

            new Achievement("besoin-de-lunettes", "Besoin de lunettes ?", "Écrivez cent mots avec un zoom de 300 %."),
            new Achievement(Minimalist, "Minimaliste", "Exportez un livre sans avoir utilisé de couleur personnalisée pour les fichiers, d'objectif de chapitre ni d'état de finition des documents."),
            new Achievement("pensez-a-vous-etirer", "Pensez à vous étirer", "Gardez l'application ouverte pendant plus de 8 heures consécutives."),
            new Achievement(About, "Enfin quelqu'un qui en a quelque chose à faire !", "Cliquez sur « À propos de Marabook »."),
            new Achievement("inner-peace", "Inner peace", "Écrivez 5 000 mots en mode calme."),
            new Achievement(OldSchool, "À l'ancienne", "Imprimez un document depuis Marabook."),

            new Achievement("petit-nerd", "Petit nerd", "Obtenez cinq succès."),
            new Achievement("poisson-panerd", "Poisson panerd", "Obtenez vingt succès."),
            new Achievement("nerdinator", "Nerdinator", "Obtenez cinquante succès."),
            new Achievement(Emperor, "Empereur des nerds", "Obtenez tous les succès."),
        };

        /// <summary>Anciens identifiants (première liste du 12/09) → nouveaux,
        /// pour les réglages déjà écrits.</summary>
        public static readonly Dictionary<string, string> RenamedIds = new Dictionary<string, string>
        {
            { "roi-des-nerds", Emperor },
            { "c-est-pour-ca-la-pile", "aristote" },
            { "pensez-a-sauvegarder", "damn-boi" },
        };

        public static Achievement Find(string id)
        {
            foreach (var achievement in All)
                if (achievement.Id == id) return achievement;
            foreach (var achievement in Secrets)
                if (achievement.Id == id) return achievement;
            return null;
        }

        public static bool IsTier(string id)
        {
            return id == "petit-nerd" || id == "poisson-panerd" || id == "nerdinator" || id == Emperor;
        }

        /// <summary>La condition mesurable d'un succès ; false pour les succès
        /// à événement et pour les paliers (traités à part).</summary>
        public static bool Holds(string id, AchievementFacts f)
        {
            switch (id)
            {
                case "ne-quelque-part": return f.TotalWords >= 1;
                case "clavier-chaud": return f.TotalWords >= 5000;
                case "canal-carpien": return f.TotalWords >= 150000;
                case "mitrailleur": return f.TotalWords >= 500000;
                case "toucher-de-l-herbe": return f.TotalWords >= 1000000;
                case "time-to-stop": return f.TotalWords >= 10000000;
                case "dans-deux-mois": return f.Books >= 1;
                case "et-d-un": return f.DoneTexts >= 1;
                case "check-check-check": return f.DoneTexts >= 20;
                case "overachiever": return f.DoneTexts >= 100;
                case "gros-beta": return f.BetaBook;
                case "deux-heures-max": return f.MaxBookPages >= 1000;
                case "flashbacks-philo": return f.FinishedBookParts >= 3;
                case "debut-de-la-fin": return FinishedBook(f);
                case "chercheur-debutant": return f.ResearchItems >= 1;
                case "c-est-simple": return f.ResearchItems >= 30;
                case "cartographieur": return f.Plans >= 1;
                case "psychorigide": return f.MaxPlanColumns >= 30 || f.MaxPlanBricks >= 100;
                case "reste-bien-propre": return f.TimeSystems >= 1 && f.TimelineCount >= 1;
                case "archeos": return f.OwnEvents > 20;
                case "multiverse-of-madness": return f.TimeSystems >= 5;
                case "mister-frises": return f.TimelineCount >= 5;
                case "weekend-man": return f.CustomWeekDays;
                case "page-blanche": return f.BlankSevenDays;
                case "fouille-merde": return f.MaxAnnotations > 100;
                case "probleme-de-worldbuilding": return f.MaxFootnotes > 20;
                case "sur-stimulation": return f.AllProofOptions;
                case "aristote": return f.MaxDocPages > 100;
                case "archiviste-debutant": return f.LexiconEntries >= 1;
                case "academicien": return f.LexiconEntries >= 50;
                case "tolkienniste": return f.LexiconEntries >= 200;
                case "profiler": return f.CharacterSheets >= 1;
                case "liberticide": return f.CharacterSheets >= 30;
                case "fier-parent": return f.CharacterSheets >= 100;
                case "une-vie-a-peindre": return f.Sheets > 10 && f.CharacterSheets == 0;
                case "pas-de-petit-detail": return f.Sheets >= 100;
                case "maitre-planificateur": return f.Plans >= 6 && f.Sheets >= 100;
                case "genealogiste": return f.MaxGenealogy > 20;
                case "jamais-content": return f.SheetCategories >= 10;
                case "toujours-plus": return f.FullSheet;
                case Doppelganger: return f.GodComplex;
                case FireKeeper: return f.LongOriginalTimeline;
                case WhiteWood: return f.PlanMatchesBook;
                case Sworn: return f.FinishedBookWithoutTen;
                case "terre-brulee": return f.PermanentlyDeleted >= 1;
                case "masochiste": return f.PermanentlyDeleted >= 20;
                case "chirurgien": return f.MaxFolderDepth >= 3;
                case "picky-eater": return f.ShortcutsChanged >= 10;
                case "pimp-my-write": return f.AccentChanged;
                case "speedrunner": return f.MaxDayWords >= 20000;
                case "autre-addiction": return f.UsageStreak >= 31;
                case "accessible": return f.Pinned >= 10;
                case "damn-boi": return f.PlotBytes >= 1024L * 1024 * 1024;
                case "vivre-dangereusement": return f.DirtyHours > 2;
                case "incertitude": return f.MaxSnapshots >= 10;
                case "illustrateur": return f.BookWithImage;
                case "pointilliste": return f.MaxTemplatesApplied >= 4;
                case "sniffeur-de-papier": return f.OddBook;
                case "sanderson": return f.Books > 5;
                case "besoin-de-lunettes": return f.WordsAtMaxZoom >= 100;
                case "pensez-a-vous-etirer": return f.OpenHours > 8;
                case "inner-peace": return f.WordsInCalm >= 5000;
                default: return f.ModuleHolds != null && f.ModuleHolds.Contains(id); // succès d'un module (DLC)
            }
        }

        /// <summary>« Le début de la fin » : FinishedBookParts vaut -1 tant
        /// qu'aucun livre n'est fini, sinon le nombre de parties du livre fini.</summary>
        private static bool FinishedBook(AchievementFacts f)
        {
            return f.FinishedBookParts >= 0;
        }

        /// <summary>Les succès à débloquer maintenant : ceux dont la condition
        /// tient et qui manquent encore, puis les paliers (cinq, vingt,
        /// cinquante, tous — les succès à événement comptent, l'Empereur les
        /// exige).</summary>
        public static List<string> Earned(AchievementFacts facts, ICollection<string> unlocked)
        {
            var earned = new List<string>();
            foreach (var achievement in All)
            {
                if (IsTier(achievement.Id) || unlocked.Contains(achievement.Id)) continue;
                if (Holds(achievement.Id, facts)) earned.Add(achievement.Id);
            }
            var count = CountKnown(unlocked) + earned.Count;
            AddTier("petit-nerd", 5, ref count, unlocked, earned);
            AddTier("poisson-panerd", 20, ref count, unlocked, earned);
            AddTier("nerdinator", 50, ref count, unlocked, earned);
            if (!unlocked.Contains(Emperor))
            {
                var complete = true;
                foreach (var achievement in All)
                {
                    if (achievement.Id == Emperor) continue;
                    if (!unlocked.Contains(achievement.Id) && !earned.Contains(achievement.Id)) { complete = false; break; }
                }
                if (complete) earned.Add(Emperor);
            }
            return earned;
        }

        private static void AddTier(string id, int threshold, ref int count, ICollection<string> unlocked, List<string> earned)
        {
            if (unlocked.Contains(id) || count < threshold) return;
            earned.Add(id);
            count++;
        }

        /// <summary>Un livre « fini à 100 % » (Complétionniste) : chaque écrit
        /// terminé, au moins une page liminaire et une table des matières, un
        /// gabarit, un auteur, et les champs Métadonnées / Édition remplis.</summary>
        public static bool IsBookComplete(Project project, BinderItem book)
        {
            if (book == null || book.Book == null) return false;
            var texts = 0;
            var extras = 0;
            var toc = false;
            var templates = 0;
            foreach (var item in Descendants(book))
            {
                if (item.Kind == ItemKind.PageTemplate) { templates++; continue; }
                if (item.Kind != ItemKind.Text) continue;
                if (item.IsToc) { toc = true; continue; }
                if (!item.IsStory) { extras++; continue; }
                texts++;
                if (item.Status != "done") return false;
            }
            if (texts == 0 || extras == 0 || !toc || templates == 0) return false;
            var info = book.Book;
            var author = Filled(info.AuthorOverride) || (project != null && Filled(project.Author));
            return author && Filled(info.Isbn) && Filled(info.Publisher) && Filled(info.Year)
                && Filled(info.Genre) && Filled(info.Audience) && info.Themes.Count > 0
                && Filled(info.Pitch) && Filled(info.BackCover);
        }

        /// <summary>« Minimaliste » : un livre exporté sans couleur de carte
        /// sur aucun de ses éléments, sans objectif de chapitres, et sans
        /// état de finition posé sur ses documents.</summary>
        public static bool IsMinimalist(BinderItem book)
        {
            if (book == null || book.Book == null) return false;
            if (book.Book.ChapterGoal > 0 || book.CardColor != null) return false;
            var texts = 0;
            foreach (var item in Descendants(book))
            {
                if (item.CardColor != null) return false;
                if (item.Kind != ItemKind.Text) continue;
                texts++;
                if (item.Status != null) return false;
            }
            return texts > 0;
        }

        /// <summary>Chapitres d'un livre : les écrits qui ne sont ni pages
        /// extra ni table des matières.</summary>
        public static int ChapterCount(BinderItem book)
        {
            var count = 0;
            foreach (var item in Descendants(book))
                if (item.IsChapter) count++;
            return count;
        }

        /// <summary>Éléments d'une liste, descendants compris (la corbeille vidée).</summary>
        public static int CountAll(IEnumerable<BinderItem> items)
        {
            var count = 0;
            foreach (var item in items)
            {
                count++;
                count += CountAll(item.Children);
            }
            return count;
        }

        private static bool Filled(string value)
        {
            return value != null && value.Trim().Length > 0;
        }

        /// <summary>Les faits lisibles dans le projet seul. Les comptes de pages
        /// viennent de la fenêtre (null = inconnus, jamais bloquants) ;
        /// <paramref name="blankSince"/> (id → « yyyy-MM-dd ») mémorise depuis
        /// quand chaque écrit est vierge et se met à jour ici.</summary>
        public static AchievementFacts Gather(Project project, Func<BinderItem, int> docPages,
            Func<BinderItem, int> bookPages, Dictionary<string, string> blankSince, DateTime now, ICollection<string> unlocked = null)
        {
            var f = new AchievementFacts { FinishedBookParts = -1 };
            if (project == null) return f;
            f.TotalWords = project.Journal.TotalWords();
            foreach (var day in project.Journal.Days) f.MaxDayWords = Math.Max(f.MaxDayWords, day.Words);
            f.LexiconEntries = project.Lexicon.Count;
            f.SheetCategories = project.SheetCategories.Count;
            var today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var weekAgo = now.AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var authors = new HashSet<string>();
            if (Filled(project.Author)) authors.Add(Correction.FrenchTokenizer.Fold(project.Author.Trim()));
            if (Filled(Defaults.Author)) authors.Add(Correction.FrenchTokenizer.Fold(Defaults.Author.Trim())); // l'auteur par défaut (22/09)
            var seen = new HashSet<string>();

            foreach (var item in project.AllItems())
            {
                if (item.IsCategory) continue;
                var root = item.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                if (item.Pinned) f.Pinned++;
                if (root != null && root.CategoryKey == Project.KeyResearch) f.ResearchItems++;
                switch (item.Kind)
                {
                    case ItemKind.Book:
                        f.Books++;
                        if (item.ImageId != null) f.BookWithImage = true;
                        if (bookPages != null) f.MaxBookPages = Math.Max(f.MaxBookPages, bookPages(item));
                        f.MaxTemplatesApplied = Math.Max(f.MaxTemplatesApplied, TemplatesApplied(item));
                        if (IsFinished(item)) f.FinishedBookParts = Math.Max(f.FinishedBookParts, PartCount(item));
                        if (IsBetaBook(item)) f.BetaBook = true;
                        if (IsOddBook(item)) f.OddBook = true;
                        if (Filled(item.Book.AuthorOverride)) authors.Add(Correction.FrenchTokenizer.Fold(item.Book.AuthorOverride.Trim()));
                        break;
                    case ItemKind.Text:
                        if (item.Status == "done" && item.IsStory) f.DoneTexts++;
                        if (item.Document != null)
                        {
                            f.MaxAnnotations = Math.Max(f.MaxAnnotations, item.Document.Annotations.Count);
                            f.MaxFootnotes = Math.Max(f.MaxFootnotes, item.Document.Footnotes.Count);
                        }
                        if (docPages != null) f.MaxDocPages = Math.Max(f.MaxDocPages, docPages(item));
                        f.MaxSnapshots = Math.Max(f.MaxSnapshots, SnapshotStore.Of(project, item.Id).Count);
                        if (blankSince != null && item.IsStory)
                        {
                            var blank = item.Document == null || item.Document.ToPlainText().Trim().Length == 0;
                            if (!blank) blankSince.Remove(item.Id);
                            else
                            {
                                seen.Add(item.Id);
                                string since;
                                if (!blankSince.TryGetValue(item.Id, out since)) blankSince[item.Id] = today;
                                else if (string.CompareOrdinal(since, weekAgo) <= 0) f.BlankSevenDays = true;
                            }
                        }
                        break;
                    case ItemKind.Plan:
                        f.Plans++;
                        if (item.Plan != null && PlanMatchesBook(project, item.Plan)) f.PlanMatchesBook = true;
                        if (item.Plan != null)
                        {
                            f.MaxPlanColumns = Math.Max(f.MaxPlanColumns, item.Plan.Columns.Count);
                            var bricks = 0;
                            foreach (var column in item.Plan.Columns) bricks += column.Entries.Count;
                            f.MaxPlanBricks = Math.Max(f.MaxPlanBricks, bricks);
                        }
                        break;
                    case ItemKind.Sheet:
                        f.Sheets++;
                        var category = project.TopSheetCategoryOf(item);
                        var character = category != null && IsCharacterCategory(category.Name);
                        if (character) f.CharacterSheets++;
                        if (character && authors.Contains(Correction.FrenchTokenizer.Fold((item.Title ?? "").Trim()))) f.GodComplex = true;
                        if (IsFullSheet(project, item)) f.FullSheet = true;
                        if (item.Relations.Count > 0)
                        {
                            var linked = 0;
                            foreach (var node in Genealogy.Build(project, item))
                                if (node.IsSelf || node.TargetId != null) linked++;
                            f.MaxGenealogy = Math.Max(f.MaxGenealogy, linked);
                        }
                        break;
                    case ItemKind.Folder:
                        f.MaxFolderDepth = Math.Max(f.MaxFolderDepth, FolderDepth(item));
                        break;
                }
            }
            // Les trois succès qui débloquent un skin (25/11). Le dernier relit tout un livre : seulement
            // tant qu'il n'est pas obtenu.
            foreach (var timeline in Timelines.All(project))
                if (IsLongOriginalTimeline(project, timeline)) { f.LongOriginalTimeline = true; break; }
            // Les frises et les temporalités (2.0.0, 21/12). Les naissances et les décès naissent des fiches :
            // ils ne sont pas enregistrés sur la frise, et un événement rangé à la main sous ces types ne compte pas non plus.
            f.TimeSystems = project.TimeSystems.Count;
            foreach (var system in project.TimeSystems) if (HasCustomWeekDays(system)) { f.CustomWeekDays = true; break; }
            foreach (var timeline in Timelines.All(project))
            {
                f.TimelineCount++;
                if (timeline.Timeline == null) continue;
                foreach (var entry in timeline.Timeline.Events)
                    if (entry != null && !entry.Derived && entry.TypeId != TimelineInfo.BirthTypeId && entry.TypeId != TimelineInfo.DeathTypeId) f.OwnEvents++;
            }
            if (unlocked == null || !unlocked.Contains(Sworn)) f.FinishedBookWithoutTen = AnyFinishedBookWithoutTen(project);
            // Les écrits disparus (corbeille, autre projet) sortent du suivi.
            if (blankSince != null)
            {
                var stale = new List<string>();
                foreach (var id in blankSince.Keys) if (!seen.Contains(id)) stale.Add(id);
                foreach (var id in stale) blankSince.Remove(id);
            }
            return f;
        }

        /// <summary>Une temporalité ORIGINALE : pas le calendrier de notre monde — des ères, ou d'autres mois.</summary>
        public static bool IsOriginalSystem(TimeSystem system)
        {
            if (system == null) return false;
            if (system.HasSegments) return true;
            var ours = TimeSystem.Gregorian();
            if (system.Months.Count != ours.Months.Count) return true;
            for (var i = 0; i < ours.Months.Count; i++)
                if (system.Months[i].Days != ours.Months[i].Days || !string.Equals((system.Months[i].Name ?? "").Trim(), ours.Months[i].Name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>L'étendue d'une frise, en années : le plus grand de son fragment (De… à…), de l'écart
        /// entre sa première et sa dernière brique, et de la durée de ses ères.</summary>
        public static long TimelineYears(Project project, BinderItem timeline)
        {
            if (timeline == null || timeline.Timeline == null) return 0;
            var info = timeline.Timeline;
            long span = 0;
            if (info.HasFragment) span = Math.Max(span, Math.Abs(info.To.Year - info.From.Year));
            long first = long.MaxValue, last = long.MinValue;
            foreach (var entry in info.Events)
            {
                if (entry == null || entry.IsPending || entry.Start == null) continue;
                first = Math.Min(first, entry.Start.Year);
                last = Math.Max(last, entry.End != null ? entry.End.Year : entry.Start.Year);
            }
            if (first != long.MaxValue) span = Math.Max(span, last - first);
            var system = Timelines.SystemOf(project, timeline);
            if (!info.HasFragment && system != null && system.HasSegments)
            {
                long eras = 0;
                foreach (var segment in system.Segments) eras += Math.Max(0, segment.Length);
                span = Math.Max(span, eras);
            }
            return span;
        }

        /// <summary>« Weekend-man » : la semaine de cette temporalité n'est pas celle de notre monde — un jour
        /// renommé, ajouté ou retiré (une semaine vidée de ses jours ne compte pas).</summary>
        public static bool HasCustomWeekDays(TimeSystem system)
        {
            if (system == null || system.WeekDays.Count == 0) return false;
            var ours = TimeSystem.Gregorian().WeekDays;
            if (system.WeekDays.Count != ours.Count) return true;
            for (var i = 0; i < ours.Count; i++)
                if (!string.Equals((system.WeekDays[i] ?? "").Trim(), ours[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>« Gardien du Feu » : une frise d'une temporalité originale, sur PLUS de dix mille ans.</summary>
        public static bool IsLongOriginalTimeline(Project project, BinderItem timeline)
        {
            if (timeline == null || timeline.Timeline == null || project == null) return false;
            if (project.FindTimeSystem(timeline.Timeline.SystemId) == null) return false; // une frise sans temporalité à elle
            return IsOriginalSystem(Timelines.SystemOf(project, timeline)) && TimelineYears(project, timeline) > FireKeeperYears;
        }

        /// <summary>« Faiseur de Bois Blanc » : le plan est relié à un LIVRE qui a un nombre de chapitres
        /// prévus, et compte exactement autant de colonnes.</summary>
        public static bool PlanMatchesBook(Project project, PlanInfo plan)
        {
            if (project == null || plan == null || plan.LinkedItemId == null) return false;
            var book = project.FindById(plan.LinkedItemId);
            if (book == null || book.Kind != ItemKind.Book || book.Book == null || book.Book.ChapterGoal <= 0) return false;
            var root = book.RootCategory();
            if (root != null && root.CategoryKey == Project.KeyTrash) return false;
            return plan.Columns.Count == book.Book.ChapterGoal;
        }

        /// <summary>Les personnages fichés (hors Corbeille) dont aucun nom n'apparaît dans les écrits du livre.</summary>
        public static int CharactersAbsentFrom(Project project, BinderItem book)
        {
            if (project == null || book == null) return 0;
            var text = new System.Text.StringBuilder();
            foreach (var item in Descendants(book))
                if (item.Kind == ItemKind.Text && item.Document != null) text.Append(item.Document.ToPlainText()).Append('\n');
            var whole = text.ToString();
            var absent = 0;
            foreach (var sheet in project.AllItems())
            {
                if (sheet.Kind != ItemKind.Sheet || sheet.IsCategory) continue;
                var root = sheet.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                var category = project.TopSheetCategoryOf(sheet);
                if (category == null || !IsCharacterCategory(category.Name)) continue;
                var names = Presence.NamesOf(sheet, project.TemplateOf(sheet));
                if (names.Count == 0 || Presence.CountIn(whole, names) == 0) absent++;
            }
            return absent;
        }

        /// <summary>« Assermenté » : un livre FINI (le même « fini » que « Le début de la fin ») où au moins
        /// dix personnages déjà fichés n'apparaissent pas.</summary>
        public static bool AnyFinishedBookWithoutTen(Project project)
        {
            if (project == null) return false;
            foreach (var item in project.AllItems())
            {
                if (item.Kind != ItemKind.Book || item.IsCategory) continue;
                var root = item.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                if (IsFinished(item) && CharactersAbsentFrom(project, item) >= SwornAbsent) return true;
            }
            return false;
        }

        public static bool IsCharacterCategory(string name)
        {
            return name != null && name.Trim().ToLowerInvariant().StartsWith("personnage");
        }

        /// <summary>« Toujours plus ! » : plus de 50 champs (modèle + libres),
        /// tous remplis.</summary>
        public static bool IsFullSheet(Project project, BinderItem sheet)
        {
            var template = project == null ? null : project.TemplateOf(sheet);
            var total = sheet.FreeInfo.Count + (template == null ? 0 : template.Fields.Count);
            if (total <= 50) return false;
            foreach (var entry in sheet.FreeInfo)
                if (!Filled(entry.Value)) return false;
            if (template != null)
                foreach (var field in template.Fields)
                {
                    string value;
                    if (!sheet.FieldValues.TryGetValue(field.Id, out value) || !Filled(value)) return false;
                }
            return true;
        }

        /// <summary>Profondeur d'un dossier parmi les DOSSIERS seulement (un
        /// livre ne compte pas comme niveau) : dossier à la racine = 1.</summary>
        private static int FolderDepth(BinderItem folder)
        {
            var depth = 0;
            for (var cursor = folder; cursor != null && !cursor.IsCategory; cursor = cursor.Parent)
                if (cursor.Kind == ItemKind.Folder) depth++;
            return depth;
        }

        /// <summary>Gabarits DISTINCTS appliqués aux écrits du livre — 0 si le
        /// livre en a créé moins de quatre (« créez ET appliquez »).</summary>
        private static int TemplatesApplied(BinderItem book)
        {
            var created = 0;
            var applied = new HashSet<string>();
            foreach (var item in Descendants(book))
            {
                if (item.Kind == ItemKind.PageTemplate) created++;
                else if (item.Kind == ItemKind.Text && item.PageTemplateId != null) applied.Add(item.PageTemplateId);
            }
            return created >= 4 ? applied.Count : 0;
        }

        /// <summary>Livre fini : au moins un écrit, tous terminés, 150 000
        /// signes (espaces comprises) au total, pages extra exclues.</summary>
        private static bool IsFinished(BinderItem book)
        {
            var texts = 0;
            var signs = 0;
            foreach (var item in Descendants(book))
            {
                if (!item.IsStory) continue;
                texts++;
                if (item.Status != "done") return false;
                if (item.Document != null) signs += item.Document.ToPlainText().Length;
            }
            return texts > 0 && signs >= 150000;
        }

        /// <summary>Les parties d'un livre : ses dossiers, à tout niveau.</summary>
        private static int PartCount(BinderItem book)
        {
            var parts = 0;
            foreach (var item in Descendants(book))
                if (item.Kind == ItemKind.Folder) parts++;
            return parts;
        }

        /// <summary>« Gros bêta » : objectif de chapitres posé et atteint,
        /// chaque chapitre à l'état « bêta ».</summary>
        private static bool IsBetaBook(BinderItem book)
        {
            if (book.Book == null || book.Book.ChapterGoal <= 0) return false;
            var chapters = 0;
            foreach (var item in Descendants(book))
            {
                if (!item.IsStory) continue;
                if (item.Status != "beta") return false;
                chapters++;
            }
            return chapters >= book.Book.ChapterGoal;
        }

        /// <summary>« Sniffeur de papier » : format et marges hors du gabarit
        /// par défaut, ET un fond perdu différent des 3 mm.</summary>
        private static bool IsOddBook(BinderItem book)
        {
            if (book.Book == null || book.Book.Template == null) return false;
            return !book.Book.Template.SameLayout(BookInfo.DefaultTemplate())
                && Math.Abs(book.Book.BleedMm - 3) > 0.01;
        }

        private static IEnumerable<BinderItem> Descendants(BinderItem item)
        {
            foreach (var child in item.Children)
            {
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
    }
}
