using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Marabook.App
{
    /// <summary>L'association des fichiers .plot (22/09, trois OS en P4) : au
    /// lancement, si aucune application n'ouvre les .plot, ou si celle
    /// inscrite a disparu (dossier déplacé, ancienne copie effacée), Marabook
    /// s'inscrit pour la session de l'utilisateur — jamais d'élévation.
    /// Windows : les clés HKCU (les mêmes que tools\associate-plot.bat et
    /// que l'installeur). Linux : un lanceur .desktop et un type MIME dans
    /// ~/.local/share (xdg-mime). macOS : rien ici — l'association vient de
    /// l'Info.plist du bundle, posé par le script de publication.
    /// Une autre copie de Marabook encore présente garde la main : on ne se
    /// vole pas l'association entre copies.</summary>
    public static class FileAssociation
    {
        public const string Extension = ".plot";
        public const string ProgId = "Marabook.Project";
        public const string Description = "Projet Marabook";
        public const string MimeType = "application/x-marabook-project";
        // Les fichiers de relecture (2.0.0, 02/12) : un double-clic ouvre le mode relecture.
        public const string BetaExtension = ".beta";
        public const string BetaProgId = "Marabook.Review";
        public const string BetaDescription = "Relecture Marabook";
        public const string BetaMimeType = "application/x-marabook-review";

        /// <summary>Un type de fichier de Marabook (25/12, Rémi : une icône par
        /// extension, sur les trois systèmes). <see cref="Opens"/> : un
        /// double-clic lance Marabook ; sinon le type ne porte que son nom et
        /// son icône — ces fichiers s'importent depuis l'application.
        /// L'icône : assets/&lt;Icon&gt;.ico (Windows), assets/&lt;Icon&gt;-file.png
        /// (Linux, et source du .icns de macOS — publish.ps1).</summary>
        public sealed class FileKind
        {
            public string[] Extensions;
            public string ProgId, Description, MimeType, Icon;
            public bool Opens;
        }

        public static readonly FileKind[] Kinds =
        {
            new FileKind { Extensions = new[] { Extension }, ProgId = ProgId, Description = Description, MimeType = MimeType, Icon = "plot", Opens = true },
            new FileKind { Extensions = new[] { BetaExtension }, ProgId = BetaProgId, Description = BetaDescription, MimeType = BetaMimeType, Icon = "beta", Opens = true },
            new FileKind { Extensions = new[] { ".loupe" }, ProgId = "Marabook.Loupe", Description = "Fiche de relecture Marabook", MimeType = "application/x-marabook-loupe", Icon = "loupe" },
            new FileKind { Extensions = new[] { ".marag", ".usgab" }, ProgId = "Marabook.Gabarit", Description = "Gabarit de page Marabook", MimeType = "application/x-marabook-gabarit", Icon = "marag" },
            new FileKind { Extensions = new[] { ".mdlc" }, ProgId = "Marabook.Module", Description = "Module Marabook", MimeType = "application/x-marabook-module", Icon = "mdlc" },
            new FileKind { Extensions = new[] { ".tea" }, ProgId = "Marabook.MindMap", Description = "Carte Mental-o", MimeType = "application/x-marabook-mindmap", Icon = "tea" }
        };

        /// <summary>Inscrit Marabook si rien (ou plus rien) n'ouvre les .plot.
        /// Rend vrai si l'inscription vient d'être faite.</summary>
        public static bool EnsureRegistered()
        {
            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return EnsureWindows();
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return EnsureLinux();
                return false;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------ Windows

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static bool EnsureWindows()
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "Marabook.exe");
            if (!File.Exists(exe)) return false; // les exécutables de tests
            var done = false;
            if (NeedsRegistration(exe, Extension)) { Register(exe); done = true; }
            if (NeedsRegistration(exe, BetaExtension)) { RegisterType(exe, BetaExtension, BetaProgId, BetaDescription); done = true; }
            if (EnsureIcons(exe)) { RefreshShell(); done = true; }
            return done;
        }

        /// <summary>Les icônes par type (25/12). Pour un type que cette copie
        /// ouvre déjà : son icône à elle (une inscription d'avant le 25/12
        /// donnait plot.ico aux .beta). Pour un type qui ne s'ouvre pas : un
        /// nom et une icône, sans commande — et jamais sur une extension qu'une
        /// autre application a déjà prise. Rend vrai si une clé a changé.</summary>
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static bool EnsureIcons(string exe)
        {
            var changed = false;
            var folder = Path.GetDirectoryName(exe) ?? "";
            using (var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes"))
            {
                foreach (var kind in Kinds)
                {
                    var icon = Path.Combine(folder, "assets", kind.Icon + ".ico");
                    if (!File.Exists(icon)) continue;
                    if (kind.Opens)
                    {
                        // seulement si la commande est la nôtre : l'icône d'une autre copie ne nous regarde pas
                        using (var command = classes.OpenSubKey(kind.ProgId + @"\shell\open\command"))
                        {
                            var target = command == null ? null : CommandTarget(command.GetValue(null) as string ?? "");
                            if (string.IsNullOrEmpty(target) || !string.Equals(Path.GetFullPath(target), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)) continue;
                        }
                    }
                    else
                    {
                        var ours = false;
                        foreach (var extension in kind.Extensions)
                        {
                            using (var key = classes.CreateSubKey(extension))
                            {
                                var current = key.GetValue(null) as string;
                                if (string.IsNullOrEmpty(current)) { key.SetValue(null, kind.ProgId); changed = true; ours = true; }
                                else if (current == kind.ProgId) ours = true;
                            }
                        }
                        if (!ours) continue;
                        using (var key = classes.CreateSubKey(kind.ProgId))
                            if (key.GetValue(null) as string != kind.Description) { key.SetValue(null, kind.Description); changed = true; }
                    }
                    using (var key = classes.CreateSubKey(kind.ProgId + @"\DefaultIcon"))
                        if (!string.Equals(key.GetValue(null) as string, icon + ",0", StringComparison.OrdinalIgnoreCase)) { key.SetValue(null, icon + ",0"); changed = true; }
                }
            }
            return changed;
        }

        /// <summary>Vrai s'il n'y a pas d'association, ou si l'exécutable
        /// qu'elle désigne n'existe plus.</summary>
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static bool NeedsRegistration(string exe, string extension)
        {
            using (var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes"))
            {
                if (classes == null) return true;
                string progId;
                using (var ext = classes.OpenSubKey(extension))
                    progId = ext == null ? null : ext.GetValue(null) as string;
                if (string.IsNullOrEmpty(progId)) return true;
                using (var command = classes.OpenSubKey(progId + @"\shell\open\command"))
                {
                    var value = command == null ? null : command.GetValue(null) as string;
                    if (string.IsNullOrEmpty(value)) return true;
                    var target = CommandTarget(value);
                    if (target == null) return false; // une commande qu'on ne sait pas lire : on n'y touche pas
                    if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)) return false;
                    return !File.Exists(target); // une autre copie vivante garde la main
                }
            }
        }

        /// <summary>L'exécutable d'une commande « "C:\…\x.exe" "%1" ».</summary>
        private static string CommandTarget(string command)
        {
            var text = command.Trim();
            if (text.StartsWith("\""))
            {
                var end = text.IndexOf('"', 1);
                return end > 1 ? text.Substring(1, end - 1) : null;
            }
            var space = text.IndexOf(' ');
            return space > 0 ? text.Substring(0, space) : text;
        }

        /// <summary>Les clés HKCU : extension → ProgId, libellé, icône
        /// (assets\plot.ico s'il est là, sinon l'icône de l'exécutable), commande.</summary>
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        public static void Register(string exe)
        {
            RegisterType(exe, Extension, ProgId, Description);
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static void RegisterType(string exe, string extension, string progId, string description)
        {
            var folder = Path.GetDirectoryName(exe) ?? "";
            var icon = Path.Combine(folder, Path.Combine("assets", (extension == BetaExtension ? "beta" : "plot") + ".ico"));
            if (!File.Exists(icon)) icon = Path.Combine(folder, Path.Combine("assets", "plot.ico"));
            using (var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes"))
            {
                using (var key = classes.CreateSubKey(extension)) key.SetValue(null, progId);
                using (var key = classes.CreateSubKey(progId)) key.SetValue(null, description);
                using (var key = classes.CreateSubKey(progId + @"\DefaultIcon"))
                    key.SetValue(null, File.Exists(icon) ? icon + ",0" : exe + ",0");
                using (var key = classes.CreateSubKey(progId + @"\shell\open\command"))
                    key.SetValue(null, "\"" + exe + "\" \"%1\"");
            }
            RefreshShell();
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

        private static void RefreshShell()
        {
            try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { } // SHCNE_ASSOCCHANGED
        }

        // ------------------------------------------------------------ Linux (XDG)

        /// <summary>~/.local/share/applications/marabook.desktop et
        /// ~/.local/share/mime/packages/marabook.xml, puis xdg-mime ; réécrits
        /// quand l'exécutable désigné n'existe plus (copie déplacée).</summary>
        private static bool EnsureLinux()
        {
            var exe = Path.Combine(AppContext.BaseDirectory, "Marabook");
            if (!File.Exists(exe)) return false;
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var share = Path.Combine(home, ".local", "share");
            var desktop = Path.Combine(share, "applications", "marabook.desktop");
            if (File.Exists(desktop))
            {
                var current = File.ReadAllText(desktop);
                var line = current.IndexOf("Exec=", StringComparison.Ordinal);
                if (line >= 0)
                {
                    var end = current.IndexOf('\n', line);
                    var command = (end < 0 ? current.Substring(line + 5) : current.Substring(line + 5, end - line - 5)).Trim();
                    var target = CommandTarget(command);
                    // …et il connaît déjà les fichiers de relecture (2.0.0) : sinon on le réécrit.
                    // …et les icônes par type (25/12) sont posées : sinon on réécrit aussi.
                    if (target != null && (target == exe || File.Exists(target)) && current.Contains(BetaMimeType) && LinuxIconsInstalled(share)) return false;
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(desktop));
            var icon = Path.Combine(AppContext.BaseDirectory, "assets", "marabook.png");
            File.WriteAllText(desktop,
                "[Desktop Entry]\n" +
                "Type=Application\n" +
                "Name=Marabook\n" +
                "Comment=Traitement de texte et construction narrative pour les romans\n" +
                "Exec=\"" + exe + "\" %f\n" +
                (File.Exists(icon) ? "Icon=" + icon + "\n" : "") +
                "Terminal=false\n" +
                "Categories=Office;WordProcessor;\n" +
                "MimeType=" + MimeType + ";" + BetaMimeType + ";\n");
            var mime = Path.Combine(share, "mime", "packages", "marabook.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(mime));
            var xml = new System.Text.StringBuilder();
            xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<mime-info xmlns=\"http://www.freedesktop.org/standards/shared-mime-info\">\n");
            foreach (var kind in Kinds)
            {
                xml.Append("  <mime-type type=\"" + kind.MimeType + "\">\n    <comment>" + kind.Description + "</comment>\n");
                foreach (var extension in kind.Extensions) xml.Append("    <glob pattern=\"*" + extension + "\"/>\n");
                xml.Append("  </mime-type>\n");
            }
            xml.Append("</mime-info>\n");
            File.WriteAllText(mime, xml.ToString());
            InstallLinuxIcons(share);
            Run("update-mime-database", Path.Combine(share, "mime"));
            Run("update-desktop-database", Path.Combine(share, "applications"));
            Run("xdg-mime", "default marabook.desktop " + MimeType);
            Run("xdg-mime", "default marabook.desktop " + BetaMimeType);
            return true;
        }

        /// <summary>Les icônes des types (25/12) : le thème hicolor de
        /// l'utilisateur, une image de 512 px par type, nommée d'après le type
        /// MIME (« application-x-marabook-project.png ») — les bureaux la
        /// réduisent à la taille voulue.</summary>
        private static string LinuxIconFolder(string share)
        {
            return Path.Combine(share, "icons", "hicolor", "512x512", "mimetypes");
        }

        private static bool LinuxIconsInstalled(string share)
        {
            foreach (var kind in Kinds)
            {
                var source = Path.Combine(AppContext.BaseDirectory, "assets", kind.Icon + "-file.png");
                if (!File.Exists(source)) continue;
                var target = Path.Combine(LinuxIconFolder(share), kind.MimeType.Replace('/', '-') + ".png");
                if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(source).Length) return false;
            }
            return true;
        }

        private static void InstallLinuxIcons(string share)
        {
            try
            {
                var folder = LinuxIconFolder(share);
                Directory.CreateDirectory(folder);
                foreach (var kind in Kinds)
                {
                    var source = Path.Combine(AppContext.BaseDirectory, "assets", kind.Icon + "-file.png");
                    if (File.Exists(source)) File.Copy(source, Path.Combine(folder, kind.MimeType.Replace('/', '-') + ".png"), true);
                }
                Run("gtk-update-icon-cache", "-f -t \"" + Path.Combine(share, "icons", "hicolor") + "\"");
            }
            catch { }
        }

        private static void Run(string command, string arguments)
        {
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo(command, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var process = System.Diagnostics.Process.Start(start))
                    if (process != null) process.WaitForExit(5000);
            }
            catch { }
        }
    }
}
