namespace Marabook.Model
{
    /// <summary>Page layout — the project default, a document's own setup, or
    /// a book template ("gabarit"). Lengths are millimeters; PxPerMm converts
    /// to WPF pixels (96 dpi) for the editor surface.
    /// Margins follow the print-shop nomenclature: de tête (top), de pied
    /// (bottom), petit fond (binding side — mapped to the left), grand fond
    /// (outer edge — mapped to the right). Defaults 20/20/30/20 mm.
    /// Line numbers and hyphenation apply to the editor when WPF supports it
    /// and to print/export otherwise.</summary>
    public class PageSetup
    {
        public const double PxPerMm = 96.0 / 25.4;

        public double PageWidthMm = 210;  // A4
        public double PageHeightMm = 297;
        public double MarginTopMm = 20;    // de tête
        public double MarginBottomMm = 20; // de pied
        public double MarginLeftMm = 30;   // petit fond (côté reliure)
        public double MarginRightMm = 20;  // grand fond (côté extérieur)
        public int Columns = 1;
        /// <summary>Le plus grand nombre de colonnes (lot D, 05/12 : quatre ; trois avant).</summary>
        public const int MaxColumns = 4;
        /// <summary>La gouttière entre deux colonnes, en mm (lot D, 05/12).</summary>
        public double ColumnGapMm = DefaultColumnGapMm;
        public const double DefaultColumnGapMm = 5;
        /// <summary>LA GRILLE DE LIGNES DE BASE (lot D, 05/12) : chaque ligne
        /// du texte se pose sur un pas régulier depuis le haut de la zone de
        /// texte — les lignes de deux colonnes voisines, et celles du recto et
        /// du verso, tombent à la même hauteur (le « registre »).</summary>
        public bool BaselineGrid;
        /// <summary>Le pas de la grille, en points ; 0 = l'interligne du style Corps.</summary>
        public double BaselineStepPt;
        /// <summary>La grille se voit à l'écran (jamais sur le papier).</summary>
        public bool ShowBaselineGrid;
        /// <summary>Une colonne plus étroite ne se compose pas : la gouttière cède d'abord.</summary>
        public const double MinColumnPx = 60;
        public bool ShowMarginGuides = true; // « marges apparentes » — visibles par défaut
        /// <summary>LE FOND PERDU se voit à l'écran (06/12) : un cadre rouge
        /// autour de la page, à la distance du fond perdu du livre (3 mm hors
        /// livre) — ce qui dépasse le format fini et tombe à la coupe.</summary>
        public bool ShowBleed;
        public bool LineNumbers;          // printed output (phase 4)
        // SANS EFFET depuis la v36 (09/10) : la césure se règle par style
        // (réglage « césure » de chaque style, Corps l'a) ; le bouton du
        // ruban qui pilotait ce drapeau est retiré — à faux par défaut, il
        // rendait le style Corps inopérant sans que rien ne le dise. Gardé
        // (écrit vrai) pour les Marabook d'avant qui lisent le .plot.
        public bool Hyphenation = true;
        public bool FooterPageNumbers = true;
        public string FooterFont = "Times New Roman";
        public double FooterSizePt = 10;

        public double PageWidthPx { get { return PageWidthMm * PxPerMm; } }
        public double ContentWidthPx
        {
            get { return (PageWidthMm - MarginLeftMm - MarginRightMm) * PxPerMm; }
        }

        /// <summary>Le nombre de colonnes de texte, borné (1 à MaxColumns).</summary>
        public int ColumnCount
        {
            get { return Columns < 1 ? 1 : Columns > MaxColumns ? MaxColumns : Columns; }
        }

        /// <summary>La gouttière en px — nulle à une colonne, réduite quand
        /// elle ne laisserait pas MinColumnPx à chaque colonne.</summary>
        public double ColumnGapPx
        {
            get
            {
                var n = ColumnCount;
                if (n == 1) return 0;
                var gap = System.Math.Max(0, ColumnGapMm) * PxPerMm;
                var room = (ContentWidthPx - n * MinColumnPx) / (n - 1);
                return System.Math.Max(0, System.Math.Min(gap, room));
            }
        }

        /// <summary>La largeur d'UNE colonne de texte (lot D, 05/12) : la zone
        /// de texte, gouttières ôtées, partagée. À une colonne, la zone entière.</summary>
        public double ColumnWidthPx
        {
            get
            {
                var n = ColumnCount;
                if (n == 1) return ContentWidthPx;
                return System.Math.Max(1, (ContentWidthPx - (n - 1) * ColumnGapPx) / n);
            }
        }

        /// <summary>L'abscisse d'une colonne depuis le bord gauche de la zone de texte.</summary>
        public double ColumnXPx(int column)
        {
            return column <= 0 ? 0 : column * (ColumnWidthPx + ColumnGapPx);
        }

        /// <summary>La colonne qui porte une abscisse (depuis le bord gauche de
        /// la zone de texte) : la gouttière se partage entre ses deux voisines.</summary>
        public int ColumnAt(double x)
        {
            var n = ColumnCount;
            if (n == 1) return 0;
            var step = ColumnWidthPx + ColumnGapPx;
            var column = (int)System.Math.Floor((x + ColumnGapPx / 2) / step);
            return column < 0 ? 0 : column >= n ? n - 1 : column;
        }

        public PageSetup Clone()
        {
            return (PageSetup)MemberwiseClone();
        }

        /// <summary>True when both setups share the layout rules a book
        /// template dictates: page size and the four margins.</summary>
        public bool SameLayout(PageSetup other)
        {
            if (other == null) return false;
            return Close(PageWidthMm, other.PageWidthMm)
                && Close(PageHeightMm, other.PageHeightMm)
                && Close(MarginTopMm, other.MarginTopMm)
                && Close(MarginBottomMm, other.MarginBottomMm)
                && Close(MarginLeftMm, other.MarginLeftMm)
                && Close(MarginRightMm, other.MarginRightMm);
        }

        /// <summary>Copies the template-governed rules onto this setup, leaving
        /// the document's own toggles (folio, césure…) untouched.</summary>
        public void ApplyLayout(PageSetup template)
        {
            PageWidthMm = template.PageWidthMm;
            PageHeightMm = template.PageHeightMm;
            MarginTopMm = template.MarginTopMm;
            MarginBottomMm = template.MarginBottomMm;
            MarginLeftMm = template.MarginLeftMm;
            MarginRightMm = template.MarginRightMm;
        }

        private static bool Close(double a, double b)
        {
            return System.Math.Abs(a - b) < 0.05;
        }
    }
}
