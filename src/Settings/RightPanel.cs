using System;
using Marabook.Model;

namespace Marabook.Settings
{
    /// <summary>Qui occupe la colonne de droite (batch 39). Les panneaux
    /// s'y excluent — Général (l'inspecteur), Correction, Recherche,
    /// Versions, et pour un livre Métadonnées et Publication — et quatre
    /// booléens indépendants encodaient jadis cette seule information,
    /// résolue par une cascade de priorité écrite à la main. Un seul champ
    /// désormais ; « aucun » est la colonne repliée.</summary>
    public enum RightPanel
    {
        None,
        Inspector,
        Correction,
        Search,
        Versions,
        // Métadonnées, Publication et Édition d'un livre ont quitté le rail
        // le 22/09 : ce sont les onglets de la page livre (BookView).
        Pinned,      // l'écrit ou la fiche ÉPINGLÉ SUR LE CÔTÉ, lu en miroir (b47)
        Lexicon,     // la définition d'un mot du dictionnaire personnel (18/09) — épinglable au rail
        Notebook,    // le CARNET (14/11) : des notes en Markdown à l'échelle de l'application — toujours au rail, sous le Lexique
        Calculator,  // le CALCULATEUR DE DATES (14/11) : un onglet à la demande (Astrolabe, clic droit de la frise), épinglable comme le Lexique
        StyleReport, // le BILAN DE STYLE de l'écrit ouvert (09/10) : un onglet le temps du bilan, fermé avec le rail ou au changement d'écrit
        // Les onglets d'une CARTE ouverte (lot 12, 16/11, Rémi) : tout en bas du rail, sous un filet.
        MapSky,      // jour, nuit et saisons
        MapShapes,   // zones et repères
        MapNavigation, // repères de navigation (lot 13) : équateur, tropiques, marqueurs du monde, mesures lat/lon
        // L'IMAGE sélectionnée dans un écrit (05/12, Rémi) : son onglet à elle, juste sous le Général
        // — avant, ses propriétés prenaient la place du Général. Grisé sans image sélectionnée.
        Image,
        // LA TABLE DES MATIÈRES ouverte (2.1.0, 28/12, Rémi) : son menu à elle, juste sous le Général,
        // tant qu'on est dedans — format, signe de conduite, contenu, mise à jour.
        Toc
    }

    /// <summary>Les règles pures autour du panneau de droite — sans WPF,
    /// donc testables en console (C18).</summary>
    public static class RightPanels
    {
        // L'épinglé (b47) est un outil de partout, comme Recherche : en queue.
        private static readonly RightPanel[] ForText =
            { RightPanel.Inspector, RightPanel.Image, RightPanel.Correction, RightPanel.Search, RightPanel.Versions, RightPanel.Pinned };
        // Une table des matières ouverte (28/12) : une page fabriquée — ni image, ni correction, ni versions.
        private static readonly RightPanel[] ForToc =
            { RightPanel.Inspector, RightPanel.Toc, RightPanel.Search, RightPanel.Pinned };
        private static readonly RightPanel[] ForBook =
            { RightPanel.Inspector, RightPanel.Search, RightPanel.Pinned };
        private static readonly RightPanel[] ForOthers =
            { RightPanel.Inspector, RightPanel.Search, RightPanel.Pinned };
        // Une racine (30/09) : Général OFFERT — l'onglet reste au rail, grisé
        // (Available le refuse) — au lieu de disparaître puis de manquer.
        private static readonly RightPanel[] ForCategory =
            { RightPanel.Inspector, RightPanel.Search, RightPanel.Pinned };
        // Le Lexique (18/09) n'a d'onglet que demandé : épinglé au rail, ou
        // ouvert le temps d'une définition. Mêmes tableaux, un onglet de plus
        // en queue — des instances fixes, le rail compare par référence.
        //
        // Le Carnet (14/11, Rémi) est TOUJOURS au rail, sous le Lexique : il
        // ferme la marche des outils permanents. Le Bilan de style (09/10),
        // un onglet le temps du bilan, reste en queue.
        private static RightPanel[] Append(RightPanel[] source, RightPanel extra)
        {
            var result = new RightPanel[source.Length + 1];
            Array.Copy(source, result, source.Length);
            result[source.Length] = extra;
            return result;
        }

        /// <summary>Les variantes d'un tableau de base, par index
        /// (lexique ? 1 : 0) + (calculateur ? 2 : 0) + (bilan ? 4 : 0) : le
        /// Lexique, le Carnet (toujours), le Calculateur de dates (14/11, à la
        /// demande), le Bilan de style. Des instances fixes — le rail compare
        /// par référence.</summary>
        private static RightPanel[][] WithTools(RightPanel[] source, RightPanel[] tail = null)
        {
            var variants = new RightPanel[8][];
            for (var i = 0; i < 8; i++)
            {
                var panels = source;
                if ((i & 1) != 0) panels = Append(panels, RightPanel.Lexicon);
                panels = Append(panels, RightPanel.Notebook);
                if ((i & 2) != 0) panels = Append(panels, RightPanel.Calculator);
                if ((i & 4) != 0) panels = Append(panels, RightPanel.StyleReport);
                if (tail != null) foreach (var last in tail) panels = Append(panels, last);
                variants[i] = panels;
            }
            return variants;
        }

        private static readonly RightPanel[][] TextTools = WithTools(ForText);
        private static readonly RightPanel[][] TocTools = WithTools(ForToc);
        private static readonly RightPanel[][] BookTools = WithTools(ForBook);
        private static readonly RightPanel[][] OthersTools = WithTools(ForOthers);
        private static readonly RightPanel[][] CategoryTools = WithTools(ForCategory);
        // Une carte ouverte (lot 12) : ses deux onglets ferment le rail, sous les outils de partout.
        private static readonly RightPanel[][] MapTools = WithTools(ForOthers, new[] { RightPanel.MapSky, RightPanel.MapShapes, RightPanel.MapNavigation });

        /// <summary>Un onglet propre à la carte ouverte : le rail le sépare des autres par un filet.</summary>
        public static bool BelongsToMap(RightPanel panel)
        {
            return panel == RightPanel.MapSky || panel == RightPanel.MapShapes || panel == RightPanel.MapNavigation;
        }

        /// <summary>Le nom persisté dans settings.json (« rightPanel »).</summary>
        public static string Name(RightPanel panel)
        {
            switch (panel)
            {
                case RightPanel.Inspector: return "inspector";
                case RightPanel.Correction: return "correction";
                case RightPanel.Search: return "search";
                case RightPanel.Versions: return "versions";
                case RightPanel.Pinned: return "pinned";
                case RightPanel.Lexicon: return "lexicon";
                case RightPanel.Notebook: return "notebook";
                case RightPanel.Calculator: return "calculator";
                case RightPanel.StyleReport: return "style-report";
                case RightPanel.MapSky: return "map-sky";
                case RightPanel.MapShapes: return "map-shapes";
                case RightPanel.MapNavigation: return "map-navigation";
                case RightPanel.Image: return "image";
                case RightPanel.Toc: return "toc";
                default: return "none";
            }
        }

        /// <summary>L'inverse de Name ; un nom inconnu vaut l'inspecteur,
        /// comme un settings.json neuf.</summary>
        public static RightPanel Parse(string name)
        {
            switch (name)
            {
                case "none": return RightPanel.None;
                case "correction": return RightPanel.Correction;
                case "search": return RightPanel.Search;
                case "versions": return RightPanel.Versions;
                case "pinned": return RightPanel.Pinned;
                case "lexicon": return RightPanel.Lexicon;
                case "notebook": return RightPanel.Notebook;
                case "calculator": return RightPanel.Calculator; // sans épingle au lancement : indisponible, donc absent
                case "style-report": return RightPanel.StyleReport; // sans bilan au lancement : indisponible, donc grisé
                case "map-sky": return RightPanel.MapSky;       // hors d'une carte : indisponible, donc absent
                case "map-shapes": return RightPanel.MapShapes;
                case "map-navigation": return RightPanel.MapNavigation;
                case "image": return RightPanel.Image; // sans image sélectionnée au lancement : indisponible, la coquille rend le Général
                case "toc": return RightPanel.Toc;     // hors d'une table des matières : indisponible, la coquille rend l'onglet d'avant
                default: return RightPanel.Inspector;
            }
        }

        /// <summary>Migration des quatre anciens booléens (inspectorVisible,
        /// correctionPanel, searchPanel, versionsPanel) : l'ordre est la
        /// priorité historique de la cascade — Versions, puis Recherche, puis
        /// Correction, puis l'inspecteur — pour qu'un utilisateur retrouve
        /// exactement ce qu'il avait.</summary>
        public static RightPanel Migrate(bool inspector, bool correction, bool search, bool versions)
        {
            if (versions) return RightPanel.Versions;
            if (search) return RightPanel.Search;
            if (correction) return RightPanel.Correction;
            return inspector ? RightPanel.Inspector : RightPanel.None;
        }

        /// <summary>Les onglets du rail selon la nature de l'élément courant
        /// (null = rien de sélectionné), dans l'ordre d'affichage : un écrit
        /// a Correction et Versions ; un livre Édition, Métadonnées et
        /// Publication ; une racine de la Pile n'a que Recherche (batch 43 —
        /// leur Général ne montrait rien), sauf l'Accueil qui garde son
        /// Général (les raccourcis « Commencer ») ; tout le reste (fiches,
        /// plans, dossiers, niveau projet) a Général et Recherche.</summary>
        public static RightPanel[] Offered(ItemKind? kind, bool homeRoot = false, bool lexicon = false, bool report = false, bool calculator = false, bool toc = false)
        {
            var variant = (lexicon ? 1 : 0) + (calculator ? 2 : 0);
            if (kind == ItemKind.Text && toc) return TocTools[variant]; // la table des matières ouverte (28/12)
            if (kind == ItemKind.Text && report) return TextTools[variant + 4]; // le bilan ne vaut que pour un écrit
            if (kind == ItemKind.Text) return TextTools[variant];
            if (kind == ItemKind.Book) return BookTools[variant];
            if (kind == ItemKind.Map) return MapTools[variant];
            if (kind == ItemKind.Category && !homeRoot) return CategoryTools[variant];
            return OthersTools[variant];
        }

        public static bool Offers(ItemKind? kind, RightPanel panel, bool homeRoot = false, bool lexicon = false, bool report = false, bool calculator = false, bool toc = false)
        {
            return Array.IndexOf(Offered(kind, homeRoot, lexicon, report, calculator, toc), panel) >= 0;
        }

        /// <summary>Général DÉCRIT l'élément courant ; les autres sont des
        /// outils — le filet du rail les sépare.</summary>
        public static bool DescribesCurrent(RightPanel panel)
        {
            return panel == RightPanel.Inspector || panel == RightPanel.Image // l'image sélectionnée EST ce qu'on décrit (05/12)
                || panel == RightPanel.Toc;                                   // la table ouverte aussi (28/12)
        }

        /// <summary>Le panneau est-il disponible dans le contexte ? Règles de
        /// domaine, pas d'ordonnancement : il faut un projet ; le mode calme
        /// et le journal masquent toute la colonne ; le panneau doit être
        /// offert pour la nature de l'élément courant ; Recherche seule vit
        /// sans élément courant (« on cherche avant d'avoir cliqué », b37) ;
        /// l'épinglé (b47) ne demande qu'une épingle posée, élément courant
        /// ou non.</summary>
        public static bool Available(RightPanel panel, bool columnHidden, bool hasProject, ItemKind? kind, bool homeRoot = false, bool hasPin = false, bool hasLexicon = false, bool hasReport = false, bool hasCalculator = false, bool hasImage = false, bool isToc = false)
        {
            if (columnHidden || !hasProject) return false;
            if (!Offers(kind, panel, homeRoot, panel == RightPanel.Lexicon, panel == RightPanel.StyleReport, panel == RightPanel.Calculator, isToc)) return false;
            if (panel == RightPanel.Toc) return isToc;             // une table des matières est ouverte (28/12)
            // Le Calculateur de dates (14/11) : épinglé au rail ou ouvert à la demande — comme le Lexique.
            if (panel == RightPanel.Calculator) return hasCalculator;
            if (panel == RightPanel.StyleReport) return hasReport; // le temps d'un bilan (09/10)
            if (panel == RightPanel.Image) return hasImage;        // une image est sélectionnée dans l'écrit (05/12)
            // Le Général d'une racine ne montre rien (b43) : offert pour que
            // l'onglet reste visible, indisponible donc grisé (30/09).
            if (panel == RightPanel.Inspector && kind == ItemKind.Category && !homeRoot) return false;
            if (panel == RightPanel.Pinned) return hasPin;
            // Le Lexique (18/09) : épinglé au rail ou ouvert pour une
            // définition — élément courant ou non, comme l'épinglé.
            if (panel == RightPanel.Lexicon) return hasLexicon;
            // Le Carnet (14/11) appartient à l'application : aucun élément courant requis.
            if (panel == RightPanel.Notebook) return true;
            return panel == RightPanel.Search || kind != null;
        }

        /// <summary>Un clic sur un onglet du rail : l'onglet actif replie la
        /// colonne, tout autre devient le panneau actif.</summary>
        public static RightPanel Toggle(RightPanel active, RightPanel clicked)
        {
            return active == clicked ? RightPanel.None : clicked;
        }
    }
}
