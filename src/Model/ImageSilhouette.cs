using System;

namespace Marabook.Model
{
    /// <summary>Le canal alpha d'une image, à une taille réduite : ce qu'il
    /// faut pour suivre son TRACÉ (ombre, bordure, habillage au contour)
    /// sans garder ses pixels.</summary>
    public sealed class AlphaPlane
    {
        public int Width, Height;
        public byte[] Alpha; // Width × Height, 0 = transparent

        /// <summary>L'alpha au point (u, v) de l'image, en fractions ; 0 dehors.</summary>
        public double At(double u, double v)
        {
            if (u < 0 || v < 0 || u > 1 || v > 1) return 0;
            var x = u * Width - 0.5;
            var y = v * Height - 0.5;
            var x0 = (int)Math.Floor(x);
            var y0 = (int)Math.Floor(y);
            var fx = x - x0;
            var fy = y - y0;
            return Pixel(x0, y0) * (1 - fx) * (1 - fy) + Pixel(x0 + 1, y0) * fx * (1 - fy)
                + Pixel(x0, y0 + 1) * (1 - fx) * fy + Pixel(x0 + 1, y0 + 1) * fx * fy;
        }

        private double Pixel(int x, int y)
        {
            if (x < 0) x = 0; else if (x >= Width) x = Width - 1;
            if (y < 0) y = 0; else if (y >= Height) y = Height - 1;
            return Alpha[y * Width + x];
        }

        /// <summary>Une image a-t-elle de la transparence qui compte ? Quelques
        /// pixels à peine adoucis (un bord anticrénelé) ne font pas un détourage.</summary>
        public static bool HasHoles(byte[] alpha)
        {
            if (alpha == null || alpha.Length == 0) return false;
            var clear = 0;
            for (var i = 0; i < alpha.Length; i++) if (alpha[i] < 128) clear++;
            return clear > Math.Max(8, alpha.Length / 500);
        }

        /// <summary>Le plan d'un alpha décodé, ramené à maxSide au plus ; null si l'image n'a pas de trou.</summary>
        public static AlphaPlane From(byte[] alpha, int width, int height, int maxSide)
        {
            if (alpha == null || width <= 0 || height <= 0 || alpha.Length < width * height || !HasHoles(alpha)) return null;
            var scale = Math.Max(1.0, Math.Max(width, height) / (double)Math.Max(16, maxSide));
            var w = Math.Max(1, (int)Math.Round(width / scale));
            var h = Math.Max(1, (int)Math.Round(height / scale));
            if (w == width && h == height) return new AlphaPlane { Width = width, Height = height, Alpha = alpha };
            var plane = new byte[w * h];
            for (var y = 0; y < h; y++)
            {
                var y0 = y * height / h;
                var y1 = Math.Max(y0 + 1, (y + 1) * height / h);
                for (var x = 0; x < w; x++)
                {
                    var x0 = x * width / w;
                    var x1 = Math.Max(x0 + 1, (x + 1) * width / w);
                    var sum = 0;
                    for (var sy = y0; sy < y1; sy++)
                        for (var sx = x0; sx < x1; sx++) sum += alpha[sy * width + sx];
                    plane[y * w + x] = (byte)(sum / ((y1 - y0) * (x1 - x0)));
                }
            }
            return new AlphaPlane { Width = w, Height = h, Alpha = plane };
        }
    }

    /// <summary>LE TRACÉ de ce qu'un cadre montre (05/12/2026, Rémi : « les
    /// ombres portées et bordures devraient s'appliquer au tracé sur les .png
    /// et pas sur le cadre entier ») : un masque dans le repère du cadre —
    /// l'alpha de l'image, rogné au cadre et à ses coins —, d'où se tirent
    /// l'ombre (le masque flouté) et la bordure (un liseré à l'extérieur du
    /// tracé). Le même calcul sert l'écran, le PDF et l'habillage au contour.
    /// Tout est dans le repère du cadre AVANT rotation.</summary>
    public sealed class ImageSilhouette
    {
        public int Width, Height; // le raster
        public double Scale;      // pixels du raster par px de page
        public int Pad;           // marge du raster autour du cadre, en pixels du raster
        public byte[] Mask;       // 0 à 255

        /// <summary>La marge autour du cadre, en px de page.</summary>
        public double PadPx { get { return Pad / Scale; } }

        /// <summary>Le masque de ce que le cadre montre. alpha null = image
        /// opaque (le masque est le cadre lui-même, coins arrondis compris).
        /// padPx : la marge à garder autour, pour le flou et le liseré.</summary>
        public static ImageSilhouette Of(AlphaPlane alpha, ImageFrame frame, double scale, double padPx)
        {
            var box = frame.Frame;
            scale = Math.Max(0.05, scale);
            var pad = (int)Math.Ceiling(Math.Max(0, padPx) * scale);
            var w = Math.Max(1, (int)Math.Ceiling(box.Width * scale)) + pad * 2;
            var h = Math.Max(1, (int)Math.Ceiling(box.Height * scale)) + pad * 2;
            var mask = new byte[w * h];
            var content = frame.Content;
            var radius = Math.Max(0, Math.Min(frame.Corner, Math.Min(box.Width, box.Height) / 2));
            for (var y = pad; y < h - pad; y++)
            {
                var py = (y - pad + 0.5) / scale;          // dans le cadre, depuis son coin
                if (py > box.Height) continue;
                for (var x = pad; x < w - pad; x++)
                {
                    var px = (x - pad + 0.5) / scale;
                    if (px > box.Width) continue;
                    var cover = Inside(px, py, box.Width, box.Height, radius, scale);
                    if (cover <= 0) continue;
                    if (alpha != null)
                    {
                        if (content.Width <= 0 || content.Height <= 0) continue;
                        var u = (box.X + px - content.X) / content.Width;
                        var v = (box.Y + py - content.Y) / content.Height;
                        if (frame.FlipH) u = 1 - u;
                        if (frame.FlipV) v = 1 - v;
                        cover *= alpha.At(u, v) / 255.0;
                    }
                    else if (frame.Framed && !frame.Clips)
                    {
                        // « Adapter » : l'image opaque ne couvre pas tout le cadre.
                        var cx = box.X + px;
                        var cy = box.Y + py;
                        if (cx < content.X || cy < content.Y || cx > content.Right || cy > content.Bottom) continue;
                    }
                    mask[y * w + x] = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, cover)));
                }
            }
            return new ImageSilhouette { Width = w, Height = h, Scale = scale, Pad = pad, Mask = mask };
        }

        /// <summary>La part d'un point dans un rectangle à coins arrondis (bord adouci sur un pixel du raster).</summary>
        private static double Inside(double x, double y, double width, double height, double radius, double scale)
        {
            if (radius <= 0.01) return 1;
            var dx = x < radius ? radius - x : x > width - radius ? x - (width - radius) : 0;
            var dy = y < radius ? radius - y : y > height - radius ? y - (height - radius) : 0;
            if (dx <= 0 || dy <= 0) return 1;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            return Math.Max(0, Math.Min(1, (radius - distance) * scale + 0.5));
        }

        /// <summary>Le tracé est-il vide (image entièrement transparente dans le cadre) ?</summary>
        public bool IsEmpty
        {
            get
            {
                for (var i = 0; i < Mask.Length; i++) if (Mask[i] > 8) return false;
                return true;
            }
        }

        /// <summary>L'OMBRE : le masque flouté de blurPx (px de page), au même raster.</summary>
        public byte[] Shadow(double blurPx)
        {
            var radius = Math.Max(1, (int)Math.Round(blurPx * Scale / 2));
            var a = new int[Mask.Length];
            var b = new int[Mask.Length];
            for (var i = 0; i < Mask.Length; i++) a[i] = Mask[i];
            for (var pass = 0; pass < 3; pass++)
            {
                BoxBlur(a, b, Width, Height, radius, true);
                BoxBlur(b, a, Width, Height, radius, false);
            }
            var result = new byte[Mask.Length];
            for (var i = 0; i < result.Length; i++) result[i] = (byte)Math.Max(0, Math.Min(255, a[i]));
            return result;
        }

        private static void BoxBlur(int[] source, int[] target, int width, int height, int radius, bool horizontal)
        {
            var span = radius * 2 + 1;
            var lines = horizontal ? height : width;
            var length = horizontal ? width : height;
            var step = horizontal ? 1 : width;
            for (var line = 0; line < lines; line++)
            {
                var start = horizontal ? line * width : line;
                var sum = 0;
                for (var i = -radius; i <= radius; i++)
                    if (i >= 0 && i < length) sum += source[start + i * step];
                for (var i = 0; i < length; i++)
                {
                    target[start + i * step] = sum / span;
                    var leaving = i - radius;
                    var entering = i + radius + 1;
                    if (leaving >= 0) sum -= source[start + leaving * step];
                    if (entering < length) sum += source[start + entering * step];
                }
            }
        }

        /// <summary>LA BORDURE : un liseré de widthPx (px de page) à
        /// l'EXTÉRIEUR du tracé, bord adouci. Rien sous l'image elle-même.</summary>
        public byte[] Ring(double widthPx)
        {
            var distance = OutsideDistance();
            var reach = Math.Max(0, widthPx) * Scale;
            var ring = new byte[Mask.Length];
            for (var i = 0; i < ring.Length; i++)
            {
                var d = distance[i];
                if (d <= 0)
                {
                    // Sur le bord adouci du tracé : le liseré comble ce que l'image ne couvre pas.
                    if (Mask[i] < 255 && reach > 0) ring[i] = (byte)(255 - Mask[i]);
                    continue;
                }
                var cover = reach - (d - 0.5) + 0.5;
                if (cover <= 0) continue;
                ring[i] = (byte)Math.Round(255 * Math.Min(1, cover) * (255 - Mask[i]) / 255.0);
            }
            return ring;
        }

        /// <summary>La distance (en pixels du raster) de chaque point au tracé ; 0 dedans.
        /// Transformée euclidienne exacte, en deux passes (Felzenszwalb et Huttenlocher).</summary>
        public float[] OutsideDistance()
        {
            const float Far = 1e18f;
            var w = Width;
            var h = Height;
            var grid = new float[w * h];
            for (var i = 0; i < grid.Length; i++) grid[i] = Mask[i] >= 128 ? 0 : Far;
            var size = Math.Max(w, h);
            var f = new float[size];
            var d = new float[size];
            var v = new int[size];
            var z = new float[size + 1];
            for (var x = 0; x < w; x++)
            {
                for (var y = 0; y < h; y++) f[y] = grid[y * w + x];
                Transform(f, d, v, z, h);
                for (var y = 0; y < h; y++) grid[y * w + x] = d[y];
            }
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++) f[x] = grid[y * w + x];
                Transform(f, d, v, z, w);
                for (var x = 0; x < w; x++) grid[y * w + x] = (float)Math.Sqrt(d[x]);
            }
            return grid;
        }

        private static void Transform(float[] f, float[] d, int[] v, float[] z, int n)
        {
            const float Far = 1e18f;
            var k = 0;
            v[0] = 0;
            z[0] = -Far;
            z[1] = Far;
            for (var q = 1; q < n; q++)
            {
                float s;
                while (true)
                {
                    var p = v[k];
                    s = ((f[q] + (float)q * q) - (f[p] + (float)p * p)) / (2f * q - 2f * p);
                    if (s <= z[k] && k > 0) k--;
                    else break;
                }
                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = Far;
            }
            k = 0;
            for (var q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                var p = v[k];
                d[q] = (float)(q - p) * (q - p) + f[p];
            }
        }

        /// <summary>L'emprise horizontale du tracé, rangée par rangée, dans le
        /// repère de la PAGE (rotation du cadre comprise) : pour chaque bande
        /// de rowPx de haut depuis top, l'abscisse la plus à gauche et la plus
        /// à droite couvertes (NaN = rien). Sert l'habillage au contour.</summary>
        public void PageSpans(ImageFrame frame, double top, double rowPx, int rows, double[] lefts, double[] rights)
        {
            for (var i = 0; i < rows; i++) { lefts[i] = double.NaN; rights[i] = double.NaN; }
            var box = frame.Frame;
            var turned = Math.Abs(frame.Rotation) > 0.01;
            var half = 0.5 / Scale;
            for (var y = Pad; y < Height - Pad; y++)
                for (var x = Pad; x < Width - Pad; x++)
                {
                    if (Mask[y * Width + x] < 96) continue;
                    var px = box.X + (x - Pad + 0.5) / Scale;
                    var py = box.Y + (y - Pad + 0.5) / Scale;
                    if (turned)
                    {
                        var page = frame.ToPageSpace(px, py);
                        px = page.X;
                        py = page.Y;
                    }
                    var first = (int)Math.Floor((py - half - top) / rowPx);
                    var last = (int)Math.Floor((py + half - top) / rowPx);
                    for (var row = first; row <= last; row++)
                    {
                        if (row < 0 || row >= rows) continue;
                        if (double.IsNaN(lefts[row]) || px - half < lefts[row]) lefts[row] = px - half;
                        if (double.IsNaN(rights[row]) || px + half > rights[row]) rights[row] = px + half;
                    }
                }
        }
    }
}
