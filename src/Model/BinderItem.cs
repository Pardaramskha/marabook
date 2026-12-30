using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    public enum ItemKind
    {
        Category, // one of the four fixed roots of the Binder ("la Pile")
        Folder,
        Text,
        Sheet,    // a template-based wiki card (fiche)
        Media,    // an imported file (research material)
        Book,     // Écrits only: metadata + gabarit + « Publier »
        PageTemplate, // gabarit de pages d'un livre : deux pages vis-à-vis,
                      // en-têtes/pieds recto-verso, pastille de couleur
        Plan,         // racine Plans : colonnes, éléments d'intensité, notes (batch 35)
        MindMap,     // racine Cartes mentales : un .tea de Mental-o dans le .plot (22/09, module à code)
        Timeline,     // racine Chronologie : une frise chronologique posée sur un système temporel (1.2.0)
        Map           // racine Cartes : une image découpée en tuiles, ses zones, ses repères (2.0.0, 16/11)
    }

    /// <summary>Les états d'avancement d'un texte : clés stables persistées,
    /// libellés français, couleur de pastille.</summary>
    public static class TextStatus
    {
        public static readonly string[] Keys =
        { "todo", "draft", "revise", "correct", "reread", "beta", "done" }; // « À relire » (04/12, Rémi), avant la bêta

        public static string Label(string key)
        {
            switch (key ?? "")
            {
                case "todo": return "À écrire";
                case "draft": return "Brouillon";
                case "revise": return "À réviser";
                case "correct": return "À corriger";
                case "reread": return "À relire";
                case "beta": return "Bêta";
                case "done": return "Terminé";
                default: return "";
            }
        }

        /// <summary>"#RRGGBB" de la pastille d'état.</summary>
        public static string ColorOf(string key)
        {
            switch (key ?? "")
            {
                case "todo": return "#7F8C8D";
                case "draft": return "#2980B9";
                case "revise": return "#E67E22";
                case "correct": return "#C0392B";
                case "reread": return "#D4A017";
                case "beta": return "#8E44AD";
                case "done": return "#27AE60";
                default: return "#7F8C8D";
            }
        }
    }

    /// <summary>A node of the Binder tree. Categories are fixed roots (cannot be
    /// renamed, moved or deleted). Text items hold a pivot TextDocument.</summary>
    public class BinderItem
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Title = "";
        public ItemKind Kind = ItemKind.Text;
        public string CategoryKey; // categories only: "writings" | "research" | "sheets" | "trash"
        public string Synopsis = "";
        public string Notes = ""; // texts and sheets: working notes (corkboard cards show them first)
        public string Icon; // null = default; "glyph:<char>" preset or "file:<name>" custom (app icons folder)

        // État d'avancement du texte ("todo"|"draft"|"revise"|"correct"|
        // "beta"|"done", null = aucun) et couleur de carte au corkboard
        // ("#RRGGBB", null = neutre). Pour un DOSSIER de livre, la couleur
        // teinte sa boîte (bordure + fond éclairci).
        public string Status;
        public string CardColor;
        // Épinglé sur l'Accueil (batch 41, v18) : persisté seulement quand
        // vrai ; voyage avec l'item (un épinglé jeté puis restauré revient).
        public bool Pinned;
        public TextDocument Document = new TextDocument(); // text items and sheet bodies

        // Sheets: main image (wiki portrait); texts and books: the card picture
        // shown instead of the excerpt (12/09). Stored in the project image store.
        public string ImageId;

        // Sheet items only.
        public string TemplateId;
        public string CategoryId; // catégorie de fiches (batch 31), null = sans
        public Dictionary<string, string> FieldValues = new Dictionary<string, string>();
        // Les fiches de MODULE (DLC, 22/09, .plot v27) : par id de module,
        // ses valeurs par id de champ. Une entrée présente (même vide) = la
        // fiche du module a été créée pour cet élément.
        public Dictionary<string, Dictionary<string, string>> ModuleValues = new Dictionary<string, Dictionary<string, string>>();
        public List<InfoEntry> FreeInfo = new List<InfoEntry>();
        public List<SheetRelation> Relations = new List<SheetRelation>(); // fiches (batch 34)
        public List<EvolutionEntry> Evolution = new List<EvolutionEntry>(); // fiches : les étapes liées aux écrits (batch 47)
        public List<Dissonance> Dissonances = new List<Dissonance>(); // fiches : sauts dans le temps, points de référence (1.2.0, 12/11)
        public Dictionary<string, double> RadarValues = new Dictionary<string, double>(); // fiches : valeur par id d'axe du radar (b47 bis), par pas de 0,5
        // LES TAGS d'une fiche (1.1.0, .plot v41) : des mots libres, rognés,
        // sans doublon (casse ignorée) — le filtre par tag de la bibliothèque,
        // les puces du Général du rail. Vide = aucun.
        public List<string> Tags = new List<string>();
        // L'AUTEUR OU L'AUTRICE DE CET ÉCRIT (2.2.0, lot 7), pour un recueil à plusieurs voix : "" = celui du
        // livre ou du projet (Project.AuthorOf). Champ facultatif « author » du .plot.
        public string Author = "";

        // « IGNORER PARTOUT » dans CET écrit (1.1.0, .plot v44, 30/10, Rémi) :
        // des mots (tels qu'affichés, pliés à la comparaison) et des règles
        // (« règle:<id> ») que le correcteur ne relève plus dans ce document
        // seul — ni dans le projet, ni globalement. Vide = rien.
        public List<string> ProofIgnored = new List<string>();

        // « IGNORER ICI » enregistré (01/12/2026, Rémi) : des signalements précis,
        // ancrés au texte de leur paragraphe — voir ProofSpot. Vide = rien.
        public List<ProofSpot> ProofHere = new List<ProofSpot>();

        /// <summary>LA PLACE OÙ L'ON A LAISSÉ L'ÉCRIT (02/12, Rémi : « se retrouver au même endroit en
        /// le rouvrant ») : paragraphe et position du caret, puis paragraphe et position de la ligne
        /// en haut de la fenêtre, puis son décalage en px (à 100 %). Null = jamais quitté, ou quitté
        /// tout en haut. Enregistrée avec l'écrit ; ne salit pas le projet à elle seule.</summary>
        public int[] View;

        // LES FICHES DE SCÈNE d'un écrit (2.0.0, 21/11, clé "scenes") : une par
        // scène, dans l'ordre du texte — le découpage suit les séparateurs de
        // scène (Scenes). Vide = rien de renseigné.
        public List<SceneMeta> Scenes = new List<SceneMeta>();

        // L'OBJECTIF et la LIMITE d'un écrit (1.1.0, v41) : un nombre et son
        // unité (TextGoal.Words, Chars, Pages). 0 = aucun. L'objectif se
        // remplit à mesure qu'on écrit (Général du rail) ; la limite dépassée
        // cercle la carte de rouge au tableau.
        public int Goal;
        public string GoalUnit = TextGoal.Words;
        public int Limit;
        public string LimitUnit = TextGoal.Words;

        // Media items only: raw bytes, written to the zip on save.
        public byte[] MediaBytes;
        public string MediaExtension; // includes the dot, e.g. ".png"

        // Books only: metadata + gabarit.
        public BookInfo Book;

        // Plans only (batch 35): colonnes, briques, liens.
        public PlanInfo Plan;
        // Une carte mentale (22/09, v29) : le .tea complet de Mental-o, tel
        // quel — l'éditeur vit dans le module, Marabook garde les octets.
        public byte[] MapBytes;
        // Une frise (1.2.0, .plot v46) : son système temporel, ses types, ses briques.
        public TimelineInfo Timeline;
        // Une carte (2.0.0, .plot v46) : ses tuiles, ses zones, ses repères, son échelle.
        public MapInfo Map;

        // Texts only: the document's own page setup. Null = project default.
        // Documents created inside a book copy the book's gabarit here.
        public PageSetup Page;

        // Texts only: header/footer applied to every page (menu Gabarit de
        // l'éditeur), and the id of the applied page gabarit — which then
        // wins over Header/Footer with its recto/verso pairs.
        public HeaderFooter Header, Footer;
        public string PageTemplateId;

        // LE CHAPITRAGE (02/12/2026, Rémi) — remplace la « page extra » : six
        // réglages à part, tous faux sur un chapitre ordinaire (Model/Chaptering.cs,
        // fenêtre « Chapitrage & Pagination »). Ils n'ont de sens que dans un livre.
        public bool OffPagination; // ses pages ne font pas avancer la pagination générale (et n'ont pas de numéro)
        public bool NoFolio;       // ses pages comptent, le numéro n'y est pas imprimé
        public bool NotChapter;    // hors du total de chapitres et de l'objectif
        public bool OffToc;        // absent de la table des matières
        public bool OffStory;      // hors récit : mots non comptés, ignoré du plan, des scènes, des présences
        public bool OffCharts;     // écarté d'office des graphiques de mots
        public bool IsToc; // table des matières, régénérée dynamiquement
        // Les RÉGLAGES d'une table des matières (2.1.0, 28/12, .plot v49) : titre, polices, tailles,
        // espacement, signe de conduite, parties, mise à jour — le menu « Table des matières » du rail.
        // Null = une table d'avant, ou tout au défaut (ExtraPages.SettingsOf les crée).
        public TocSettings Toc;

        /// <summary>Un texte du RÉCIT : ses mots comptent, les outils d'écriture le suivent.</summary>
        public bool IsStory { get { return Kind == ItemKind.Text && !OffStory && !IsToc; } }
        /// <summary>Un CHAPITRE : un texte du récit qui compte dans le total de chapitres.</summary>
        public bool IsChapter { get { return IsStory && !NotChapter; } }
        /// <summary>Listé dans la table des matières (qui ne se liste pas elle-même).</summary>
        public bool InToc { get { return Kind == ItemKind.Text && !OffToc && !IsToc; } }
        /// <summary>Le numéro de page s'imprime sur ses pages.</summary>
        public bool ShowsFolio { get { return !NoFolio && !OffPagination; } }
        // La PLACE dans le livre (b49, .plot v26) : liminaire (« front »,
        // avant le corps), page de fin (« back », après le corps) ou annexe
        // (« annex », tout à la fin) — ExtraPages.Section*. Null = le corps
        // du texte ; une vieille page extra sans section est une liminaire.
        // La SORTE (ExtraPages.Kind*) dit ce qu'elle est : les pages
        // dynamiques (index, notes de fin, glossaire) s'y reconnaissent.
        public string ExtraSection;
        public string ExtraKind;

        // Le dossier HORS-LIVRE d'un livre (29/09, .plot v34) : ses documents
        // (notes, lettres d'accompagnement) ne comptent ni dans le livre, ni
        // dans ses statistiques, ni dans l'export ou la publication. Un seul
        // par livre, titré « Hors-livre », ni renommable ni déplaçable.
        public bool IsOutOfBook;
        public const string OutOfBookTitle = "Hors-livre";

        /// <summary>Le dossier Hors-livre d'un livre, s'il existe.</summary>
        public BinderItem OutOfBookFolder()
        {
            foreach (var child in Children)
                if (child.IsOutOfBook) return child;
            return null;
        }

        /// <summary>Cet item vit-il dans le dossier Hors-livre d'un livre
        /// (lui-même compris) ?</summary>
        public bool IsInsideOutOfBook()
        {
            for (var item = this; item != null; item = item.Parent)
                if (item.IsOutOfBook) return true;
            return false;
        }

        // PageTemplate items only: color chip + the four recto/verso slots.
        public string TemplateColor; // "#RRGGBB", null = pas de pastille
        public HeaderFooter HeaderRecto, FooterRecto, HeaderVerso, FooterVerso;
        public double HeaderGapMm, FooterGapMm;      // écart au bloc de texte (0 = centré marge)
        public bool HeaderHideFirst, FooterHideFirst; // masqués sur la 1re page du document
        public bool HeaderHideEmpty, FooterHideEmpty; // masqués sur les pages VIDES — sans texte (2.1.0, 29/12)

        public List<BinderItem> Children = new List<BinderItem>();

        // Runtime only, rebuilt after load — never serialized.
        public BinderItem Parent;

        // Runtime only, set at load — never serialized. True when this item's
        // text entry was unreadable in the .plot: the document opened empty
        // (title preserved) instead of failing the whole project.
        public bool LoadDamaged;

        /// <summary>Une COPIE de l'item pour « Dupliquer » (30/09) : nouvel id,
        /// même contenu — document cloné à fond (PivotEdit.Clone), champs de
        /// fiche, infos libres, relations, étapes (nouveaux ids), image de
        /// carte partagée, mise en page et gabarit recopiés, enfants dupliqués
        /// de même ; l'épingle ne suit pas. L'original prend « (copie) ».</summary>
        public BinderItem Duplicate(bool renamed = true)
        {
            var copy = new BinderItem
            {
                Kind = Kind,
                CategoryKey = CategoryKey,
                Title = renamed ? Title + " (copie)" : Title,
                Synopsis = Synopsis,
                Notes = Notes,
                Icon = Icon,
                Status = Status,
                CardColor = CardColor,
                Document = Document == null ? null : PivotEdit.Clone(Document),
                ImageId = ImageId,
                TemplateId = TemplateId,
                CategoryId = CategoryId,
                FieldValues = new Dictionary<string, string>(FieldValues),
                RadarValues = new Dictionary<string, double>(RadarValues),
                Tags = new List<string>(Tags),
                Scenes = Marabook.Model.Scenes.CloneAll(Scenes),
                Goal = Goal,
                GoalUnit = GoalUnit,
                Limit = Limit,
                LimitUnit = LimitUnit,
                MediaBytes = MediaBytes == null ? null : (byte[])MediaBytes.Clone(),
                MediaExtension = MediaExtension,
                MapBytes = MapBytes == null ? null : (byte[])MapBytes.Clone(),
                Timeline = Timeline == null ? null : Timeline.Clone(),
                Map = Map == null ? null : Map.Clone(),
                Page =Page == null ? null : Page.Clone(),
                Header = Header == null ? null : Header.Clone(),
                Footer = Footer == null ? null : Footer.Clone(),
                PageTemplateId = PageTemplateId,
                OffPagination = OffPagination,
                NoFolio = NoFolio,
                NotChapter = NotChapter,
                OffToc = OffToc,
                OffStory = OffStory,
                OffCharts = OffCharts,
                IsToc = IsToc,
                ExtraSection = ExtraSection,
                ExtraKind = ExtraKind,
                TemplateColor = TemplateColor,
                HeaderRecto = HeaderRecto == null ? null : HeaderRecto.Clone(),
                FooterRecto = FooterRecto == null ? null : FooterRecto.Clone(),
                HeaderVerso = HeaderVerso == null ? null : HeaderVerso.Clone(),
                FooterVerso = FooterVerso == null ? null : FooterVerso.Clone(),
                HeaderGapMm = HeaderGapMm,
                FooterGapMm = FooterGapMm,
                HeaderHideFirst = HeaderHideFirst,
                FooterHideFirst = FooterHideFirst,
                HeaderHideEmpty = HeaderHideEmpty,
                FooterHideEmpty = FooterHideEmpty
            };
            foreach (var pair in ModuleValues) copy.ModuleValues[pair.Key] = new Dictionary<string, string>(pair.Value);
            foreach (var info in FreeInfo)
                copy.FreeInfo.Add(new InfoEntry { Title = info.Title, Value = info.Value, Group = info.Group, Kind = info.Kind, Options = new List<string>(info.Options) });
            foreach (var relation in Relations)
                copy.Relations.Add(new SheetRelation { Kind = relation.Kind, TargetId = relation.TargetId, Name = relation.Name });
            foreach (var step in Evolution)
                copy.Evolution.Add(new EvolutionEntry { TextId = step.TextId, Title = step.Title, Note = step.Note });
            foreach (var entry in Dissonances) { var twin = entry.Clone(); twin.Id = Guid.NewGuid().ToString("N"); copy.Dissonances.Add(twin); }
            foreach (var child in Children)
            {
                var twin = child.Duplicate(false);
                twin.Parent = copy;
                copy.Children.Add(twin);
            }
            return copy;
        }

        public bool IsCategory { get { return Kind == ItemKind.Category; } }

        /// <summary>La racine « Accueil » (batch 41) : un point d'entrée, pas
        /// un dossier — jamais d'enfant, jamais de dépôt, pas un conteneur.</summary>
        public bool IsHomeRoot { get { return IsCategory && CategoryKey == Project.KeyHome; } }

        /// <summary>Ce qui peut RECEVOIR des enfants. Un écrit n’en reçoit plus (01/12/2026, Rémi : « seuls
        /// des dossiers ou des livres peuvent contenir des écrits ») : ni création, ni dépôt, ni import ne
        /// rangent rien sous un écrit. Les sous-écrits d’un ancien projet restent où ils sont, visibles, et
        /// se sortent en les glissant.</summary>
        public bool CanHaveChildren
        {
            get
            {
                if (IsHomeRoot) return false;
                return Kind == ItemKind.Category || Kind == ItemKind.Folder
                    || Kind == ItemKind.Book;
            }
        }

        /// <summary>True containers (category, folder, book): show the
        /// corkboard on click and receive new items created while selected.</summary>
        public bool IsContainer
        {
            get
            {
                if (IsHomeRoot) return false;
                return Kind == ItemKind.Category || Kind == ItemKind.Folder
                    || Kind == ItemKind.Book;
            }
        }

        /// <summary>The book this item lives in (itself included), or null.</summary>
        public BinderItem EnclosingBook()
        {
            var item = this;
            while (item != null)
            {
                if (item.Kind == ItemKind.Book) return item;
                item = item.Parent;
            }
            return null;
        }

        // Cache des champs cherchables (batch 37), clé = empreinte du contenu
        // (motif CheckerHost) : un item inchangé ne reconstruit rien.
        private List<SearchField> _searchFields;
        private long _searchFingerprint;
        private bool _searchCached;

        /// <summary>LES champs cherchables de l'item — la seule définition
        /// (Searchable.Build) — servis depuis le cache tant que l'empreinte
        /// du contenu n'a pas bougé. La liste rendue est PARTAGÉE : ne pas la
        /// modifier (la recherche de fond la lit hors du fil UI).</summary>
        public List<SearchField> SearchFields(Project project)
        {
            var fingerprint = Searchable.Fingerprint(this, project);
            if (_searchCached && fingerprint == _searchFingerprint && _searchFields != null) return _searchFields;
            _searchFields = Searchable.Build(this, project);
            _searchFingerprint = fingerprint;
            _searchCached = true;
            return _searchFields;
        }

        /// <summary>Everything searchable about this item as one string (the
        /// reference scanner): the concatenation of SearchFields.</summary>
        public string SearchText()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var field in SearchFields(null)) sb.Append(field.Text).Append('\n');
            return sb.ToString();
        }

        public bool IsDescendantOf(BinderItem other)
        {
            var p = Parent;
            while (p != null)
            {
                if (p == other) return true;
                p = p.Parent;
            }
            return false;
        }

        /// <summary>The category this item ultimately lives under (itself if a category).</summary>
        public BinderItem RootCategory()
        {
            var item = this;
            while (item.Parent != null) item = item.Parent;
            return item;
        }

        public void RelinkChildren()
        {
            foreach (var child in Children)
            {
                child.Parent = this;
                child.RelinkChildren();
            }
        }
    }
}
