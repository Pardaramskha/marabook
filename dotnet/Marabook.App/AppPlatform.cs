using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Marabook.Exchange;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>Ce qui varie d'un système à l'autre (IPlatform, P0) vu des
    /// trois OS : le dossier des données, l'interpréteur Python, LibreOffice.
    /// Windows garde ses règles historiques (%APPDATA%\Marabook, python\
    /// python.exe embarqué) ; Linux suit XDG, macOS ~/Library.</summary>
    public sealed class AppPlatform : IPlatform
    {
        /// <summary>Ouvre un fichier (ou une URL) avec l'application du
        /// système : ShellExecute sur Windows, open sur macOS, xdg-open sur Linux.</summary>
        /// <summary>Montre un fichier dans son dossier : l'Explorateur le
        /// sélectionne sur Windows ; ailleurs, le dossier s'ouvre.</summary>
        public static void RevealInFolder(string path)
        {
            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"");
            else if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX))
                System.Diagnostics.Process.Start("open", new[] { "-R", path }); // le Finder sélectionne le fichier (21/11)
            // Linux : le gestionnaire de fichiers par défaut de la distribution ouvre le dossier (xdg-open ne sélectionne pas).
            else OpenWithShell(System.IO.Path.GetDirectoryName(path) ?? path);
        }

        public static void OpenWithShell(string path)
        {
            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            else if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX))
                System.Diagnostics.Process.Start("open", new[] { path });
            else
                System.Diagnostics.Process.Start("xdg-open", new[] { path });
        }

        public static readonly bool IsWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        public static readonly bool IsMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        public static readonly bool IsLinux = RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

        /// <summary>Branche la plate-forme et le codec d'images sur le cœur.</summary>
        public static void Install()
        {
            Platform.Init();
            Platform.Current = new AppPlatform();
            Platform.Images = new AvaloniaImageCodec();
            // Les cartes de l'Encyclopédie (20/11) : le cœur demande l'image, l'interface la dessine.
            Marabook.Exchange.Encyclopedia.MapRenderer = MapImages.Png;
            Encyclopedia.ShrinkImage = ShrinkForWeb; // les images de l'Encyclopédie HTML, réduites et en JPEG pour les photos (31/10, 1/11)
            Settings.AppSettings.MacKeys = IsMac; // les raccourcis s'écrivent « ⇧⌘S » (02/10)
        }

        /// <summary>Une image pour le web (1/11) : plus large que maxWidth, elle
        /// est réduite ; une photo (sans transparence) s'écrit en JPEG, une
        /// image à transparence en PNG ; un gros PNG opaque est réencodé en
        /// JPEG même sans réduction, si cela l'allège. Null = garder
        /// l'original (déjà petite, un GIF, un SVG, ou illisible).</summary>
        private static byte[] ShrinkForWeb(byte[] bytes, int maxWidth)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                using (var bitmap = SkiaSharp.SKBitmap.Decode(bytes))
                {
                    if (bitmap == null || bitmap.Width <= 0) return null;
                    var resize = bitmap.Width > maxWidth;
                    var transparent = ImageImport.HasTransparency(bitmap);
                    var png = Encyclopedia.ExtensionOf(bytes, "") == ".png";
                    if (!resize && (transparent || !png || bytes.Length < 200 * 1024)) return null;
                    var source = resize ? ImageImport.ResizeToWidth(bitmap, maxWidth) : bitmap;
                    try
                    {
                        using (var image = SkiaSharp.SKImage.FromBitmap(source))
                        using (var data = image.Encode(transparent ? SkiaSharp.SKEncodedImageFormat.Png : SkiaSharp.SKEncodedImageFormat.Jpeg, transparent ? 100 : ImageImport.JpegQuality))
                        {
                            if (data == null) return null;
                            var result = data.ToArray();
                            return !resize && result.Length >= bytes.Length ? null : result;
                        }
                    }
                    finally { if (!ReferenceEquals(source, bitmap)) source.Dispose(); }
                }
            }
            catch (Exception) { return null; }
        }

        /// <summary>« Windows », « Linux » ou « macOS » — pour la barre d'état.</summary>
        public static string OsName
        {
            get { return IsWindows ? "Windows" : IsMac ? "macOS" : IsLinux ? "Linux" : RuntimeInformation.OSDescription; }
        }

        public string DataFolder
        {
            get
            {
                string folder;
                if (IsWindows)
                    folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Marabook");
                else if (IsMac)
                    folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "Library", "Application Support", "Marabook");
                else
                {
                    var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                    var config = !string.IsNullOrEmpty(xdg) ? xdg
                        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
                    folder = Path.Combine(config, "marabook");
                }
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        /// <summary>Faux en sonde (30/12) : seul un Python livré à côté de l'application compte. Depuis que
        /// grammalecte/ est copié à côté de l'application compilée, la sonde trouvait sous Linux et macOS le
        /// python3 du système et démarrait un vrai moteur — jamais sous Windows, où rien n'est livré à côté
        /// d'une compilation. Les contrôles de la sonde posent leurs alertes à la main : la même chose partout.</summary>
        public static bool SystemPythonAllowed = true;

        public string PythonExecutable(string baseFolder)
        {
            if (IsWindows) return Path.Combine(baseFolder, "python", "python.exe");
            // Une distribution portable livrée à côté (python-build-standalone),
            // sinon le python3 du système.
            var bundled = Path.Combine(baseFolder, "python", "bin", "python3");
            if (File.Exists(bundled)) return bundled;
            // macOS (1/11) : dans le bundle, Python vit dans Contents/Resources
            // (codesign refuse ses dossiers à nom pointé dans Contents/MacOS).
            var inResources = Path.GetFullPath(Path.Combine(baseFolder, "..", "Resources", "python", "bin", "python3"));
            if (File.Exists(inResources)) return inResources;
            if (!SystemPythonAllowed) return bundled;
            // Le pont vérifie File.Exists : un nom nu ne passe pas — le python3
            // du PATH, résolu en chemin complet (P4).
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var folder in path.Split(Path.PathSeparator))
            {
                if (folder.Length == 0) continue;
                var candidate = Path.Combine(folder, "python3");
                if (File.Exists(candidate)) return candidate;
            }
            return "/usr/bin/python3";
        }

        public string FindLibreOffice()
        {
            string[] candidates;
            if (IsWindows)
                candidates = new[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LibreOffice", "program", "soffice.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "LibreOffice", "program", "soffice.exe")
                };
            else if (IsMac)
                candidates = new[] { "/Applications/LibreOffice.app/Contents/MacOS/soffice" };
            else
                candidates = new[] { "/usr/bin/soffice", "/usr/bin/libreoffice", "/snap/bin/libreoffice", "/usr/local/bin/soffice" };
            foreach (var candidate in candidates)
                if (File.Exists(candidate)) return candidate;
            return null;
        }
    }

    /// <summary>Le codec d'images du cœur sur Avalonia (Skia derrière) : les
    /// dimensions par l'en-tête sinon par le décodage, le réencodage PNG. Les
    /// pixels RVB pour le PDF viendront avec la composition (P2).</summary>
    public sealed class AvaloniaImageCodec : IImageCodec
    {
        public bool TryGetSize(byte[] bytes, out int width, out int height)
        {
            if (ImageHeader.TryReadSize(bytes, out width, out height) && height > 0) return true;
            width = 0;
            height = 0;
            if (bytes == null) return false;
            try
            {
                using (var stream = new MemoryStream(bytes))
                using (var bitmap = new Bitmap(stream))
                {
                    width = bitmap.PixelSize.Width;
                    height = bitmap.PixelSize.Height;
                    return width > 0 && height > 0;
                }
            }
            catch { return false; }
        }

        /// <summary>Les pixels RVB24 sur blanc (le PDF), l'image réduite à
        /// maxWidthPx si elle est plus large — décodée par Skia.</summary>
        public byte[] ToRgb24(byte[] bytes, double maxWidthPx, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (bytes == null) return null;
            try
            {
                int headerWidth, headerHeight;
                var known = TryGetSize(bytes, out headerWidth, out headerHeight);
                var target = maxWidthPx > 0 && known && headerWidth > maxWidthPx ? (int)Math.Round(maxWidthPx) : 0;
                using (var stream = new MemoryStream(ImageImport.ScreenBytes(bytes)))
                using (var bitmap = target > 0 ? Bitmap.DecodeToWidth(stream, target) : new Bitmap(stream))
                    return AvaloniaFontEngine.Rgb24OverWhite(bitmap, out width, out height);
            }
            catch { return null; }
        }

        public byte[] Optimize(byte[] bytes, string extension, out string newExtension)
        {
            var result = ImageImport.Optimize(bytes, extension);
            newExtension = result.Extension;
            return result.Bytes;
        }

        /// <summary>L'image d'un écrit : telle quelle (lot A des images, 05/12).
        /// Null = un TIFF que Marabook ne lit pas.</summary>
        public byte[] Faithful(byte[] bytes, string extension, out string newExtension)
        {
            var result = ImageImport.Keep(bytes, extension);
            newExtension = result == null ? extension : result.Extension;
            return result == null ? null : result.Bytes;
        }

        /// <summary>Les pixels RVB24 et l'alpha à part (la transparence vraie
        /// du PDF), ramenés en sRVB quand l'image porte un autre profil
        /// (Adobe RVB, Display P3) ; réduite à maxWidthPx si elle est plus large.</summary>
        public byte[] ToRgb24Alpha(byte[] bytes, double maxWidthPx, out int width, out int height, out byte[] alpha)
        {
            width = 0;
            height = 0;
            alpha = null;
            if (bytes == null) return null;
            try
            {
                // Un SVG n'a pas de pixels : il est DESSINÉ à la largeur demandée, plus grand ou plus petit (A5 bis, 06/12).
                var vector = maxWidthPx > 0 && VectorImage.IsSvg(bytes);
                using (var decoded = vector ? SvgImage.Render(bytes, (int)Math.Round(maxWidthPx)) : ImageImport.DecodeAny(bytes))
                {
                    if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0) return null;
                    var source = decoded;
                    var target = maxWidthPx > 0 ? (int)Math.Round(maxWidthPx) : 0;
                    if (target > 0 && decoded.Width > target) source = ImageImport.ResizeToWidth(decoded, target);
                    try
                    {
                        width = source.Width;
                        height = source.Height;
                        var info = new SkiaSharp.SKImageInfo(width, height, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul, SkiaSharp.SKColorSpace.CreateSrgb());
                        var rgba = new byte[width * height * 4];
                        var pin = GCHandle.Alloc(rgba, GCHandleType.Pinned);
                        try
                        {
                            using (var pixmap = source.PeekPixels())
                                if (pixmap == null || !pixmap.ReadPixels(info, pin.AddrOfPinnedObject(), width * 4)) return null;
                        }
                        finally { pin.Free(); }
                        var count = width * height;
                        var rgb = new byte[count * 3];
                        var opaque = true;
                        for (int i = 0, o = 0; i < count; i++)
                        {
                            rgb[o++] = rgba[i * 4];
                            rgb[o++] = rgba[i * 4 + 1];
                            rgb[o++] = rgba[i * 4 + 2];
                            if (rgba[i * 4 + 3] != 255) opaque = false;
                        }
                        if (!opaque)
                        {
                            alpha = new byte[count];
                            for (var i = 0; i < count; i++) alpha[i] = rgba[i * 4 + 3];
                        }
                        return rgb;
                    }
                    finally { if (!ReferenceEquals(source, decoded)) source.Dispose(); }
                }
            }
            catch { width = 0; height = 0; alpha = null; return null; }
        }

        public byte[] ToPng(byte[] bytes)
        {
            if (bytes == null) return null;
            if (VectorImage.IsSvg(bytes)) return SvgImage.ScreenPng(bytes);
            try
            {
                using (var stream = new MemoryStream(bytes))
                using (var bitmap = new Bitmap(stream))
                using (var output = new MemoryStream())
                {
                    bitmap.Save(output);
                    return output.ToArray();
                }
            }
            catch { return null; }
        }
    }
}
