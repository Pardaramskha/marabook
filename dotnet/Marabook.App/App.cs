using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>L'application : la plate-forme du cœur, les réglages, le
    /// thème, la fenêtre principale.</summary>
    public class App : Application
    {
        public static Launch Launch { get; private set; }

        public override void Initialize()
        {
            // Le nom de l'application (12/10, Rémi) : sans lui, Avalonia bâtit
            // le menu d'application de macOS avec « Avalonia Application »
            // (titre de la barre du haut, « Masquer », « Quitter »), malgré le
            // CFBundleName du bundle.
            Name = Marabook.Model.AppInfo.Name;
            MacAppMenu.Install(this); // le menu de l'application, en français, sans « About Avalonia » (26/12)
            Launch = Launch.Parse(Program.Args);
            AppPlatform.Install();
            if (Launch.SettingsPath != null) AppSettings.PathOverride = Launch.SettingsPath;
            // Une sonde ou une capture n'écrit jamais dans le secours de l'utilisateur.
            if (Launch.Isolated) Persistence.RecoveryStore.Root =System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-recovery");
            // Ni dans ses copies horodatées (relecture du lot S, 30/12) : chaque sonde y laissait cinq dossiers.
            if (Launch.Isolated) Persistence.Backups.Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-sauvegardes");
            AppSettings.Load();
            if (Launch.Dark) AppSettings.DarkTheme = true;
            Chrome.Toggle(AppSettings.DarkTheme);
            // Les modules à code (26/10, Mental-O en DLC) : le registre posé
            // avant la lecture du dossier dlc ; une sonde ou une capture lit un
            // dossier vide, jamais les DLC de l'utilisateur.
            // MARABOOK_DLC_ROOT (26/10) : un dossier de DLC imposé — pour
            // sonder ou capturer AVEC un module (le dossier de l'utilisateur
            // n'est jamais lu par un lancement isolé).
            var dlcRoot = Environment.GetEnvironmentVariable("MARABOOK_DLC_ROOT");
            if (!string.IsNullOrEmpty(dlcRoot)) Marabook.Model.Modules.RootOverride = dlcRoot;
            else if (Launch.Isolated) Marabook.Model.Modules.RootOverride = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-dlc");
            Marabook.Model.Modules.CodeHost = CodeModuleHost.Instance;
            CodeModuleHost.Instance.SetDarkTheme(AppSettings.DarkTheme);
            // La pose d'une mise à jour (2.1.1) n'a besoin d'aucun module.
            if (Launch.InstallTarget == null)
            {
                try { Marabook.Model.Modules.Load(); }
                catch (Exception failure) { Marabook.Model.Modules.LastLoadError = failure.Message; }
            }
            RequestedThemeVariant = AppSettings.DarkTheme ? ThemeVariant.Dark : ThemeVariant.Light;
            // Le thème de base (gabarits des contrôles), ses ressources
            // remplacées par nos pinceaux, puis nos styles par-dessus.
            Styles.Add(new SimpleTheme());
            Theme.OverrideResources(Resources);
            Styles.Add(Theme.Build());
            ModalChrome.Install();
            Buttons.InstallNames(); // un nom pour chaque bouton, lecteurs d'écran (24/12)
            FootDiamond.Install(); // le losange du pied des menus et des listes déroulantes (skins « Museum », 25/11)
            TipDiagnostics.Install(); // le journal des infobulles, sur demande (MARABOOK_BULLES, 26/11)
            MacKeys.Install(); // macOS : la touche « < > » n'est pas la virgule (⌘< ouvrait « Ouvrir par le nom », 23/12)
            TabSlide.Install(); // la pastille des onglets glisse (skins « Museum », 25/11)
            PillPearl.Install(); // la perle des pilules (skins « Museum », 24/11) // l'habit des fenêtres de dialogue : cadre arrondi, barre de titre, voile (24/11)
            Skin.Install(this, Styles.Count - 1); // le fond et l'habillage du skin (21/11)
            SmoothScroll.Install(); // le défilement fluide à la molette, partout (0.50.0)
        }

        /// <summary>Bascule clair/sombre en direct (menu, Préférences).</summary>
        public static void ApplyTheme(bool dark)
        {
            Chrome.Toggle(dark);
            if (Current != null)
                Current.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            Accessibility.Apply(); // le zoom de l'interface, s'il est demandé (22/11) — avant les styles, qui en dépendent
            Skin.Apply(); // le fond, les styles et l'habillage du skin suivent (21/11)
            Accessibility.ApplyStyles(); // …puis ceux de l'accessibilité, s'ils ont changé (22/11)
        }

        /// <summary>La fenêtre principale, propriétaire des dialogues (null
        /// avant son ouverture).</summary>
        public static Window MainWindowOrNull
        {
            get
            {
                var desktop = Current == null ? null : Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
                return desktop == null ? null : desktop.MainWindow;
            }
        }

        /// <summary>Quitter (Application.Current.Shutdown() de WPF).</summary>
        public static void Exit()
        {
            var desktop = Current == null ? null : Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop != null) desktop.Shutdown();
        }

        public override void OnFrameworkInitializationCompleted()
        {
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop != null)
            {
                desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
                // LA POSE D'UNE MISE À JOUR (2.1.1, 29/12) : cette version, lancée depuis le dossier où elle a
                // été déballée, n'ouvre QUE sa fenêtre d'installation — ni projet, ni accueil, ni vérification.
                if (Launch.InstallTarget != null)
                {
                    desktop.MainWindow = new UpdateInstallWindow(UpdateInstaller.FromLaunch(Launch));
                    base.OnFrameworkInitializationCompleted();
                    return;
                }
                // UN FICHIER DE RELECTURE (2.0.0, 02/12) : double-cliqué, un .beta n'ouvre QUE le mode
                // relecture — ni projet, ni Pile, ni accueil. Illisible, on le dit et l'on quitte.
                if (Launch.BetaPath != null && !Launch.Probe && !Launch.Demo)
                {
                    try
                    {
                        var review = ReviewWindow.OpenReader(Launch.BetaPath);
                        review.ShowInTaskbar = true;
                        desktop.MainWindow = review;
                        // « --capture image.png relecture.beta » : la fenêtre rendue en PNG, puis quitter — de quoi
                        // vérifier ce chemin de lancement sans écran.
                        if (Launch.CapturePath != null)
                            review.Opened += delegate
                            {
                                var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                                timer.Tick += delegate
                                {
                                    timer.Stop();
                                    try
                                    {
                                        var size = new PixelSize((int)Math.Ceiling(review.Bounds.Width), (int)Math.Ceiling(review.Bounds.Height));
                                        using (var shot = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96, 96)))
                                        {
                                            shot.Render(review);
                                            shot.Save(Launch.CapturePath);
                                        }
                                        Console.WriteLine("RELECTURE OK — " + review.Title);
                                    }
                                    catch (Exception error) { Console.Error.WriteLine("capture : " + error.Message); }
                                    review.Close();
                                };
                                timer.Start();
                            };
                        base.OnFrameworkInitializationCompleted();
                        return;
                    }
                    catch (Exception failure)
                    {
                        var sorry = new Window { Width = 520, Height = 180, Title = "Marabook", WindowStartupLocation = WindowStartupLocation.CenterScreen, CanResize = false };
                        sorry.Content = new Avalonia.Controls.TextBlock
                        {
                            Text = "Cette relecture ne s'ouvre pas :\n\n" + failure.Message + "\n\n" + Launch.BetaPath,
                            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                            Margin = new Avalonia.Thickness(20)
                        };
                        desktop.MainWindow = sorry;
                        base.OnFrameworkInitializationCompleted();
                        return;
                    }
                }
                // Le système demande d'ouvrir un .plot (macOS) : écouté DÈS MAINTENANT — la fenêtre de
                // lancement retarde la naissance de la fenêtre principale, la demande l'attend (04/12).
                var activatable = TryGetFeature(typeof(IActivatableLifetime)) as IActivatableLifetime;
                if (activatable != null)
                    activatable.Activated += delegate(object sender, ActivatedEventArgs e)
                    {
                        var files = e as FileActivatedEventArgs;
                        if (files == null || files.Files.Count == 0) return;
                        var path = files.Files[0].TryGetLocalPath();
                        if (path == null) return;
                        if (_main != null) _main.OpenFromSystem(path); else _askedBySystem = path;
                    };
                // LA FENÊTRE DE LANCEMENT (04/12, Rémi) : l'image d'abord, au milieu de l'écran ; la question
                // des mises à jour part aussitôt sur un fil de fond ; la fenêtre principale se bâtit derrière
                // l'image, et ne se montre que GitHub ayant répondu (LaunchSplash).
                if (LaunchSplash.Wanted(Launch))
                {
                    var chrono = System.Diagnostics.Stopwatch.StartNew();
                    if (Marabook.Perf.Enabled)
                        try { Console.WriteLine("[lancement] du processus à la fenêtre de lancement : " + (int)(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds + " ms"); } catch { }
                    var early = Launch.Isolated ? null : MainWindow.StartEarlyUpdateCheck();
                    var splash = new LaunchSplash();
                    splash.WhenPainted(delegate
                    {
                        var painted = chrono.ElapsedMilliseconds;
                        var built = BuildMain(desktop);
                        if (Marabook.Perf.Enabled)
                            Console.WriteLine("[lancement] image dessinée en " + painted + " ms, fenêtre principale bâtie en " + (chrono.ElapsedMilliseconds - painted) + " ms"
                                + (early == null ? "" : early.All.IsCompleted ? ", GitHub avait déjà répondu" : ", GitHub n'a pas encore répondu"));
                        built.Opened += delegate { if (Marabook.Perf.Enabled) Console.WriteLine("[lancement] fenêtre principale à l'écran " + chrono.ElapsedMilliseconds + " ms après la fenêtre de lancement"); };
                        splash.HandOver(built, early == null ? null : early.All);
                    });
                    splash.Show();
                    base.OnFrameworkInitializationCompleted();
                    return;
                }
                BuildMain(desktop);
            }
            base.OnFrameworkInitializationCompleted();
        }

        private MainWindow _main;       // la fenêtre principale, une fois bâtie
        private string _askedBySystem;  // un .plot demandé par le système avant qu'elle n'existe

        /// <summary>Bâtit la fenêtre principale, la donne au cycle de vie et pose ses filets. Appelé
        /// d'emblée (lancements sans fenêtre de lancement : Avalonia la montre de lui-même) ou derrière
        /// la fenêtre de lancement (qui la montre le moment venu).</summary>
        private MainWindow BuildMain(IClassicDesktopStyleApplicationLifetime desktop)
        {
            {
                var window = new MainWindow(Launch);
                _main = window;
                desktop.MainWindow = window;
                if (_askedBySystem != null) { var asked = _askedBySystem; _askedBySystem = null; window.OpenFromSystem(asked); }
                // Fin de processus garantie (1.0.3-patch-b) : sur macOS, ⌘Q
                // fermait les fenêtres mais le processus restait (le point
                // sous l'icône du Dock), à tuer à la main. Quand Avalonia
                // annonce la sortie, tout est déjà écrit (réglages, verrou,
                // secours : la fermeture de la fenêtre) ; si la boucle
                // principale ne rend pas la main dans les trois secondes, le
                // processus s'arrête de lui-même.
                desktop.Exit += delegate(object sender, ControlledApplicationLifetimeExitEventArgs e)
                {
                    var code = e.ApplicationExitCode;
                    var watchdog = new System.Threading.Thread(delegate()
                    {
                        System.Threading.Thread.Sleep(3000);
                        Environment.Exit(code);
                    }) { IsBackground = true, Name = "fin-de-processus" };
                    watchdog.Start();
                };
                // (Les .plot que le système demande d'ouvrir — macOS : double-clic dans le Finder,
                // « Ouvrir avec », 1.0.3-patch-b — sont écoutés plus haut, avant la fenêtre de lancement.)
                // Le filet du secours (18/09, rebranché sur Avalonia le 28/09 :
                // il manquait, et tout clic droit fautif emportait le
                // processus sans rapport) : une erreur non rattrapée sur le
                // fil d'interface écrit le secours et le rapport, s'explique,
                // et l'application continue ; une erreur fatale ailleurs écrit
                // au moins le secours avant la chute.
                Avalonia.Threading.Dispatcher.UIThread.UnhandledException += delegate(object sender, Avalonia.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    if (Launch != null && Launch.Isolated) return; // les sondes veulent la chute et la pile
                    window.OnCrash(e.Exception);
                    e.Handled = true;
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    window.OnFatal(e.ExceptionObject as Exception);
                };
                return window;
            }
        }
    }
}
