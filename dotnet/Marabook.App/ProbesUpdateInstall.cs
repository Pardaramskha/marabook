using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>SONDE DE LA POSE D'UNE MISE À JOUR (2.1.1, 29/12/2026, Rémi) : fermer Marabook juste après
    /// une mise à jour le rouvrait sur l'ancienne version avec un message d'échec. La nouvelle version se
    /// pose elle-même dans une fenêtre (UpdateInstaller) : le moteur sur de faux dossiers, le retour
    /// arrière, le refus quand elle ne démarre pas, la fenêtre et ses deux issues.
    /// MARABOOK_PROBE_ONLY=installation la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeUpdateInstall(MainWindow shell)
        {
            Console.WriteLine("-- pose d'une mise à jour : la nouvelle version s'installe dans sa fenêtre, plus de retour arrière à la montre (2.1.1, 29/12)");
            var root = Path.Combine(Path.GetTempPath(), "marabook-sonde-pose-" + Guid.NewGuid().ToString("N"));
            var timeout = Updater.StartTimeoutSeconds;
            UpdateInstallWindow window = null;
            try
            {
                // ================================================== le moteur
                var job = PoseStage(root, "un");
                var steps = 0;
                var last = -1.0;
                var ordered = true;
                UpdateInstaller.Apply(job, delegate(string step, double fraction) { steps++; if (fraction < last) ordered = false; last = fraction; });
                Check(PoseRead(job.AppDir, Updater.Exe) == "nouveau" && PoseRead(job.AppDir, "a.txt") == "nouveau" && PoseRead(job.AppDir, Path.Combine("sous", "b.txt")) == "nouveau",
                    "la nouvelle version est copiée par-dessus l'ancienne, sous-dossiers compris");
                Check(PoseRead(job.AppDir, "garde.txt") == "ancien", "un fichier que la mise à jour ne connaît pas reste en place");
                Check(!Directory.Exists(job.AppDir + ".avant-maj") && !File.Exists(Path.Combine(job.AppDir, UpdateInstaller.ReadyMark)), "la sauvegarde est retirée une fois la copie vérifiée, le signal de démarrage n'est pas recopié");
                Check(steps >= 3 && ordered && last == 1, "l'avancement est annoncé, toujours croissant, jusqu'au bout (" + steps + " annonces)");

                // — la mise à jour déballée a disparu : rien n'est touché.
                job = PoseStage(root, "deux");
                File.Delete(Path.Combine(job.Content, Updater.Exe));
                UpdateInstaller.Failure failure = null;
                try { UpdateInstaller.Apply(job, null); } catch (UpdateInstaller.Failure f) { failure = f; }
                Check(failure != null && failure.RolledBack && PoseRead(job.AppDir, "a.txt") == "ancien" && !Directory.Exists(job.AppDir + ".avant-maj"), "mise à jour déballée disparue : refus, rien n'est modifié");

                // — la copie rate en route (Windows : un fichier tenu par un autre programme) : retour arrière.
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    job = PoseStage(root, "trois");
                    failure = null;
                    using (new FileStream(Path.Combine(job.AppDir, "sous", "z.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
                        try { UpdateInstaller.Apply(job, null); } catch (UpdateInstaller.Failure f) { failure = f; }
                    Check(failure != null && failure.RolledBack, "un fichier verrouillé pendant la copie : l'échec est dit, avec le retour arrière" + (failure == null ? "" : " — « " + failure.Message.Replace("\n", " ") + " »"));
                    Check(PoseRead(job.AppDir, Updater.Exe) == "ancien" && PoseRead(job.AppDir, "a.txt") == "ancien" && PoseRead(job.AppDir, Path.Combine("sous", "z.txt")) == "ancien",
                        "…l'ancienne version est revenue, fichier pour fichier");
                    Check(!File.Exists(Path.Combine(job.AppDir, "sous", "b.txt")) && !Directory.Exists(job.AppDir + ".avant-maj"), "…ce que la nouvelle avait ajouté est retiré, la sauvegarde aussi");
                }
                else Console.WriteLine("  (hors Windows : le verrou de fichier n'existe pas, le retour arrière en cours de copie n'est pas joué)");

                // ================================================== la nouvelle version ne démarre pas
                job = PoseStage(root, "quatre");
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) File.WriteAllText(Path.Combine(job.Content, Updater.Exe), "#!/bin/sh\nexit 3\n");
                Updater.StartTimeoutSeconds = 8;
                string refusal = null;
                var chrono = Stopwatch.StartNew();
                try { await Task.Run(delegate { Updater.Install(new Updater.Prepared { Info = new Updater.Info { Version = "9.9.9" }, Temp = job.Temp, Content = job.Content }, job.AppDir); }); }
                catch (Exception error) { refusal = error.Message; }
                Check(refusal != null && refusal.Contains("n'a pas pu démarrer") && PoseRead(job.AppDir, Updater.Exe) == "ancien" && PoseRead(job.AppDir, "a.txt") == "ancien",
                    "une nouvelle version qui ne démarre pas : l'ancienne le dit et reste en place, sans rien avoir touché (" + chrono.ElapsedMilliseconds + " ms)");

                // ================================================== la fenêtre
                job = PoseStage(root, "cinq");
                job.Pid = 0;
                UpdateInstaller.Job relaunched = null;
                UpdateInstaller.LaunchHook = delegate(UpdateInstaller.Job j) { relaunched = j; };
                window = new UpdateInstallWindow(job);
                window.Show();
                await Task.WhenAny(window.FinishedForProbe, Task.Delay(15000));
                for (var i = 0; i < 2; i++) await Settle();
                Check(File.Exists(Path.Combine(job.Temp, UpdateInstaller.ReadyMark)), "la fenêtre ouverte, elle pose le signal que l'ancienne version attend pour se fermer");
                Check(window.StageForProbe == UpdateInstallWindow.Stage.Done && PoseRead(job.AppDir, "a.txt") == "nouveau", "elle attend la fermeture, copie, et le dit : « " + window.HeadingForProbe + " »");
                Check(window.IsVisible && window.RestartForProbe.IsVisible && window.CloseForProbe.IsEnabled && window.FractionForProbe == 1,
                    "installation finie : la fenêtre RESTE ouverte, barre pleine, avec « Redémarrer Marabook » et « Fermer »");
                Check(relaunched == null, "rien n'est relancé tant qu'on ne le demande pas");
                Shot(window, "maj-installee.png");
                window.RestartForProbe.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(relaunched == job && !window.IsVisible, "« Redémarrer Marabook » relance l'application installée et ferme la fenêtre");

                relaunched = null;
                job = PoseStage(root, "six");
                job.Pid = 0;
                window = new UpdateInstallWindow(job);
                window.Show();
                await Task.WhenAny(window.FinishedForProbe, Task.Delay(15000));
                await Settle();
                window.CloseForProbe.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(!window.IsVisible && relaunched == null && PoseRead(job.AppDir, "a.txt") == "nouveau", "« Fermer » : la mise à jour reste installée, Marabook ne se rouvre pas");

                // — l'ancienne version ne se ferme pas encore : la fenêtre attend ; la fermer renonce, sans rien toucher.
                job = PoseStage(root, "sept");
                job.Pid = Process.GetCurrentProcess().Id;
                window = new UpdateInstallWindow(job);
                window.Show();
                for (var i = 0; i < 4; i++) await Settle();
                Check(window.StageForProbe == UpdateInstallWindow.Stage.Waiting && PoseRead(job.AppDir, "a.txt") == "ancien" && !window.RestartForProbe.IsVisible,
                    "tant que l'ancienne version tourne, la fenêtre attend : « " + window.StatusForProbe + " »");
                Shot(window, "maj-attente.png");
                window.Close();
                await Task.WhenAny(window.FinishedForProbe, Task.Delay(5000));
                await Settle();
                Check(window.StageForProbe == UpdateInstallWindow.Stage.Cancelled && PoseRead(job.AppDir, "a.txt") == "ancien" && !Directory.Exists(job.AppDir + ".avant-maj"),
                    "fermée pendant l'attente : la mise à jour est abandonnée, rien n'a été modifié");

                // — la copie rate : la fenêtre le dit et propose de relancer la version remise.
                job = PoseStage(root, "huit");
                job.Pid = 0;
                File.Delete(Path.Combine(job.Content, Updater.Exe));
                window = new UpdateInstallWindow(job);
                window.Show();
                await Task.WhenAny(window.FinishedForProbe, Task.Delay(15000));
                for (var i = 0; i < 2; i++) await Settle();
                Check(window.StageForProbe == UpdateInstallWindow.Stage.Failed && window.IsVisible && window.RestartForProbe.IsVisible && window.StatusForProbe.Contains("Rien n'a été modifié"),
                    "un échec : la fenêtre reste, dit pourquoi, et propose de relancer la version en place");
                Shot(window, "maj-echec.png");
                window.Close();
                await Settle();

                // ================================================== la ligne de commande
                var launch = Launch.Parse(new[] { "--maj-poser", job.AppDir, "--maj-pid", "4242", "--maj-temp", job.Temp });
                Check(launch.InstallTarget == Path.GetFullPath(job.AppDir) && launch.InstallPid == 4242 && launch.InstallTemp == Path.GetFullPath(job.Temp) && !launch.Unattended,
                    "« --maj-poser --maj-pid --maj-temp » : le contrat entre deux versions est lu");
            }
            catch (Exception error)
            {
                Check(false, "la sonde de la pose d'une mise à jour s'arrête : " + error);
            }
            finally
            {
                UpdateInstaller.LaunchHook = null;
                Updater.StartTimeoutSeconds = timeout;
                try { if (window != null && window.IsVisible) window.Close(); } catch { }
                await Settle();
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        /// <summary>Une fausse installation et une fausse mise à jour déballée, dans un dossier à part.</summary>
        private static UpdateInstaller.Job PoseStage(string root, string name)
        {
            var folder = Path.Combine(root, name);
            var app = Path.Combine(folder, "app");
            var temp = Path.Combine(folder, "travail");
            var content = Path.Combine(temp, "contenu");
            Directory.CreateDirectory(Path.Combine(app, "sous"));
            Directory.CreateDirectory(Path.Combine(content, "sous"));
            File.WriteAllText(Path.Combine(app, Updater.Exe), "ancien");
            File.WriteAllText(Path.Combine(app, "a.txt"), "ancien");
            File.WriteAllText(Path.Combine(app, "garde.txt"), "ancien");
            File.WriteAllText(Path.Combine(app, "sous", "z.txt"), "ancien");
            File.WriteAllText(Path.Combine(content, Updater.Exe), "nouveau");
            File.WriteAllText(Path.Combine(content, "a.txt"), "nouveau");
            File.WriteAllText(Path.Combine(content, "sous", "b.txt"), "nouveau");
            File.WriteAllText(Path.Combine(content, "sous", "z.txt"), "nouveau, plus long");
            return new UpdateInstaller.Job { AppDir = app, Content = content, Temp = temp, Pid = 0 };
        }

        private static string PoseRead(string folder, string name)
        {
            var path = Path.Combine(folder, name);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
    }
}
