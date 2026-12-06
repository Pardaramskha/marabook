using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Marabook.Model;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>LE HEIC ET L'AVIF (A5 bis, 06/12/2026) — les photos des
    /// téléphones. Skia ne les lit pas, et leurs décodeurs (HEVC, AV1) sont
    /// trop gros pour être réécrits ici : Marabook passe par ceux du système.
    /// — Windows : les codecs d'images de Windows (WIC), par COM. Ils viennent
    ///   avec les « Extensions d'image HEIF » et « Extensions vidéo HEVC / AV1 »
    ///   du Microsoft Store, présentes sur la plupart des Windows 11 ;
    /// — macOS : l'outil « sips », livré avec le système ;
    /// — Linux : « heif-convert » (libheif) ou ImageMagick, s'ils sont là.
    /// L'image décodée entre dans le projet comme un TIFF : convertie une
    /// fois, à l'import, en PNG sans perte (le profil de couleur qu'elle porte
    /// — Display P3 sur un iPhone — la suit). Sans décodeur, l'import le dit
    /// et dit quoi installer ; rien n'entre à moitié.</summary>
    public static class HeifImage
    {
        public static bool IsHeif(byte[] b)
        {
            if (b == null || b.Length < 16 || b[4] != 'f' || b[5] != 't' || b[6] != 'y' || b[7] != 'p') return false;
            var brand = "" + (char)b[8] + (char)b[9] + (char)b[10] + (char)b[11];
            switch (brand)
            {
                case "heic": case "heix": case "hevc": case "hevx": case "heim": case "heis": case "hevm": case "hevs":
                case "mif1": case "msf1": case "avif": case "avis":
                    return true;
                default: return false;
            }
        }

        public static bool IsAvif(byte[] b)
        {
            if (!IsHeif(b)) return false;
            if (b[8] == 'a' && b[9] == 'v') return true;
            // « mif1 » : la marque est générique, les compatibles disent le codec.
            var size = (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
            for (var i = 16; i + 4 <= Math.Min(size, b.Length); i += 4)
                if (b[i] == 'a' && b[i + 1] == 'v' && b[i + 2] == 'i') return true;
            return false;
        }

        public static string Advice(byte[] bytes)
        {
            var avif = IsAvif(bytes);
            if (OperatingSystem.IsWindows())
                return avif
                    ? "cet AVIF ne se lit pas ici — installez « Extension vidéo AV1 » depuis le Microsoft Store (gratuite), ou enregistrez l'image en JPEG ou en PNG."
                    : "ce HEIC ne se lit pas ici — installez « Extensions d'image HEIF » et « Extensions vidéo HEVC » depuis le Microsoft Store, ou enregistrez l'image en JPEG ou en PNG.";
            if (OperatingSystem.IsMacOS())
                return "cette image " + (avif ? "AVIF" : "HEIC") + " ne se lit pas ici — ouvrez-la dans Aperçu et exportez-la en JPEG ou en PNG.";
            return "cette image " + (avif ? "AVIF" : "HEIC") + " ne se lit pas ici — installez libheif (« heif-convert ») ou ImageMagick, ou enregistrez-la en JPEG ou en PNG.";
        }

        // La dernière image décodée, gardée le temps que l'import la reprenne :
        // « est-elle lisible ? » puis « entre-la » ne la décodent qu'une fois.
        private static readonly object Gate = new object();
        private static WeakReference<byte[]> _stashSource;
        private static SKBitmap _stash;

        /// <summary>L'image est-elle lisible ici ? (Elle est décodée, et gardée pour l'appel suivant.)</summary>
        public static bool CanDecode(byte[] bytes)
        {
            var bitmap = Decode(bytes);
            if (bitmap == null) return false;
            lock (Gate)
            {
                if (_stash != null) _stash.Dispose();
                _stash = bitmap;
                _stashSource = new WeakReference<byte[]>(bytes);
            }
            return true;
        }

        /// <summary>Les pixels d'un HEIC ou d'un AVIF ; null = pas de décodeur sur cette machine, ou fichier abîmé.</summary>
        public static SKBitmap Decode(byte[] bytes)
        {
            if (!IsHeif(bytes)) return null;
            lock (Gate)
            {
                byte[] source;
                if (_stash != null && _stashSource != null && _stashSource.TryGetTarget(out source) && ReferenceEquals(source, bytes))
                {
                    var kept = _stash;
                    _stash = null;
                    _stashSource = null;
                    return kept;
                }
            }
            var path = Path.Combine(Path.GetTempPath(), "marabook-" + Guid.NewGuid().ToString("N") + (IsAvif(bytes) ? ".avif" : ".heic"));
            try
            {
                File.WriteAllBytes(path, bytes);
                if (OperatingSystem.IsWindows())
                {
                    try { return DecodeWic(path); }
                    catch (Exception) { return null; }
                }
                return DecodeByTool(path);
            }
            catch (Exception) { return null; }
            finally { try { File.Delete(path); } catch (Exception) { } }
        }

        // ------------------------------------------------------------ macOS, Linux : l'outil du système

        private static SKBitmap DecodeByTool(string path)
        {
            var png = path + ".png";
            try
            {
                var done = OperatingSystem.IsMacOS()
                    ? Run("sips", "-s", "format", "png", path, "--out", png)
                    : Run("heif-convert", path, png) || Run("magick", path, png) || Run("convert", path, png);
                if (!done || !File.Exists(png)) return null;
                return SKBitmap.Decode(File.ReadAllBytes(png));
            }
            finally { try { File.Delete(png); } catch (Exception) { } }
        }

        private static bool Run(string tool, params string[] arguments)
        {
            try
            {
                var info = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var argument in arguments) info.ArgumentList.Add(argument);
                using (var process = Process.Start(info))
                {
                    if (process == null) return false;
                    process.StandardOutput.ReadToEndAsync();
                    process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(60000))
                    {
                        try { process.Kill(); } catch (Exception) { }
                        return false;
                    }
                    return process.ExitCode == 0;
                }
            }
            catch (Exception) { return false; } // l'outil n'est pas installé
        }

        // ------------------------------------------------------------ Windows : WIC

        private static readonly Guid ClsidFactory = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a");
        private static Guid _bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f"); // 32 bits BVRA, alpha non prémultiplié

        private static SKBitmap DecodeWic(string path)
        {
            object created = null;
            IWICBitmapDecoder decoder = null;
            IWICBitmapFrameDecode frame = null;
            IWICFormatConverter converter = null;
            try
            {
                created = Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidFactory, true));
                var factory = (IWICImagingFactory)created;
                if (factory.CreateDecoderFromFilename(path, IntPtr.Zero, 0x80000000, 0, out decoder) < 0 || decoder == null) return null;
                if (decoder.GetFrame(0, out frame) < 0 || frame == null) return null;
                if (factory.CreateFormatConverter(out converter) < 0 || converter == null) return null;
                if (converter.Initialize(frame, ref _bgra, 0, IntPtr.Zero, 0, 0) < 0) return null;
                uint width, height;
                if (converter.GetSize(out width, out height) < 0 || width == 0 || height == 0) return null;
                if ((long)width * height * 4 > int.MaxValue) return null;
                var pixels = new byte[(int)(width * height * 4)];
                if (converter.CopyPixels(IntPtr.Zero, width * 4, (uint)pixels.Length, pixels) < 0) return null;

                var opaque = true;
                for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] != 255) { opaque = false; break; }
                var bitmap = new SKBitmap(new SKImageInfo((int)width, (int)height, SKColorType.Bgra8888, opaque ? SKAlphaType.Opaque : SKAlphaType.Unpremul, ColorSpaceOf(factory, frame)));
                Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
                return bitmap;
            }
            finally
            {
                // Dans l'ordre inverse : le décodeur tient le fichier ouvert tant qu'il vit.
                Release(converter);
                Release(frame);
                Release(decoder);
                Release(created);
            }
        }

        /// <summary>Le profil ICC que la photo porte (Display P3 sur un iPhone), s'il n'est pas du sRVB.</summary>
        private static SKColorSpace ColorSpaceOf(IWICImagingFactory factory, IWICBitmapFrameDecode frame)
        {
            IWICColorContext context = null;
            try
            {
                uint count;
                if (frame.GetColorContexts(0, null, out count) < 0 || count == 0) return null;
                if (factory.CreateColorContext(out context) < 0 || context == null) return null;
                var contexts = new[] { context };
                if (frame.GetColorContexts(1, contexts, out count) < 0) return null;
                uint size;
                if (context.GetProfileBytes(0, null, out size) < 0 || size == 0 || size > 16 * 1024 * 1024) return null;
                var profile = new byte[size];
                if (context.GetProfileBytes(size, profile, out size) < 0) return null;
                var described = ImageProfile.Describe(profile);
                if (described == null || described.Space != IccInfo.Rgb || described.IsSrgb) return null;
                return SKColorSpace.CreateIcc(profile);
            }
            catch (Exception) { return null; }
            finally { Release(context); }
        }

        private static void Release(object com)
        {
            try { if (com != null && Marshal.IsComObject(com)) Marshal.ReleaseComObject(com); }
            catch (Exception) { }
        }

        // Les interfaces de WIC, réduites aux méthodes appelées — mais chaque
        // table doit garder TOUTES celles qui précèdent, dans l'ordre du SDK.

        [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICImagingFactory
        {
            [PreserveSig] int CreateDecoderFromFilename([MarshalAs(UnmanagedType.LPWStr)] string fileName, IntPtr vendor, uint desiredAccess, int metadataOptions, out IWICBitmapDecoder decoder);
            [PreserveSig] int CreateDecoderFromStream(IntPtr stream, IntPtr vendor, int metadataOptions, out IntPtr decoder);
            [PreserveSig] int CreateDecoderFromFileHandle(IntPtr handle, IntPtr vendor, int metadataOptions, out IntPtr decoder);
            [PreserveSig] int CreateComponentInfo(ref Guid clsid, out IntPtr info);
            [PreserveSig] int CreateDecoder(ref Guid format, IntPtr vendor, out IntPtr decoder);
            [PreserveSig] int CreateEncoder(ref Guid format, IntPtr vendor, out IntPtr encoder);
            [PreserveSig] int CreatePalette(out IntPtr palette);
            [PreserveSig] int CreateFormatConverter(out IWICFormatConverter converter);
            [PreserveSig] int CreateBitmapScaler(out IntPtr scaler);
            [PreserveSig] int CreateBitmapClipper(out IntPtr clipper);
            [PreserveSig] int CreateBitmapFlipRotator(out IntPtr rotator);
            [PreserveSig] int CreateStream(out IntPtr stream);
            [PreserveSig] int CreateColorContext(out IWICColorContext context);
        }

        [ComImport, Guid("9EDDE9E7-8DEE-47ea-99DF-E6FAF2ED44BF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICBitmapDecoder
        {
            [PreserveSig] int QueryCapability(IntPtr stream, out uint capability);
            [PreserveSig] int Initialize(IntPtr stream, int cacheOptions);
            [PreserveSig] int GetContainerFormat(out Guid format);
            [PreserveSig] int GetDecoderInfo(out IntPtr info);
            [PreserveSig] int CopyPalette(IntPtr palette);
            [PreserveSig] int GetMetadataQueryReader(out IntPtr reader);
            [PreserveSig] int GetPreview(out IntPtr preview);
            [PreserveSig] int GetColorContexts(uint count, IntPtr contexts, out uint actual);
            [PreserveSig] int GetThumbnail(out IntPtr thumbnail);
            [PreserveSig] int GetFrameCount(out uint count);
            [PreserveSig] int GetFrame(uint index, out IWICBitmapFrameDecode frame);
        }

        [ComImport, Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICBitmapSource
        {
            [PreserveSig] int GetSize(out uint width, out uint height);
            [PreserveSig] int GetPixelFormat(out Guid format);
            [PreserveSig] int GetResolution(out double dpiX, out double dpiY);
            [PreserveSig] int CopyPalette(IntPtr palette);
            [PreserveSig] int CopyPixels(IntPtr rect, uint stride, uint bufferSize, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] buffer);
        }

        [ComImport, Guid("3B16811B-6A43-4ec9-A813-3D930C13B940"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICBitmapFrameDecode : IWICBitmapSource
        {
            [PreserveSig] new int GetSize(out uint width, out uint height);
            [PreserveSig] new int GetPixelFormat(out Guid format);
            [PreserveSig] new int GetResolution(out double dpiX, out double dpiY);
            [PreserveSig] new int CopyPalette(IntPtr palette);
            [PreserveSig] new int CopyPixels(IntPtr rect, uint stride, uint bufferSize, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] buffer);
            [PreserveSig] int GetMetadataQueryReader(out IntPtr reader);
            [PreserveSig] int GetColorContexts(uint count, [In, Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.Interface, SizeParamIndex = 0)] IWICColorContext[] contexts, out uint actual);
            [PreserveSig] int GetThumbnail(out IntPtr thumbnail);
        }

        [ComImport, Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICFormatConverter : IWICBitmapSource
        {
            [PreserveSig] new int GetSize(out uint width, out uint height);
            [PreserveSig] new int GetPixelFormat(out Guid format);
            [PreserveSig] new int GetResolution(out double dpiX, out double dpiY);
            [PreserveSig] new int CopyPalette(IntPtr palette);
            [PreserveSig] new int CopyPixels(IntPtr rect, uint stride, uint bufferSize, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] buffer);
            [PreserveSig] int Initialize(IWICBitmapSource source, ref Guid destinationFormat, int dither, IntPtr palette, double alphaThreshold, int paletteType);
        }

        [ComImport, Guid("3C613A02-34B2-44ea-9A7C-45AEA9C6FD43"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICColorContext
        {
            [PreserveSig] int InitializeFromFilename([MarshalAs(UnmanagedType.LPWStr)] string fileName);
            [PreserveSig] int InitializeFromMemory(IntPtr buffer, uint size);
            [PreserveSig] int InitializeFromExifColorSpace(uint value);
            [PreserveSig] int GetType(out int type);
            [PreserveSig] int GetProfileBytes(uint size, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] byte[] buffer, out uint actual);
        }
    }
}
