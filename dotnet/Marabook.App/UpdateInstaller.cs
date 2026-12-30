using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LA POSE D'UNE MISE À JOUR (2.1.1, 29/12/2026, Rémi). Avant, un script (maj.cmd / maj.sh)
    /// attendait la fermeture de Marabook, recopiait les fichiers, relançait l'application puis, DIX
    /// SECONDES plus tard, regardait si elle tournait encore : sinon il remettait l'ancienne version et la
    /// relançait avec « La mise à jour n'a pas pu démarrer ». Fermer Marabook dans ces dix secondes passait
    /// donc pour un plantage — l'application se rouvrait seule, sur l'ancienne version, avec ce message.
    ///
    /// Maintenant, c'est la NOUVELLE version, lancée depuis le dossier où elle a été déballée
    /// (« --maj-poser »), qui fait le travail dans une fenêtre : elle attend la fermeture de l'ancienne,
    /// sauvegarde, copie, vérifie, puis propose « Redémarrer Marabook » ou « Fermer ». Rien n'est deviné
    /// à la montre : si elle ne démarre pas, l'ancienne version le sait avant d'avoir touché à quoi que ce
    /// soit (Updater.Install attend son signal) ; si la copie rate, l'ancienne version est remise et la
    /// fenêtre le dit.
    ///
    /// CONTRAT ENTRE VERSIONS : une version N lance l'exécutable de la version N+1 avec
    /// « --maj-poser &lt;dossier de l'application&gt; --maj-pid &lt;pid&gt; --maj-temp &lt;dossier de travail&gt; »
    /// et attend le fichier <see cref="ReadyMark"/> dans le dossier de travail. Ces noms ne changent plus.</summary>
    public static class UpdateInstaller
    {
        /// <summary>Le signal « la nouvelle version a démarré », posé dans le dossier de travail.</summary>
        public const string ReadyMark = "installeur-pret";
        /// <summary>Les dossiers de travail que l'on s'autorise à effacer portent ce préfixe (Updater.Prepare).</summary>
        public const string TempPrefix = "marabook-maj-";

        public sealed class Job
        {
            public string AppDir;   // le dossier de l'application installée (sur macOS : …/Marabook.app/Contents/MacOS)
            public string Content;  // le dossier déballé de la nouvelle version (celui de l'exécutable)
            public string Temp;     // le dossier de travail, effacé à la fin
            public int Pid;         // l'ancienne version, à attendre
        }

        /// <summary>La pose a raté ; <see cref="RolledBack"/> dit si la version d'avant est utilisable
        /// (jamais touchée, ou remise en place).</summary>
        public sealed class Failure : Exception
        {
            public bool RolledBack;
            public Failure(string message, bool rolledBack, Exception inner) : base(message, inner) { RolledBack = rolledBack; }
        }

        /// <summary>Sonde : ce qui relance l'application à la place du vrai lancement.</summary>
        public static Action<Job> LaunchHook;

        public static Job FromLaunch(Launch launch)
        {
            return new Job
            {
                AppDir = launch.InstallTarget,
                Pid = launch.InstallPid,
                Temp = launch.InstallTemp,
                Content = AppContext.BaseDirectory.TrimEnd('\\', '/')
            };
        }

        public static void MarkReady(Job job)
        {
            try { if (!string.IsNullOrEmpty(job.Temp) && Directory.Exists(job.Temp)) File.WriteAllText(Path.Combine(job.Temp, ReadyMark), "ok"); }
            catch { }
        }

        /// <summary>Attend que l'ancienne version ait quitté. Faux si l'on a renoncé entre-temps.</summary>
        public static bool WaitForExit(int pid, Func<bool> cancelled)
        {
            if (pid <= 0) return true;
            while (true)
            {
                if (cancelled != null && cancelled()) return false;
                try
                {
                    using (var process = Process.GetProcessById(pid))
                        if (process.HasExited) return true;
                }
                catch (ArgumentException) { return true; }          // plus de processus à ce numéro
                catch (InvalidOperationException) { return true; }
                catch (Exception) { return true; }                   // illisible : on n'attend pas pour toujours
                Thread.Sleep(200);
            }
        }

        /// <summary>Sauvegarde, copie, vérification. <paramref name="report"/> reçoit l'étape et son
        /// avancement (0 à 1). Lève <see cref="Failure"/> ; l'ancienne version est alors revenue si elle
        /// avait été touchée.</summary>
        public static void Apply(Job job, Action<string, double> report)
        {
            if (report == null) report = delegate { };
            var app = job.AppDir.TrimEnd('\\', '/');
            var content = job.Content.TrimEnd('\\', '/');
            if (!File.Exists(Path.Combine(content, Updater.Exe)))
                throw new Failure("La mise à jour déballée a disparu (" + content + ").\n\nRien n'a été modifié.", true, null);
            if (!Directory.Exists(app))
                throw new Failure("Le dossier de Marabook est introuvable (" + app + ").", false, null);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) ApplyManaged(app, content, report);
            else ApplyUnix(app, content, report);
        }

        // ------------------------------------------------------------ Windows : copie fichier par fichier

        private static void ApplyManaged(string app, string content, Action<string, double> report)
        {
            var backup = app + ".avant-maj";
            var before = RelativeFiles(app);
            try
            {
                report("Sauvegarde de la version installée…", 0);
                if (Directory.Exists(backup)) Directory.Delete(backup, true);
                for (var i = 0; i < before.Count; i++)
                {
                    CopyFile(Path.Combine(app, before[i]), Path.Combine(backup, before[i]));
                    if (i % 20 == 0) report("Sauvegarde de la version installée…", 0.35 * i / Math.Max(1, before.Count));
                }
            }
            catch (Exception error)
            {
                try { if (Directory.Exists(backup)) Directory.Delete(backup, true); } catch { }
                throw new Failure("La version installée n'a pas pu être sauvegardée : " + error.Message + "\n\nRien n'a été modifié.", true, error);
            }
            try
            {
                var incoming = RelativeFiles(content);
                for (var i = 0; i < incoming.Count; i++)
                {
                    if (incoming[i] == ReadyMark) continue;
                    CopyFile(Path.Combine(content, incoming[i]), Path.Combine(app, incoming[i]));
                    if (i % 20 == 0) report("Copie de la nouvelle version…", 0.35 + 0.55 * i / Math.Max(1, incoming.Count));
                }
                report("Vérification…", 0.92);
                foreach (var name in incoming)
                {
                    if (name == ReadyMark) continue;
                    var target = new FileInfo(Path.Combine(app, name));
                    if (!target.Exists || target.Length != new FileInfo(Path.Combine(content, name)).Length)
                        throw new IOException("le fichier « " + name + " » n'est pas arrivé entier");
                }
            }
            catch (Exception error)
            {
                var back = Restore(app, backup, before);
                throw new Failure("La nouvelle version n'a pas pu être copiée : " + error.Message
                    + (back ? "\n\nLa version précédente a été remise en place." : "\n\nLa version précédente n'a pas pu être remise entièrement : sa copie est dans « " + backup + " »."), back, error);
            }
            try { Directory.Delete(backup, true); } catch { }
            try { Updater.NoteInstalledVersion(app, AppInfo.Version); } catch { }
            report("Terminé", 1);
        }

        /// <summary>Remet la sauvegarde : ses fichiers par-dessus, puis ce que la nouvelle version avait
        /// ajouté est retiré. Faux si tout n'est pas revenu (la sauvegarde est alors gardée).</summary>
        private static bool Restore(string app, string backup, List<string> before)
        {
            var ok = true;
            foreach (var name in before)
                try
                {
                    // Un fichier que la copie n'avait pas encore atteint est resté tel quel : on n'y touche pas
                    // (celui qui a fait échouer la copie est peut-être encore tenu).
                    var saved = new FileInfo(Path.Combine(backup, name));
                    var current = new FileInfo(Path.Combine(app, name));
                    if (current.Exists && current.Length == saved.Length && current.LastWriteTimeUtc == saved.LastWriteTimeUtc) continue;
                    CopyFile(saved.FullName, current.FullName);
                }
                catch { ok = false; }
            if (!ok) return false;
            var kept = new HashSet<string>(before, StringComparer.OrdinalIgnoreCase);
            foreach (var name in RelativeFiles(app))
                if (!kept.Contains(name))
                    try { File.Delete(Path.Combine(app, name)); } catch { }
            try { Directory.Delete(backup, true); } catch { }
            return true;
        }

        private static List<string> RelativeFiles(string folder)
        {
            var list = new List<string>();
            var root = folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                list.Add(file.Substring(root.Length));
            return list;
        }

        /// <summary>Une copie qui insiste : un antivirus ou l'ancienne version qui finit de se fermer
        /// tiennent parfois un fichier un instant.</summary>
        private static void CopyFile(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(to))
                    {
                        var attributes = File.GetAttributes(to);
                        if ((attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(to, attributes & ~FileAttributes.ReadOnly);
                    }
                    File.Copy(from, to, true);
                    return;
                }
                catch (Exception error)
                {
                    if (attempt >= 5 || !(error is IOException || error is UnauthorizedAccessException)) throw;
                    Thread.Sleep(400);
                }
            }
        }

        // ------------------------------------------------------------ macOS, Linux : les commandes du script d'avant

        private static void ApplyUnix(string app, string content, Action<string, double> report)
        {
            var exe = Path.Combine(app, Updater.Exe);
            var bundle = Updater.BundleOf(app);
            var newBundle = Updater.BundleOf(content);
            var swap = bundle != null && newBundle != null; // macOS, bundle contre bundle (1.0.3-patch-b)
            var backup = (swap ? bundle : app) + ".avant-maj";
            report("Sauvegarde de la version installée…", 0.05);
            if (swap)
            {
                // Le Marabook.app entier est remplacé : l'ancien mis de côté (mv, atomique), le nouveau
                // copié à sa place ; si la copie rate, l'ancien revient.
                if (Sh("rm -rf " + Q(backup) + " && mv " + Q(bundle) + " " + Q(backup)) != 0)
                    throw new Failure("La version installée n'a pas pu être mise de côté.\n\nRien n'a été modifié.", true, null);
                report("Copie de la nouvelle version…", 0.4);
                if (Sh("cp -a " + Q(newBundle) + " " + Q(bundle)) != 0 || !File.Exists(exe))
                {
                    var back = Sh("rm -rf " + Q(bundle) + " && mv " + Q(backup) + " " + Q(bundle)) == 0;
                    throw new Failure("La nouvelle version n'a pas pu être copiée." + (back ? "\n\nLa version précédente a été remise en place." : "\n\nLa version précédente est dans « " + backup + " »."), back, null);
                }
                Sh("xattr -dr com.apple.quarantine " + Q(bundle) + " 2>/dev/null"); // jamais bloqué par Gatekeeper au relancement
            }
            else
            {
                // À plat (Linux, ou macOS sans bundle) : le dossier de l'exécutable est recopié par-dessus.
                if (Sh("rm -rf " + Q(backup) + " && cp -a " + Q(app) + " " + Q(backup)) != 0)
                {
                    Sh("rm -rf " + Q(backup));
                    throw new Failure("La version installée n'a pas pu être sauvegardée.\n\nRien n'a été modifié.", true, null);
                }
                report("Copie de la nouvelle version…", 0.4);
                if (Sh("cp -a " + Q(content) + "/. " + Q(app) + "/") != 0 || !File.Exists(exe))
                {
                    var back = Sh("cp -a " + Q(backup) + "/. " + Q(app) + "/") == 0;
                    if (back) Sh("rm -rf " + Q(backup));
                    throw new Failure("La nouvelle version n'a pas pu être copiée." + (back ? "\n\nLa version précédente a été remise en place." : "\n\nLa version précédente est dans « " + backup + " »."), back, null);
                }
                Sh("rm -f " + Q(Path.Combine(app, ReadyMark)));
            }
            report("Vérification…", 0.92);
            Sh("chmod +x " + Q(exe));
            Sh("rm -rf " + Q(backup));
            report("Terminé", 1);
        }

        private static string Q(string path) { return "'" + path.Replace("'", "'\\''") + "'"; }

        private static int Sh(string command)
        {
            try
            {
                var start = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, CreateNoWindow = true };
                start.ArgumentList.Add("-c");
                start.ArgumentList.Add(command);
                using (var process = Process.Start(start))
                {
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }
            catch { return -1; }
        }

        // ------------------------------------------------------------ la suite : relancer, nettoyer

        /// <summary>Relance Marabook depuis son dossier d'installation. MARABOOK_MAJ_ARGS (banc d'essai) :
        /// des arguments à lui passer — une sonde le relance sur des réglages à part.</summary>
        public static void Relaunch(Job job)
        {
            if (LaunchHook != null) { LaunchHook(job); return; }
            var exe = Path.Combine(job.AppDir.TrimEnd('\\', '/'), Updater.Exe);
            var start = new ProcessStartInfo(exe, Environment.GetEnvironmentVariable("MARABOOK_MAJ_ARGS") ?? "")
            {
                UseShellExecute = false,
                WorkingDirectory = job.AppDir
            };
            Process.Start(start);
        }

        /// <summary>Efface le dossier de travail une fois cette fenêtre fermée — elle tourne dedans et ne
        /// peut pas l'effacer elle-même. Seulement un dossier créé par Updater.Prepare.</summary>
        public static void CleanLater(Job job)
        {
            try
            {
                var temp = (job.Temp ?? "").TrimEnd('\\', '/');
                if (temp.Length == 0 || !Directory.Exists(temp)) return;
                if (!Path.GetFileName(temp).StartsWith(TempPrefix, StringComparison.Ordinal)) return;
                ProcessStartInfo start;
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    start = new ProcessStartInfo("cmd.exe", "/c \"ping 127.0.0.1 -n 4 >nul & rmdir /s /q \"" + temp + "\"\"") { WindowStyle = ProcessWindowStyle.Hidden };
                else
                {
                    start = new ProcessStartInfo("/bin/sh");
                    start.ArgumentList.Add("-c");
                    start.ArgumentList.Add("sleep 3; rm -rf " + Q(temp));
                }
                start.CreateNoWindow = true;
                start.UseShellExecute = false;
                start.WorkingDirectory = Path.GetTempPath();
                Process.Start(start);
            }
            catch { }
        }
    }

    /// <summary>La fenêtre de la mise à jour (2.1.1) : ouverte tout le temps de l'installation, elle dit
    /// l'étape et l'avancement, puis laisse le choix — « Redémarrer Marabook » ou « Fermer ». Elle ne se
    /// ferme pas pendant la copie ; avant (l'ancienne version se ferme encore), la fermer renonce à la
    /// mise à jour sans rien avoir touché.</summary>
    public class UpdateInstallWindow : Window
    {
        public enum Stage { Waiting, Working, Done, Failed, Cancelled }

        private readonly UpdateInstaller.Job _job;
        private readonly TextBlock _heading, _status;
        private readonly Border _track, _fill;
        private readonly Button _restart, _close;
        private readonly TaskCompletionSource<bool> _finished = new TaskCompletionSource<bool>();
        private Stage _stage = Stage.Waiting;
        private double _fraction;
        private volatile bool _cancelled;
        private bool _cleaned;

        public Stage StageForProbe { get { return _stage; } }
        public Task FinishedForProbe { get { return _finished.Task; } }
        public string StatusForProbe { get { return _status.Text; } }
        public string HeadingForProbe { get { return _heading.Text; } }
        public Button RestartForProbe { get { return _restart; } }
        public Button CloseForProbe { get { return _close; } }
        public double FractionForProbe { get { return _fraction; } }

        public UpdateInstallWindow(UpdateInstaller.Job job)
        {
            _job = job;
            Title = "Mise à jour de Marabook";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            ShowInTaskbar = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Chrome.RaisedBg;

            var panel = new StackPanel { Margin = new Thickness(20, 18, 20, 16) };
            _heading = new TextBlock { Text = "Installation de Marabook " + AppInfo.Version, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap };
            panel.Children.Add(_heading);
            _status = new TextBlock { Text = "Marabook se ferme…", FontSize = 13, Foreground = Chrome.SoftText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Tag = "update-status" };
            panel.Children.Add(_status);
            _fill = new Border { Background = Chrome.Accent, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Chrome.Border, Margin = new Thickness(0, 14, 0, 0), Child = _fill, Tag = "update-progress" };
            _track.SizeChanged += delegate { ShowFraction(_fraction); };
            panel.Children.Add(_track);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            _close = Buttons.Text("Fermer", null, Buttons.Bar, Buttons.Look.Outline);
            _close.MinWidth = 88;
            _close.Tag = "update-close";
            _close.Click += delegate { Close(); };
            _restart = Buttons.Text("Redémarrer Marabook", null, Buttons.Bar, Buttons.Look.Primary);
            _restart.Margin = new Thickness(8, 0, 0, 0);
            _restart.Tag = "update-restart";
            _restart.IsVisible = false;
            _restart.Click += delegate
            {
                try { UpdateInstaller.Relaunch(_job); }
                catch (Exception error) { _status.Text = "Marabook n'a pas pu être relancé : " + error.Message; return; }
                Close();
            };
            row.Children.Add(_close);
            row.Children.Add(_restart);
            panel.Children.Add(row);
            Content = panel;

            Opened += delegate { Start(); };
            Closing += delegate(object sender, WindowClosingEventArgs e)
            {
                // Pendant la copie, on ne ferme pas : une installation à moitié posée ne démarre plus.
                if (_stage == Stage.Working) { e.Cancel = true; return; }
                _cancelled = true;
            };
            Closed += delegate
            {
                if (_cleaned) return;
                _cleaned = true;
                UpdateInstaller.CleanLater(_job);
            };
        }

        private void Start()
        {
            UpdateInstaller.MarkReady(_job);
            Task.Factory.StartNew(delegate
            {
                if (!UpdateInstaller.WaitForExit(_job.Pid, delegate { return _cancelled; }))
                {
                    Post(delegate { _stage = Stage.Cancelled; _finished.TrySetResult(false); });
                    return;
                }
                var refused = false;
                Dispatcher.UIThread.InvokeAsync(delegate
                {
                    // La fenêtre fermée à l'instant même : on ne commence pas.
                    if (_cancelled) { refused = true; _stage = Stage.Cancelled; return; }
                    _stage = Stage.Working;
                    _close.IsEnabled = false;
                }).Wait();
                if (refused) { _finished.TrySetResult(false); return; }
                try
                {
                    UpdateInstaller.Apply(_job, delegate(string step, double fraction) { Post(delegate { _status.Text = step; ShowFraction(fraction); }); });
                    Post(delegate
                    {
                        _stage = Stage.Done;
                        _heading.Text = "Marabook " + AppInfo.Version + " est installé";
                        _status.Text = "La mise à jour est en place. Vos projets et vos réglages n'ont pas bougé.";
                        ShowFraction(1);
                        Offer("Redémarrer Marabook");
                        _finished.TrySetResult(true);
                        // MARABOOK_MAJ_AUTO=redemarrer | fermer (banc d'essai) : le bouton cliqué tout seul.
                        var auto = Environment.GetEnvironmentVariable("MARABOOK_MAJ_AUTO");
                        if (auto == "redemarrer") _restart.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                        else if (auto == "fermer") Close();
                    });
                }
                catch (Exception error)
                {
                    var failure = error as UpdateInstaller.Failure;
                    Post(delegate
                    {
                        _stage = Stage.Failed;
                        _heading.Text = "La mise à jour n'a pas pu être installée";
                        _status.Text = error.Message;
                        _fill.Background = Chrome.Danger;
                        // Sans retour arrière complet, relancer une installation bancale n'aiderait pas.
                        if (failure == null || failure.RolledBack) Offer("Relancer Marabook");
                        else _close.IsEnabled = true;
                        _finished.TrySetResult(false);
                    });
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        private void Offer(string label)
        {
            _close.IsEnabled = true;
            _restart.Content = Buttons.TextContent(label);
            _restart.IsVisible = true;
            _restart.IsDefault = true;
            _restart.Focus();
        }

        private void ShowFraction(double fraction)
        {
            _fraction = Math.Max(0, Math.Min(1, fraction));
            _fill.Height = _track.Height;
            _fill.Width = Math.Max(0, _track.Bounds.Width * _fraction);
        }

        private static void Post(Action action) { Dispatcher.UIThread.Post(action); }
    }
}
