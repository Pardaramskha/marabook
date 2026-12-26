using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>UN VRAI LECTEUR DE PDF POUR LES SONDES (24/12/2026). Les sondes
    /// des images rouvraient les PDF exportés avec PDFium ; PDFium est parti
    /// dans le DLC « Toolbox », et Marabook ne sait plus dessiner une page de
    /// PDF. Elles passent donc par un programme QUI N'EST PAS LE NÔTRE : Poppler
    /// (pdfinfo pour compter les pages, pdftoppm pour les dessiner), ce qui
    /// vaut mieux pour une vérification. MARABOOK_PROBE_POPPLER = le dossier de
    /// ses programmes (par exemple /opt/homebrew/bin) ; sans lui, le rendu réel
    /// n'est pas joué, comme avant sans MARABOOK_PROBE_PDFIUM. Rien de ceci
    /// n'est livré ni appelé hors de la sonde.</summary>
    internal static class ProbePdfReader
    {
        /// <summary>Le dossier de Poppler donné à la sonde, ou null.</summary>
        public static string Folder
        {
            get
            {
                var folder = Environment.GetEnvironmentVariable("MARABOOK_PROBE_POPPLER");
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
                return File.Exists(Tool(folder, "pdfinfo")) && File.Exists(Tool(folder, "pdftoppm")) ? folder : null;
            }
        }

        /// <summary>Pourquoi le dernier PDF ne s'est pas ouvert.</summary>
        public static string LastError = "";

        private static string Tool(string folder, string name)
        {
            return Path.Combine(folder, OperatingSystem.IsWindows() ? name + ".exe" : name);
        }

        private static string Run(string program, string arguments, out int code)
        {
            var info = new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using (var process = Process.Start(info))
            {
                var output = process.StandardOutput.ReadToEnd();
                var errors = process.StandardError.ReadToEnd();
                process.WaitForExit();
                code = process.ExitCode;
                return code == 0 ? output : errors;
            }
        }

        internal sealed class Document : IDisposable
        {
            private readonly string _work;
            private readonly string _file;
            public int PageCount;

            internal Document(string work, string file, int pages) { _work = work; _file = file; PageCount = pages; }

            /// <summary>La page dessinée par pdftoppm, en BGRA prémultiplié (ce que rendait PDFium), ou null.</summary>
            public byte[] Render(int pageIndex, int longest, out int width, out int height)
            {
                width = 0;
                height = 0;
                var stem = Path.Combine(_work, "page" + pageIndex);
                int code;
                var page = (pageIndex + 1).ToString(CultureInfo.InvariantCulture);
                Run(Tool(Folder, "pdftoppm"), "-png -singlefile -f " + page + " -l " + page + " -scale-to " + longest.ToString(CultureInfo.InvariantCulture) + " \"" + _file + "\" \"" + stem + "\"", out code);
                if (code != 0 || !File.Exists(stem + ".png")) return null;
                using (var decoded = SKBitmap.Decode(stem + ".png"))
                {
                    if (decoded == null) return null;
                    using (var bitmap = new SKBitmap(new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Premul)))
                    {
                        if (!decoded.CopyTo(bitmap, SKColorType.Bgra8888)) return null;
                        width = bitmap.Width;
                        height = bitmap.Height;
                        var pixels = new byte[width * height * 4];
                        System.Runtime.InteropServices.Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
                        return pixels;
                    }
                }
            }

            public void Dispose()
            {
                try { Directory.Delete(_work, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Ouvre ce PDF avec Poppler ; null s'il le refuse (LastError dit pourquoi).</summary>
        public static Document Open(byte[] pdf)
        {
            LastError = "";
            var folder = Folder;
            if (folder == null) { LastError = "Poppler n'est pas donné"; return null; }
            var work = Path.Combine(Path.GetTempPath(), "marabook-sonde-pdf-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            var file = Path.Combine(work, "fichier.pdf");
            File.WriteAllBytes(file, pdf);
            int code;
            var output = Run(Tool(folder, "pdfinfo"), "\"" + file + "\"", out code);
            var pages = -1;
            if (code == 0)
                foreach (var line in output.Split('\n'))
                    if (line.StartsWith("Pages:", StringComparison.Ordinal)) int.TryParse(line.Substring(6).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pages);
            if (pages < 0)
            {
                LastError = code == 0 ? "pdfinfo ne dit pas le nombre de pages" : output.Trim();
                try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return null;
            }
            return new Document(work, file, pages);
        }
    }
}
