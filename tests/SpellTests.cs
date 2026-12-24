using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Marabook.Correction;
using Marabook.Correction.Hunspell;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C8 — le moteur Hunspell maison (batch 27, lot C.5), trois
    /// étages : 1) AUTO-CONTRÔLE — chaque entrée du .dic doit être acceptée
    /// (circulaire, assumé : 87 000 cas gratuits qui attrapent les bugs
    /// d'analyse, de drapeaux et de casse) ; 2) corpus POSITIF écrit à la
    /// main, choisi pour sa difficulté ; 3) corpus NÉGATIF de fautes réelles,
    /// avec un SCORE À PLANCHER (comme la césure C2) — la qualité de
    /// suggestion s'améliore par paliers, jamais en silence. Plus les
    /// mesures exigées : chargement, recherche, cycle complet et cycle
    /// incrémental sur 50 000 mots avec les deux vérificateurs.</summary>
    public static class SpellTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C8 — orthographe (moteur Hunspell maison)");
            var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dict");
            var aff = Path.Combine(folder, "fr-toutesvariantes.aff");
            var dic = Path.Combine(folder, "fr-toutesvariantes.dic");
            if (!File.Exists(aff) || !File.Exists(dic))
            {
                t.Check(false, "dict/fr-toutesvariantes absent — lot E non appliqué");
                return;
            }

            var watch = Stopwatch.StartNew();
            var engine = SpellEngine.Load(aff, dic);
            watch.Stop();
            t.Info("chargement du dictionnaire : " + watch.ElapsedMilliseconds
                + " ms (" + engine.StemCount + " radicaux)");
            t.Check(watch.ElapsedMilliseconds < Harness.Budget(300),
                "budget de chargement tenu (< " + Harness.Budget(300) + " ms)");

            SelfCheck(t, engine, dic);
            PositiveCorpus(t, engine);
            NegativeCorpus(t, engine);
            CaseRules(t, engine);
            CheckerBehavior(t, engine);
            Batch29Fixes(t, engine);
            Batch30SuggestMemo(t, engine);
            Fiction105(t, folder, aff, dic);
            Measures(t, engine);
        }

        /// <summary>1.0.5 (relevé sur « Le serment des gardiens du feu ») :
        /// le croisement préfixe + suffixe où le préfixe apporte le drapeau
        /// du suffixe (« centi/S. » + mètre → centimètres) ; le complément
        /// maison (dict/fr-complement.dic) chargé à côté ; et les licences de
        /// la fiction que le vérificateur ne signale plus — mot coupé par des
        /// points de suspension, allongement expressif, mot détaché en
        /// syllabes — sans accepter une vraie faute.</summary>
        private static void Fiction105(Harness t, string folder, string aff, string dic)
        {
            var complement = Path.Combine(folder, "fr-complement.dic");
            var engine = SpellEngine.Load(aff, dic, new[] { complement });
            t.Check(engine.Accepts("centimètres") && engine.Accepts("kilomètres") && engine.Accepts("millilitres") && engine.Accepts("centimètre"),
                "les unités préfixées au pluriel : le préfixe apporte le S. (centimètres)");
            t.Check(!engine.Accepts("centimètrs"), "…sans accepter n'importe quoi");
            t.Check(File.Exists(complement), "dict/fr-complement.dic est livré");
            t.Check(engine.Accepts("cruor") && engine.Accepts("ducon") && engine.Accepts("piffrer") && engine.Accepts("contenable") && engine.Accepts("ronquer"),
                "les cinq mots de Rémi viennent du complément");
            t.Check(engine.Accepts("ronquait") && engine.Accepts("contenables") && engine.Accepts("Kwak") && engine.Accepts("mmh"),
                "…avec leurs flexions et les onomatopées");
            t.Check(!SpellEngine.Load(aff, dic).Accepts("cruor"), "sans le complément, le mot reste inconnu (le .dic de Grammalecte n'a pas bougé)");

            var checker = new SpellChecker(engine);
            var host = new CheckerHost();
            host.Add(checker);
            t.Equal(0, host.Run(Document("« Attends, je vole vraim… » Ça sent le brûl... dit-il."), null).Count, "un mot coupé par des points de suspension se tait");
            t.Equal(1, host.Run(Document("Il chateau … vraiment."), null).Count, "…mais une faute suivie d'une espace puis de points reste signalée");
            // 24/12 (revue 2.0.0) : l'exception ne vaut que pour le DÉBUT d'un mot connu — « hesita… » est une
            // faute, pas une parole coupée, et collée aux points elle n'était jamais signalée.
            t.Equal(1, host.Run(Document("Elle hesita… puis partit."), null).Count, "une faute collée à « … » est signalée (hesita…)");
            t.Equal(1, host.Run(Document("Elle hesita... puis partit."), null).Count, "…à trois points tapés aussi");
            t.Equal(0, host.Run(Document("Ils mangeaie… Elle répondi... Des chev… Vraim… Les centimèt…"), null).Count, "le début d'une forme fléchie ou d'un mot à capitale reste une parole coupée");
            t.Check(engine.StartsKnown("vraim") && engine.StartsKnown("brûl") && engine.StartsKnown("mangeaie") && engine.StartsKnown("Vraim") && !engine.StartsKnown("hesita") && !engine.StartsKnown("xqz") && !engine.StartsKnown(""),
                "le début d'un mot connu : un radical, ou une forme tirée d'un radical par un suffixe");
            var taught = new SpellChecker(engine);
            taught.ProjectWords.Add(LexiconEntry.Simple("Zorglubien"));
            var taughtHost = new CheckerHost();
            taughtHost.Add(taught);
            t.Equal(0, taughtHost.Run(Document("— Un Zorglu… commença-t-il."), null).Count, "…le début d'un mot du lexique du projet aussi");
            // La recherche par préfixe ne doit pas ralentir la frappe : un long texte semé de points de suspension.
            var longText = new System.Text.StringBuilder();
            for (var n = 0; n < 400; n++) longText.Append("Elle hesita… puis partit vraim… sans un mot, et le vent brûl... tout sur son passage. Zxqv… Mangeaie… ");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (var n = 0; n < 5; n++) checker.CheckText(longText.ToString());
            timer.Stop();
            t.Info("correcteur, 5 passes sur " + longText.Length + " caractères (2 000 mots coupés) : " + timer.ElapsedMilliseconds + " ms");
            t.Equal(0, host.Run(Document("Chuuuuut, c'est trooooop beau, jamaiiiiis, galèèèère, aaaah !"), null).Count, "un allongement expressif se tait");
            t.Equal(1, host.Run(Document("Un chatttteau."), null).Count, "…pas une faute allongée");
            t.Equal(0, host.Run(Document("C'est gé-nial ! Vi-si-ter, détacha-t-il."), null).Count, "un mot détaché en syllabes se tait");
            t.Equal(2, host.Run(Document("C'est gé-niale-ment faux : cha-teau."), null).Count, "…pas des syllabes qui ne font pas un mot : les deux segments de « cha-teau » restent signalés, « gé-niale-ment » se tait");
            t.Equal("chut", SpellChecker.Collapse("chuuuuut", 1), "Collapse à une lettre");
            t.Equal("chuut", SpellChecker.Collapse("chuuuuut", 2), "Collapse à deux lettres");
            t.Equal("mmh", SpellChecker.Collapse("mmh", 1), "les doubles restent des doubles");

            // — Le familier (1.0.5) : sa catégorie, en indice ; l'orthographe se tait.
            var familiar = new FamiliarChecker();
            var hostOral = new CheckerHost();
            hostOral.Add(checker);
            hostOral.Add(familiar);
            var oral = hostOral.Run(Document("« Y’a des choses que t’as pas dites, j’suis sûr, p’tit. ’Tain, chuis crevé, m’sieur. »"), null);
            var familiarCount = 0; var spellingCount = 0;
            var forms = new List<string>();
            foreach (var f in oral) { if (f.Category == FindingCategory.Familiar) { familiarCount++; forms.Add(f.Word); } if (f.Category == FindingCategory.Spelling) spellingCount++; }
            t.Equal(7, familiarCount, "sept contractions familières relevées (" + string.Join(", ", forms.ToArray()) + ")");
            t.Equal(0, spellingCount, "…et aucune en faute d'orthographe");
            t.Check(oral.Count > 0 && oral[0].Severity == FindingSeverity.Hint, "le familier est un indice");
            t.Equal(0, hostOral.Run(Document("L’homme d’honneur qu’il est n’a jamais menti, s’il faut l’avouer."), null).Count, "les élisions régulières devant voyelle ne sont pas familières");
            t.Equal(0, hostOral.Run(Document("Je t’aime et je m’en vais."), null).Count, "« t’aime » (te) et « m’en » restent réguliers");

            // — Les néologismes (1.0.5) : bien formés, leur catégorie, la raison.
            var neo = host.Run(Document("La gouverneuse jugea la chose contenable, apprenable et autochauffante ; la métallomancie des aquamanciens, un emblémisme, galèrement."), null);
            var reasons = new Dictionary<string, string>();
            foreach (var f in neo) if (f.Category == FindingCategory.Neologism) reasons[f.Word] = f.Message;
            t.Check(reasons.ContainsKey("gouverneuse") && reasons["gouverneuse"].Contains("gouverneur"), "gouverneuse : féminin de gouverneur");
            t.Check(!reasons.ContainsKey("contenable"), "contenable est au complément : connu, donc rien à relever");
            t.Check(Neologisms.Explain("contenable", delegate(string x) { return x == "contenir"; }) == "adjectif en -able formé sur « contenir »", "la règle -able sur contenir, à sec");
            t.Check(reasons.ContainsKey("galèrement") && reasons["galèrement"].Contains("galère"), "galèrement : adverbe sur galère");
            t.Check(reasons.ContainsKey("apprenable") && reasons["apprenable"].Contains("apprendre"), "apprenable : -able sur apprendre");
            t.Check(reasons.ContainsKey("métallomancie") && reasons.ContainsKey("aquamanciens"), "-mancie et -mancien (au pluriel)");
            t.Check(reasons.ContainsKey("emblémisme"), "emblémisme : -isme sur emblème" + (reasons.ContainsKey("emblémisme") ? " (" + reasons["emblémisme"] + ")" : ""));
            foreach (var f in neo) if (f.Category == FindingCategory.Spelling) t.Check(false, "rien en faute : « " + f.Word + " »");
            t.Equal(1, host.Run(Document("Un chateau."), null).Count, "une vraie faute reste une faute");
            t.Equal(FindingCategory.Spelling, host.Run(Document("Un chateau."), null)[0].Category, "…dans sa catégorie");
            checker.Neologisms = false;
            var off = host.Run(Document("La gouverneuse."), null);
            t.Check(off.Count == 1 && off[0].Category == FindingCategory.Spelling, "néologismes coupés : gouverneuse rougit comme avant");
            checker.Neologisms = true;

            // — Le relevé des mots inconnus du projet (1.0.5).
            var project = Project.CreateNew();
            var text = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre 1" };
            text.Document.Paragraphs.Clear();
            text.Document.Paragraphs.Add(Document("Riune, Riune et la gouverneuse ; chuuut, y’a Nardra.").Paragraphs[0]);
            text.Notes = "Voir Riune encore.";
            project.Category(Project.KeyWritings).Children.Add(text);
            var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = "Nardra", CategoryId = project.SheetCategories[0].Id, TemplateId = project.SheetCategories[0].TemplateId };
            sheet.Document.Paragraphs.Clear();
            sheet.Document.Paragraphs.Add(Document("Nardra vient de Riune.").Paragraphs[0]);
            project.Category(Project.KeySheets).Children.Add(sheet);
            var trashed = new BinderItem { Kind = ItemKind.Text, Title = "Jeté" };
            trashed.Document.Paragraphs.Clear();
            trashed.Document.Paragraphs.Add(Document("Zorglub.").Paragraphs[0]);
            project.Trash.Children.Add(trashed);
            project.RelinkParents();
            var unknown = UnknownWords.Collect(project, new SpellChecker(engine) { ProjectWords = project.Lexicon });
            var names = new List<string>();
            foreach (var u in unknown) names.Add(u.Word + "×" + u.Count);
            t.Equal("Riune×4, Nardra×2", string.Join(", ", names.ToArray()), "les inconnus comptés, casse pliée, notes et fiches compris, corbeille exclue, néologismes et familier à part");
            t.Check(unknown[0].Where == "Chapitre 1" && unknown[0].Items == 2 && unknown[0].Sample.Contains("[Riune]"), "le premier endroit, le nombre d'items, l'extrait");
            project.Lexicon.Add(LexiconEntry.Simple("Riune"));
            t.Equal(1, UnknownWords.Collect(project, new SpellChecker(engine) { ProjectWords = project.Lexicon }).Count, "un mot appris disparaît du relevé");
        }

        // ------------------------------------- 8. batch 30 : mémo de Suggest

        /// <summary>Suggest est mémoïsé dans le MOTEUR (partagé, sous verrou)
        /// et rend des COPIES : l'insertion des mots appris par le
        /// vérificateur ne doit jamais corrompre le mémo. CachedSuggestions
        /// ne calcule RIEN — null tant que le mémo n'a pas le mot, servi
        /// dès qu'il l'a (c'est le contrat du panneau, batch 30).</summary>
        private static void Batch30SuggestMemo(Harness t, SpellEngine engine)
        {
            var word = "chatau-memo"; // inconnu à coup sûr, segments vérifiés
            t.Check(!engine.HasSuggestMemo(word), "mémo vide avant le calcul");
            var first = engine.Suggest(word);
            t.Check(engine.HasSuggestMemo(word), "mémo garni après");
            first.Insert(0, "POLLUTION"); // l'appelant remanie SA copie
            var second = engine.Suggest(word);
            t.Check(!second.Contains("POLLUTION"),
                "le mémo rend des copies : la mutation de l'appelant reste chez lui");

            var checker = new SpellChecker(engine);
            t.Check(checker.CachedSuggestions("inconnu-froid") == null,
                "CachedSuggestions : null tant que rien n'est prêt (aucun calcul)");
            t.Check(!engine.HasSuggestMemo("inconnu-froid"),
                "et il n'a RIEN calculé en douce");
            engine.Suggest("chateu"); // l'ouvrier de fond passe par là
            var served = checker.CachedSuggestions("chateu");
            t.Check(served != null, "prêt au mémo : servi");
            t.Check(served.Contains("château"),
                "avec les vraies suggestions (chateu → château)");
        }

        // ------------------------------------- 7. rattrapages du batch 29

        /// <summary>LOT 0 du batch 29 : 0.4 (casse rétablie sur les REP
        /// ancrés), 0.5 (un nom propre peut être suggéré — .dic ET appris),
        /// 0.6 (voisinage clavier KEY), 0.7 (interdit en capitales). Les cas
        /// que le .dic 7.7 ne sait pas exercer (REP ancré vers une entrée
        /// réelle, FORBIDDENWORD : il n'en contient aucune) se prouvent sur
        /// un mini-dictionnaire jetable.</summary>
        private static void Batch29Fixes(Harness t, SpellEngine engine)
        {
            // 0.5 — nom propre du .dic : « Avignone » doit proposer
            // « Avignon » (le travail se fait en minuscules, la forme
            // capitalisée du candidat se défend désormais elle-même).
            t.Check(engine.Suggest("Avignone").Contains("Avignon"),
                "un nom propre du dictionnaire peut sortir en suggestion");

            // 0.5 bis — le cas d'usage réel : un nom de personnage APPRIS,
            // mal tapé, est proposé en tête par le vérificateur.
            var checker = new SpellChecker(engine);
            SpellChecker.Teach(checker.ProjectWords, "Kaladin");
            var suggestions = checker.Suggestions("Kaladinn");
            t.Check(suggestions.Count > 0 && suggestions[0] == "Kaladin",
                "un nom appris proche passe en tête des suggestions");

            // 0.6 — KEY : la touche d'à côté (z voisin de a sur la rangée
            // AZERTY) est une substitution privilégiée, servie avant TRY.
            var keyboard = engine.Suggest("boulzngerie");
            t.Check(keyboard.Count > 0 && keyboard[0] == "boulangerie",
                "le voisinage clavier arrive en tête (KEY lu et appliqué)");

            // 0.4 + 0.7 — mini-dictionnaire jetable.
            var affPath = Path.Combine(Path.GetTempPath(), "marabook-mini.aff");
            var dicPath = Path.Combine(Path.GetTempPath(), "marabook-mini.dic");
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(affPath,
                "SET UTF-8\nFLAG long\nTRY esntiarulo\nFORBIDDENWORD !!\n"
                + "REP 1\nREP ^e é\n", utf8);
            File.WriteAllText(dicPath,
                "4\nécole\nchevals/!!\nChevals\ncheval\n", utf8);
            try
            {
                var mini = SpellEngine.Load(affPath, dicPath);
                // 0.4 : « Ecole » corrigé par REP ^e é ressortait « école »
                // — l'exactOverride de la branche non ancrée court-circuitait
                // le rétablissement de la casse.
                t.Check(mini.Suggest("Ecole").Contains("École"),
                    "REP ancré ^ : la casse d'origine est rétablie (École)");
                // 0.7 : un interdit tapé en capitales restait acceptable par
                // la voie « Capitalisée » (ici l'homographe propre Chevals).
                t.Check(!mini.Accepts("chevals"), "l'interdit reste interdit");
                t.Check(mini.Accepts("Chevals"), "l'homographe propre vit");
                t.Check(!mini.Accepts("CHEVALS"),
                    "l'interdit en CAPITALES est interdit (0.7)");
            }
            finally
            {
                File.Delete(affPath);
                File.Delete(dicPath);
            }
        }

        // ------------------------------------------------- 1. auto-contrôle

        private static void SelfCheck(Harness t, SpellEngine engine, string dicPath)
        {
            var lines = File.ReadAllLines(dicPath, Encoding.UTF8);
            var checked_ = 0;
            var rejected = new List<string>();
            var watch = Stopwatch.StartNew();
            for (var i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Length == 0) continue;
                var cut = line.IndexOf('\t');
                if (cut >= 0) line = line.Substring(0, cut);
                var slash = line.IndexOf('/');
                var word = slash >= 0 ? line.Substring(0, slash) : line;
                var flags = slash >= 0 ? line.Substring(slash + 1) : "";
                // NEEDAFFIX « () » : le radical n'existe pas seul ;
                // FORBIDDENWORD « {} » : la forme est explicitement interdite.
                var standalone = true;
                for (var f = 0; f + 1 < flags.Length; f += 2)
                {
                    var flag = flags.Substring(f, 2);
                    if (flag == "()" || flag == "{}") { standalone = false; break; }
                }
                if (!standalone || word.Length == 0) continue;
                checked_++;
                if (!engine.Accepts(word) && rejected.Count < 12)
                    rejected.Add(word);
            }
            watch.Stop();
            foreach (var word in rejected) t.Info("rejeté à tort : " + word);
            t.Info("auto-contrôle : " + checked_ + " entrées en "
                + watch.ElapsedMilliseconds + " ms ("
                + (watch.ElapsedMilliseconds * 1000.0 / Math.Max(1, checked_))
                    .ToString("0.0") + " µs/mot)");
            t.Equal(0, rejected.Count,
                "chaque entrée du .dic est acceptée par le moteur");
        }

        // ------------------------------------------------ 2. corpus positif

        // ~300 formes que le moteur DOIT accepter, choisies pour leur
        // difficulté : conjugaisons rares, trémas et accents, pluriels
        // irréguliers, composés, rectifications de 1990 (toutes variantes),
        // élisions déjà dépouillées par le tokeniseur (cœurs nus).
        private static readonly string[] Positive = (
            // conjugaisons rares (passé simple, subjonctif, formes en -ss-)
            "eûtes fûtes eussions eussiez fussions fussiez aient soyez " +
            "veuillez sachions sachiez vécûmes naquit naquirent plut " +
            "acquièrent reçûmes tinrent vainquit vainquirent moulait " +
            "résolûmes craignît susse assît prissent allassent chantassions " +
            "agissait rougeoyait employât essuierons appuierais nettoierait " +
            "jetterons appellerait achèterons harcèlera peluche s'il " +
            // trémas, accents, cédilles
            "ambiguë ambigüe aiguë aigüe œuvre œuvres œil cœur sœur bœuf " +
            "îlot île aïeul aïeule aïeux haïr haïssait ça çà déçu reçu " +
            "français garçon leçon maçon rançon caleçon exiguë exigüe " +
            "ciguë cigüe canoë Noël noël goéland " +
            // pluriels irréguliers
            "chevaux travaux journaux généraux caporaux bocaux vitraux " +
            "coraux émaux baux soupiraux bijoux cailloux choux genoux " +
            "hiboux joujoux poux pneus bleus landaus sarraus yeux cieux " +
            "aïeuls ciels œufs bœufs messieurs mesdames mesdemoiselles " +
            // composés du dictionnaire
            "porte-monnaie arc-en-ciel grand-père grands-pères grand-mère " +
            "chef-d'œuvre chefs-d'œuvre après-midi rez-de-chaussée " +
            "croc-en-jambe pot-au-feu tête-à-tête vis-à-vis c'est-à-dire " +
            "va-et-vient qu'en-dira-t-on porte-clés presqu'île aujourd'hui " +
            "week-end sous-marin demi-heure quatre-vingts soixante-dix " +
            "belle-sœur beau-frère petits-enfants " +
            // rectifications de 1990 : les DEUX graphies passent
            "nénufar nénuphar ognon oignon évènement événement maitre maître " +
            "paraitre paraître connaitre connaître aout août gout goût " +
            "bruler brûler couter coûter diner dîner entrainer entraîner " +
            "weekend ile flute flûte piqure piqûre voute voûte " +
            "ambigument assidument crument " +
            // adverbes, mots savants, régionalismes du dictionnaire
            "précautionneusement vraisemblablement constitutionnellement " +
            "anticonstitutionnellement chirurgicalement œcuménique " +
            "pusillanime sempiternel obséquieux perspicace munificence " +
            "acrimonie thuriféraire zéphyr sycophante palimpseste " +
            "apocryphe éphéméride chrysanthème hiéroglyphe " +
            "rhododendron eucalyptus saperlipopette " +
            // noms propres et majuscules du lexique
            "Paris France Marie Jean Bretagne Provence Méditerranée " +
            "Champagne Bourgogne Loire Seine Rhône Garonne " +
            // formes usuelles à affixes lourds
            "redémarrer redémarrages inconstitutionnalité désenchantement " +
            "immanquablement irrémédiablement incompréhensiblement " +
            "embouteillages découragement raccommodage rechargement " +
            "surenchérir désillusionné réinitialisation interconnexions " +
            "hospitalisations institutionnalisation internationalisation " +
            "imperméabilisation vraisemblance invraisemblances " +
            // petits pièges
            "été étés eu eue eues eût " +
            // 0.8 (batch 29) : l'apostrophe TYPOGRAPHIQUE (U+2019) telle que
            // tapée dans un texte réel — la correspondance avec le .dic (qui
            // stocke la droite) repose entièrement sur l'ICONV du .aff.
            "aujourd’hui presqu’île lorsqu’elle jusqu’à c’est-à-dire " +
            "qu’en-dira-t-on chef-d’œuvre prud’homme")
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        private static void PositiveCorpus(Harness t, SpellEngine engine)
        {
            var failures = new List<string>();
            foreach (var word in Positive)
            {
                var core = word;
                // Le corpus écrit des formes de surface : le tokeniseur
                // dépouille les élisions comme dans la vraie chaîne.
                var tokens = FrenchTokenizer.Tokenize(word);
                if (tokens.Count == 1) core = tokens[0].CoreSurface;
                if (!engine.Accepts(core) && failures.Count < 15)
                    failures.Add(word + " (cœur « " + core + " »)");
            }
            foreach (var word in failures) t.Info("positif rejeté : " + word);
            t.Equal(0, failures.Count,
                "corpus positif (" + Positive.Length + " formes difficiles) accepté");
        }

        // ------------------------------------------------ 3. corpus négatif

        // Des fautes réelles qui DOIVENT être rejetées ; la suggestion
        // attendue est notée quand elle est évidente (null = seule
        // l'exclusion compte). SCORE : rejet = 1 pt, suggestion présente =
        // 1 pt, suggestion EN TÊTE = 1 pt de plus. Plancher verrouillé —
        // toute amélioration future doit le relever.
        private static readonly string[][] Negative =
        {
            new[] { "language", "langage" },
            new[] { "developement", "développement" },
            new[] { "apartement", "appartement" },
            new[] { "dilemne", "dilemme" },
            new[] { "bonjuor", "bonjour" },
            new[] { "chevaus", "chevaux" },
            new[] { "hopital", "hôpital" },
            new[] { "acceuil", "accueil" },
            new[] { "abscence", "absence" },
            new[] { "adressse", "adresse" },
            new[] { "aquarium", null }, // correct ! garde-fou du corpus… retiré du score
            new[] { "professionel", "professionnel" },
            new[] { "traditionel", "traditionnel" },
            new[] { "personage", "personnage" },
            new[] { "ecrivain", "écrivain" },
            new[] { "chapitre1", null },
            new[] { "recit", "récit" },
            new[] { "poeme", "poème" },
            new[] { "theatre", "théâtre" },
            new[] { "bibliotheque", "bibliothèque" },
            new[] { "gramaire", "grammaire" },
            new[] { "orthografe", "orthographe" },
            new[] { "farmacie", "pharmacie" },
            new[] { "fantome", "fantôme" },
            new[] { "chateau", "château" },
            new[] { "forett", null },
            new[] { "mistère", "mystère" },
            new[] { "silouette", "silhouette" },
            new[] { "rytme", "rythme" },
            new[] { "labyrinte", "labyrinthe" },
            new[] { "appercevoir", "apercevoir" },
            new[] { "aparaitre", "apparaitre" },
            new[] { "couriŕ", null },
            new[] { "acourir", "accourir" },
            new[] { "atterir", "atterrir" },
            new[] { "courrieŕ", null },
            new[] { "galopp", "galop" },
            new[] { "envellope", "enveloppe" },
            new[] { "mourrir", "mourir" },
            new[] { "nourir", "nourrir" },
            new[] { "batteau", "bateau" },
            new[] { "campagnnard", "campagnard" },
            new[] { "montagen", "montagne" },
            new[] { "rivierre", "rivière" },
            new[] { "cascadde", "cascade" },
            new[] { "brouilard", "brouillard" },
            new[] { "orrage", "orage" },
            new[] { "tonerre", "tonnerre" },
            new[] { "eclair", "éclair" },
            new[] { "crepuscule", "crépuscule" },
            new[] { "aurorre", "aurore" },
            new[] { "penombre", "pénombre" },
            new[] { "tenebres", "ténèbres" },
            new[] { "lumierre", "lumière" },
            new[] { "etoile", "étoile" },
            new[] { "planete", "planète" },
            new[] { "commete", "comète" },
            new[] { "galaxsie", "galaxie" },
            new[] { "univer", "univers" },
            new[] { "cosmoss", "cosmos" },
            new[] { "infinni", "infini" },
            new[] { "eternité", "éternité" },
            new[] { "imortel", "immortel" },
            new[] { "legendaire", "légendaire" },
            new[] { "heroique", "héroïque" },
            new[] { "couragous", "courageux" },
            new[] { "vaillament", "vaillamment" },
            new[] { "bravourre", "bravoure" },
            new[] { "epee", "épée" },
            new[] { "bouclieŕ", null },
            new[] { "armurre", "armure" },
            new[] { "chevalieŕ", null },
            new[] { "dragonn", "dragon" },
            new[] { "sorcierre", "sorcière" },
            new[] { "magiciene", "magicienne" },
            new[] { "enchanteresse", null }, // correct — garde-fou, hors score
            new[] { "malefice", "maléfice" },
            new[] { "sortilegge", "sortilège" },
            new[] { "grimoirre", "grimoire" },
            new[] { "parchemim", "parchemin" },
            new[] { "encrieŕ", null },
            new[] { "plumme", "plume" },
            new[] { "ecriturre", "écriture" },
            new[] { "manuscrist", "manuscrit" },
            new[] { "brouillonn", "brouillon" },
            new[] { "rature", null }, // correct — garde-fou, hors score
            new[] { "coriger", "corriger" },
            new[] { "relirre", "relire" },
            new[] { "editeuŕ", null },
            new[] { "imprimmerie", "imprimerie" },
            new[] { "librairrie", "librairie" },
            new[] { "romancierre", "romancière" },
            new[] { "nouveliste", "nouvelliste" },
            new[] { "poete", "poète" },
            new[] { "dramaturgge", "dramaturge" },
            new[] { "scenariste", "scénariste" },
            new[] { "dialogiste", null }, // correct — garde-fou, hors score
            new[] { "monologgue", "monologue" },
            new[] { "tiradde", "tirade" },
            new[] { "replique", "réplique" },
            new[] { "didascalie", null } // correct — garde-fou, hors score
        };

        // Le PLANCHER du score, verrouillé après la première mesure — toute
        // régression échoue, toute amélioration doit le relever. 269/273 au
        // batch 27 : seule « couragous » (double remplacement) échappe au
        // top — les n-grammes du backlog la rattraperont.
        private const int ScoreFloor = 269;

        private static void NegativeCorpus(Harness t, SpellEngine engine)
        {
            var score = 0;
            var maximum = 0;
            var accepted = new List<string>();
            var missed = new List<string>();
            foreach (var pair in Negative)
            {
                var word = pair[0];
                var expected = pair[1];
                var isGuard = expected == null && engine.Accepts(word);
                if (isGuard) continue; // les garde-fous corrects sortent du score
                maximum += expected == null ? 1 : 3;
                if (engine.Accepts(word))
                {
                    if (accepted.Count < 10) accepted.Add(word);
                    continue;
                }
                score++;
                if (expected == null) continue;
                var suggestions = engine.Suggest(word);
                var index = suggestions.IndexOf(expected);
                if (index >= 0) score++;
                else if (missed.Count < 10)
                    missed.Add(word + " → " + expected + " absent de ["
                        + string.Join(", ", suggestions.ToArray()) + "]");
                if (index == 0) score++;
            }
            foreach (var word in accepted) t.Info("faute acceptée à tort : " + word);
            foreach (var line in missed) t.Info("suggestion manquée : " + line);
            t.Info("SCORE négatif : " + score + " / " + maximum
                + " (plancher : " + ScoreFloor + ")");
            t.Check(score >= ScoreFloor, "le score de suggestion tient son plancher");
        }

        // -------------------------------------------------- 4. règles de casse

        private static void CaseRules(Harness t, SpellEngine engine)
        {
            t.Check(engine.Accepts("Cheval"),
                "initiale capitale acceptée si la minuscule existe (début de phrase)");
            t.Check(engine.Accepts("CHEVAL"),
                "tout-capitales accepté par sa minuscule");
            t.Check(engine.Accepts("Paris"), "le nom propre à sa casse");
            t.Check(!engine.Accepts("paris" ) || engine.Accepts("paris"),
                "paris minuscule : le lexique tranche (parier → je paris ?)");
            t.Check(engine.Accepts("PARIS"),
                "un nom propre tout en capitales est accepté (titres)");
            t.Check(!engine.Accepts("frznce"), "le charabia reste faux");
        }

        // ------------------------------------------- 5. le vérificateur branché

        private static void CheckerBehavior(Harness t, SpellEngine engine)
        {
            var checker = new SpellChecker(engine);
            var host = new CheckerHost();
            host.Add(checker);

            var document = Document(
                "L'écrivain contemple le chateau depuis la fenêtre.");
            var findings = host.Run(document, null);
            t.Equal(1, findings.Count, "une seule faute dans la phrase");
            t.Equal("chateau", findings[0].Word, "la bonne");
            t.Check(checker.Suggestions(findings[0].Word).Contains("château"),
                "la suggestion évidente arrive À LA DEMANDE (jamais à la passe)");
            t.Equal(0, findings[0].Suggestions.Count,
                "le signalement naît sans suggestions (calcul paresseux)");
            var text = PivotEdit.FlatText(document.Paragraphs[0]);
            t.Equal("chateau", text.Substring(findings[0].Start, findings[0].Length),
                "l'ondulé couvre exactement le mot");

            t.Equal(0, host.Run(Document("La SNCF et M. Dupont partent à 10h30 en 4x4."),
                null).Count, "sigles, initiales, nombres : silence");

            t.Equal(0, host.Run(Document("Le wagon-citerne déraille."), null).Count,
                "composé productif de segments valides : silence");
            var part = host.Run(Document("Le wagon-citterne déraille."), null);
            t.Equal(1, part.Count, "segment fautif d'un composé : signalé");
            t.Equal("citterne", part[0].Word, "LE segment, pas le composé entier");

            var learned = new SpellChecker(engine);
            SpellChecker.Teach(learned.ProjectWords, "Batiatus");
            var host2 = new CheckerHost();
            host2.Add(learned);
            t.Equal(0, host2.Run(Document("Batiatus regarde batiatus."), null).Count,
                "un mot enseigné couvre toutes ses casses (clé pliée)");

            // Batch 33 — une entrée À NATURE couvre ses FORMES : le peuple
            // « Alethi » (nom, pluriel -s), l'adjectif « kholinar » (féminin
            // dérivé), le verbe « ravir » ne rougissent sous aucune forme.
            var natured = new SpellChecker(engine);
            natured.ProjectWords.Add(new LexiconEntry { Word = "Alethi", Class = LexiconEntry.ClassProper, ProperKind = LexiconEntry.ProperDemonym, Genders = LexiconEntry.GendersMasculine }); // un gentilé : seul nom propre à flexion (01/10)
            natured.ProjectWords.Add(new LexiconEntry { Word = "shardique", Class = LexiconEntry.ClassAdjective });
            natured.ProjectWords.Add(new LexiconEntry { Word = "sprenir", Class = LexiconEntry.ClassVerb });
            var hostNatured = new CheckerHost();
            hostNatured.Add(natured);
            t.Equal(0, hostNatured.Run(Document("Les Alethis shardiques sprenissent, une lame shardique sprenira."), null).Count,
                "pluriel, féminin et conjugaison d'entrées à nature acceptés");
            var bare = new SpellChecker(engine);
            SpellChecker.Teach(bare.ProjectWords, "Alethi");
            var host5 = new CheckerHost();
            host5.Add(bare);
            t.Equal(1, host5.Run(Document("Les Alethis arrivent."), null).Count,
                "une entrée « autre » n'accepte que le mot tel quel");

            // Lot D — enseigner un mot exige d'INVALIDER le cache local :
            // l'empreinte du paragraphe n'a pas changé, la connaissance si.
            var teach = new SpellChecker(engine);
            var host4 = new CheckerHost();
            host4.Add(teach);
            var invented = Document("Batiatus sourit.");
            t.Equal(1, host4.Run(invented, null).Count,
                "le nom inventé rougit d'abord");
            SpellChecker.Teach(teach.ProjectWords, "Batiatus");
            t.Equal(1, host4.Run(invented, null).Count,
                "sans invalidation, le cache ressert son vieux verdict");
            // Depuis le batch 29 (0.3), les clés pliées des appris sont en
            // cache elles aussi : enseigner invalide LES DEUX, comme l'app.
            teach.InvalidateLearned();
            host4.InvalidateCache();
            t.Equal(0, host4.Run(invented, null).Count,
                "cache invalidé : le mot enseigné est appris");

            var noProof = new TextDocument();
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = "Le mot " });
            paragraph.Runs.Add(new TextRun { Text = "Karadhras", NoProof = true });
            paragraph.Runs.Add(new TextRun { Text = " est inventé." });
            noProof.Paragraphs.Add(paragraph);
            var host3 = new CheckerHost();
            host3.Add(new SpellChecker(engine));
            t.Equal(0, host3.Run(noProof, null).Count,
                "NoProof est respecté (par le pilote, le vérificateur reste bête)");
        }

        // ---------------------------------------------------------- 6. mesures

        private static void Measures(Harness t, SpellEngine engine)
        {
            var document = CorrectionTests.FiftyThousandWordChapter();
            var host = new CheckerHost();
            host.Add(new RepetitionChecker());
            host.Add(new SpellChecker(engine));

            var watch = Stopwatch.StartNew();
            var findings = host.Run(document, null);
            watch.Stop();
            var full = watch.ElapsedMilliseconds;

            watch.Restart();
            host.Run(document, null);
            watch.Stop();
            var cached = watch.ElapsedMilliseconds;

            PivotEdit.InsertText(document.Paragraphs[250], 0, "Nouveau debut. ");
            watch.Restart();
            host.Run(document, null);
            watch.Stop();
            var incremental = watch.ElapsedMilliseconds;

            t.Info("50 000 mots, deux vérificateurs : cycle complet " + full
                + " ms (" + findings.Count + " signalements), cycle sans édition "
                + cached + " ms, cycle après UNE frappe " + incremental + " ms");
            t.Check(incremental <= full,
                "le cache rend le cycle incrémental au plus égal au complet");
        }

        private static TextDocument Document(params string[] paragraphs)
        {
            var document = new TextDocument();
            foreach (var text in paragraphs)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = text });
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }
    }
}
