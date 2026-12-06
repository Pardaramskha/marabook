using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>LA MOSAÏQUE (lot D des images, 05/12/2026) : plusieurs images
    /// rangées d'un seul geste. Deux dispositions, calculées ici sans rien
    /// savoir de l'écran :
    /// « rows » — EN RANGÉES : chaque image garde ses proportions, chaque
    /// rangée remplit la largeur (les images d'une rangée ont la même hauteur,
    /// les rangées n'ont pas forcément la même) ; rien n'est rogné.
    /// « grid » — EN GRILLE : des cases toutes pareilles, que les images
    /// remplissent (elles deviennent des cadres, leur surplus rogné).
    /// Les rectangles rendus partent de (0, 0).</summary>
    public static class ImageMosaic
    {
        public const string Rows = "rows";
        public const string Grid = "grid";

        /// <summary>L'intervalle d'office entre deux images : 3 mm.</summary>
        public const double DefaultGapPx = 3 * PageSetup.PxPerMm;

        /// <summary>Combien d'images par rangée pour un nombre d'images donné.</summary>
        public static int ColumnsFor(int count)
        {
            if (count <= 1) return 1;
            if (count <= 3) return count;
            if (count == 4) return 2;
            if (count <= 9) return 3;
            return 4;
        }

        /// <summary>La hauteur de rangée visée : celle d'images au format 3:2
        /// rangées par ColumnsFor dans la largeur donnée.</summary>
        public static double TargetRowHeight(int count, double width, double gap)
        {
            var columns = ColumnsFor(count);
            return Math.Max(8, (width - (columns - 1) * gap) / columns / 1.5);
        }

        /// <summary>EN RANGÉES. <paramref name="ratios"/> : largeur / hauteur de
        /// chaque image, dans l'ordre de lecture. Une rangée se ferme sur
        /// l'image qui amène sa hauteur au plus près de la hauteur visée ; la
        /// dernière, incomplète, garde la hauteur visée plutôt que de grossir
        /// pour remplir la largeur.</summary>
        public static List<Box> Justified(IList<double> ratios, double width, double gap, double targetHeight)
        {
            var boxes = new List<Box>();
            if (ratios == null || ratios.Count == 0 || width <= 0) return boxes;
            targetHeight = Math.Max(4, targetHeight);
            gap = Math.Max(0, gap);
            var y = 0.0;
            var start = 0;
            while (start < ratios.Count)
            {
                var end = start;
                var sum = 0.0;
                var height = double.MaxValue;
                while (end < ratios.Count)
                {
                    var next = sum + Ratio(ratios[end]);
                    var nextHeight = (width - (end - start) * gap) / next;
                    // Cette image de plus rapproche-t-elle la rangée de la hauteur visée ?
                    if (end > start && Math.Abs(nextHeight - targetHeight) > Math.Abs(height - targetHeight)) break;
                    sum = next;
                    height = nextHeight;
                    end++;
                    if (height <= targetHeight) break;
                }
                // La dernière rangée, trop peu garnie pour remplir la largeur : à la hauteur visée, calée à gauche.
                if (end == ratios.Count && height > targetHeight * 1.25) height = targetHeight;
                height = Math.Max(1, height);
                var x = 0.0;
                for (var i = start; i < end; i++)
                {
                    var w = Ratio(ratios[i]) * height;
                    boxes.Add(new Box(x, y, w, height));
                    x += w + gap;
                }
                y += height + gap;
                start = end;
            }
            return boxes;
        }

        /// <summary>EN GRILLE : <paramref name="columns"/> cases par rangée, toutes
        /// de la même taille (<paramref name="cellRatio"/> = largeur / hauteur).</summary>
        public static List<Box> Uniform(int count, double width, double gap, int columns, double cellRatio)
        {
            var boxes = new List<Box>();
            if (count <= 0 || width <= 0) return boxes;
            columns = Math.Max(1, Math.Min(columns, count));
            gap = Math.Max(0, gap);
            var w = Math.Max(1, (width - (columns - 1) * gap) / columns);
            var h = Math.Max(1, w / Ratio(cellRatio));
            for (var i = 0; i < count; i++)
                boxes.Add(new Box(i % columns * (w + gap), i / columns * (h + gap), w, h));
            return boxes;
        }

        /// <summary>Le format de case qui va le mieux à ces images : paysage
        /// (3:2), carré ou portrait (2:3), selon leur format médian.</summary>
        public static double CellRatioFor(IList<double> ratios)
        {
            if (ratios == null || ratios.Count == 0) return 1.5;
            var sorted = new List<double>(ratios);
            sorted.Sort();
            var median = Ratio(sorted[sorted.Count / 2]);
            if (median >= 1.2) return 1.5;
            if (median <= 0.84) return 2.0 / 3.0;
            return 1;
        }

        // ------------------------------------------------------------ les gabarits d'emplacements (D4)

        /// <summary>UN GABARIT D'IMAGES : des emplacements vides rangés sur un
        /// quadrillage de cases égales — chaque emplacement dit sa case de
        /// départ et combien il en couvre.</summary>
        public sealed class Preset
        {
            public string Id;
            public string Name;
            public int Columns;
            public int Rows;
            public double CellRatio; // largeur / hauteur d'une case
            public int[][] Cells;    // { colonne, rangée, colonnes couvertes, rangées couvertes }
        }

        private static Preset Make(string id, string name, int columns, int rows, double cellRatio, params int[][] cells)
        {
            return new Preset { Id = id, Name = name, Columns = columns, Rows = rows, CellRatio = cellRatio, Cells = cells };
        }

        /// <summary>Les gabarits offerts, du plus simple au plus garni.</summary>
        public static readonly Preset[] Presets =
        {
            Make("one", "Une image", 1, 1, 1.5, new[] { 0, 0, 1, 1 }),
            Make("band", "Un bandeau", 1, 1, 3, new[] { 0, 0, 1, 1 }),
            Make("two", "Deux côte à côte", 2, 1, 1.5, new[] { 0, 0, 1, 1 }, new[] { 1, 0, 1, 1 }),
            Make("three", "Trois en bandeau", 3, 1, 1, new[] { 0, 0, 1, 1 }, new[] { 1, 0, 1, 1 }, new[] { 2, 0, 1, 1 }),
            Make("big-two", "Une grande, deux petites", 3, 2, 1.5, new[] { 0, 0, 2, 2 }, new[] { 2, 0, 1, 1 }, new[] { 2, 1, 1, 1 }),
            Make("two-big", "Deux petites, une grande", 3, 2, 1.5, new[] { 0, 0, 1, 1 }, new[] { 0, 1, 1, 1 }, new[] { 1, 0, 2, 2 }),
            Make("four", "Quatre en carré", 2, 2, 1.5, new[] { 0, 0, 1, 1 }, new[] { 1, 0, 1, 1 }, new[] { 0, 1, 1, 1 }, new[] { 1, 1, 1, 1 }),
            Make("big-three", "Une grande, trois dessous", 3, 3, 1.5, new[] { 0, 0, 3, 2 }, new[] { 0, 2, 1, 1 }, new[] { 1, 2, 1, 1 }, new[] { 2, 2, 1, 1 })
        };

        public static Preset FindPreset(string id)
        {
            foreach (var preset in Presets)
                if (preset.Id == id) return preset;
            return null;
        }

        /// <summary>Les rectangles d'un gabarit dans une largeur : une case
        /// couvrant plusieurs cases prend aussi les intervalles entre elles.</summary>
        public static List<Box> BoxesOf(Preset preset, double width, double gap)
        {
            var boxes = new List<Box>();
            if (preset == null || width <= 0) return boxes;
            gap = Math.Max(0, gap);
            var columns = Math.Max(1, preset.Columns);
            var w = Math.Max(1, (width - (columns - 1) * gap) / columns);
            var h = Math.Max(1, w / Ratio(preset.CellRatio));
            foreach (var cell in preset.Cells)
                boxes.Add(new Box(cell[0] * (w + gap), cell[1] * (h + gap), cell[2] * w + (cell[2] - 1) * gap, cell[3] * h + (cell[3] - 1) * gap));
            return boxes;
        }

        /// <summary>La hauteur totale d'une disposition.</summary>
        public static double HeightOf(IList<Box> boxes)
        {
            var bottom = 0.0;
            if (boxes != null) foreach (var box in boxes) bottom = Math.Max(bottom, box.Bottom);
            return bottom;
        }

        /// <summary>La même disposition, réduite pour tenir dans une hauteur
        /// (centrée dans sa largeur d'origine) ; inchangée si elle y tient.</summary>
        public static List<Box> FitHeight(IList<Box> boxes, double width, double maxHeight)
        {
            var result = new List<Box>();
            if (boxes == null) return result;
            var height = HeightOf(boxes);
            if (maxHeight <= 0 || height <= maxHeight + 0.01) { result.AddRange(boxes); return result; }
            var factor = maxHeight / height;
            var shift = width * (1 - factor) / 2;
            foreach (var box in boxes)
                result.Add(new Box(shift + box.X * factor, box.Y * factor, box.Width * factor, box.Height * factor));
            return result;
        }

        private static double Ratio(double ratio)
        {
            return double.IsNaN(ratio) || ratio <= 0.05 ? 1 : ratio > 20 ? 20 : ratio;
        }
    }
}
