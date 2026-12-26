using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Marabook.Exchange;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>Une image trouvée dans le presse-papiers.</summary>
    public sealed class ClipboardImage
    {
        public byte[] Bytes;
        public string Extension; // « .png »…
        public string Name;      // le nom du fichier copié, ou « Image collée.png »
    }

    /// <summary>LES IMAGES DU PRESSE-PAPIERS (lot A des images, 05/12/2026).
    /// Avant ce lot, Ctrl+V ne savait coller que du texte ou un fragment de
    /// Marabook : une image copiée ailleurs ne donnait rien. Trois sources,
    /// dans l'ordre :
    /// — des FICHIERS image copiés dans l'Explorateur ou le Finder ;
    /// — une image posée par une application sous un format nommé (« PNG »,
    ///   « image/png »… : navigateurs, logiciels de dessin, suites bureautiques) ;
    /// — sur Windows, l'image « brute » du presse-papiers (CF_DIB) : capture
    ///   d'écran (Impr. écran, Win+Maj+S), historique du presse-papiers
    ///   (Win+V), Paint — lue directement auprès du système, puis gardée en
    ///   PNG sans perte ;
    /// — en dernier recours, et c'est le chemin de macOS (08/12) : l'image que
    ///   le système sait rendre lui-même (capture d'écran, image copiée dans
    ///   Aperçu ou un navigateur), gardée en PNG sans perte.</summary>
    public static class ClipboardImages
    {
        public const string PastedName = "Image collée";

        /// <summary>Les formats nommés sous lesquels les applications posent une image encodée.</summary>
        private static readonly string[] NamedFormats =
        {
            "PNG", "image/png", "public.png", "JFIF", "image/jpeg", "public.jpeg", "image/webp", "org.webmproject.webp",
            "image/tiff", "public.tiff", "image/bmp", "image/gif", "GIF"
        };

        /// <summary>Les images du presse-papiers, ou une liste vide.</summary>
        public static async Task<List<ClipboardImage>> Read(TopLevel top)
        {
            var images = new List<ClipboardImage>();
            var clipboard = top == null ? null : top.Clipboard;
            string[] formats = null;
            if (clipboard != null)
            {
                try { formats = await clipboard.GetFormatsAsync(); }
                catch { formats = null; }
            }
            formats = formats ?? new string[0];

            // 1 — des fichiers copiés.
            if (Array.IndexOf(formats, DataFormats.Files) >= 0)
            {
                try
                {
                    var items = await clipboard.GetDataAsync(DataFormats.Files) as IEnumerable<IStorageItem>;
                    if (items != null)
                        foreach (var item in items)
                        {
                            var path = item.TryGetLocalPath();
                            if (path == null) continue;
                            var extension = Path.GetExtension(path).ToLowerInvariant();
                            if (Array.IndexOf(ImportedImages.Supported, extension) < 0) continue;
                            var info = new FileInfo(path);
                            if (!info.Exists || info.Length == 0 || info.Length > ImportedImages.MaxBytes) continue;
                            images.Add(new ClipboardImage { Bytes = File.ReadAllBytes(path), Extension = extension, Name = Path.GetFileName(path) });
                        }
                }
                catch { }
                if (images.Count > 0) return images;
            }

            // 2 — une image encodée, sous un format nommé.
            foreach (var name in NamedFormats)
            {
                if (Array.IndexOf(formats, name) < 0) continue;
                try
                {
                    var bytes = await clipboard.GetDataAsync(name) as byte[];
                    var extension = Sniff(bytes);
                    if (extension == null) continue;
                    images.Add(new ClipboardImage { Bytes = bytes, Extension = extension, Name = PastedName + extension });
                    return images;
                }
                catch { }
            }

            // 3 — Windows : le format « PNG » puis l'image brute, lus auprès du système.
            if (AppPlatform.IsWindows)
            {
                var native = ReadWindows();
                if (native != null) images.Add(native);
            }
            if (images.Count > 0 || clipboard == null) return images;

            // 4 — l'image du presse-papiers telle que le système la tend (08/12). Sur macOS, une capture
            // d'écran ou une image copiée dans Aperçu, Safari, Photos… s'annonce sous les types du Mac
            // (« Apple PNG pasteboard type », « public.tiff ») : les lire par leur nom ne rend rien, seule
            // la lecture en image aboutit. Elle est gardée en PNG, sans perte — ⌘V ne collait rien.
            try
            {
                using (var bitmap = await Avalonia.Input.Platform.ClipboardExtensions.TryGetBitmapAsync(clipboard))
                {
                    if (bitmap != null && bitmap.PixelSize.Width > 0 && bitmap.PixelSize.Height > 0)
                        using (var stream = new MemoryStream())
                        {
                            bitmap.Save(stream); // PNG
                            var png = stream.ToArray();
                            if (Sniff(png) == ".png" && png.LongLength <= ImportedImages.MaxBytes)
                                images.Add(new ClipboardImage { Bytes = png, Extension = ".png", Name = PastedName + ".png" });
                        }
                }
            }
            catch { }
            return images;
        }

        /// <summary>L'extension que disent les premiers octets, ou null si ce n'est pas une image connue.</summary>
        public static string Sniff(byte[] b)
        {
            if (b == null || b.Length < 12) return null;
            if (b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G') return ".png";
            if (b[0] == 0xFF && b[1] == 0xD8) return ".jpg";
            if (b[0] == 'G' && b[1] == 'I' && b[2] == 'F') return ".gif";
            if (b[0] == 'B' && b[1] == 'M') return ".bmp";
            if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return ".webp";
            if (Tiff.IsTiff(b)) return ".tif";
            if (HeifImage.IsHeif(b)) return HeifImage.IsAvif(b) ? ".avif" : ".heic";
            if (VectorImage.IsSvg(b)) return ".svg";
            return null;
        }

        // ------------------------------------------------------------ Windows

        private const uint CfDib = 8;

        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint RegisterClipboardFormatW(string name);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalUnlock(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern UIntPtr GlobalSize(IntPtr handle);

        private static ClipboardImage ReadWindows()
        {
            try
            {
                // Une autre application peut tenir le presse-papiers un instant : quelques essais.
                var opened = false;
                for (var attempt = 0; attempt < 8 && !opened; attempt++)
                {
                    opened = OpenClipboard(IntPtr.Zero);
                    if (!opened) System.Threading.Thread.Sleep(15);
                }
                if (!opened) return null;
                try
                {
                    // Le PNG d'abord : il garde la transparence, l'image brute non.
                    var pngFormat = RegisterClipboardFormatW("PNG");
                    if (pngFormat != 0 && IsClipboardFormatAvailable(pngFormat))
                    {
                        var png = Copy(GetClipboardData(pngFormat));
                        if (Sniff(png) == ".png") return new ClipboardImage { Bytes = png, Extension = ".png", Name = PastedName + ".png" };
                    }
                    if (!IsClipboardFormatAvailable(CfDib)) return null;
                    var dib = Copy(GetClipboardData(CfDib));
                    var bmp = DibToBmp(dib);
                    if (bmp == null) return null;
                    // Gardée en PNG : sans perte, et bien plus légère qu'un BMP.
                    var asPng = ImageImport.ToPng(bmp);
                    if (asPng == null) return null;
                    return new ClipboardImage { Bytes = asPng, Extension = ".png", Name = PastedName + ".png" };
                }
                finally { CloseClipboard(); }
            }
            catch { return null; }
        }

        private static byte[] Copy(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return null;
            var size = (long)GlobalSize(handle).ToUInt64();
            if (size <= 0 || size > ImportedImages.MaxBytes * 4) return null;
            var pointer = GlobalLock(handle);
            if (pointer == IntPtr.Zero) return null;
            try
            {
                var bytes = new byte[size];
                Marshal.Copy(pointer, bytes, 0, (int)size);
                return bytes;
            }
            finally { GlobalUnlock(handle); }
        }

        /// <summary>Une image brute du presse-papiers (un en-tête BITMAPINFO
        /// puis les pixels) devient un fichier BMP : il ne lui manque que
        /// l'en-tête de fichier de 14 octets, qui dit où commencent les pixels.</summary>
        public static byte[] DibToBmp(byte[] dib)
        {
            if (dib == null || dib.Length < 40) return null;
            var headerSize = BitConverter.ToInt32(dib, 0);
            if (headerSize < 40 || headerSize > dib.Length) return null;
            var bitCount = BitConverter.ToInt16(dib, 14);
            var compression = BitConverter.ToInt32(dib, 16);
            var colorsUsed = BitConverter.ToInt32(dib, 32);
            var palette = colorsUsed > 0 ? colorsUsed : bitCount <= 8 ? 1 << bitCount : 0;
            // Trois masques de couleur suivent un en-tête de 40 octets en « BI_BITFIELDS ».
            var masks = headerSize == 40 && compression == 3 ? 12 : 0;
            var pixelsAt = 14 + headerSize + masks + palette * 4;
            if (pixelsAt > 14 + dib.Length) return null;
            var bmp = new byte[14 + dib.Length];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
            BitConverter.GetBytes(pixelsAt).CopyTo(bmp, 10);
            Buffer.BlockCopy(dib, 0, bmp, 14, dib.Length);
            return bmp;
        }
    }
}
