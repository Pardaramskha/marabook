using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>LE CALCULATEUR D'IMPRESSION (2.1.0, 29/12/2026, Rémi) : de quoi
    /// estimer la TRANCHE d'un livre — l'épaisseur de son dos — d'après le
    /// nombre de pages, le papier et la reliure, puis la largeur de la
    /// couverture à plat et le poids.
    ///
    /// La formule est celle que publient les imprimeurs à la demande
    /// (Coollibri, « Comment calcule-t-on l'épaisseur de la tranche d'un
    /// livre ? ») :
    ///     épaisseur du bloc = (grammage / 1000) × main × (pages / 2)
    /// — une feuille porte deux pages ; la MAIN est le volume du papier
    /// (cm³/g) : à grammage égal, un bouffant est plus épais qu'un couché.
    /// Le dos ajoute les deux plats de la couverture, et ce que la reliure
    /// demande (un cousu : environ 1 mm ; un cartonné : ses deux cartons).
    ///
    /// Les MAINS proposées sont des valeurs usuelles, pas celles d'un
    /// imprimeur : chacun a ses papiers. Le résultat est une estimation —
    /// la cote qui fait foi est celle du gabarit de couverture de
    /// l'imprimeur.</summary>
    public static class PrintEstimate
    {
        public sealed class Paper
        {
            public string Name;
            public double Grams; // g/m²
            public double Bulk;  // la main, cm³/g
            public bool Custom;
        }

        public sealed class Binding
        {
            public string Key, Name;
            public bool HasSpine;        // un dos sur lequel on imprime
            public double ExtraMm;       // ce que la reliure ajoute au dos, hors couverture
            public bool HardCover;       // cartonné : deux cartons au lieu de deux plats souples
            public int MinPages, MaxPages; // 0 = pas de borne connue
            public int PageMultiple = 2; // un agrafé va par cahiers de 4 pages
            public string Note;
        }

        public const string Glued = "colle", Sewn = "cousu", Hard = "cartonne", Stapled = "agrafe", Spiral = "spirale";

        /// <summary>L'épaisseur d'un carton de couverture rigide, en mm (usuelle : 2 à 2,5 mm).</summary>
        public const double BoardMm = 2.0;
        /// <summary>La main d'une carte de couverture (250 à 350 g) : proche de 1.</summary>
        public const double CoverBulk = 1.0;
        /// <summary>En deçà, un titre au dos ne tient pas proprement.</summary>
        public const double SpineTextMinMm = 5.0;

        public static readonly Paper[] Papers =
        {
            new Paper { Name = "Standard 90 g blanc (offset)", Grams = 90, Bulk = 1.25 },
            new Paper { Name = "Offset 80 g blanc", Grams = 80, Bulk = 1.25 },
            new Paper { Name = "Bouffant 80 g blanc", Grams = 80, Bulk = 1.6 },
            new Paper { Name = "Bouffant 80 g crème", Grams = 80, Bulk = 1.6 },
            new Paper { Name = "Bouffant 90 g ivoire", Grams = 90, Bulk = 1.6 },
            new Paper { Name = "Couché satin 115 g", Grams = 115, Bulk = 0.85 },
            new Paper { Name = "Couché 135 g", Grams = 135, Bulk = 0.85 },
            new Paper { Name = "Personnalisé…", Grams = 90, Bulk = 1.25, Custom = true }
        };

        public static readonly Binding[] Bindings =
        {
            new Binding { Key = Glued, Name = "Dos carré collé", HasSpine = true, MinPages = 60, MaxPages = 700,
                Note = "La reliure du roman broché. Selon l'imprimeur, il faut 60 à 80 pages au moins, et pas plus de 500 à 700." },
            new Binding { Key = Sewn, Name = "Dos carré cousu collé", HasSpine = true, ExtraMm = 1.0, MinPages = 60, MaxPages = 0,
                Note = "Les cahiers sont cousus avant d'être collés : compter environ 1 mm de plus au dos." },
            new Binding { Key = Hard, Name = "Relié cartonné (rembordé)", HasSpine = true, HardCover = true, MinPages = 60, MaxPages = 0,
                Note = "Couverture rigide : deux cartons d'environ 2 mm remplacent les plats souples. Le gabarit de l'imprimeur ajoute les chasses et les mors." },
            new Binding { Key = Stapled, Name = "Agrafé (piqûre à cheval)", HasSpine = false, MinPages = 8, MaxPages = 60, PageMultiple = 4,
                Note = "Deux agrafes dans le pli : pas de dos à imprimer. Le nombre de pages est un multiple de 4 ; au-delà d'une soixantaine de pages, la plupart des imprimeurs passent au dos carré." },
            new Binding { Key = Spiral, Name = "Spirale", HasSpine = false, MinPages = 0, MaxPages = 0,
                Note = "Pas de dos à imprimer : la couverture est faite de deux plats séparés." }
        };

        public sealed class Result
        {
            public int Pages;          // le nombre de pages retenu (arrondi au multiple de la reliure)
            public int Sheets;         // feuilles du bloc
            public double SheetMm;     // épaisseur d'une feuille
            public double BlockMm;     // le bloc de pages
            public double SpineMm;     // la tranche : le bloc, la couverture, ce que la reliure ajoute
            public double CoverWidthMm, CoverHeightMm; // la couverture à plat, fonds perdus compris
            public double WeightG;     // le poids approximatif d'un exemplaire
            public bool HasSpine;
            public readonly List<string> Notes = new List<string>();
            public readonly List<string> Warnings = new List<string>();
        }

        public static Binding BindingOf(string key)
        {
            foreach (var binding in Bindings) if (binding.Key == key) return binding;
            return Bindings[0];
        }

        /// <summary>L'épaisseur d'une feuille, en mm : (grammage / 1000) × main.</summary>
        public static double SheetThickness(double grams, double bulk)
        {
            return Math.Max(0, grams) / 1000.0 * Math.Max(0, bulk);
        }

        /// <summary>L'estimation. pageWidthMm × pageHeightMm : le format fini ;
        /// bleedMm : le fond perdu de la couverture ; coverGrams : le grammage
        /// de la carte de couverture (souple).</summary>
        public static Result Compute(int pages, double grams, double bulk, Binding binding, double coverGrams,
            double pageWidthMm, double pageHeightMm, double bleedMm)
        {
            if (binding == null) binding = Bindings[0];
            var result = new Result { HasSpine = binding.HasSpine };
            pages = Math.Max(0, pages);
            var multiple = Math.Max(2, binding.PageMultiple);
            var rounded = pages % multiple == 0 ? pages : pages + (multiple - pages % multiple);
            if (rounded != pages)
                result.Notes.Add(multiple == 4
                    ? pages + " pages : arrondi à " + rounded + " (cahiers de 4 pages)."
                    : pages + " pages : arrondi à " + rounded + " (une feuille porte deux pages).");
            result.Pages = rounded;
            result.Sheets = rounded / 2;
            result.SheetMm = SheetThickness(grams, bulk);
            result.BlockMm = result.Sheets * result.SheetMm;

            var coverSides = binding.HardCover ? 2 * BoardMm : 2 * SheetThickness(coverGrams, CoverBulk);
            result.SpineMm = result.BlockMm + coverSides + binding.ExtraMm;

            var bleed = Math.Max(0, bleedMm);
            result.CoverHeightMm = pageHeightMm + 2 * bleed;
            result.CoverWidthMm = binding.HasSpine
                ? 2 * pageWidthMm + result.SpineMm + 2 * bleed
                : 2 * pageWidthMm + 2 * bleed; // agrafé : une feuille pliée ; spirale : deux plats, la même surface

            // Le poids : la surface des feuilles par leur grammage, plus la couverture.
            var pageArea = pageWidthMm * pageHeightMm / 1e6; // m²
            var coverWeight = binding.HardCover
                ? 2 * pageArea * BoardMm * 700 // un carton gris : environ 700 g/m² par mm
                : (2 * pageWidthMm + (binding.HasSpine ? result.SpineMm : 0)) * pageHeightMm / 1e6 * Math.Max(0, coverGrams);
            result.WeightG = result.Sheets * pageArea * Math.Max(0, grams) + coverWeight;

            if (binding.MinPages > 0 && rounded < binding.MinPages)
                result.Warnings.Add(binding.Name + " : il faut en général " + binding.MinPages + " pages au moins (ce livre : " + rounded + ").");
            if (binding.MaxPages > 0 && rounded > binding.MaxPages)
                result.Warnings.Add(binding.Name + " : au-delà de " + binding.MaxPages + " pages, la plupart des imprimeurs refusent (ce livre : " + rounded + ").");
            if (binding.HasSpine && rounded > 0 && result.SpineMm < SpineTextMinMm)
                result.Warnings.Add("Une tranche de moins de " + SpineTextMinMm.ToString("0") + " mm est trop étroite pour y imprimer un titre.");
            return result;
        }
    }
}
