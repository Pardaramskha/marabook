using System;
using System.Globalization;

namespace Marabook.Model
{
    /// <summary>LES RETOUCHES LÉGÈRES D'UNE IMAGE (lot E des images, E4,
    /// 07/12/2026) : luminosité, contraste, niveaux de gris. Elles sont NON
    /// DESTRUCTIVES : ce sont trois réglages du placement (ImageLayout), jamais
    /// une réécriture du fichier — l'image du magasin reste celle de l'auteur,
    /// la même image posée deux fois peut être retouchée de deux façons, et
    /// tout se reprend ou s'annule à tout moment.
    ///
    /// Cette classe est la SEULE à faire le calcul : l'écran et le PDF passent
    /// par la même table de 256 valeurs, pour que la page imprimée soit celle
    /// qu'on a réglée. Pure, sans dépendance.</summary>
    public sealed class ImageRetouch
    {
        /// <summary>De -100 (noir) à 100 (blanc) ; 0 = l'image telle quelle.</summary>
        public double Brightness;
        /// <summary>De -100 (très adouci) à 100 (très contrasté) ; 0 = l'image telle quelle.</summary>
        public double Contrast;
        /// <summary>L'image passe en niveaux de gris.</summary>
        public bool Gray;

        public const double Limit = 100;

        /// <summary>La part de l'échelle que la luminosité déplace à fond de course : à 100, un gris moyen devient blanc.</summary>
        private const double BrightnessReach = 0.5;

        public bool IsNone { get { return !Gray && Math.Abs(Brightness) < 0.05 && Math.Abs(Contrast) < 0.05; } }

        /// <summary>Les retouches d'un placement, ou null s'il n'en a pas — ou
        /// si l'image est SIMPLE : les retouches sont un réglage du mode cadre,
        /// elles dorment quand on repasse en simple.</summary>
        public static ImageRetouch Of(ImageLayout layout)
        {
            if (layout == null || !layout.Framed) return null;
            var retouch = new ImageRetouch
            {
                Brightness = Clamp(layout.Brightness),
                Contrast = Clamp(layout.Contrast),
                Gray = layout.Gray
            };
            return retouch.IsNone ? null : retouch;
        }

        public static double Clamp(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
            return Math.Max(-Limit, Math.Min(Limit, value));
        }

        /// <summary>Ce qui distingue deux retouches (au dixième) : la clé des caches de l'écran et du PDF.</summary>
        public string Key
        {
            get
            {
                var inv = CultureInfo.InvariantCulture;
                return Math.Round(Brightness, 1).ToString("0.#", inv) + "/" + Math.Round(Contrast, 1).ToString("0.#", inv) + (Gray ? "/g" : "/c");
            }
        }

        private byte[] _table;

        /// <summary>La table des 256 valeurs d'un canal : le contraste d'abord
        /// (autour du gris moyen), la luminosité ensuite. La courbe de
        /// contraste est celle, classique, qui passe d'une pente d'un tiers
        /// (-100 : l'image s'aplatit vers le gris moyen) à une pente de 3
        /// environ (100) sans jamais s'inverser.</summary>
        public byte[] Table()
        {
            if (_table != null) return _table;
            var table = new byte[256];
            var c = Clamp(Contrast) * 1.275; // l'échelle ±127,5 de la formule
            var factor = 259.0 * (c + 255.0) / (255.0 * (259.0 - c));
            var shift = Clamp(Brightness) / Limit * BrightnessReach * 255.0;
            for (var i = 0; i < 256; i++)
            {
                var value = factor * (i - 127.5) + 127.5 + shift;
                table[i] = (byte)Math.Max(0, Math.Min(255, Math.Round(value)));
            }
            _table = table;
            return table;
        }

        /// <summary>Le gris d'un pixel : la luminance perçue (Rec. 601), celle des photos.</summary>
        public static int Luma(int r, int g, int b)
        {
            return (r * 299 + g * 587 + b * 114 + 500) / 1000;
        }

        /// <summary>Retouche des pixels RVB24 (trois octets par pixel, sans alpha), sur place.</summary>
        public void Apply(byte[] rgb, int pixelCount)
        {
            if (rgb == null || IsNone) return;
            var table = Table();
            var count = Math.Min(pixelCount, rgb.Length / 3);
            for (var i = 0; i < count; i++)
            {
                var o = i * 3;
                if (Gray)
                {
                    var level = table[Luma(rgb[o], rgb[o + 1], rgb[o + 2])];
                    rgb[o] = rgb[o + 1] = rgb[o + 2] = level;
                }
                else
                {
                    rgb[o] = table[rgb[o]];
                    rgb[o + 1] = table[rgb[o + 1]];
                    rgb[o + 2] = table[rgb[o + 2]];
                }
            }
        }

        /// <summary>Retouche des pixels de quatre octets à ALPHA PRÉMULTIPLIÉ
        /// (ceux d'une bitmap d'écran), sur place. redFirst : l'ordre RVBA,
        /// sinon BVRA. Un pixel à demi transparent est dé-prémultiplié le
        /// temps du calcul : sans cela, la retouche assombrirait les bords
        /// d'une image détourée.</summary>
        public void ApplyPremultiplied(byte[] pixels, int pixelCount, bool redFirst)
        {
            if (pixels == null || IsNone) return;
            var table = Table();
            var count = Math.Min(pixelCount, pixels.Length / 4);
            for (var i = 0; i < count; i++)
            {
                var o = i * 4;
                int a = pixels[o + 3];
                if (a == 0) continue;
                int c0 = pixels[o], c1 = pixels[o + 1], c2 = pixels[o + 2];
                if (a < 255)
                {
                    c0 = Math.Min(255, (c0 * 255 + a / 2) / a);
                    c1 = Math.Min(255, (c1 * 255 + a / 2) / a);
                    c2 = Math.Min(255, (c2 * 255 + a / 2) / a);
                }
                if (Gray)
                {
                    var level = redFirst ? Luma(c0, c1, c2) : Luma(c2, c1, c0);
                    c0 = c1 = c2 = table[level];
                }
                else
                {
                    c0 = table[c0];
                    c1 = table[c1];
                    c2 = table[c2];
                }
                if (a < 255)
                {
                    c0 = (c0 * a + 127) / 255;
                    c1 = (c1 * a + 127) / 255;
                    c2 = (c2 * a + 127) / 255;
                }
                pixels[o] = (byte)c0;
                pixels[o + 1] = (byte)c1;
                pixels[o + 2] = (byte)c2;
            }
        }

        /// <summary>« luminosité +20, contraste -10, niveaux de gris » — ce que la médiathèque dit d'une image retouchée.</summary>
        public string Describe()
        {
            var parts = new System.Collections.Generic.List<string>();
            if (Math.Abs(Brightness) >= 0.5) parts.Add("luminosité " + Signed(Brightness));
            if (Math.Abs(Contrast) >= 0.5) parts.Add("contraste " + Signed(Contrast));
            if (Gray) parts.Add("niveaux de gris");
            return string.Join(", ", parts.ToArray());
        }

        private static string Signed(double value)
        {
            var rounded = Math.Round(value);
            return (rounded > 0 ? "+" : "−") + Math.Abs(rounded).ToString("0", CultureInfo.InvariantCulture);
        }
    }
}
