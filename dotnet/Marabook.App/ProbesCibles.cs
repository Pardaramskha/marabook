using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Marabook.App
{
    // Les sondes ciblées (25/12/2026, Rémi). La sonde complète prend de six à
    // douze minutes : pendant qu'on travaille sur UNE partie de l'application,
    // on ne joue que les sondes de cette partie, et la complète se garde pour
    // les fusions dans dev.
    //
    //   MARABOOK_PROBE_ONLY=atelier            une partie
    //   MARABOOK_PROBE_ONLY=atelier,modules    plusieurs, dans l'ordre donné
    //   MARABOOK_PROBE_ONLY=?                  la liste des parties, sans rien jouer
    //   MARABOOK_PROBE_ONLY=module:<id>        l'essai qu'apporte un DLC
    //
    // Une clé inconnue est un ÉCHEC, avec la liste : avant, elle lançait la
    // sonde complète sans rien dire, et on attendait dix minutes pour rien.
    // Une sonde ajoutée ailleurs s'inscrit ici, avec la partie qu'elle couvre.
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

        private static readonly List<Target> Targets = new List<Target>
        {
            T("aide", "Centre d'aide, tutoriel, aide F1 des fenêtres", ProbeTutorial),
            T("acces", "noms des boutons pour les lecteurs d'écran, focus des fenêtres", ProbeAccessibility),
            T("atelier", "page Atelier, WGYC, tuile de la Toolbox", ProbeAtelier),
            T("modules", "DLC : contrat des modules, boîtes et outils apportés", ProbeModuleTools),
            T("lot30", "Atelier (suite), Préférences › Dépendances, repli de la Pile", ProbeLot30),
            T("export", "gestionnaire d'export, préréglages, EPUB, PDF", ProbeExport),
            T("images", "images dans les écrits : pose, cadre, page, gestion, exports", async delegate (MainWindow shell)
            {
                await ProbeImages(shell); await ProbeImagesFrame(shell); await ProbeImagesPage(shell);
                await ProbeImagesRevue(shell); await ProbeImagesGestion(shell); await ProbeImagesExports(shell);
            }),
            T("retouches", "retouche des images", ProbeRetouches),
            T("chapitrage", "Chapitrage & Pagination", ProbeChaptering),
            T("retouches2812", "Édition sans ralentissement, gabarits (zoom, annulation, faux texte, zones lisibles), séparateur de scène à l'export", ProbePatch2812),
            T("retouches2912", "place d'un écrit sans plantage, ruban des gabarits, pages vides, Tailles en Statistiques, calculateur d'impression", ProbePatch2912),
            T("installation", "pose d'une mise à jour : fenêtre d'installation, retour arrière, refus", ProbeUpdateInstall),
            T("tdm", "table des matières réglable (menu du rail, mise à jour), dépôt entre deux dossiers de la Pile", ProbeToc),
            T("relectures", "relectures : envoi, retour, fusion", ProbeReviews),
            T("relecture", "mode relecture de l'éditeur", ProbeProofing),
            T("correction", "correcteur : orthographe, grammaire, majuscule automatique", ProbeCorrection),
            T("sections", "sections personnalisées et agrégats des fiches", delegate (MainWindow shell) { return ProbeSections(); }),
            T("genealogie", "arbres généalogiques, liens de parenté", delegate (MainWindow shell) { return ProbeGenealogyBonds(); }),
            T("scenes", "scènes, modèles de projet", ProbeScenes),
            T("scindee", "vue scindée", ProbeSplit),
            T("interface", "interface allégée (26/12) : Univers verrouillé, Pile, ruban, retours, alertes", ProbeInterface),
            T("interface-skins", "interface allégée sous les neuf skins, clair et sombre ; ruban au zoom maximal", ProbeInterfaceSkins),
            T("lot2910", "ruban (Prépresse, Formatage), écrit de livre grisé, veuves et orphelines, palette (29/10)", async delegate (MainWindow shell)
            {
                // Dans la sonde complète, un écrit est déjà ouvert quand ce lot arrive : seule, elle en ouvre un.
                shell.HideVeilForProbe();
                foreach (var item in shell.Project.AllItems())
                    if (item.Kind == Marabook.Model.ItemKind.Text && item.Document != null && item.RootCategory().CategoryKey == Marabook.Model.Project.KeyWritings) { shell.Binder.SelectItem(item.Id, true); break; }
                for (var i = 0; i < 4; i++) await Settle();
                await ProbeFixes2910(shell);
            }),
            T("profils", "profils d'utilisation, sections de la Pile", ProbeProfiles),
            T("bulles", "infobulles", ProbeTips),
            T("museum", "Muséum des skins", ProbeMuseum),
            T("polices", "polices embarquées et importées", ProbeFonts),
            T("lanceur", "fenêtre d'accueil, projets récents", ProbeLauncher),
            T("import-plot", "import d'un .plot dans un autre", ProbePlotImport),
            T("rattrapages", "lot de rattrapages (novembre)", ProbeCatchUp),
            T("dette", "lot « dette » (novembre)", ProbeDebt),
            T("revue2412", "les neuf correctifs de la revue du 24/12", ProbeRevue2412),
            T("lot23", "lot 23", ProbeLot23),
            T("lot28", "lot 28 et nouveau projet", async delegate (MainWindow shell) { await ProbeLot28(shell); await ProbeNewProject(shell); }),
            T("lot31", "lot 31", ProbeLot31),
            T("lot0212", "lot du 2 décembre", ProbeBatch0212),
            T("lot0412", "lot du 4 décembre", ProbeBatch0412),
        };

        /// <summary>Joue les sondes nommées par MARABOOK_PROBE_ONLY. Vrai : la
        /// sonde s'arrête là (ciblée, liste, ou clé inconnue) ; faux : rien de
        /// demandé, la sonde complète continue.</summary>
        private static async Task<bool> RunTargeted(MainWindow shell)
        {
            var only = (Environment.GetEnvironmentVariable("MARABOOK_PROBE_ONLY") ?? "").Trim();
            if (only.Length == 0) return false;
            if (only.StartsWith("module:", StringComparison.Ordinal))
            {
                await ProbeModuleTrial(shell, only.Substring("module:".Length));
                return true;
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
            if (unknown.Count > 0 || chosen.Count == 0)
            {
                Console.WriteLine("Sondes ciblées (MARABOOK_PROBE_ONLY=clé[,clé…]) :");
                foreach (var target in Targets) Console.WriteLine("  " + target.Key.PadRight(13) + target.Covers);
                Console.WriteLine("  module:<id>  l'essai qu'apporte un DLC installé");
                foreach (var key in unknown) Check(false, "sonde ciblée inconnue : « " + key + " »");
                return true;
            }
            foreach (var target in chosen)
            {
                Console.WriteLine("-- sonde ciblée : " + target.Key + " (" + target.Covers + ")");
                await target.Run(shell);
            }
            return true;
        }
    }
}
