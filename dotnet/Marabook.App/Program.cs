using System;
using System.IO;
using Avalonia;
using System.Collections.Generic;
using Avalonia.Media;

namespace Marabook.App
{
    /// <summary>Le point d'entrée de Marabook sur Avalonia (P1). Arguments :
    /// un chemin .plot (ouvert au démarrage) ; pour les sondes et captures :
    /// « --demo » (un projet d'exemple en mémoire), « --capture &lt;png&gt; »
    /// (la fenêtre rendue en PNG une fois posée, puis quitte), « --probe »
    /// (les vérifications de la sonde, OK/ÉCHEC sur la sortie, code de retour
    /// = échecs), « --save-probe » (enregistre le projet ouvert, ou un projet
    /// neuf, après chaque vue : OK / ERREUR + pile), « --dark », « --settings
    /// &lt;fichier&gt; ». Toute exécution
    /// de sonde ou de capture lit des réglages NEUFS dans un fichier
    /// temporaire : jamais ceux de l'utilisateur.</summary>
    public static class Program
    {
        public static string[] Args = new string[0];

        [STAThread]
        public static int Main(string[] args)
        {
            Args = args ?? new string[0];
            // « --reinitialiser-styles-globaux » (28/09) : les styles globaux
            // des réglages reviennent aux défauts de Marabook (nouvelle
            // empreinte : chaque projet les reprend à l'ouverture), sans
            // ouvrir l'application — un outil de support.
            if (Array.IndexOf(Args, "--reinitialiser-styles-globaux") >= 0)
            {
                var launch = Launch.Parse(Args);
                AppPlatform.Install();
                if (launch.SettingsPath != null) Settings.AppSettings.PathOverride = launch.SettingsPath;
                Settings.AppSettings.Load();
                Settings.AppSettings.GlobalStyles = Model.StyleSheet.CreateDefault();
                Settings.GlobalStyles.PushFromSettings(null); // empreinte neuve + enregistrement
                Console.WriteLine("Styles globaux remis aux défauts de Marabook.");
                return 0;
            }
            // « --convertir-dictionnaire <fichier> » (30/09) : le script de
            // migration d'un dictionnaire EXPORTÉ (.json Marabook, ou liste
            // .txt/.dic) vers le format à types, natures et flexion — écrit en
            // .json à côté, l'original gardé en .bak. Les .plot et les réglages
            // se convertissent d'eux-mêmes à l'ouverture (LexiconEntry.Migrate).
            var convertAt = Array.IndexOf(Args, "--convertir-dictionnaire");
            if (convertAt >= 0)
            {
                if (convertAt + 1 >= Args.Length) { Console.Error.WriteLine("Usage : --convertir-dictionnaire <fichier.json|.txt|.dic>"); return 2; }
                var source = Args[convertAt + 1];
                try
                {
                    var entries = Model.LexiconExchange.Read(source);
                    System.IO.File.Copy(source, source + ".bak", true);
                    var target = System.IO.Path.ChangeExtension(source, ".json");
                    Model.LexiconExchange.Export(entries, target);
                    Console.WriteLine(entries.Count + " entrée(s) converties dans " + target + " ; "
                        + Model.LexiconEntry.CountNeedingReview(entries) + " à revoir (pastille « migration nécessaire ») ; original gardé : " + source + ".bak");
                    return 0;
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine("Conversion impossible : " + error.Message);
                    return 1;
                }
            }
            // Les .plot s'ouvrent d'un double-clic si rien ne les ouvrait (22/09) —
            // jamais depuis une sonde ou une capture.
            // …ni depuis la pose d'une mise à jour (2.1.1) : elle tourne dans un dossier temporaire.
            var asked = Launch.Parse(Args);
            if (!asked.Isolated && asked.InstallTarget == null) FileAssociation.EnsureRegistered();
            var code = (Silent ? BuildSilentApp() : BuildAvaloniaApp()).StartWithClassicDesktopLifetime(Args);
            return Probes.Failures > 0 ? Probes.Failures : code;
        }

        /// <summary>LA SONDE SILENCIEUSE (25/11/2026, Rémi : « faire tourner la sonde vole mon focus et
        /// bourre mon écran de fenêtres ») : la sonde et ses cousines (--probe, --save-probe, --capture,
        /// --maj-test, --police, --pages…) tournent SANS ÉCRAN, sur les trois systèmes — la plateforme
        /// « headless » d'Avalonia à la place de celle du système : aucune fenêtre n'est créée chez lui,
        /// donc rien ne s'affiche, rien ne prend le clavier ni la souris, rien n'entre au Dock ou dans la
        /// barre des tâches. Le dessin reste le vrai (Skia) : les mesures de texte, les images de
        /// MARABOOK_PROBE_SHOTS et les captures sont celles de l'application.
        /// « --visible » (ou MARABOOK_PROBE_VISIBLE=1) rend les fenêtres, pour regarder une sonde tourner
        /// — ou pour jouer le vrai fenêtrage du système (la CI le fait : personne n'y travaille).
        /// « --demo » seul reste visible : c'est l'application que l'on regarde, elle ne quitte pas d'elle-même.
        /// Ce que le sans-écran ne joue pas : les fenêtres à part des menus et des infobulles (ils sont
        /// posés dans la fenêtre de l'application) — la sonde le dit quand elle saute un contrôle.</summary>
        public static bool Silent
        {
            get
            {
                if (!Launch.Parse(Args ?? new string[0]).Unattended) return false;
                if (Array.IndexOf(Args, "--visible") >= 0) return false;
                return Environment.GetEnvironmentVariable("MARABOOK_PROBE_VISIBLE") != "1";
            }
        }

        private static AppBuilder BuildSilentApp()
        {
            var builder = AppBuilder.Configure<App>().UseSkia();
            return Avalonia.Headless.AvaloniaHeadlessPlatformExtensions.UseHeadless(builder, new Avalonia.Headless.AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .WithInterFont()
                .With(Fallbacks())
                .LogToTrace();
        }

        /// <summary>LES POLICES DE SECOURS (25/11/2026) : où chercher un caractère que la police en cours n'a
        /// pas (« → », « ○ », « ✦ »…), AVANT de s'en remettre au système. Sans elles, sur macOS, un seul
        /// caractère introuvable faisait entrer la police « LastResort » (des cases à point d'interrogation,
        /// pour TOUS les caractères) dans les polices connues d'Avalonia ; de là, selon l'ordre de ses tables,
        /// elle pouvait servir de secours à des caractères que d'autres polices avaient pourtant — des flèches
        /// et des puces en cases, au hasard des polices déjà chargées (vu sous « Ascension »). Inter d'abord
        /// (embarquée : la même sur les trois systèmes), puis les polices de symboles de chaque système ;
        /// une police absente est simplement passée.</summary>
        private static FontManagerOptions Fallbacks()
        {
            var families = new[] { "fonts:Inter#Inter", "Apple Symbols", "Zapf Dingbats", "Arial Unicode MS", "Segoe UI Symbol", "Segoe UI", "DejaVu Sans", "Noto Sans Symbols", "Noto Sans Symbols 2" };
            var fallbacks = new List<FontFallback>();
            foreach (var family in families) fallbacks.Add(new FontFallback { FontFamily = new FontFamily(family) });
            return new FontManagerOptions { FontFallbacks = fallbacks };
        }

        /// <summary>La configuration Avalonia (aussi lue par le concepteur et
        /// les sondes headless). Inter : la même police d'interface sur les
        /// trois OS.</summary>
        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .With(Fallbacks())
                .LogToTrace();
        }
    }

    /// <summary>Ce que la ligne de commande demande.</summary>
    public sealed class Launch
    {
        public string PlotPath;     // un projet à ouvrir
        public string BetaPath;     // une relecture à ouvrir (2.0.0) : Marabook n'ouvre alors QUE le mode relecture
        public string CapturePath;  // rendre la fenêtre en PNG puis quitter
        public bool Demo;           // un projet d'exemple en mémoire (sondes, captures)
        public bool Probe;          // la sonde en place, puis quitter
        public bool AnimateGlobe;   // --animer-globe : ouvrir la premiere carte du monde entier au globe et lancer « Animer » (captures)
        public bool Dark;           // thème sombre forcé (captures)
        public bool Prefs;          // la capture montre les Préférences
        public string HelpImages;   // --images-aide <dossier> : fabrique les images des fenêtres d'aide sur le projet d'exemple, puis quitte (21/12)
        public string OpenTitle;    // --open <titre> : l'élément ouvert avant la capture (« journal » = le Journal)
        public string PinTitle;     // --pin <titre> : l'élément épinglé sur le côté avant la capture (hotfix 1.0.3-a)
        public bool PlanChart;      // --intensite : le plan ouvert montre son graphique d'intensité (hotfix 1.0.3-a)
        public bool SheetText;      // --texte-libre : la fiche ouverte montre son onglet Texte libre (hotfix 1.0.3-a)
        public bool Correction;     // --correction : le panneau des relevés ouvert sur le premier écrit (capture, 30/10)
        public string SelectTitle;  // --select <titre> : la tuile choisie dans le tableau ou la bibliothèque affichés (diagnostic de la sélection, 1.0.3)
        public string Tint;         // --tint #hex : la couleur posée sur cette tuile avant de la choisir
        public bool TintAfter;      // --tint-apres : …ou APRÈS l'avoir choisie (le tableau se rebâtit avec la carte sélectionnée)
        public bool UpdateRolledBack; // --maj-annulee : le script de mise à jour a remis l'ancienne version
        public int PrefsTab = -1;   // …ouvertes sur cet onglet (--tab N)
        public bool Lab;            // la capture montre la fenêtre de diagnostic du rendu
        public double Scale = 1;    // l'échelle de la capture (2 = pixels doublés)
        public string SettingsPath; // un settings.json à part
        public bool SaveProbe;      // --save-probe : ouvre le .plot donné, le marque modifié, l'enregistre (silencieux), dit OK ou la pile, quitte
        public string FontProbe;    // --police <famille> : dit comment la face se résout (graisse, simulations), puis quitte (29/09)
        public string PagesProbe;   // --pages <fichier.plot> : la pagination de chaque livre, texte par texte, compte seul contre PDF publié, puis quitte (09/10)
        public string GraphProbe;   // --graphe <fichier.plot> : le graphe relationnel du projet — noms cherchés et présences de chaque fiche, orphelins — puis quitte (28/10)
        public string EncyclopediaProbe, EncyclopediaFolder; // --encyclopedie <fichier.plot> <dossier> : l'Encyclopédie HTML de toutes les fiches, écrite dans le dossier, puis quitte (31/10)
        public string WordProbe;    // --mot <mot[,mot…]> : accepté ou refusé par le dictionnaire embarqué, radicaux ou suggestions, puis quitte (10/10)
        public string NamesProbe;    // --noms <fichier.plot> : les fiches manquantes (noms propres récurrents) du projet, puis quitte (12/10)
        public string SpellingProbe; // --ortho <fichier.plot> : les mots inconnus de chaque écrit (MARABOOK_ORTHO_FIND filtre les titres), puis quitte (10/10)
        public string InstallTarget; // --maj-poser <dossier> : CETTE version, déballée, s'installe dans ce dossier — la fenêtre de la mise à jour, rien d'autre (2.1.1, UpdateInstaller)
        public int InstallPid;       // --maj-pid <pid> : l'ancienne version, dont on attend la fermeture
        public string InstallTemp;   // --maj-temp <dossier> : le dossier de travail, où poser le signal de démarrage, effacé à la fin
        public string LocalUpdate;  // --maj-locale <dossier> : pose la version déballée dans ce dossier comme une mise à jour téléchargée, puis quitte — le banc d'essai de l'installation (29/12)
        public bool UpdateProbe;    // --maj-test : interroge GitHub, télécharge et déballe la dernière release comme au lancement, dit le résultat, quitte (01/10)

        /// <summary>Vrai pour un lancement qui fait son travail SEUL puis quitte (sonde, capture, diagnostic) :
        /// personne n'a besoin de le voir — il tourne sans écran (Program.Silent, 25/11).</summary>
        public bool Unattended { get { return Probe || CapturePath != null || SaveProbe || FontProbe != null || UpdateProbe || PagesProbe != null || GraphProbe != null || EncyclopediaProbe != null || WordProbe != null || SpellingProbe != null || NamesProbe != null; } }
        public bool Isolated { get { return Demo || Probe || CapturePath != null || SaveProbe || FontProbe != null || UpdateProbe || PagesProbe != null || GraphProbe != null || EncyclopediaProbe != null || WordProbe != null || SpellingProbe != null || NamesProbe != null; } }

        public static Launch Parse(string[] args)
        {
            var launch = new Launch();
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (arg == "--capture" && i + 1 < args.Length) { launch.CapturePath = args[++i]; continue; }
                if (arg == "--settings" && i + 1 < args.Length) { launch.SettingsPath = args[++i]; continue; }
                if (arg == "--demo") { launch.Demo = true; continue; }
                if (arg == "--images-aide" && i + 1 < args.Length) { launch.HelpImages = args[++i]; launch.Demo = true; launch.CapturePath = System.IO.Path.Combine(launch.HelpImages, "_fabrique.png"); continue; } // sans écran, isolé, comme une capture
                if (arg == "--probe") { launch.Probe = true; AppPlatform.SystemPythonAllowed = false; continue; }
                if (arg == "--dark") { launch.Dark = true; continue; }
                if (arg == "--prefs") { launch.Prefs = true; continue; }
                if (arg == "--animer-globe") { launch.AnimateGlobe = true; continue; } // capture : la premiere carte du monde entier, au globe, animee (lot 15)
                if (arg == "--maj-annulee") { launch.UpdateRolledBack = true; continue; }
                if (arg == "--open" && i + 1 < args.Length) { launch.OpenTitle = args[++i]; continue; }
                if (arg == "--select" && i + 1 < args.Length) { launch.SelectTitle = args[++i]; continue; }
                if (arg == "--pin" && i + 1 < args.Length) { launch.PinTitle = args[++i]; continue; }
                if (arg == "--texte-libre") { launch.SheetText = true; continue; }
                if (arg == "--intensite") { launch.PlanChart = true; continue; }
                if (arg == "--correction") { launch.Correction = true; continue; }
                if (arg == "--tint" && i + 1 < args.Length) { launch.Tint = args[++i]; continue; }
                if (arg == "--tint-apres") { launch.TintAfter = true; continue; }
                if (arg == "--tab" && i + 1 < args.Length) { int.TryParse(args[++i], out launch.PrefsTab); launch.Prefs = true; continue; }
                if (arg == "--lab") { launch.Lab = true; continue; }
                if (arg == "--save-probe") { launch.SaveProbe = true; continue; }
                if (arg == "--police" && i + 1 < args.Length) { launch.FontProbe = args[++i]; continue; } // diagnostic : comment la face se résout (29/09)
                if (arg == "--pages" && i + 1 < args.Length) { launch.PagesProbe = args[++i]; continue; } // diagnostic de la pagination d'un livre (09/10)
                if (arg == "--graphe" && i + 1 < args.Length) { launch.GraphProbe = args[++i]; continue; } // diagnostic du graphe relationnel (28/10)
                if (arg == "--encyclopedie" && i + 2 < args.Length) { launch.EncyclopediaProbe = args[++i]; launch.EncyclopediaFolder = args[++i]; continue; } // l'Encyclopédie HTML d'un projet (31/10)
                if (arg == "--mot" && i + 1 < args.Length) { launch.WordProbe = args[++i]; continue; } // diagnostic du dictionnaire (10/10)
                if (arg == "--ortho" && i + 1 < args.Length) { launch.SpellingProbe = args[++i]; continue; }
                if (arg == "--noms" && i + 1 < args.Length) { launch.NamesProbe = args[++i]; continue; } // diagnostic des fiches manquantes (12/10) // diagnostic de l'orthographe d'un projet (10/10)
                if (arg == "--maj-poser" && i + 1 < args.Length) { launch.InstallTarget = Path.GetFullPath(args[++i]); continue; }
                if (arg == "--maj-pid" && i + 1 < args.Length) { int.TryParse(args[++i], out launch.InstallPid); continue; }
                if (arg == "--maj-temp" && i + 1 < args.Length) { launch.InstallTemp = Path.GetFullPath(args[++i]); continue; }
                if (arg == "--maj-locale" && i + 1 < args.Length) { launch.LocalUpdate = Path.GetFullPath(args[++i]); continue; }
                if (arg == "--maj-test") { launch.UpdateProbe = true; continue; } // diagnostic de la mise à jour (01/10)
                if (arg == "--scale" && i + 1 < args.Length) { double.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out launch.Scale); continue; }
                if (arg.StartsWith("--", StringComparison.Ordinal)) continue;
                if (File.Exists(arg) && string.Equals(Path.GetExtension(arg), ".beta", StringComparison.OrdinalIgnoreCase)) { launch.BetaPath = Path.GetFullPath(arg); continue; }
                if (File.Exists(arg)) launch.PlotPath = Path.GetFullPath(arg);
            }
            if (launch.SettingsPath == null && launch.Isolated)
                launch.SettingsPath = Path.Combine(Path.GetTempPath(), "marabook-sonde-" + Guid.NewGuid().ToString("N") + ".json");
            return launch;
        }
    }
}
