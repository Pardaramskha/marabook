using System;
using System.IO;
using System.Text;

namespace Marabook.Model
{
    /// <summary>Ce qui varie d'un système à l'autre et que le cœur doit
    /// pourtant connaître (portage Avalonia, lot P0) : le dossier des données
    /// de l'utilisateur, l'interpréteur Python livré, LibreOffice. L'app pose
    /// la sienne au démarrage ; sans rien, les règles Windows d'aujourd'hui.</summary>
    public interface IPlatform
    {
        /// <summary>Le dossier des données (%APPDATA%\Marabook sur Windows,
        /// ~/.config/marabook ou ~/Library ailleurs). Créé s'il manque.</summary>
        string DataFolder { get; }

        /// <summary>L'exécutable Python de la distribution embarquée sous
        /// <paramref name="baseFolder"/> (python\python.exe sur Windows).</summary>
        string PythonExecutable(string baseFolder);

        /// <summary>Le binaire LibreOffice installé, ou null.</summary>
        string FindLibreOffice();
    }

    /// <summary>Le point d'accès du cœur à sa plate-forme et à son codec
    /// d'images. Statique : le cœur n'a pas de conteneur, et les tests
    /// console remplacent ce qu'ils veulent.</summary>
    public static class Platform
    {
        static Platform()
        {
            // Sous .NET 8, les pages de code (Windows-1252 des vieux .dic) ne
            // sont pas chargées d'office : le fournisseur s'enregistre une
            // fois, pour tout le cœur. Par réflexion : le type n'existe pas
            // dans le .NET Framework 4.8 (qui a déjà toutes les pages de code)
            // et csc doit compiler ce fichier aussi. Jamais fatal.
            try
            {
                var provider = Type.GetType("System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages");
                var instance = provider == null ? null : provider.GetProperty("Instance");
                var value = instance == null ? null : instance.GetValue(null, null) as EncodingProvider;
                if (value != null) Encoding.RegisterProvider(value);
            }
            catch { }
        }

        /// <summary>Force l'initialisation statique (les encodages) — à appeler
        /// au démarrage avant toute lecture de fichier tiers.</summary>
        public static void Init() { }

        public static IPlatform Current = new DefaultPlatform();

        /// <summary>Le décodeur d'images : celui de l'interface (WPF, puis
        /// Skia) une fois l'app lancée ; sans interface, les en-têtes seuls.</summary>
        public static IImageCodec Images = new HeaderImageCodec();
    }

    /// <summary>Les règles Windows historiques, en .NET nu.</summary>
    public sealed class DefaultPlatform : IPlatform
    {
        public string DataFolder
        {
            get
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var folder = Path.Combine(appData, "Marabook");
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        public string PythonExecutable(string baseFolder)
        {
            return Path.Combine(baseFolder, Path.Combine("python", "python.exe"));
        }

        public string FindLibreOffice()
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Path.Combine("LibreOffice", Path.Combine("program", "soffice.exe"))),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Path.Combine("LibreOffice", Path.Combine("program", "soffice.exe")))
            };
            foreach (var candidate in candidates)
                if (File.Exists(candidate)) return candidate;
            return null;
        }
    }

    /// <summary>Ce que le cœur demande à un décodeur d'images : les dimensions,
    /// des pixels RVB pour le PDF, un réencodage PNG pour l'EPUB. L'interface
    /// fournit le sien (WPF : BitmapDecoder ; Avalonia : Skia).</summary>
    public interface IImageCodec
    {
        /// <summary>Les dimensions en pixels — l'en-tête d'abord, le décodage
        /// sinon ; false = illisible.</summary>
        bool TryGetSize(byte[] bytes, out int width, out int height);

        /// <summary>Les pixels RVB24 sur fond blanc (le papier), l'image
        /// réduite à au plus <paramref name="maxWidthPx"/> de large (jamais
        /// agrandie) ; null = illisible.</summary>
        byte[] ToRgb24(byte[] bytes, double maxWidthPx, out int width, out int height);

        /// <summary>L'image réencodée en PNG ; null = impossible.</summary>
        byte[] ToPng(byte[] bytes);

        /// <summary>L'image OPTIMISÉE pour entrer dans un projet (1.0.6) :
        /// réduite et réencodée si elle est trop grande ; sinon, ou sans
        /// décodeur, les octets tels quels. newExtension = celle du résultat.</summary>
        byte[] Optimize(byte[] bytes, string extension, out string newExtension);

        /// <summary>L'image FIDÈLE (lot A des images, 05/12) : celle d'un écrit
        /// de livre ou de document entre telle quelle, octet pour octet — ni
        /// réduite, ni réencodée. Seules exceptions : un format que l'écran ne
        /// sait pas montrer (TIFF) est converti SANS PERTE en PNG, et un JPEG
        /// couché par son appareil (orientation EXIF) est redressé.</summary>
        byte[] Faithful(byte[] bytes, string extension, out string newExtension);

        /// <summary>Les pixels RVB24 NON aplatis et, à part, le canal alpha
        /// (null = image opaque) : la transparence vraie du PDF. L'image est
        /// réduite à au plus <paramref name="maxWidthPx"/> de large (0 = tous
        /// ses pixels) ; null = illisible.</summary>
        byte[] ToRgb24Alpha(byte[] bytes, double maxWidthPx, out int width, out int height, out byte[] alpha);
    }

    /// <summary>Le codec sans interface : il lit les en-têtes, ne décode rien.</summary>
    public sealed class HeaderImageCodec : IImageCodec
    {
        public bool TryGetSize(byte[] bytes, out int width, out int height)
        {
            return ImageHeader.TryReadSize(bytes, out width, out height) && height > 0;
        }

        public byte[] ToRgb24(byte[] bytes, double maxWidthPx, out int width, out int height)
        {
            width = 0;
            height = 0;
            return null;
        }

        public byte[] ToPng(byte[] bytes)
        {
            return null;
        }

        public byte[] Optimize(byte[] bytes, string extension, out string newExtension)
        {
            newExtension = extension;
            return bytes;
        }

        public byte[] Faithful(byte[] bytes, string extension, out string newExtension)
        {
            newExtension = extension;
            return bytes;
        }

        public byte[] ToRgb24Alpha(byte[] bytes, double maxWidthPx, out int width, out int height, out byte[] alpha)
        {
            width = 0;
            height = 0;
            alpha = null;
            return null;
        }
    }

    /// <summary>Les dimensions lues dans l'en-tête d'un PNG, GIF, BMP ou JPEG —
    /// sans décoder (l'ancien ImageCache.PixelWidthOf, hauteur en plus).</summary>
    public static class ImageHeader
    {
        /// <summary>Ce fichier PEUT-il porter de la transparence ? Faux pour un
        /// JPEG, un BMP, un PNG sans canal alpha ni palette : inutile de le
        /// décoder pour chercher son tracé.</summary>
        public static bool MayHaveAlpha(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 30) return false;
            if (bytes[0] == 0xFF && bytes[1] == 0xD8) return false;                 // JPEG
            if (bytes[0] == 'B' && bytes[1] == 'M') return false;                   // BMP
            if (bytes[0] == 0x89 && bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G')
            {
                var type = bytes[25];
                if (type == 4 || type == 6) return true;                            // gris + alpha, RVB + alpha
                // Sans canal alpha, la transparence passe par un bloc tRNS, placé avant les pixels.
                var limit = Math.Min(bytes.Length - 4, 4096);
                for (var i = 33; i < limit; i++)
                    if (bytes[i] == 't' && bytes[i + 1] == 'R' && bytes[i + 2] == 'N' && bytes[i + 3] == 'S') return true;
                return false;
            }
            return true;                                                            // WebP, GIF, TIFF : on regarde
        }

        public static int PixelWidth(byte[] bytes)
        {
            int width, height;
            return TryReadSize(bytes, out width, out height) ? width : 0;
        }

        /// <summary>Vrai dès que la largeur est lue ; la hauteur peut rester
        /// à 0 sur un en-tête tronqué (l'appelant décode alors, ou renonce).</summary>
        public static bool TryReadSize(byte[] b, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (b == null) return false;
            try
            {
                if (b.Length > 24 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G')
                {
                    width = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
                    height = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
                    return width > 0;
                }
                if (b.Length > 10 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F')
                {
                    width = b[6] | (b[7] << 8);
                    height = b[8] | (b[9] << 8);
                    return width > 0;
                }
                if (b.Length > 22 && b[0] == 'B' && b[1] == 'M')
                {
                    width = b[18] | (b[19] << 8) | (b[20] << 16) | (b[21] << 24);
                    if (b.Length > 26)
                        height = Math.Abs(b[22] | (b[23] << 8) | (b[24] << 16) | (b[25] << 24)); // négatif = de haut en bas
                    return width > 0;
                }
                // WebP (lot A, 05/12) : « RIFF....WEBP » puis VP8 (avec perte),
                // VP8L (sans perte) ou VP8X (étendu) — chacun range ses dimensions à sa façon.
                if (b.Length > 30 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F'
                    && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P' && b[12] == 'V' && b[13] == 'P' && b[14] == '8')
                {
                    if (b[15] == 'X')
                    {
                        width = 1 + (b[24] | (b[25] << 8) | (b[26] << 16));
                        height = 1 + (b[27] | (b[28] << 8) | (b[29] << 16));
                    }
                    else if (b[15] == 'L')
                    {
                        if (b[20] != 0x2F) return false;
                        var bits = b[21] | (b[22] << 8) | (b[23] << 16) | (b[24] << 24);
                        width = 1 + (bits & 0x3FFF);
                        height = 1 + ((bits >> 14) & 0x3FFF);
                    }
                    else
                    {
                        if (b[23] != 0x9D || b[24] != 0x01 || b[25] != 0x2A) return false;
                        width = (b[26] | (b[27] << 8)) & 0x3FFF;
                        height = (b[28] | (b[29] << 8)) & 0x3FFF;
                    }
                    return width > 0;
                }
                // TIFF : les balises ImageWidth (256) et ImageLength (257) du premier répertoire.
                if (Tiff.IsTiff(b)) return Tiff.TryReadSize(b, out width, out height);
                // SVG (A5 bis, 06/12) : sa taille nominale, en pixels d'écran — il n'a pas de pixels à lui.
                if (b.Length > 4 && (b[0] == '<' || b[0] == 0xEF || b[0] == ' ' || b[0] == '\r' || b[0] == '\n' || b[0] == '\t') && VectorImage.IsSvg(b))
                    return VectorImage.TryReadSize(b, out width, out height);
                if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
                {
                    var i = 2;
                    while (i + 9 < b.Length && b[i] == 0xFF)
                    {
                        var marker = b[i + 1];
                        var length = (b[i + 2] << 8) | b[i + 3];
                        if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                        {
                            height = (b[i + 5] << 8) | b[i + 6];
                            width = (b[i + 7] << 8) | b[i + 8];
                            return width > 0;
                        }
                        if (length < 2) break;
                        i += 2 + length;
                    }
                }
            }
            catch (IndexOutOfRangeException) { }
            return false;
        }

        /// <summary>Ce que l'en-tête d'un JPEG dit de lui (lot A, 05/12), ou
        /// null si ce n'en est pas un : de quoi décider s'il peut entrer TEL
        /// QUEL dans un PDF (DCTDecode), et s'il faut le redresser à l'import.</summary>
        public static JpegInfo ReadJpeg(byte[] b)
        {
            if (b == null || b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return null;
            var info = new JpegInfo();
            try
            {
                var i = 2;
                while (i + 4 <= b.Length)
                {
                    if (b[i] != 0xFF) return null;
                    var marker = b[i + 1];
                    if (marker == 0xFF) { i++; continue; }                      // bourrage
                    if (marker == 0xD8 || (marker >= 0xD0 && marker <= 0xD7) || marker == 0x01) { i += 2; continue; }
                    if (marker == 0xD9 || marker == 0xDA) break;                 // fin, ou début des données
                    var length = (b[i + 2] << 8) | b[i + 3];
                    if (length < 2 || i + 2 + length > b.Length) return null;
                    var data = i + 4;
                    if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                    {
                        info.Precision = b[data];
                        info.Height = (b[data + 1] << 8) | b[data + 2];
                        info.Width = (b[data + 3] << 8) | b[data + 4];
                        info.Components = b[data + 5];
                        info.Progressive = marker == 0xC2;
                        info.Baseline = marker == 0xC0 || marker == 0xC1 || marker == 0xC2;
                    }
                    else if (marker == 0xEE && length >= 14 && b[data] == 'A' && b[data + 1] == 'd' && b[data + 2] == 'o' && b[data + 3] == 'b' && b[data + 4] == 'e')
                    {
                        info.Adobe = true;
                        info.AdobeTransform = b[data + 11];
                    }
                    else if (marker == 0xE1 && length >= 16 && b[data] == 'E' && b[data + 1] == 'x' && b[data + 2] == 'i' && b[data + 3] == 'f' && b[data + 4] == 0)
                        info.Orientation = ExifOrientation(b, data + 6, i + 2 + length);
                    i += 2 + length;
                }
            }
            catch (IndexOutOfRangeException) { return null; }
            return info.Width > 0 && info.Height > 0 ? info : null;
        }

        /// <summary>L'orientation EXIF (balise 0x0112 du premier répertoire), 1 par défaut.</summary>
        private static int ExifOrientation(byte[] b, int tiff, int end)
        {
            if (tiff + 8 > end) return 1;
            var little = b[tiff] == 'I';
            Func<int, int> u16 = delegate(int o) { return little ? b[o] | (b[o + 1] << 8) : (b[o] << 8) | b[o + 1]; };
            Func<int, int> u32 = delegate(int o) { return little ? b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24) : (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]; };
            if (u16(tiff + 2) != 42) return 1;
            var ifd = tiff + u32(tiff + 4);
            if (ifd < tiff || ifd + 2 > end) return 1;
            var count = u16(ifd);
            for (var k = 0; k < count; k++)
            {
                var entry = ifd + 2 + 12 * k;
                if (entry + 12 > end) break;
                if (u16(entry) != 0x0112) continue;
                var value = u16(entry + 8);
                return value >= 1 && value <= 8 ? value : 1;
            }
            return 1;
        }
    }

    /// <summary>L'en-tête d'un JPEG, lu sans décoder.</summary>
    public sealed class JpegInfo
    {
        public int Width, Height;
        /// <summary>1 = gris, 3 = couleur (YCbCr ou RVB), 4 = CMJN (ou YCCK).</summary>
        public int Components;
        /// <summary>Bits par composante : 8 presque toujours.</summary>
        public int Precision;
        public bool Baseline, Progressive;
        /// <summary>Marqueur « Adobe » : un JPEG CMJN qui le porte range ses encres INVERSÉES.</summary>
        public bool Adobe;
        public int AdobeTransform;
        /// <summary>L'orientation EXIF, 1 à 8 ; 1 = à l'endroit.</summary>
        public int Orientation = 1;

        /// <summary>Les quarts de tour horaires qui redressent l'image
        /// (orientations 3, 6 et 8 ; les orientations en miroir, rarissimes,
        /// sont laissées telles quelles).</summary>
        public int QuarterTurns
        {
            get { return Orientation == 6 ? 1 : Orientation == 3 ? 2 : Orientation == 8 ? 3 : 0; }
        }

        /// <summary>Ce JPEG peut-il entrer tel quel dans un PDF (DCTDecode) ?</summary>
        public bool PdfReady
        {
            get { return Baseline && Precision == 8 && (Components == 1 || Components == 3 || Components == 4); }
        }
    }
}
