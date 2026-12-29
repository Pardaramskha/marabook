using System;
using System.Collections.Generic;
using System.Text;

namespace Marabook.Model
{
    /// <summary>LES RÉGLAGES D'UNE TABLE DES MATIÈRES (2.1.0, 28/12/2026,
    /// Rémi : « pas paramétrables, visuellement pas folles »). Chaque page
    /// « Table des matières » d'un livre porte les siens (BinderItem.Toc,
    /// .plot v49, clé "tocSettings") — le menu « Table des matières » du rail
    /// les règle. Ce qui est LISTÉ, lui, reste le réglage de chaque écrit
    /// (« Afficher dans la table des matières » du chapitrage) : une seule
    /// vérité, que la table, la fenêtre de chapitrage et l'EPUB partagent.
    ///
    /// Les longueurs sont en px (1 pt = 4/3 px), comme les styles.</summary>
    public class TocSettings
    {
        // --- Le titre de la page ---
        public string Title = DefaultTitle;   // vide = pas de titre
        public bool TitleCaps = true;         // en capitales
        public string TitleFont;              // null = la police des lignes
        public double TitleSize = 26;

        // --- Les lignes ---
        public string Font;                   // null = la police du texte du livre (style « Liminaire »)
        public double Size = 16;              // 12 pt
        public bool Bold = true;              // les titres des écrits en gras
        public double Leading = 120;          // interligne, en % du corps
        public double Gap = 19.2;             // l'espace entre deux lignes de la table

        // --- Ce qui sépare un titre de sa page ---
        public string Leader = LeaderDots;

        // --- Le contenu ---
        public bool ShowParts;                // les dossiers / parties du livre en intertitres

        // --- La mise à jour ---
        public bool Auto = true;              // la table se refait d'elle-même quand les pages bougent

        public const string DefaultTitle = "Table des matières";

        public const string LeaderDots = "dots";         // . . . . . . .
        public const string LeaderTight = "tight";       // ..............
        public const string LeaderDashes = "dashes";     // - - - - - - -
        public const string LeaderMiddle = "middle";     // · · · · · · ·
        public const string LeaderLine = "line";         // ______________
        public const string LeaderNone = "none";         // le numéro au bord droit, rien entre
        public const string LeaderInline = "inline";     // le numéro juste après le titre
        public const string LeaderNoFolio = "nofolio";   // pas de numéro de page du tout

        /// <summary>Les signes offerts, dans l'ordre du menu.</summary>
        public static readonly string[] Leaders =
            { LeaderDots, LeaderTight, LeaderDashes, LeaderMiddle, LeaderLine, LeaderNone, LeaderInline, LeaderNoFolio };

        public static string LeaderName(string leader)
        {
            switch (leader)
            {
                case LeaderTight: return "Points serrés  ........";
                case LeaderDashes: return "Tirets  - - - - -";
                case LeaderMiddle: return "Points médians  · · · · ·";
                case LeaderLine: return "Ligne continue  ______";
                case LeaderNone: return "Aucun (page à droite)";
                case LeaderInline: return "Aucun (page après le titre)";
                case LeaderNoFolio: return "Sans numéro de page";
                default: return "Points de conduite  . . . . .";
            }
        }

        /// <summary>Le MOTIF répété entre un titre et sa page (ParagraphStyle.TabLeader) :
        /// vide = un blanc, null = pas de tabulation du tout (numéro à la suite, ou absent).</summary>
        public static string LeaderPattern(string leader)
        {
            switch (leader)
            {
                case LeaderTight: return ".";
                case LeaderDashes: return "- ";
                case LeaderMiddle: return "· ";
                case LeaderLine: return "_";
                case LeaderNone: return "";
                case LeaderInline:
                case LeaderNoFolio: return null;
                default: return ". ";
            }
        }

        public bool ShowsFolios { get { return Leader != LeaderNoFolio; } }

        public TocSettings Clone() { return (TocSettings)MemberwiseClone(); }

        /// <summary>Tout est au défaut : rien à écrire dans le .plot.</summary>
        public bool IsDefault
        {
            get { return Signature() == new TocSettings().Signature(); }
        }

        /// <summary>Une empreinte des réglages — deux tables réglées pareil ont la même.</summary>
        public string Signature()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return new StringBuilder()
                .Append(Title).Append('\u0001').Append(TitleCaps).Append('\u0001').Append(TitleFont).Append('\u0001')
                .Append(TitleSize.ToString("R", inv)).Append('\u0001').Append(Font).Append('\u0001')
                .Append(Size.ToString("R", inv)).Append('\u0001').Append(Bold).Append('\u0001')
                .Append(Leading.ToString("R", inv)).Append('\u0001').Append(Gap.ToString("R", inv)).Append('\u0001')
                .Append(Leader).Append('\u0001').Append(ShowParts).Append('\u0001').Append(Auto).ToString();
        }

        /// <summary>Des valeurs tenables, quoi qu'on ait lu ou tapé.</summary>
        public void Clamp()
        {
            if (Title == null) Title = "";
            if (Array.IndexOf(Leaders, Leader) < 0) Leader = LeaderDots;
            TitleSize = Math.Max(8, Math.Min(96, TitleSize));
            Size = Math.Max(6, Math.Min(48, Size));
            Leading = Math.Max(80, Math.Min(300, Leading));
            Gap = Math.Max(0, Math.Min(96, Gap));
            if (TitleFont != null && TitleFont.Trim().Length == 0) TitleFont = null;
            if (Font != null && Font.Trim().Length == 0) Font = null;
        }
    }

    /// <summary>Une ligne de la table telle qu'elle DEVRAIT être — de quoi la
    /// bâtir, et de quoi dire en quoi la page affichée a vieilli.</summary>
    public class TocLine
    {
        public string Id;      // l'écrit (ou le dossier d'une partie)
        public string Title;
        public int Folio;      // 0 : sans numéro (hors pagination, ou une partie)
        public bool IsPart;    // un intertitre de partie
        public bool InPart;    // un écrit rangé sous une partie affichée (en retrait)
    }

    /// <summary>Ce qui sépare la table affichée de la table à jour.</summary>
    public class TocDrift
    {
        public List<string> Changes = new List<string>(); // en clair, une ligne par écart
        public bool Any { get { return Changes.Count > 0; } }

        /// <summary>« 3 lignes ont changé » — le mot d'état du panneau.</summary>
        public string Headline
        {
            get
            {
                if (Changes.Count == 0) return "La table est à jour";
                return Changes.Count == 1 ? "1 ligne a changé" : Changes.Count + " lignes ont changé";
            }
        }
    }
}
