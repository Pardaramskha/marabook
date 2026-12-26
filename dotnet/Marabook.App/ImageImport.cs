using System;
using System.IO;
using System.Runtime.InteropServices;
using Marabook.Model;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>L'optimisation des images À L'IMPORT (1.0.6, 14/10) : les
    /// images déjà enregistrées dans un .plot ne bougent JAMAIS ; les nouvelles
    /// sont ramenées à au plus MaxSide px de côté et réencodées — JPEG de
    /// qualité 85 quand l'image est opaque, PNG quand elle a de la
    /// transparence. Les portraits de Rémi arrivaient en 3 000 × 4 000 px et
    /// 5 à 6 Mo chacun : vingt fiches, 43 Mo de .plot et une bibliothèque qui
    /// ramait. Le GIF (animé) et ce qui ne se décode pas restent tels quels.
    /// Partagé par la fenêtre de recadrage, les sites d'import de l'app et
    /// le codec du cœur (.docx, Markdown).
    ///
    /// DEUX RÉGIMES depuis le lot A des images (05/12/2026, décision de Rémi) :
    /// — FIDÈLE (Keep, Apply(…, faithful: true)) pour les images des ÉCRITS
    ///   — livres et documents : l'original entre tel quel, à sa pleine
    ///   définition, sans réduction ni réencodage (le standard d'impression
    ///   est 300 ppp : 2 048 px ne font que 17 cm) ;
    /// — OPTIMISÉ (Optimize, Apply) pour tout le reste — portraits et corps
    ///   des fiches, tuiles, couverture de l'Encyclopédie : inchangé.
    /// Dans les deux régimes, un JPEG couché par son appareil (orientation
    /// EXIF) est redressé, et un TIFF — que Skia ne lit pas — est décodé par
    /// le cœur (Model/Tiff.cs) puis gardé en PNG, sans perte.</summary>
    public static class ImageImport
    {
        public const int MaxSide = 2048;          // le plus grand côté après import
        public const int JpegQuality = 85;
        /// <summary>La qualité d'un JPEG fidèle qu'il a fallu réencoder (recadré, pivoté, redressé).</summary>
        public const int FaithfulJpegQuality = 95;
        public const int ReencodeAbove = 1200 * 1024; // au-delà d'1,2 Mo, on réencode même sans réduire

        public sealed class Result
        {
            public byte[] Bytes;
            public string Extension; // « .jpg » ou « .png », ou celle d'origine si rien n'a bougé
            public int Width;
            public int Height;
            public bool Changed;     // faux : les octets d'origine, tels quels
            /// <summary>L'original d'imprimeur (A8, 06/12) : le TIFF CMJN dont l'image vient, à garder à côté d'elle ; null sinon.</summary>
            public byte[] Original;
            public string OriginalExtension;
        }

        /// <summary>Optimise des octets d'image ; rend toujours quelque chose
        /// d'utilisable (au pire l'original).</summary>
        public static Result Optimize(byte[] bytes, string extension)
        {
            var untouched = new Result { Bytes = bytes, Extension = Normalize(extension), Changed = false };
            if (bytes == null || bytes.Length == 0) return untouched;
            if (VectorImage.IsSvg(bytes)) untouched.Extension = ".svg"; // un dessin vectoriel reste lui-même, partout (A5 bis, 06/12)
            if (untouched.Extension == ".gif" || untouched.Extension == ".svg") return untouched;
            try
            {
                // Un JPEG couché (EXIF) est redressé, puis optimisé comme les autres.
                var turns = ExifTurns(bytes);
                if (turns != 0) return Apply(bytes, extension, turns, SKRectI.Empty) ?? untouched;
                using (var bitmap = DecodeAny(bytes))
                {
                    if (bitmap == null) return untouched;
                    untouched.Width = bitmap.Width;
                    untouched.Height = bitmap.Height;
                    var needsResize = Math.Max(bitmap.Width, bitmap.Height) > MaxSide;
                    var tiff = IsForeign(bytes); // TIFF, HEIC, AVIF : jamais gardés tels quels, l'écran ne les lit pas
                    if (!tiff && !needsResize && bytes.Length <= ReencodeAbove) return untouched;
                    var encoded = Encode(needsResize ? Resize(bitmap, MaxSide) : bitmap, needsResize || tiff, false, false);
                    if (encoded == null) return untouched;
                    // Sans réduction, on ne garde le réencodage que s'il fait maigrir.
                    if (!tiff && !needsResize && encoded.Bytes.Length >= bytes.Length) return untouched;
                    return encoded;
                }
            }
            catch (Exception) { return untouched; }
        }

        /// <summary>L'image FIDÈLE (lot A des images, 05/12) : les octets
        /// d'origine, tels quels. Deux exceptions : un JPEG couché (EXIF) est
        /// redressé — réencodé en qualité 95 —, et un TIFF devient un PNG sans
        /// perte. Null quand l'image est un TIFF que Marabook ne lit pas
        /// (compression JPEG, BigTIFF, 1 bit) : l'appelant le dit à l'auteur.</summary>
        public static Result Keep(byte[] bytes, string extension)
        {
            var untouched = new Result { Bytes = bytes, Extension = Normalize(extension), Changed = false };
            if (bytes == null || bytes.Length == 0) return untouched;
            try
            {
                if (IsForeign(bytes) || ExifTurns(bytes) != 0)
                    return Apply(bytes, extension, ExifTurns(bytes), SKRectI.Empty, true);
                int width, height;
                if (VectorImage.IsSvg(bytes))
                {
                    // Un SVG entre tel quel — s'il se dessine.
                    if (SvgImage.ScreenPng(bytes) == null) return null;
                    untouched.Extension = ".svg";
                }
                if (ImageHeader.TryReadSize(bytes, out width, out height)) { untouched.Width = width; untouched.Height = height; }
            }
            catch (Exception) { }
            return untouched;
        }

        /// <summary>Les quarts de tour horaires qui redressent un JPEG couché
        /// par son appareil (orientation EXIF) ; 0 pour tout le reste.</summary>
        public static int ExifTurns(byte[] bytes)
        {
            var jpeg = ImageHeader.ReadJpeg(bytes);
            return jpeg == null ? 0 : jpeg.QuarterTurns;
        }

        /// <summary>Ce TIFF est-il de ceux que Marabook ne lit pas ?</summary>
        public static bool IsUnreadableTiff(byte[] bytes)
        {
            return Tiff.IsTiff(bytes) && Tiff.Decode(bytes) == null;
        }

        /// <summary>Les formats que l'écran ne lit pas : convertis une fois, à l'import, en PNG sans perte.</summary>
        public static bool IsForeign(byte[] bytes)
        {
            return Tiff.IsTiff(bytes) || HeifImage.IsHeif(bytes);
        }

        /// <summary>Pourquoi cette image ne peut pas entrer (un TIFF d'une
        /// variante non lue, un HEIC ou un AVIF sans décodeur sur la machine,
        /// un SVG qui ne se dessine pas) ; null = rien à redire.</summary>
        public static string UnreadableAdvice(byte[] bytes)
        {
            if (IsUnreadableTiff(bytes)) return UnreadableTiffAdvice;
            if (HeifImage.IsHeif(bytes)) return HeifImage.CanDecode(bytes) ? null : HeifImage.Advice(bytes);
            if (VectorImage.IsSvg(bytes) && SvgImage.ScreenPng(bytes) == null) return "ce SVG ne se lit pas — vérifiez qu'il s'ouvre dans un navigateur, ou enregistrez-le en « SVG simple » depuis votre logiciel de dessin.";
            return null;
        }

        public const string UnreadableTiffAdvice = "ce TIFF n'est pas d'une variante que Marabook lit (compression JPEG, BigTIFF, image au trait en 1 bit) — enregistrez-le en TIFF LZW, en PNG ou en JPEG.";

        /// <summary>Décode des octets d'image : Skia pour tout ce qu'il lit,
        /// le décodeur du cœur pour le TIFF. Null = illisible.</summary>
        public static SKBitmap DecodeAny(byte[] bytes)
        {
            if (bytes == null) return null;
            if (HeifImage.IsHeif(bytes)) return HeifImage.Decode(bytes);
            if (VectorImage.IsSvg(bytes)) return SvgImage.Render(bytes, 0);
            if (!Tiff.IsTiff(bytes)) return DecodeTagged(bytes);
            var tiff = Tiff.Decode(bytes);
            if (tiff == null) return null;
            // Le profil que le TIFF porte (A9, 06/12) suit ses pixels — sauf en CMJN : ils viennent d'être ramenés en RVB.
            SKColorSpace space = null;
            if (!tiff.WasCmyk)
            {
                var profile = Tiff.ReadIccProfile(bytes);
                var described = ImageProfile.Describe(profile);
                if (described != null && described.Space == IccInfo.Rgb && !described.IsSrgb)
                    try { space = SKColorSpace.CreateIcc(profile); } catch (Exception) { space = null; }
            }
            var bitmap = new SKBitmap(new SKImageInfo(tiff.Width, tiff.Height, SKColorType.Rgba8888, tiff.HasAlpha ? SKAlphaType.Unpremul : SKAlphaType.Opaque, space));
            Marshal.Copy(tiff.Rgba, 0, bitmap.GetPixels(), tiff.Rgba.Length);
            return bitmap;
        }

        /// <summary>Le décodage de Skia, AVEC le profil de couleur de l'image
        /// (A9, 06/12). SKBitmap.Decode le jette « par compatibilité » : les
        /// pixels d'une photo en Adobe RVB ou en Display P3 étaient alors lus
        /// comme du sRVB — ternis dans le PDF, et le profil perdu dès que
        /// l'image était pivotée ou recadrée. Une image en sRVB (ou sans
        /// profil) se décode exactement comme avant.</summary>
        private static SKBitmap DecodeTagged(byte[] bytes)
        {
            using (var data = SKData.CreateCopy(bytes))
            using (var codec = SKCodec.Create(data))
            {
                if (codec == null) return null;
                var info = codec.Info;
                if (info.ColorSpace == null || info.ColorSpace.IsSrgb) return SKBitmap.Decode(codec);
                if (info.AlphaType == SKAlphaType.Unpremul) info.AlphaType = SKAlphaType.Premul; // comme SKBitmap.Decode
                return SKBitmap.Decode(codec, info);
            }
        }

        /// <summary>L'image réencodée en PNG, sans perte (une image brute du
        /// presse-papiers, un TIFF) ; null = illisible.</summary>
        public static byte[] ToPng(byte[] bytes)
        {
            try
            {
                using (var bitmap = DecodeAny(bytes))
                {
                    if (bitmap == null) return null;
                    using (var image = SKImage.FromBitmap(bitmap))
                    using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                        return data == null ? null : data.ToArray();
                }
            }
            catch (Exception) { return null; }
        }

        /// <summary>Rotation (quarts de tour horaires) puis recadrage (en
        /// pixels de l'image TOURNÉE ; vide = tout) puis optimisation. Null
        /// si l'image ne se décode pas. faithful : l'image d'un écrit — jamais
        /// réduite, et réencodée seulement si elle a été tournée ou recadrée
        /// (PNG sans perte, ou JPEG de qualité 95 quand la source en est un).</summary>
        public static Result Apply(byte[] bytes, string extension, int quarterTurns, SKRectI crop, bool faithful = false)
        {
            if (bytes == null) return null;
            try
            {
                using (var decoded = DecodeAny(bytes))
                {
                    if (decoded == null) return null;
                    var turned = Rotate(decoded, quarterTurns);
                    var cropped = crop.IsEmpty ? turned : Crop(turned, crop);
                    var tiff = Tiff.IsTiff(bytes);
                    var changed = quarterTurns % 4 != 0 || cropped != turned || tiff || HeifImage.IsHeif(bytes);
                    var needsResize = !faithful && Math.Max(cropped.Width, cropped.Height) > MaxSide;
                    if (!changed && !needsResize && (faithful || bytes.Length <= ReencodeAbove))
                        return new Result { Bytes = bytes, Extension = VectorImage.IsSvg(bytes) ? ".svg" : Normalize(extension), Width = cropped.Width, Height = cropped.Height, Changed = false };
                    var result = Encode(needsResize ? Resize(cropped, MaxSide) : cropped, true, faithful, ImageHeader.ReadJpeg(bytes) != null);
                    // Un TIFF CMJN entré tel quel dans un écrit (ni tourné, ni recadré) : ses encres restent à côté de l'image (A8, 06/12).
                    if (result != null && faithful && tiff && quarterTurns % 4 == 0 && cropped == turned && Tiff.IsCmyk(bytes))
                    {
                        result.Original = bytes;
                        result.OriginalExtension = ".tif";
                    }
                    if (cropped != turned) cropped.Dispose();
                    if (turned != decoded) turned.Dispose();
                    return result;
                }
            }
            catch (Exception) { return null; }
        }

        public static string Normalize(string extension)
        {
            var ext = (extension ?? "").Trim().ToLowerInvariant();
            if (ext == ".jpeg") ext = ".jpg";
            return ext.Length == 0 ? ".png" : ext;
        }

        /// <summary>L'image a-t-elle un pixel non opaque ? (Le type alpha d'un
        /// PNG décodé dit « Unpremul » même pour une image pleine.)</summary>
        public static bool HasTransparency(SKBitmap bitmap)
        {
            if (bitmap.AlphaType == SKAlphaType.Opaque) return false;
            var pixels = bitmap.Pixels;
            for (var i = 0; i < pixels.Length; i++)
                if (pixels[i].Alpha < 255) return true;
            return false;
        }

        /// <summary>Les octets que l'écran sait lire : ceux de l'image — ou, pour
        /// un SVG, son tirage en PNG (fait une fois, gardé avec le fichier).</summary>
        public static byte[] ScreenBytes(byte[] bytes)
        {
            return VectorImage.IsSvg(bytes) ? SvgImage.ScreenPng(bytes) : bytes;
        }

        public static SKBitmap Resize(SKBitmap bitmap, int maxSide)
        {
            var scale = (double)maxSide / Math.Max(bitmap.Width, bitmap.Height);
            var width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
            var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
            var info = new SKImageInfo(width, height, bitmap.ColorType, bitmap.AlphaType, bitmap.ColorSpace); // son profil la suit (A9)
            return bitmap.Resize(info, SKFilterQuality.High) ?? bitmap;
        }

        /// <summary>Réduite à une LARGEUR (l'Encyclopédie, 1/11) ; jamais agrandie.</summary>
        public static SKBitmap ResizeToWidth(SKBitmap bitmap, int maxWidth)
        {
            if (bitmap.Width <= maxWidth) return bitmap;
            var scale = (double)maxWidth / bitmap.Width;
            var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
            var info = new SKImageInfo(maxWidth, height, bitmap.ColorType, bitmap.AlphaType, bitmap.ColorSpace);
            return bitmap.Resize(info, SKFilterQuality.High) ?? bitmap;
        }

        public static SKBitmap Rotate(SKBitmap bitmap, int quarterTurns)
        {
            var turns = ((quarterTurns % 4) + 4) % 4;
            if (turns == 0) return bitmap;
            var swap = turns == 1 || turns == 3;
            // Le profil de l'image (Adobe RVB, Display P3…) suit ses pixels : même espace des deux côtés, rien n'est converti (A9, 06/12).
            var rotated = new SKBitmap(new SKImageInfo(swap ? bitmap.Height : bitmap.Width, swap ? bitmap.Width : bitmap.Height, bitmap.ColorType, bitmap.AlphaType, bitmap.ColorSpace));
            using (var canvas = new SKCanvas(rotated))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate(rotated.Width / 2f, rotated.Height / 2f);
                canvas.RotateDegrees(90 * turns);
                canvas.Translate(-bitmap.Width / 2f, -bitmap.Height / 2f);
                canvas.DrawBitmap(bitmap, 0, 0);
            }
            return rotated;
        }

        private static SKBitmap Crop(SKBitmap bitmap, SKRectI crop)
        {
            var rect = SKRectI.Intersect(crop, new SKRectI(0, 0, bitmap.Width, bitmap.Height));
            if (rect.IsEmpty || (rect.Width == bitmap.Width && rect.Height == bitmap.Height)) return bitmap;
            var cropped = new SKBitmap(new SKImageInfo(rect.Width, rect.Height, bitmap.ColorType, bitmap.AlphaType, bitmap.ColorSpace));
            if (!bitmap.ExtractSubset(cropped, rect))
            {
                cropped.Dispose();
                cropped = new SKBitmap(new SKImageInfo(rect.Width, rect.Height, bitmap.ColorType, bitmap.AlphaType, bitmap.ColorSpace));
                using (var canvas = new SKCanvas(cropped))
                    canvas.DrawBitmap(bitmap, new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom), new SKRect(0, 0, rect.Width, rect.Height));
                return cropped;
            }
            // ExtractSubset partage les pixels : une copie indépendante avant que l'original ne parte.
            var copy = cropped.Copy();
            cropped.Dispose();
            return copy;
        }

        /// <summary>JPEG 85 si opaque, PNG sinon. Fidèle : PNG (sans perte),
        /// sauf une source JPEG opaque, réencodée en JPEG de qualité 95.</summary>
        private static Result Encode(SKBitmap bitmap, bool changed, bool faithful, bool fromJpeg)
        {
            var png = HasTransparency(bitmap) || (faithful && !fromJpeg);
            using (var image = SKImage.FromBitmap(bitmap))
            using (var data = image.Encode(png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, png ? 100 : faithful ? FaithfulJpegQuality : JpegQuality))
            {
                if (data == null) return null;
                return new Result
                {
                    Bytes = data.ToArray(),
                    Extension = png ? ".png" : ".jpg",
                    Width = bitmap.Width,
                    Height = bitmap.Height,
                    Changed = changed
                };
            }
        }

        /// <summary>Une image de synthèse (sonde) : pleine couleur, ou avec un
        /// coin transparent.</summary>
        public static byte[] Synthetic(int width, int height, bool transparentCorner, bool png)
        {
            using (var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                using (var paint = new SKPaint { Color = new SKColor(90, 110, 220) })
                    canvas.DrawRect(transparentCorner ? width / 4 : 0, 0, width, height, paint);
                using (var paint = new SKPaint { Color = new SKColor(230, 60, 60) })
                    canvas.DrawCircle(width * 0.7f, height * 0.3f, Math.Min(width, height) / 5f, paint);
                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 92))
                    return data.ToArray();
            }
        }
    }
}
