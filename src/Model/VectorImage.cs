using System;
using System.Globalization;
using System.IO;
using System.Xml;

namespace Marabook.Model
{
    /// <summary>Ce que le cœur sait d'un SVG sans le dessiner (A5 bis,
    /// 06/12/2026) : le reconnaître, et lire sa taille NOMINALE — celle que
    /// son auteur lui a donnée, en pixels d'écran (96 par pouce). Un SVG n'a
    /// pas de pixels : il se dessine net à toute taille, ne reçoit donc jamais
    /// d'alerte de résolution, et le PDF le tire à la taille où il est posé.
    /// Le dessin lui-même est l'affaire de l'application (Skia).</summary>
    public static class VectorImage
    {
        /// <summary>La résolution à laquelle un dessin vectoriel est tiré pour le PDF :
        /// le double des photos — un trait net supporte mal les 300 ppp.</summary>
        public const double PrintPpi = 600;
        /// <summary>…sans dépasser cette largeur en pixels (une pleine page A3 à 600 ppp en fait 7 000).</summary>
        public const int MaxPrintWidth = 7200;

        public static bool IsSvg(byte[] b)
        {
            if (b == null || b.Length < 12) return false;
            var i = 0;
            if (b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) i = 3;
            while (i < b.Length && (b[i] == ' ' || b[i] == '\t' || b[i] == '\r' || b[i] == '\n')) i++;
            if (i >= b.Length || b[i] != '<') return false;
            // « <svg » dans les premiers kilo-octets : après le prologue, un DOCTYPE, des commentaires.
            var limit = Math.Min(b.Length - 4, 8192);
            for (var k = i; k < limit; k++)
                if (b[k] == '<' && b[k + 1] == 's' && b[k + 2] == 'v' && b[k + 3] == 'g'
                    && (b[k + 4] == ' ' || b[k + 4] == '>' || b[k + 4] == '\r' || b[k + 4] == '\n' || b[k + 4] == '\t')) return true;
                else if (b[k] == '<' && b[k + 1] != '?' && b[k + 1] != '!' && !(b[k + 1] == 's' && b[k + 2] == 'v')) return false; // un autre élément racine
            return false;
        }

        /// <summary>Un lecteur XML qui ne va rien chercher ailleurs : ni DTD, ni entité externe.</summary>
        public static XmlReader Reader(byte[] bytes)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true };
            return XmlReader.Create(new MemoryStream(bytes), settings);
        }

        /// <summary>Une longueur SVG en pixels d'écran ; « reference » pour les pourcentages. NaN = illisible.</summary>
        public static double Length(string text, double reference)
        {
            if (string.IsNullOrEmpty(text)) return double.NaN;
            text = text.Trim();
            var end = text.Length;
            while (end > 0 && !(char.IsDigit(text[end - 1]) || text[end - 1] == '.')) end--;
            double value;
            if (!double.TryParse(text.Substring(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return double.NaN;
            switch (text.Substring(end).Trim().ToLowerInvariant())
            {
                case "": case "px": return value;
                case "pt": return value * 96 / 72;
                case "pc": return value * 16;
                case "mm": return value * 96 / 25.4;
                case "cm": return value * 96 / 2.54;
                case "in": return value * 96;
                case "em": return value * 16;
                case "ex": return value * 8;
                case "%": return double.IsNaN(reference) ? double.NaN : value * reference / 100;
                default: return double.NaN;
            }
        }

        /// <summary>Les quatre nombres d'un viewBox, ou null.</summary>
        public static double[] ViewBox(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var parts = text.Split(new[] { ' ', ',', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4) return null;
            var box = new double[4];
            for (var i = 0; i < 4; i++)
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out box[i])) return null;
            return box[2] > 0 && box[3] > 0 ? box : null;
        }

        /// <summary>La taille nominale d'après les attributs de la racine : width
        /// et height, sinon le viewBox, sinon 300 × 150 (la règle des navigateurs).</summary>
        public static void NominalSize(string widthText, string heightText, double[] viewBox, out double width, out double height)
        {
            width = Length(widthText, double.NaN);
            height = Length(heightText, double.NaN);
            var ratio = viewBox == null ? double.NaN : viewBox[2] / viewBox[3];
            if (double.IsNaN(width) && double.IsNaN(height))
            {
                width = viewBox == null ? 300 : viewBox[2];
                height = viewBox == null ? 150 : viewBox[3];
            }
            else if (double.IsNaN(width)) width = double.IsNaN(ratio) ? 300 : height * ratio;
            else if (double.IsNaN(height)) height = double.IsNaN(ratio) ? 150 : width / ratio;
            if (!(width > 0)) width = 300;
            if (!(height > 0)) height = 150;
        }

        public static bool TryReadSize(byte[] bytes, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (!IsSvg(bytes)) return false;
            try
            {
                using (var reader = Reader(bytes))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element) continue;
                        if (reader.LocalName != "svg") return false;
                        double w, h;
                        NominalSize(reader.GetAttribute("width"), reader.GetAttribute("height"), ViewBox(reader.GetAttribute("viewBox")), out w, out h);
                        width = Math.Max(1, (int)Math.Round(w));
                        height = Math.Max(1, (int)Math.Round(h));
                        return true;
                    }
                }
            }
            catch (Exception) { }
            return false;
        }
    }
}
