using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

using Marabook.Model;

namespace Marabook.App
{
    /// <summary>Le décor d'une image DÉTOURÉE à l'écran (05/12/2026) : son
    /// ombre et sa bordure suivent son tracé — l'alpha de l'image dans son
    /// cadre — et non le rectangle du cadre. Deux bitmaps du repère du cadre,
    /// calculées par le cœur (ImageSilhouette, comme le PDF) et gardées tant
    /// que la géométrie ne change pas.</summary>
    internal sealed class ImageDecor
    {
        public Bitmap Shadow, Ring; // null = pas d'ombre, pas de bordure
        private Rect _area;         // ce que les bitmaps couvrent, RELATIF au coin du cadre

        /// <summary>Ce que les bitmaps couvrent pour ce cadre, là où il est posé :
        /// le décor est gardé d'un dessin à l'autre, le cadre a pu être déplacé.</summary>
        public Rect AreaFor(ImageFrame frame)
        {
            return new Rect(frame.Frame.X + _area.X, frame.Frame.Y + _area.Y, _area.Width, _area.Height);
        }
        private string _key;

        private static readonly ConditionalWeakTable<ProjectImage, ImageDecor> Kept = new ConditionalWeakTable<ProjectImage, ImageDecor>();

        private const int MaxPixels = 1400000;

        /// <summary>Le décor au tracé de cette image dans ce cadre, ou null si
        /// l'image est opaque (le cadre fait alors le tracé, en vectoriel).</summary>
        public static ImageDecor For(ProjectImage stored, ImageFrame frame)
        {
            if (stored == null || frame == null || !frame.Framed || (frame.Shadow <= 0.001 && frame.BorderWidth <= 0.01)) return null;
            var alpha = stored.Alpha();
            if (alpha == null) return null;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var box = frame.Frame;
            var content = frame.Content;
            var key = string.Join("|", new[]
            {
                box.Width.ToString("R", inv), box.Height.ToString("R", inv),
                (content.X - box.X).ToString("R", inv), (content.Y - box.Y).ToString("R", inv), content.Width.ToString("R", inv), content.Height.ToString("R", inv),
                frame.FlipH ? "h" : "", frame.FlipV ? "v" : "", frame.Corner.ToString("R", inv),
                frame.Shadow.ToString("R", inv), frame.BorderWidth.ToString("R", inv), frame.BorderColor ?? ""
            });
            ImageDecor decor;
            if (Kept.TryGetValue(stored, out decor) && decor._key == key) return decor;
            // Une même image posée deux fois avec deux cadres différents recalcule à chaque passe : rare, et bon marché.
            var pad = Math.Max(frame.Shadow > 0.001 ? ImageFrame.ShadowBlur * 2 + 2 : 0, frame.BorderWidth + 2);
            var area = (box.Width + 2 * pad) * (box.Height + 2 * pad);
            var scale = area <= 0 ? 2 : Math.Max(0.25, Math.Min(2, Math.Sqrt(MaxPixels / area)));
            var shape = ImageSilhouette.Of(alpha, frame, scale, pad);
            decor = new ImageDecor
            {
                _key = key,
                _area = new Rect(-shape.PadPx, -shape.PadPx, shape.Width / scale, shape.Height / scale)
            };
            if (frame.Shadow > 0.001)
            {
                var force = ImageFrame.ShadowDarkness * Math.Max(0, Math.Min(1, frame.Shadow));
                decor.Shadow = Tint(shape.Shadow(ImageFrame.ShadowBlur), shape.Width, shape.Height, 0, 0, 0, force);
            }
            if (frame.BorderWidth > 0.01)
            {
                var color = ComposedRenderer.ParseColor(frame.BorderColor, Avalonia.Media.Colors.Black);
                decor.Ring = Tint(shape.Ring(frame.BorderWidth), shape.Width, shape.Height, color.R, color.G, color.B, 1);
            }
            Kept.Remove(stored);
            try { Kept.Add(stored, decor); }
            catch (ArgumentException) { }
            return decor;
        }

        /// <summary>Un masque teinté : une bitmap d'une seule couleur, dosée par le masque (alpha prémultiplié).</summary>
        private static Bitmap Tint(byte[] mask, int width, int height, byte r, byte g, byte b, double force)
        {
            var pixels = new byte[width * height * 4];
            for (var i = 0; i < mask.Length; i++)
            {
                var a = (int)Math.Round(mask[i] * force);
                if (a <= 0) continue;
                var o = i * 4;
                pixels[o] = (byte)(b * a / 255);
                pixels[o + 1] = (byte)(g * a / 255);
                pixels[o + 2] = (byte)(r * a / 255);
                pixels[o + 3] = (byte)a;
            }
            var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var locked = bitmap.Lock())
            {
                for (var y = 0; y < height; y++)
                    Marshal.Copy(pixels, y * width * 4, locked.Address + y * locked.RowBytes, width * 4);
            }
            return bitmap;
        }
    }
}
