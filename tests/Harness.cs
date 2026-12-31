using System;
using System.Collections.Generic;

namespace Marabook.Tests
{
    /// <summary>Le harnais maison : trois assertions, une liste de suites, un
    /// code de sortie. Rien de plus — ce n'est pas un framework, c'est un
    /// filet. Règle du projet : TOUT correctif de bug arrive avec le test qui
    /// l'aurait attrapé (voir PLAN.md, batch 24).</summary>
    public sealed class Harness
    {
        public int Total;
        public int Failed;
        private string _suite = "";

        public void Suite(string name)
        {
            _suite = name;
            Console.WriteLine();
            Console.WriteLine("== " + name);
        }

        public void Check(bool condition, string label)
        {
            Total++;
            if (condition) return;
            Failed++;
            Console.WriteLine("  ÉCHEC  [" + _suite + "] " + label);
        }

        public void Equal<T>(T expected, T actual, string label)
        {
            Total++;
            if (EqualityComparer<T>.Default.Equals(expected, actual)) return;
            Failed++;
            Console.WriteLine("  ÉCHEC  [" + _suite + "] " + label
                + " — attendu « " + Text(expected) + " », obtenu « " + Text(actual) + " »");
        }

        public void Throws<TException>(Action action, string label)
            where TException : Exception
        {
            Total++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            catch (Exception error)
            {
                Failed++;
                Console.WriteLine("  ÉCHEC  [" + _suite + "] " + label
                    + " — attendu " + typeof(TException).Name
                    + ", obtenu " + error.GetType().Name + " (" + error.Message + ")");
                return;
            }
            Failed++;
            Console.WriteLine("  ÉCHEC  [" + _suite + "] " + label
                + " — attendu " + typeof(TException).Name + ", rien n'a été levé");
        }

        /// <summary>Un budget de temps (ms) : tel quel sur un poste, SEXTUPLÉ
        /// sur un runner CI (variable CI posée par GitHub) — un runner Windows
        /// partagé a tenu le chargement du dictionnaire en 300 ms trois fois,
        /// puis l'a raté une fois (01/10) ; le runner macOS Intel a mis 2 004 ms
        /// sur les 50 000 mots, pour 2 000 de budget quadruplé (05/10) : le
        /// test mesure la régression, pas la machine.</summary>
        public static int Budget(int localMs)
        {
            return string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")) ? localMs : localMs * 6;
        }

        public void Info(string message)
        {
            Console.WriteLine("  " + message);
        }

        private static string Text(object value)
        {
            return value == null ? "null" : value.ToString();
        }
    }

    public static class TestMain
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Le banc d'essai du correcteur (2.2.0, lot 0) : un autre mode du harnais, sans les suites.
            if (args != null && Array.IndexOf(args, "--banc") >= 0)
            {
                // Les accents des libellés, quelle que soit la console (Git Bash lisait de l'OEM).
                try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); } catch { }
                return Bench.Main(args, Console.Out);
            }
            var harness = new Harness();
            var suites = new List<Action<Harness>>
            {
                RoundTripTests.Run,      // C1 — le .plot, champ par champ
                HyphenCorpusTests.Run,   // C2 — score de césure (plancher)
                PivotEditTests.Run,      // C3 — l'algèbre d'édition
                ComposerTests.Run,       // C4 — coupure de ligne sur métriques fixes
                CorrectionTests.Run,     // C5 — la chaîne de correction
                SearchTests.Run,         // C6 — la recherche pivot
                TokenizerTests.Run,      // C7 — le tokeniseur français unique
                SpellTests.Run,          // C8 — l'orthographe (Hunspell maison)
                GrammarBridgeTests.Run,  // C9 — pont Grammalecte (offsets, trames)
                MarkdownTests.Run,       // C10 — markdown des fiches, catégories (le dialecte est dans le cœur)
                LexiconTests.Run,        // C11 — dictionnaire personnel à natures (b33)
                TypographyTests.Run,     // C13 — passe typographique (b34)
                PlanTests.Run,           // C14 — plans (b35)
                GenealogyTests.Run,      // C15 — généalogie (b36)
                ReleaseNotesTests.Run,   // C61 — notes de version et de patch (1.1.1)
                ProjectIdentityTests.Run, // C62 — signature des projets récents (1.1.1)
                TimelineTests.Run,       // C63 — frises, systèmes temporels, liens de date, époque (1.2.0)
                TimelineLot2Tests.Run,   // C64 — frises, lot 2 : vies, changement de temporalité, annulation (1.2.0)
                DissonanceTests.Run,     // C65 — dissonances : exclusion, référence, lien ordinaire lu comme date (1.2.0)
                TimelineLot3Tests.Run,   // C66 — frises, lot 3 : an 0 par segment, années des segments, carnet (1.2.0)
                TimeMathTests.Run,       // C67 — arithmétique des dates, calendrier, Astrolabe (1.2.0)
                AstroTests.Run,          // C68 — mondes : saisons, lunes, taille ; calculateur au rail (1.2.0)
                MapTests.Run,            // C73 — Chronologie/Astrolabe séparés, fragment, cartes, Analyseur de .plot (2.0.0)
                ProjectSearchTests.Run,  // C16 — recherche projet (b37)
                DocumentDiffTests.Run,   // C17 — versions d'écrits (b38)
                RightPanelTests.Run,     // C18 — la colonne de droite (b39)
                AchievementTests.Run,    // C21 — les succès (12/09/2026)
                StyleTests.Run,          // C22 — style morphologique + synonymes (b44)
                StyleBatchTests.Run,     // C23 — b45 : frappe typographique, incises, racines, bilan
                PresenceTests.Run,       // C24 — présence et évolution (b47)
                FieldKindTests.Run,      // C25 — natures de champ (b47 bis)
                PaceTests.Run,           // C26 — objectifs et temps (b48)
                LinksTests.Run,          // C27 — les [[liens]] du texte (18/09)
                RecoveryTests.Run,       // C28 — sauvegarde de secours (18/09)
                LexiconExchangeTests.Run, // C29 — import/export du dictionnaire (18/09)
                DocxCommentsTests.Run,   // C30 — commentaires Word ↔ annotations (b49)
                NameExtractorTests.Run,  // C31 — extraction de personnages (b49)
                ExtraPagesTests.Run,     // C32 — liminaires, pages de fin, annexes (b49 suite)
                ChapteringTests.Run,     // C96 — 2.0.0 : le chapitrage, qui remplace la page extra (02/12)
                BetaReadingTests.Run,       // C97 — 2.0.0 : les relectures, jalon 1 (02/12)
                ProjectFontsTests.Run,      // C98 — 2.0.0 : l'incorporation des polices (04/12)
                PlotImportTests.Run,        // C99 — 2.0.0 : importer depuis un .plot (04/12)
                Batch0412Tests.Run,        // C100 — 2.0.0 : Trimmer, « À relire », export d'une seule couleur (04/12)
                ImagesLotATests.Run,       // C101 — 2.0.0 : images, lot A — 300 ppp, originaux gardés, TIFF, ICC, PDF (05/12)
                ImagesLotBTests.Run,       // C102 — 2.0.0 : images, lot B — simple ou en cadre, rognage, rotation, légende, rail (05/12)
                ImagesLotCTests.Run,       // C103 — 2.0.0 : images — tracé des PNG détourés, légendes numérotées, lot C (05/12)
                ImagesLotA2Tests.Run,      // C105 — 2.0.0 : images, restes du lot A — profils ICC, encres CMJN d'origine, images lues à la demande (06/12)
                ImagesLotETests.Run,       // C106 — 2.0.0 : images, lot E — retouches, images liées, médiathèque, contrôle en amont (07/12)
                ImagesLotFTests.Run,       // C107 — 2.0.0 : images, lot F — les exports : Word aller et retour, EPUB en figures, OpenDocument, Markdown (07/12)
                Patch2812Tests.Run,        // C109 — 2.1.0 : séparateur de scène à l'export sur demande, gabarits annulables, polices récentes marquées (28/12)
                Patch2912Tests.Run,        // C110 — 2.1.0 : en-tête et folio masqués sur les pages vides, calculateur d'impression (29/12)
                TocTests.Run,              // C108 — 2.1.0 : la table des matières réglable, le dépôt entre deux dossiers de la Pile (28/12)
                ImagesLotDTests.Run,       // C104 — 2.0.0 : images, lot D — colonnes, image sur N colonnes, grille de lignes, mosaïque (05/12)
                ModulesTests.Run,        // C33 — modules (DLC, 22/09)
                StyleScopeTests.Run,     // C34 — styles à portée, séparateur, styles globaux (22/09)
                EpubTests.Run,           // C35 — EPUB (22/09)
                MindMapTests.Run,        // C36 — cartes mentales (22/09)
                FinalTests.Run,          // C37 — rapports de plantage, raccourcis de l'éditeur, succès (22/09)
                ReviewTests.Run,         // C38 — revue du 22/09 : styles globaux, réglages, .plot, exports
                ImageImportTests.Run,    // C39 — images des documents importés (23/09)
                SubCategoryTests.Run,    // C50 — sous-catégories de fiches, hygiène des liens (1.0.5)
                BookFlowTests.Run,       // C51 — enchaînement des pages d'un livre (1.0.6)
                BookChartTests.Run,      // C94 — graphique des statistiques d'un livre (2.0.0)
                PlotHoldTests.Run,       // C110 — 2.0.0 : la prise du système sur un .plot ouvert (24/12)
                PivotLossesTests.Run,    // C111 — 2.0.0 : pertes du pivot — titres Word natifs, listes OpenDocument, barré Markdown (25/12)
                RtfReaderTests.Run,      // C109 — 2.0.0 : le lecteur RTF du cœur (24/12)
                SheetSectionsTests.Run,  // C108 — 2.0.0 : sections personnalisées d'une fiche — la marque, l'agrégat, le dialecte, les exports (23/12)
                AutoCapitalTests.Run,    // C52 — majuscule automatique en début de phrase (1.0.6)
                GrammarFilterTests.Run,  // C40 — second regard sur Grammalecte (23/09)
                Patch050Tests.Run,       // C41 — patch 0.50.0 : sélection par mot, format d'insertion, notes riches (25/09)
                ImagesTests.Run,         // C42 — refonte des images (26/09)
                FontPrefsTests.Run,      // C43 — catalogue de polices : l'ordre (FontOrder) et les bascules
                ExchangeImagesTests.Run,  // C44 — images dans les échanges : docx ancré, Markdown, RTF (26/09)
                TextFragmentTests.Run,   // C45 - fragment du presse-papiers mis en forme (28/09)
                PersonalLexiconTests.Run, // C46 - dictionnaire personnel vers Grammalecte, prénoms genrés (1.0.3)
                FileGuardTests.Run,      // C47 - garde du .plot : empreinte, conflit, verrou (1.0.3)
                FontAuditTests.Run,      // C48 - polices employées et manquantes (1.0.4, 07/10)
                Patch110Tests.Run,       // C53 — 1.1.0 : date de décès, tags, objectif et limite, icône de catégorie (26/10)
                WorkTabsTests.Run,       // C54 — 1.1.0 : onglets (rangée, plafond, fermeture, reprise, .plot v42) (28/10)
                GraphTests.Run,          // C55 — 1.1.0 : graphe relationnel (arêtes, lectures, disposition, .plot v43) (28/10)
                DialogueTests.Run,       // C56 — 1.1.0 : passe des dialogues (blocs, norme guillemets / tirets) (29/10)
                TutorialTests.Run,        // C57 — 1.1.0 : le tutoriel (script Markdown, consignes, script embarqué) (29/10)
                BackupTests.Run,          // C58 — 1.1.0 : enregistrement différentiel et copies horodatées (30/10)
                ItemIgnoreTests.Run,     // C59 — 1.1.0 : « Ignorer partout » par écrit, .plot v44 (30/10)
                EncyclopediaTests.Run,   // C60 — 1.1.0 : l'Encyclopédie — export des fiches (pivot, HTML, .plot v45) (31/10)
                ExportManagerTests.Run,   // C80 — 2.0.0 : gestionnaire d'export (préréglages, plan, flux, sections Word, PDF en parties) (18/11)
                FineTypographyTests.Run,  // C82 — 2.0.0 : typographie fine — césure hybride (Liang), crénage, ligatures, petites capitales, PDF/X-1a (20/11)
                Batch0212Tests.Run,       // C95 — 2.0.0 : recherche désignée, place retrouvée, raccourci d'annotation (02/12)
                Lot23Tests.Run,           // C84 — 2.0.0 : lot 23 — éléments, lieu, tags et âge d'un événement, fiches en Markdown / CSV, voix haute, LISEZMOI, champs et forces du graphe (21/11)
                PdfXTests.Run,            // C85 — 2.0.0 : profil ICC livré, lecteur de PDF, contrôle PDF/X-1a:2003 par les objets (21/11)
                PdfImportTests.Run,       // C86 — 2.0.0 : import PDF — paragraphes déduits, dépendance PdfPig téléchargée et vérifiée (21/11)
                ScenesTests.Run,          // C88 — 2.0.0 : lot 27 — scènes et fiches de scène, Tableau (outliner), modèles de projet (21/11)
                SkinsTests.Run,           // C89 — 2.0.0 : lot 28 — skins : identifiants, seconde couleur, Encyclopédie en HTML et en PDF (21/11)
                AtelierTests.Run,         // C90 — 2.0.0 : lot 29 — Atelier : paquet PDFium, PDF modernes, contrôle d'impression, recomposition (21/11)
                ProfilesTests.Run,        // C93 — 2.0.0 : profils en choix de difficulté, « Moi-même » hérite du profil quitté (25/11)
                PileSectionsTests.Run,    // C113 — 2.0.0 : la Pile se souvient de ses sections (26/12)
                UniverseLockTests.Run,    // C112 — 2.0.0 : l'Univers se déverrouille à cinq personnages (26/12)
                ProofProfileTests.Run,    // C115 — 2.2.0 : le profil de correction — niveaux, familles, conflits, reprise des options, .plot (30/12)
                ProofGroupsTests.Run,     // C116 — 2.2.0 : le regroupement du panneau — par mot, par règle, noms inconnus, corriger les N (30/12)
                ProofScopeTests.Run,      // C125 — 2.2.0 : les écrits exclus des relevés de correction d'un livre (31/12)
                Compat22Tests.Run,        // C124 — 2.2.0 : un .plot d'avant s'ouvre, se réenregistre, sans clé nouvelle (30/12)
                PrintCheckTests.Run,      // C123 — 2.2.0 : le contrôle avant impression (30/12)
                GrammarContextTests.Run,  // C122 — 2.2.0 : la grammaire en contexte, par le vrai pont (30/12)
                NotebookTests.Run,        // C121 — 2.2.0 : le carnet de corrections — ancrage, états, import et export (30/12)
                CoherenceTests.Run,       // C120 — 2.2.0 : la cohérence du livre — capitale, trait d'union, accent, nom voisin (30/12)
                BookProofTests.Run,       // C119 — 2.2.0 : l'analyse du livre — cache par écrit, annulation, noms inconnus, voisins (30/12)
                LocutionsTests.Run,       // C118 — 2.2.0 : les locutions (dict/locutions-fr.tsv) et les petits signes (30/12)
                DialogueProofTests.Run,   // C117 — 2.2.0 : les dialogues à la norme de la maison — incise, guillemets, dernière réplique, deux-points (30/12)
                BenchTests.Run,           // C114 — 2.2.0 : le banc d'essai du correcteur — banc public, banc privé qui ne dit que des nombres (30/12)
                ProofingTests.Run,        // C93 — 2.0.0 : relecture — nature d'un cran d'annulation, bascules, verbes, synonymes par nature, ignorer défait (30/11)
                ColorCodesTests.Run,      // C92 — 2.0.0 : lot 31 — codes de couleur du sélecteur (RVB, HSL, CMJN, TSV, lecture HEX et RVB) (25/11)
                Lot30Tests.Run,           // C91 — 2.0.0 : lot 30 — palette nommée, listes de pages, compacteur de PDF, verrou par mot de passe (22/11)
                DebtTests.Run,            // C87 — 2.0.0 : dette — recomposition partielle, typographie en fenêtre, index par identifiant, annulation par différence (21/11)
                CatchUpTests.Run,         // C83 — 2.0.0 : rattrapages — un fichier par écrit, EPUBCheck, rétroliens, liste des événements, cartes exportées, conjugueur (20/11)
                ExportStructureTests.Run  // C81 — 2.0.0 : export, suite — structure, filtre d'ampleur, caractères absents, ebook, contrôle EPUB (20/11)
            };
            foreach (var suite in suites)
            {
                try
                {
                    suite(harness);
                }
                catch (Exception error)
                {
                    harness.Failed++;
                    harness.Total++;
                    Console.WriteLine("  SUITE EN ÉCHEC : " + error);
                }
            }
            Console.WriteLine();
            Console.WriteLine(harness.Total + " tests, " + harness.Failed + " échec"
                + (harness.Failed > 1 ? "s" : "") + ".");
            return harness.Failed == 0 ? 0 : 1;
        }
    }
}
