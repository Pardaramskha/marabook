using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>LE CHAPITRAGE D'UN ÉCRIT DE LIVRE (02/12/2026, Rémi) — ce qui
    /// remplace la « page extra ». L'ancien drapeau unique (BinderItem.IsExtraPage)
    /// faisait six choses à la fois, sans le dire : plus de folio, plus de
    /// gabarit, hors du total de chapitres, hors de la table des matières,
    /// hors des totaux de mots, hors des outils du récit. Chacune est
    /// désormais un réglage À PART de l'écrit, visible dans la fenêtre
    /// « Chapitrage &amp; Pagination » (clic droit sur un écrit d'un livre) :
    ///
    ///  — OffPagination : ses pages ne font pas avancer la pagination générale
    ///    (et ne portent donc pas de numéro) ;
    ///  — NoFolio       : ses pages comptent, mais le numéro n'y est pas imprimé ;
    ///  — NotChapter    : il ne compte pas dans le total de chapitres ni dans l'objectif ;
    ///  — OffToc        : il n'est pas listé dans la table des matières ;
    ///  — OffStory      : il ne fait pas partie du récit — ses mots ne comptent
    ///    pas dans les totaux, et les outils d'écriture (plan, scènes,
    ///    présences, frises) l'ignorent ;
    ///  — OffCharts     : il est écarté d'office des graphiques de mots ;
    ///  — Place (BinderItem.ExtraSection) : liminaire, corps du texte (null),
    ///    page de fin ou annexe.
    ///
    /// Tous faux = un chapitre ordinaire : rien n'est écrit dans le .plot.
    /// Une ancienne page extra reçoit à l'ouverture les réglages qui
    /// reproduisent exactement son comportement d'avant (Legacy).
    /// Ici : la valeur (un jeu de réglages), les jeux d'office et leur
    /// description en clair — tout ce qui se teste sans écran.</summary>
    public sealed class Chaptering : IEquatable<Chaptering>
    {
        /// <summary>La place dans le livre : ExtraPages.Section*, null = le corps du texte.</summary>
        public string Place;
        public bool OffPagination, NoFolio, NotChapter, OffToc, OffStory, OffCharts;

        public Chaptering Clone()
        {
            return (Chaptering)MemberwiseClone();
        }

        public bool Equals(Chaptering other)
        {
            return other != null && Place == other.Place && OffPagination == other.OffPagination && NoFolio == other.NoFolio
                && NotChapter == other.NotChapter && OffToc == other.OffToc && OffStory == other.OffStory && OffCharts == other.OffCharts;
        }

        public override bool Equals(object obj) { return Equals(obj as Chaptering); }

        public override int GetHashCode()
        {
            return (Place ?? "").GetHashCode() ^ ((OffPagination ? 1 : 0) | (NoFolio ? 2 : 0) | (NotChapter ? 4 : 0) | (OffToc ? 8 : 0) | (OffStory ? 16 : 0) | (OffCharts ? 32 : 0));
        }

        /// <summary>Les réglages d'un écrit.</summary>
        public static Chaptering Of(BinderItem item)
        {
            return new Chaptering
            {
                Place = item.ExtraSection,
                OffPagination = item.OffPagination,
                NoFolio = item.NoFolio,
                NotChapter = item.NotChapter,
                OffToc = item.OffToc,
                OffStory = item.OffStory,
                OffCharts = item.OffCharts
            };
        }

        /// <summary>Pose ces réglages sur un écrit. La sorte d'une page
        /// (ExtraKind : table des matières, index…) n'y touche pas : une page
        /// dynamique le reste, où qu'on la range.</summary>
        public void ApplyTo(BinderItem item)
        {
            item.ExtraSection = Place;
            item.OffPagination = OffPagination;
            item.NoFolio = NoFolio;
            item.NotChapter = NotChapter;
            item.OffToc = OffToc;
            item.OffStory = OffStory;
            item.OffCharts = OffCharts;
        }

        // ---- les jeux d'office ------------------------------------------

        /// <summary>Un chapitre : tout compte, tout s'affiche.</summary>
        public static Chaptering Chapter()
        {
            return new Chaptering();
        }

        /// <summary>Un texte du récit qui n'est pas un chapitre — intertexte,
        /// interlude, rupture : paginé, folioté, ses mots comptent, la table
        /// des matières le liste ; seul le total de chapitres l'ignore.</summary>
        public static Chaptering Interlude()
        {
            return new Chaptering { NotChapter = true };
        }

        /// <summary>Une page de séparation au cœur du livre — titre de
        /// partie, illustration intérieure : ses pages comptent, sans numéro
        /// imprimé ; hors chapitres, hors récit, hors graphiques ; la table
        /// des matières la liste (« Première partie »).</summary>
        public static Chaptering Divider()
        {
            return new Chaptering { NoFolio = true, NotChapter = true, OffStory = true, OffCharts = true };
        }

        /// <summary>Une page hors récit, rangée à la place donnée (liminaire,
        /// page de fin, annexe) : comptée dans la pagination, sans folio
        /// imprimé, ni chapitre, ni table des matières, ni mots, ni graphiques.</summary>
        public static Chaptering Paratext(string place)
        {
            return new Chaptering { Place = place ?? ExtraPages.SectionFront, NoFolio = true, NotChapter = true, OffToc = true, OffStory = true, OffCharts = true };
        }

        /// <summary>L'ANCIENNE PAGE EXTRA, à l'identique : c'est ce que
        /// faisait le drapeau « extra » des .plot d'avant le chapitrage —
        /// comptée dans la pagination, sans folio, hors chapitres, hors table
        /// des matières, hors récit ; les graphiques, eux, la traçaient.</summary>
        public static Chaptering Legacy(string section)
        {
            return new Chaptering { Place = section ?? ExtraPages.SectionFront, NoFolio = true, NotChapter = true, OffToc = true, OffStory = true };
        }

        /// <summary>Les réglages d'une page créée par le menu « Liminaire… /
        /// Page de fin… / Annexe… » : ceux de l'ancienne page extra, reportés
        /// tels quels, à la place de sa sorte.</summary>
        public static Chaptering DefaultsFor(string kind)
        {
            return Legacy(ExtraPages.SectionOfKind(kind));
        }

        // ---- en clair ----------------------------------------------------

        /// <summary>Le nom du jeu d'office que ces réglages reproduisent, ou
        /// null s'ils sont faits main.</summary>
        public string PresetName()
        {
            if (Equals(Chapter())) return "Chapitre";
            if (Equals(Interlude())) return "Intertexte";
            if (Equals(Divider())) return "Page de partie ou d'illustration";
            if (Place != null && (Equals(Paratext(Place)) || Equals(Legacy(Place)))) return "Page hors récit"; // tracée ou non au graphique
            return null;
        }

        /// <summary>L'étiquette courte d'un écrit dans les listes (tableau du
        /// livre) : sa place s'il n'est pas dans le corps, « Hors chapitre »
        /// pour un texte du corps qui n'est pas un chapitre, null pour un chapitre.</summary>
        public static string Badge(BinderItem item)
        {
            if (item == null || item.Kind != ItemKind.Text) return null;
            if (item.ExtraSection != null) return ExtraPages.SectionLabel(item.ExtraSection);
            if (item.IsToc) return ExtraPages.SectionLabel(ExtraPages.SectionFront);
            return item.IsChapter ? null : "Hors chapitre";
        }

        /// <summary>Ce que ces réglages FONT, en phrases — le résumé au bas
        /// de la fenêtre, pour qu'on n'ait pas à deviner.</summary>
        public List<string> Describe()
        {
            var lines = new List<string>();
            if (OffPagination) lines.Add("Ses pages sont hors pagination : la numérotation reprend après lui là où elle s'était arrêtée, et aucun numéro n'y est imprimé.");
            else if (NoFolio) lines.Add("Ses pages comptent dans la pagination, mais le numéro n'y est pas imprimé.");
            else lines.Add("Ses pages sont numérotées à la suite du livre.");
            if (!OffStory && !NotChapter) lines.Add("C'est un chapitre : il compte dans le total et l'objectif de chapitres.");
            else if (!OffStory) lines.Add("Il fait partie du récit sans être un chapitre : ses mots comptent, pas le total de chapitres.");
            else lines.Add("Il est hors récit : ni chapitre, ni mots comptés ; le plan, les scènes et les présences l'ignorent.");
            lines.Add(OffToc ? "La table des matières ne le liste pas." : "La table des matières le liste" + (OffPagination ? ", sans numéro de page." : "."));
            if (OffCharts) lines.Add("Les graphiques de mots l'écartent d'office.");
            return lines;
        }
    }
}
