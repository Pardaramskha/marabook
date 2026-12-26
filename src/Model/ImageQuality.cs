using System;
using System.Globalization;

namespace Marabook.Model
{
    /// <summary>LA QUALITÉ D'IMPRESSION D'UNE IMAGE (chantier des images, lot A,
    /// 05/12/2026). Le standard de Marabook est 300 ppp : c'est ce qu'un
    /// imprimeur attend d'une image en tons continus. La résolution EFFECTIVE
    /// d'une image posée n'est pas celle de son fichier : ce sont ses pixels
    /// divisés par la taille à laquelle elle s'imprime — la même photo vaut
    /// 600 ppp en vignette et 120 ppp en pleine page. Tout est pur, testable
    /// sans interface.</summary>
    public static class ImageQuality
    {
        /// <summary>Le standard d'impression (décision de Rémi, 05/12).</summary>
        public const double PrintPpi = 300;
        /// <summary>Sous ce seuil, l'image est franchement de basse définition
        /// (les pixels se voient à l'œil nu sur le papier).</summary>
        public const double LowPpi = 150;
        /// <summary>Au-dessus, les pixels en trop n'apportent plus rien au
        /// papier : le PDF rééchantillonne à PrintPpi les images sans perte.</summary>
        public const double ResampleAbovePpi = 450;
        /// <summary>Les pixels d'écran de Marabook : 96 par pouce.</summary>
        public const double ScreenDpi = 96;

        public const int Good = 0, Under = 1, Low = 2;

        /// <summary>Les ppp effectifs : pixels de l'image par pouce de papier,
        /// pour une largeur affichée en px d'écran (96 par pouce). 0 = inconnue.</summary>
        public static double EffectivePpi(int pixelWidth, double displayedWidthPx)
        {
            if (pixelWidth <= 0 || displayedWidthPx <= 0) return 0;
            return pixelWidth / (displayedWidthPx / ScreenDpi);
        }

        /// <summary>Le niveau d'une résolution : au standard, en dessous, ou
        /// basse. Un demi-ppp de tolérance : 299,6 se lit « 300 ».</summary>
        public static int Level(double ppi)
        {
            if (ppi <= 0) return Good; // inconnue : rien à reprocher
            if (ppi >= PrintPpi - 0.5) return Good;
            return ppi >= LowPpi ? Under : Low;
        }

        /// <summary>La plus grande largeur (px d'écran) à laquelle l'image tient
        /// le standard d'impression.</summary>
        public static double MaxWidthPxAtPrint(int pixelWidth)
        {
            return pixelWidth <= 0 ? 0 : pixelWidth * ScreenDpi / PrintPpi;
        }

        /// <summary>« 312 ppp ».</summary>
        public static string PpiLabel(double ppi)
        {
            return ppi <= 0 ? "" : Math.Round(ppi).ToString("0", CultureInfo.InvariantCulture) + " ppp";
        }

        /// <summary>Ce qu'on dit d'une résolution, en clair.</summary>
        public static string Verdict(double ppi)
        {
            switch (Level(ppi))
            {
                case Under: return "sous les 300 ppp de l'impression";
                case Low: return "basse définition : les pixels se verront à l'impression";
                default: return ppi <= 0 ? "" : "qualité d'impression";
            }
        }

        /// <summary>La largeur (px d'écran) à laquelle une image s'affichera
        /// SANS composer la page : sa taille posée, sinon ses pixels, réduite à
        /// la zone qui la borne (zone de texte, ou page en placement libre).
        /// Sert au contrôle d'avant export.</summary>
        public static double EstimatedWidthPx(ImageLayout layout, int pixelWidth, int pixelHeight,
            double contentWidthPx, double contentHeightPx, double pageWidthPx, double pageHeightPx)
        {
            layout = layout ?? new ImageLayout();
            double width, height;
            ImageLayout.NaturalSize(layout, pixelWidth, pixelHeight, out width, out height);
            var rotation = layout.Framed ? layout.Rotation : 0;
            var factor = layout.Free
                ? ImageFrame.FitFactor(width, height, rotation, pageWidthPx, pageHeightPx)
                : ImageFrame.FitFactor(width, height, rotation, contentWidthPx, contentHeightPx);
            width *= factor;
            height *= factor;
            // Un cadre (lot B) ne montre parfois qu'une part de l'image : ce sont les
            // pixels de l'image ENTIÈRE, à la largeur où elle est rendue, qui font ses ppp.
            return ImageFrame.Of(layout, new Box(0, 0, width, height), pixelWidth, pixelHeight).Content.Width;
        }
    }
}
