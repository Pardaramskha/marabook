using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace Marabook.App
{
    // Les cibles de la sonde (25/12/2026, Rémi ; refaites au lot S du chantier
    // Correcteur, 30/12/2026). La sonde complète EST la suite de toutes les
    // cibles, dans l'ordre de la liste : plus aucun contrôle hors cible.
    // Pendant qu'on travaille sur UNE partie de l'application, on ne joue que
    // les cibles de cette partie.
    //
    //   MARABOOK_PROBE_ONLY=atelier            une partie
    //   MARABOOK_PROBE_ONLY=atelier,modules    plusieurs, dans l'ordre donné
    //   MARABOOK_PROBE_ONLY=?                  la liste des parties, sans rien jouer
    //   MARABOOK_PROBE_ONLY=module:<id>        l'essai qu'apporte un DLC
    //
    // Une clé inconnue est un ÉCHEC, avec la liste : avant, elle lançait la
    // sonde complète sans rien dire, et on attendait dix minutes pour rien.
    // Une sonde ajoutée ailleurs s'inscrit ici, avec la partie qu'elle couvre.
    // Une cible prépare son propre état : elle doit passer seule, dans un
    // processus neuf (tools/sonde.ps1 les joue ainsi, à plusieurs de front),
    // comme à la suite des autres.
    public static partial class Probes
    {
        private sealed class Target
        {
            public string Key, Covers;
            public Func<MainWindow, Task> Run;
        }

        private static Target T(string key, string covers, Func<MainWindow, Task> run)
        {
            return new Target { Key = key, Covers = covers, Run = run };
        }

        // L'ordre est celui de l'ancienne sonde complète : le socle, puis les lots dans l'ordre où ils s'y
        // jouaient. « projet-neuf » reste en dernier : il change de projet.
        private static readonly List<Target> Targets = new List<Target>
        {
            T("coquille", "socle : coquille, Pile, éditeur composé, panneau des relevés, gabarits, pages du livre", ProbeShell),
            T("frappe", "socle : frappe, listes, liens, recherche, copier-coller, annulation, notes, PDF, dépôt de fichiers", ProbeTyping),
            T("vues", "socle : tour des vues, verrou du rail, onglets du livre, plans, mode wiki", ProbeViews),
            T("fiches", "socle : sous-catégories de fiches, hygiène des liens, macros de styles, projet actif, polices manquantes", ProbeSheets),
            T("fichier", "socle : aller-retour du .plot, colonne de droite, sélection multiple, thème, Préférences, dialogues", ProbeProjectFile),
            T("accueil", "socle : accueil, projet introuvable, mises à jour, nouveautés, fenêtres dans l'écran", ProbeWelcome),
            T("v110", "correctifs de la 1.1.0 : Pile en sections, tags, objectif d'un écrit, catalogue de polices", Probe110),
            T("profils", "profils d'utilisation, sections de la Pile", ProbeProfiles),
            T("relations", "diagramme relationnel", ProbeRelations),
            T("genealogie", "arbres généalogiques, liens de parenté", delegate (MainWindow shell) { return ProbeGenealogyBonds(); }),
            T("sections", "sections personnalisées et agrégats des fiches", delegate (MainWindow shell) { return ProbeSections(); }),
            T("onglets", "onglets de travail", ProbeTabs),
            T("graphe", "graphe relationnel", ProbeGraph),
            T("frises", "frises chronologiques", ProbeTimelines),
            T("cartes", "fragment, parallélisme, cartes, analyseur", ProbeMaps),
            T("export", "gestionnaire d'export, préréglages, EPUB, PDF", ProbeExport),
            T("rattrapages", "lot de rattrapages (novembre)", ProbeCatchUp),
            T("scindee", "vue scindée", ProbeSplit),
            T("scenes", "scènes, modèles de projet", ProbeScenes),
            T("lot28", "lot 28 : Tableau, « Précédent », sélection multiple, skins", ProbeLot28),
            T("atelier", "page Atelier, WGYC, tuile de la Toolbox", ProbeAtelier),
            T("lot30", "Atelier (suite), Préférences › Dépendances, repli de la Pile", ProbeLot30),
            T("modules", "DLC : contrat des modules, boîtes et outils apportés", ProbeModuleTools),
            T("revue2412", "les neuf correctifs de la revue du 24/12", ProbeRevue2412),
            T("acces", "noms des boutons pour les lecteurs d'écran, focus des fenêtres", ProbeAccessibility),
            T("lot31", "lot 31", ProbeLot31),
            T("carnet", "carnet de corrections : relevés, états, import et export (2.2.0)", ProbeCarnet),
            T("controle-impression", "contrôle avant impression : la liste du livre (2.2.0)", ProbeControleImpression),
            T("correction-livre", "page Correction : tout le livre — analyse, noms inconnus, écartés (2.2.0)", ProbeCorrectionLivre),
            T("locutions", "locutions et petits signes : vérificateur, niveaux, corrections (2.2.0)", ProbeLocutions),
            T("dialogue-norme", "dialogues à la norme de la maison : vérificateur, niveaux, corrections (2.2.0)", ProbeDialogueNorme),
            T("panneau", "panneau de correction : niveaux, groupes, corriger, écarter (2.2.0)", ProbePanneau),
            T("refonte3112", "onglets Correction et Maquette prépresse du Livre, « Ignorer » et « ⋮ », infobulles courtes (2.2.0)", ProbeRefonte3112),
            T("reglages", "réglages de correction : page, profils, niveaux (2.2.0)", ProbeReglages),
            T("museum", "Muséum des skins", ProbeMuseum),
            T("dette", "lot « dette » (novembre)", ProbeDebt),
            T("retouches", "retouche des images", ProbeRetouches),
            T("chapitrage", "Chapitrage & Pagination", ProbeChaptering),
            T("retouches2812", "Édition sans ralentissement, gabarits (zoom, annulation, faux texte, zones lisibles), séparateur de scène à l'export", ProbePatch2812),
            T("retouches2912", "place d'un écrit sans plantage, ruban des gabarits, pages vides, Tailles en Statistiques, calculateur d'impression", ProbePatch2912),
            T("installation", "pose d'une mise à jour : fenêtre d'installation, retour arrière, refus", ProbeUpdateInstall),
            T("tdm", "table des matières réglable (menu du rail, mise à jour), dépôt entre deux dossiers de la Pile", ProbeToc),
            T("relectures", "relectures : envoi, retour, fusion", ProbeReviews),
            T("lanceur", "fenêtre d'accueil, projets récents", ProbeLauncher),
            T("polices", "polices embarquées et importées", ProbeFonts),
            T("import-plot", "import d'un .plot dans un autre", ProbePlotImport),
            T("images", "images dans les écrits : pose, cadre, page, gestion, exports", async delegate (MainWindow shell)
            {
                await ProbeImages(shell); await ProbeImagesFrame(shell); await ProbeImagesPage(shell);
                await ProbeImagesRevue(shell); await ProbeImagesGestion(shell); await ProbeImagesExports(shell);
            }),
            T("lot0412", "lot du 4 décembre", ProbeBatch0412),
            T("lot0212", "lot du 2 décembre", ProbeBatch0212),
            T("relecture", "mode relecture de l'éditeur", ProbeProofing),
            T("correction", "correcteur : orthographe, grammaire, majuscule automatique", ProbeCorrection),
            T("lot23", "lot 23", ProbeLot23),
            T("dialogues", "passe des dialogues", ProbeDialogues),
            T("lot2910", "ruban (Prépresse, Formatage), écrit de livre grisé, veuves et orphelines, palette (29/10)", async delegate (MainWindow shell)
            {
                // Seule, elle ouvre un écrit ; à la suite des autres, elle s'assure qu'il y en a un.
                shell.HideVeilForProbe();
                foreach (var item in shell.Project.AllItems())
                    if (item.Kind == Marabook.Model.ItemKind.Text && item.Document != null && item.RootCategory().CategoryKey == Marabook.Model.Project.KeyWritings) { shell.Binder.SelectItem(item.Id, true); break; }
                for (var i = 0; i < 4; i++) await Settle();
                await ProbeFixes2910(shell);
            }),
            T("interface", "interface allégée (26/12) : Univers verrouillé, Pile, ruban, retours, alertes", ProbeInterface),
            T("interface-skins", "interface allégée sous les neuf skins, clair et sombre ; ruban au zoom maximal", ProbeInterfaceSkins),
            T("bulles", "infobulles", ProbeTips),
            T("aide", "Centre d'aide, tutoriel, aide F1 des fenêtres", ProbeTutorial),
            T("projet-neuf", "le projet neuf s'ouvre à sa création", ProbeNewProject),
        };

        /// <summary>Joue les cibles nommées par MARABOOK_PROBE_ONLY, ou toutes : la sonde complète.</summary>
        private static async Task RunTargets(MainWindow shell)
        {
            var only = (Environment.GetEnvironmentVariable("MARABOOK_PROBE_ONLY") ?? "").Trim();
            if (only.StartsWith("module:", StringComparison.Ordinal))
            {
                await ProbeModuleTrial(shell, only.Substring("module:".Length));
                return;
            }
            var chosen = new List<Target>();
            var unknown = new List<string>();
            foreach (var part in only.Split(','))
            {
                var key = part.Trim();
                if (key.Length == 0 || key == "?") continue;
                var found = Targets.Find(delegate (Target t) { return t.Key == key; });
                if (found == null) unknown.Add(key); else if (!chosen.Contains(found)) chosen.Add(found);
            }
            if (only.Length > 0 && (unknown.Count > 0 || chosen.Count == 0))
            {
                Console.WriteLine("Sondes ciblées (MARABOOK_PROBE_ONLY=clé[,clé…]) :");
                // Deux espaces au moins entre la clé et ce qu'elle couvre : tools/sonde.ps1 lit cette liste.
                foreach (var target in Targets) Console.WriteLine("  " + target.Key.PadRight(16) + "  " + target.Covers);
                Console.WriteLine("  module:<id>       l'essai qu'apporte un DLC installé");
                foreach (var key in unknown) Check(false, "sonde ciblée inconnue : « " + key + " »");
                return;
            }
            if (only.Length == 0) chosen.AddRange(Targets);

            var timings = new List<KeyValuePair<string, double>>();
            foreach (var target in chosen)
            {
                Console.WriteLine("-- sonde ciblée : " + target.Key + " (" + target.Covers + ")");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int settlesBefore = _settles, checksBefore = _checks;
                var waitedBefore = SettleSeconds;
                // Une exception dans une cible est UN échec : les cibles suivantes se jouent quand même.
                // Une cible qui MESURE une durée garde partout le repos d'avant le lot S (voir Probes.Restful).
                Restful = MeasuringTargets.Contains(target.Key);
                try { await target.Run(shell); }
                catch (Exception error)
                {
                    Failures++;
                    Console.WriteLine("  ÉCHEC  exception dans la cible « " + target.Key + " » : " + error);
                }
                var seconds = clock.Elapsed.TotalSeconds;
                timings.Add(new KeyValuePair<string, double>(target.Key, seconds));
                Console.WriteLine("-- durée : " + target.Key + " : " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s · " + (_checks - checksBefore) + " contrôles · "
                    + (_settles - settlesBefore) + " appels à Settle() · " + (SettleSeconds - waitedBefore).ToString("0.0", CultureInfo.InvariantCulture) + " s d'attente");
            }
            if (timings.Count > 10)
            {
                timings.Sort(delegate (KeyValuePair<string, double> a, KeyValuePair<string, double> b) { return b.Value.CompareTo(a.Value); });
                Console.WriteLine("-- les dix cibles les plus longues :");
                for (var i = 0; i < 10; i++)
                    Console.WriteLine("   " + timings[i].Key.PadRight(15) + timings[i].Value.ToString("0.0", CultureInfo.InvariantCulture) + " s");
            }
        }
    }
}
