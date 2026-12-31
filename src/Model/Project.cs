using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>An image embedded in the project (sheet portraits, inline text
    /// images). Bytes are written verbatim to the .plot zip.</summary>
    public class ProjectImage
    {
        /// <summary>Ses octets, LUS À LA DEMANDE (A10 b, 06/12) : une image d'un
        /// .plot ouvert dort dans le fichier jusqu'à ce qu'on les demande. Pour
        /// savoir si elle existe ou ce qu'elle pèse, lire Length — Bytes la réveille.</summary>
        public byte[] Bytes { get { return Data.Value; } set { Data.Value = value; } }
        public readonly StoredBytes Data = new StoredBytes();
        /// <summary>Son poids en octets, sans la lire.</summary>
        public long Length { get { return Data.Length; } }
        public string Extension = ".png"; // includes the dot

        /// <summary>L'APERÇU basse qualité de l'image (05/12/2026) : un WebP de
        /// quelques dizaines de pixels, d'un à deux Ko, que l'application
        /// fabrique au premier décodage et que le .plot garde (« previews/ »).
        /// Une page s'affiche avec lui, tout de suite, pendant que la vraie
        /// image se décode en arrière-plan. null = pas encore fabriqué.</summary>
        public byte[] Preview;

        /// <summary>L'ORIGINAL D'IMPRIMEUR (A8, 06/12/2026) : le fichier TIFF
        /// CMJN dont l'image vient, gardé à côté de sa version d'écran (un
        /// PNG en RVB, que l'écran sait montrer). Un PDF en CMJN écrit ses
        /// encres telles quelles, au lieu de séparer une seconde fois le RVB.
        /// null pour toute autre image. Entrée « originals/ » du .plot.</summary>
        public byte[] Original { get { return PrintData.Value; } set { PrintData.Value = value; } }
        public readonly StoredBytes PrintData = new StoredBytes();
        /// <summary>A-t-elle un original d'imprimeur ? (Sans le lire.)</summary>
        public bool HasOriginal { get { return PrintData.Length > 0; } }
        public string OriginalExtension;

        /// <summary>LE FICHIER LIÉ (lot E, E3, 07/12/2026) : le chemin du
        /// fichier dont l'image vient, quand l'auteur a voulu le lien, avec
        /// la date (ticks UTC) et le poids qu'il avait à la dernière prise.
        /// L'image reste ENTIÈRE dans le projet : le lien ne sert qu'à voir
        /// que le fichier a changé, et à le reprendre. null = pas de lien.
        /// Entrée « imageLinks » du manifeste.</summary>
        public string LinkPath;
        public long LinkTime, LinkSize;
        public bool IsLinked { get { return !string.IsNullOrEmpty(LinkPath); } }

        private int _knownWidth, _knownHeight;
        private bool _sizeTried;

        /// <summary>Ses dimensions en pixels, lues UNE fois dans son en-tête
        /// et retenues (lot E, 07/12) — sans la garder en mémoire si elle dort
        /// dans le .plot. Faux pour une image illisible.</summary>
        public bool TryGetSize(out int width, out int height)
        {
            lock (this)
            {
                if (!_sizeTried)
                {
                    _sizeTried = true;
                    try
                    {
                        var bytes = Data.Peek();
                        int w, h;
                        if (bytes != null && Platform.Images.TryGetSize(bytes, out w, out h)) { _knownWidth = w; _knownHeight = h; }
                        _vector = VectorImage.IsSvg(bytes);
                    }
                    catch (Exception) { }
                }
                width = _knownWidth;
                height = _knownHeight;
                return width > 0 && height > 0;
            }
        }

        private bool _vector;

        /// <summary>Un dessin vectoriel (SVG) : connu après TryGetSize.</summary>
        public bool KnownVector { get { int w, h; TryGetSize(out w, out h); return _vector; } }

        private AlphaPlane _alpha;
        private bool _alphaTried;

        /// <summary>LE TRACÉ de l'image (05/12/2026) : son canal alpha, réduit
        /// à 512 px, calculé à la première demande et gardé en mémoire — null
        /// pour une image opaque (un JPEG ne se décode même pas). L'ombre, la
        /// bordure et l'habillage au contour d'une image détourée le suivent.</summary>
        public AlphaPlane Alpha()
        {
            lock (this)
            {
                if (_alphaTried) return _alpha;
                _alphaTried = true;
                if (Bytes == null || !ImageHeader.MayHaveAlpha(Bytes)) return null;
                try
                {
                    int width, height;
                    byte[] alpha;
                    var rgb = Platform.Images.ToRgb24Alpha(Bytes, AlphaSide, out width, out height, out alpha);
                    if (rgb != null) _alpha = AlphaPlane.From(alpha, width, height, AlphaSide);
                }
                catch (Exception) { _alpha = null; }
                return _alpha;
            }
        }

        public const int AlphaSide = 512;

        /// <summary>Pour les essais : pose le tracé sans décoder.</summary>
        public void SetAlpha(AlphaPlane alpha)
        {
            lock (this) { _alpha = alpha; _alphaTried = true; }
        }
    }

    /// <summary>A .plot project: metadata plus the Binder tree, whose four fixed
    /// roots are the categories Écrits / Recherche / Fiches / Corbeille.</summary>
    public class Project
    {
        public const string KeyHome = "home";             // batch 41 : l'Accueil, créé en premier
        public const string KeyWritings = "writings";
        public const string KeyResearch = "research";
        public const string KeySheets = "sheets";
        public const string KeyDictionary = "dictionary"; // batch 33 : le dictionnaire personnel
        public const string KeyPlans = "plans";           // batch 35 : les plans
        public const string KeyMindMaps = "mindmaps";     // 22/09 : les cartes mentales (module Mental-o)
        public const string KeyTimelines = "timelines";   // 1.2.0 : les frises chronologiques
        // 16/11 (Rémi) : les frises SORTENT de l'Astrolabe. La racine « timelines » (la
        // clé ne change pas : rien à migrer) s'appelle « Chronologie » et ne porte plus
        // que les frises ; l'Astrolabe a sa propre racine, sans enfants — les systèmes
        // temporels et les mondes ; les Cartes ont la leur.
        public const string TimelinesRootTitle = "Chronologie";
        public const string KeyAstrolabe = "astrolabe";
        public const string AstrolabeRootTitle = "Astrolabe";
        public const string KeyMaps = "worldmaps";        // 2.0.0 : les cartes (« maps/ » est déjà le dossier des cartes mentales)
        public const string MapsRootTitle = "Cartes";
        public const string KeyTrash = "trash";

        public string Name = "Sans titre";
        public string Author = "";

        // Runtime only, set at load — never serialized. A file written by a
        // NEWER Marabook (manifest version > FormatVersion) opens read-only:
        // saving it with this version would silently destroy every field this
        // version does not know about.
        public bool ReadOnlyNewerFormat;
        public int LoadedFormatVersion;

        // Le séparateur de scène est un STYLE depuis le 22/09 (v28) :
        // StyleSheet.SeparatorId, remplaçable par livre. Les anciens champs
        // separatorText/Font/SizePt du manifeste migrent au chargement.

        // L'empreinte de la feuille de styles globaux avec laquelle ce projet
        // a été synchronisé pour la dernière fois (22/09) : différente de
        // celle des réglages = les styles globaux ont changé ailleurs, le
        // projet les reprend à l'ouverture (Settings.GlobalStyles).
        public string GlobalStylesStamp = "";

        // Custom text/highlight colors, shared by the whole project (hex).
        public List<string> CustomColors = new List<string>();
        // Exceptions de césure : mots que le compositeur ne coupe jamais
        // (clic droit sur un mot en mode composition).
        public List<string> HyphenExceptions = new List<string>();
        // Mots ignorés par les correcteurs dans CE projet (« ignorer dans ce
        // projet » du menu de signalement) ; la liste globale vit dans les
        // réglages de l'application.
        public List<string> ProofIgnored = new List<string>();
        // Dictionnaire personnel du PROJET : les mots ENSEIGNÉS au correcteur
        // (noms propres du roman, néologismes) — « ajouter au dictionnaire »
        // ≠ « ignorer » : ignorer TAIT un signalement, enseigner APPREND un
        // mot. Le pendant global vit dans les réglages.
        // Depuis le batch 33 : des ENTRÉES avec nature grammaticale (le
        // correcteur accepte leurs formes) — les anciennes listes de chaînes
        // (v9) sont migrées en entrées « autre ».
        public List<LexiconEntry> Lexicon = new List<LexiconEntry>();
        // Règles de correction ignorées dans CE projet (« ignorer cette
        // règle » du menu d'un signalement grammatical — batch 29) : des
        // sRuleId de Grammalecte, filtrés par le pilote après cache.
        public List<string> IgnoredRules = new List<string>();
        // LES PAIRES GARDÉES de la cohérence du livre (2.2.0, lot 6) : « Garder les deux » — deux graphies que
        // l'auteur veut toutes les deux (Coherence.KeyOf). Champ FACULTATIF du .plot (clé « coherenceKept »,
        // sans changement de version) : un ancien Marabook l'ignore et ne plante pas.
        public List<string> CoherenceKept = new List<string>();
        // LE GLOSSAIRE DU LIVRE (2.2.0, 30/12) : « détente, pas gâchette ». Champ FACULTATIF du .plot (clé
        // « glossary »), écrit seulement s'il a des entrées : un ancien Marabook l'ignore et ne plante pas.
        public List<GlossaryEntry> Glossary = new List<GlossaryEntry>();
        // LE CARNET DE CORRECTIONS (2.2.0, lot 7) : les relevés des relecteurs et les alertes du correcteur que
        // l'auteur a traitées, avec leur état. Champ FACULTATIF du .plot (clé « notebook »).
        public List<NotebookEntry> Notebook = new List<NotebookEntry>();
        // Ce que la dernière analyse du livre a vu, par écrit : pour dire d'une alerte si elle est nouvelle,
        // déjà signalée ou manquée. Champ FACULTATIF du .plot (clé « proofSeen »).
        public Dictionary<string, ProofSeen> ProofSeen = new Dictionary<string, ProofSeen>(StringComparer.Ordinal);

        /// <summary>L'auteur ou l'autrice d'un écrit : le sien s'il en a un (recueil à plusieurs voix), sinon
        /// celui de son livre, sinon celui du projet.</summary>
        public string AuthorOf(BinderItem item)
        {
            for (var at = item; at != null; at = at.Parent)
            {
                if (!string.IsNullOrWhiteSpace(at.Author)) return at.Author.Trim();
                if (at.Book != null && !string.IsNullOrWhiteSpace(at.Book.AuthorOverride)) return at.Book.AuthorOverride.Trim();
            }
            return (Author ?? "").Trim();
        }
        // Le PROFIL DE CORRECTION du projet (2.2.0, lot 1) : ce que Marabook relève ici, et à quel niveau.
        // Null = le projet suit celui de l'application. Champ FACULTATIF du .plot (clé « proofProfile », sans
        // changement de version) : un Marabook d'avant ouvre le projet et l'ignore.
        public Correction.ProofProfile ProofProfile;
        public string CreatedAt = "";
        public string ModifiedAt = "";
        // L'EMPREINTE d'enregistrement (1.0.3, manifest « saveId ») : un
        // identifiant neuf à chaque Prepare. La fenêtre compare celle du
        // fichier sur le disque à celle qu'elle a lue ou écrite : différente,
        // le .plot a été modifié en dehors de Marabook (synchronisation,
        // autre machine) et rien n'est écrasé sans demander.
        public string SaveId = "";
        /// <summary>Ce que le disque porte pour ce projet (1.1.0, 30/10) :
        /// l'index du .plot lu ou écrit en dernier, pour que l'écriture
        /// suivante recopie sans les recompresser les entrées inchangées.
        /// Null pour un projet neuf ou de secours. Jamais dans le .plot.</summary>
        public Persistence.ArchiveIndex DiskIndex;
        public WritingJournal Journal = new WritingJournal();
        public StyleSheet Styles = StyleSheet.CreateDefault();
        // Modèles et catégories de fiches (batch 31) : un projet NEUF est
        // semé par SheetDefaults.Seed (CreateNew) ; un projet chargé reçoit
        // le contenu du .plot, la migration d'EnsureSheetCategories comble
        // les projets d'avant les catégories.
        public List<SheetTemplate> Templates = new List<SheetTemplate>();
        public List<SheetCategory> SheetCategories = new List<SheetCategory>();

        // LES SYSTÈMES TEMPORELS du projet (1.2.0, .plot v46) : calendrier,
        // segments (ères) et notation — une frise se pose sur l'un d'eux. Et
        // l'ÉPOQUE de la bibliothèque des fiches (une frise, une date).
        public List<TimeSystem> TimeSystems = new List<TimeSystem>();
        // Les mondes de l'Astrolabe (14/11) : taille, saisons, lunes — partagés par les calendriers qui y vivent.
        public List<World> Worlds = new List<World>();
        public EpochState Epoch = new EpochState();

        public TimeSystem FindTimeSystem(string id)
        {
            if (id == null) return null;
            foreach (var system in TimeSystems) if (system.Id == id) return system;
            return null;
        }

        // Natures de relation PERSONNALISÉES du projet (batch 36, v16) —
        // « Mentor », « Rivale »… créées depuis le sélecteur d'une fiche,
        // proposées ensuite sur toutes les fiches. Les natures livrées
        // (RelationKinds.Defaults) ne sont pas stockées ici.
        public List<string> RelationKinds = new List<string>();
        // Le schéma des relations (1.1.0, l'éditeur de relations) : les natures
        // proposées, leur place dans l'arbre, leurs réciproques. Le schéma livré
        // tant que l'éditeur ne l'a pas remanié ; les natures libres créées
        // depuis une fiche s'y ajoutent en voie « autres ».
        public RelationSchema RelationSchema = RelationSchema.Defaults();
        // Les récents (batch 41, v18) : au plus dix items OUVERTS, le plus
        // récent en tête — voir Recents. Purgés au chargement seulement.
        public List<RecentEntry> Recents = new List<RecentEntry>();

        // L'élément ÉPINGLÉ SUR LE CÔTÉ (batch 47, v21) : un écrit ou une
        // fiche lu en miroir dans la colonne de droite. Null = rien ; un id
        // dont l'item n'existe plus (ou dort à la corbeille) vaut rien.
        public string SidePinId;

        // Le PROJET ACTIF (1.0.5-a, v39) : un écrit, un dossier ou un livre
        // d'Écrits, pastille verte dans la Pile — le spectre par défaut des
        // relevés (mots inconnus, fiches manquantes). Null = aucun.
        public string ActiveScopeId;

        // Les ONGLETS ouverts (1.1.0, v42) : les ids des éléments montrés,
        // dans l'ordre, et l'index de l'actif — la rangée telle qu'on l'a
        // laissée, reprise à l'ouverture (ids disparus écartés, voir
        // WorkTabs.Restore). Vide = l'onglet unique de l'élément rouvert.
        public List<string> OpenTabs = new List<string>();
        public int ActiveTab;

        // La DISPOSITION DU GRAPHE relationnel (1.1.0, v43) : la position de
        // chaque nœud telle que la disposition l'a posée ou que l'auteur l'a
        // tirée (épinglée) — le graphe ne se réorganise pas à chaque ouverture.
        public Dictionary<string, GraphPosition> GraphLayout = new Dictionary<string, GraphPosition>();

        // L'ENCYCLOPÉDIE (1.1.0, v45, 31/10) : les options de l'export des
        // fiches (format, titre, polices, couleurs, encarts, lexique) — un
        // réglage de l'œuvre, retenu avec elle. Null = jamais réglées.
        public EncyclopediaOptions Encyclopedia;

        /// <summary>L'item du projet actif, s'il existe encore, hors corbeille
        /// et dans Écrits ; null sinon.</summary>
        public BinderItem ActiveScope()
        {
            if (string.IsNullOrEmpty(ActiveScopeId)) return null;
            var item = FindById(ActiveScopeId);
            if (item == null || item.IsCategory || item.IsDescendantOf(Trash)) return null;
            var root = item.RootCategory();
            return root != null && root.CategoryKey == KeyWritings ? item : null;
        }

        /// <summary>Les écrits d'un spectre : ceux sous cet item (lui-même
        /// compris s'il est un écrit), hors pages extra et hors corbeille ;
        /// null = tous les écrits du projet.</summary>
        public List<BinderItem> TextsIn(BinderItem scope)
        {
            var texts = new List<BinderItem>();
            var root = scope ?? Category(KeyWritings);
            if (root == null) return texts;
            CollectTexts(root, texts);
            return texts;
        }

        private static void CollectTexts(BinderItem item, List<BinderItem> into)
        {
            if (item.IsStory) into.Add(item);
            foreach (var child in item.Children) CollectTexts(child, into);
        }

        // Les instantanés (batch 38, v17) — tous les items confondus, dans
        // l'ordre chronologique ; chacun est sa propre entrée du .plot.
        public List<Snapshot> Snapshots = new List<Snapshot>();

        // LES RELECTURES (2.0.0, .plot v47) : les modèles de fiche de relecture
        // du projet (Outils › Fiches de relecture), les envois en relecture
        // (un par .beta exporté) et les retours rapatriés.
        public List<ReviewSheet> ReviewSheets = new List<ReviewSheet>();
        public List<ReviewSending> ReviewSendings = new List<ReviewSending>();
        public List<ReviewReturn> ReviewReturns = new List<ReviewReturn>();

        // L'INCORPORATION DES POLICES (2.0.0, .plot v48, 04/12) : la bascule de
        // Préférences › Projet, les faces incorporées et leurs fichiers (nom
        // d'entrée → octets). Voir ProjectFonts.
        public bool EmbedFonts;
        public List<ProjectFontFace> FontFaces = new List<ProjectFontFace>();
        public Dictionary<string, byte[]> FontFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public ReviewSheet FindReviewSheet(string id)
        {
            foreach (var sheet in ReviewSheets) if (sheet.Id == id) return sheet;
            return null;
        }

        /// <summary>Toutes les natures proposées au sélecteur : les livrées,
        /// puis les personnalisées du projet.</summary>
        public IEnumerable<string> AllRelationKinds()
        {
            foreach (var kind in RelationSchema.Names) yield return kind;
            foreach (var kind in RelationKinds)
                if (RelationSchema.Find(kind) == null) yield return kind;
        }

        /// <summary>Enregistre une nature personnalisée (sans doublon avec les
        /// livrées ni les existantes) : dans le schéma (voie « autres ») et dans
        /// l'ancienne liste, pour les Marabook d'avant le schéma ; rend la forme
        /// retenue.</summary>
        public string AddRelationKind(string kind)
        {
            var trimmed = (kind ?? "").Trim();
            if (trimmed.Length == 0) return "";
            foreach (var known in AllRelationKinds())
                if (Model.RelationKinds.Same(known, trimmed)) { RelationSchema.AddFree(known); return known; }
            RelationSchema.AddFree(trimmed);
            RelationKinds.Add(trimmed);
            return trimmed;
        }
        public PageSetup Page = new PageSetup();
        public Dictionary<string, ProjectImage> Images = new Dictionary<string, ProjectImage>();
        public List<BinderItem> Roots = new List<BinderItem>();

        /// <summary>Registers image bytes in the store and returns their id.
        /// DÉDOUBLONNÉE PAR CONTENU (lot A des images, 05/12) : les mêmes
        /// octets ne sont stockés qu'une fois — la même illustration posée dix
        /// fois, ou réimportée, ne pèse qu'une image dans le .plot. Les images
        /// du magasin ne sont jamais modifiées en place : partager un id est sûr.</summary>
        public string AddImage(byte[] bytes, string extension)
        {
            return AddImage(bytes, extension, null, null);
        }

        /// <summary>Même enregistrement, avec l'ORIGINAL D'IMPRIMEUR de l'image
        /// (A8, 06/12) : le TIFF CMJN dont elle vient, ou null. Une image déjà
        /// au magasin sans son original le reçoit.</summary>
        public string AddImage(byte[] bytes, string extension, byte[] original, string originalExtension)
        {
            var normalized = string.IsNullOrEmpty(extension) ? ".png" : extension.ToLowerInvariant();
            var same = FindSameImage(bytes, normalized);
            if (same != null)
            {
                var known = Images[same];
                if (original != null && !known.HasOriginal) { known.Original = original; known.OriginalExtension = originalExtension; }
                return same;
            }
            var image = new ProjectImage
            {
                Bytes = bytes,
                Extension = normalized,
                Original = original,
                OriginalExtension = original == null ? null : string.IsNullOrEmpty(originalExtension) ? ".tif" : originalExtension.ToLowerInvariant()
            };
            var id = Guid.NewGuid().ToString("N");
            Images[id] = image;
            return id;
        }

        /// <summary>L'id de l'image du magasin qui a exactement ces octets (et
        /// cette extension), ou null. La longueur d'abord : rien n'est comparé
        /// octet à octet tant que les tailles diffèrent.</summary>
        public string FindSameImage(byte[] bytes, string extension)
        {
            if (bytes == null || bytes.Length == 0) return null;
            foreach (var pair in Images)
            {
                // Le poids d'abord, sans lire : seule une image de la même taille est réveillée pour être comparée (A10 b).
                if (pair.Value == null || pair.Value.Length != bytes.Length) continue;
                if (!string.Equals(pair.Value.Extension, extension, StringComparison.OrdinalIgnoreCase)) continue;
                var other = pair.Value.Bytes;
                if (other == null || other.Length != bytes.Length) continue;
                if (ReferenceEquals(other, bytes) || SameBytes(other, bytes)) return pair.Key;
            }
            return null;
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            for (var i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        public ProjectImage FindImage(string id)
        {
            ProjectImage image;
            return id != null && Images.TryGetValue(id, out image) ? image : null;
        }

        /// <summary>Drops images no item references anymore (called at save so
        /// deleted pictures do not bloat the .plot forever).</summary>
        /// <summary>Les images citées par un item ou un run (revue 22/09 :
        /// la sauvegarde n'écrit que celles-là, sans purger la mémoire).</summary>
        public HashSet<string> UsedImageIds()
        {
            var used = new HashSet<string>();
            if (Encyclopedia != null && Encyclopedia.CoverImageId != null) used.Add(Encyclopedia.CoverImageId); // la couverture de l'Encyclopédie (1/11)
            foreach (var item in AllItems())
            {
                if (item.ImageId != null) used.Add(item.ImageId);
                if (item.Kind != ItemKind.Text && item.Kind != ItemKind.Sheet) continue;
                foreach (var paragraph in item.Document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                        if (run.ImageId != null) used.Add(run.ImageId);
                // Le corps Markdown d'une fiche cite ses images par
                // « ![nom](image:ID) » (1.0.5-b) : elles aussi restent.
                if (item.Kind == ItemKind.Sheet)
                    foreach (var id in MarkdownDialect.StoredImageIds(item.Document.ToPlainText()))
                        used.Add(id);
            }
            return used;
        }

        public void PurgeUnusedImages()
        {
            var used = UsedImageIds();
            var stale = new List<string>();
            foreach (var id in Images.Keys)
                if (!used.Contains(id)) stale.Add(id);
            foreach (var id in stale) Images.Remove(id);
        }

        public SheetTemplate FindTemplate(string id)
        {
            foreach (var template in Templates)
                if (template.Id == id) return template;
            return null;
        }

        public SheetCategory FindSheetCategory(string id)
        {
            foreach (var category in SheetCategories)
                if (category.Id == id) return category;
            return null;
        }

        /// <summary>La catégorie d'une fiche : la sienne si elle existe encore,
        /// sinon celle qui porte son modèle (fiches d'avant les catégories),
        /// sinon null (« Sans catégorie » dans la bibliothèque).</summary>
        public SheetCategory SheetCategoryOf(BinderItem sheet)
        {
            if (sheet == null) return null;
            var own = FindSheetCategory(sheet.CategoryId);
            if (own != null) return own;
            if (sheet.TemplateId != null)
                foreach (var category in SheetCategories)
                    if (category.TemplateId == sheet.TemplateId) return category;
            return null;
        }

        // ------------------------------------------ sous-catégories (1.0.5, v37)

        /// <summary>La catégorie d'ensemble d'une sous-catégorie ; null pour
        /// une catégorie (ou une sous-catégorie dont le parent a disparu).</summary>
        public SheetCategory ParentOf(SheetCategory category)
        {
            if (category == null || !category.IsSub) return null;
            var parent = FindSheetCategory(category.ParentId);
            return parent != null && parent != category && !parent.IsSub ? parent : null;
        }

        /// <summary>La catégorie d'ENSEMBLE : elle-même, ou son parent pour
        /// une sous-catégorie — ce que les icônes, les modules et les
        /// succès regardent (« Héros » est un Personnage).</summary>
        public SheetCategory TopOf(SheetCategory category)
        {
            var parent = ParentOf(category);
            return parent ?? category;
        }

        /// <summary>La catégorie d'ensemble d'une fiche (voir TopOf).</summary>
        public SheetCategory TopSheetCategoryOf(BinderItem sheet)
        {
            return TopOf(SheetCategoryOf(sheet));
        }

        /// <summary>Les sous-catégories d'une catégorie, dans l'ordre du projet.</summary>
        public List<SheetCategory> SubCategoriesOf(SheetCategory parent)
        {
            var list = new List<SheetCategory>();
            if (parent == null) return list;
            foreach (var category in SheetCategories)
                if (category != parent && category.IsSub && category.ParentId == parent.Id) list.Add(category);
            return list;
        }

        /// <summary>Les catégories d'ensemble seules, dans l'ordre du projet
        /// (une sous-catégorie orpheline y compte comme catégorie).</summary>
        public List<SheetCategory> TopCategories()
        {
            var list = new List<SheetCategory>();
            foreach (var category in SheetCategories)
                if (!category.IsSub || ParentOf(category) == null) list.Add(category);
            return list;
        }

        /// <summary>Toutes les catégories dans l'ordre d'affichage : chaque
        /// catégorie d'ensemble suivie de ses sous-catégories.</summary>
        public List<SheetCategory> OrderedCategories()
        {
            var list = new List<SheetCategory>();
            foreach (var top in TopCategories())
            {
                list.Add(top);
                list.AddRange(SubCategoriesOf(top));
            }
            return list;
        }

        /// <summary>« Personnage › Héros » pour une sous-catégorie, le nom
        /// seul pour une catégorie.</summary>
        public string CategoryPath(SheetCategory category)
        {
            if (category == null) return "";
            var parent = ParentOf(category);
            return parent == null ? category.Name : parent.Name + " › " + category.Name;
        }

        /// <summary>L'id du modèle de BASE des nouvelles fiches de cette
        /// catégorie : le sien, ou celui de la catégorie d'ensemble pour une
        /// sous-catégorie (hérité — changer le modèle de l'ensemble change
        /// celui de ses sous-catégories).</summary>
        public string BaseTemplateIdOf(SheetCategory category)
        {
            if (category == null) return null;
            var parent = ParentOf(category);
            return parent != null ? parent.TemplateId : category.TemplateId;
        }

        /// <summary>LE modèle effectif d'une fiche — la seule définition : son
        /// modèle (FindTemplate), complété des champs propres de sa
        /// sous-catégorie s'il y en a (SheetCategory.Compose). Tout ce qui
        /// lit ou écrit les champs d'une fiche passe par ici, jamais par
        /// FindTemplate(sheet.TemplateId) seul.</summary>
        public SheetTemplate TemplateOf(BinderItem sheet)
        {
            if (sheet == null) return null;
            var template = FindTemplate(sheet.TemplateId);
            var category = SheetCategoryOf(sheet);
            if (category == null || !category.IsSub || ParentOf(category) == null) return template;
            return category.Compose(template);
        }

        /// <summary>Crée une sous-catégorie sous cette catégorie d'ensemble
        /// (sans modèle propre, sans champ propre) et la pose juste après
        /// les sous-catégories existantes du parent. Null si le parent est
        /// lui-même une sous-catégorie ou n'est pas du projet.</summary>
        public SheetCategory AddSubCategory(SheetCategory parent, string name)
        {
            if (parent == null || parent.IsSub || !SheetCategories.Contains(parent)) return null;
            var sub = new SheetCategory { Name = (name ?? "").Trim().Length == 0 ? "Sous-catégorie" : name.Trim(), ParentId = parent.Id };
            var index = SheetCategories.IndexOf(parent) + 1;
            while (index < SheetCategories.Count && SheetCategories[index].IsSub && SheetCategories[index].ParentId == parent.Id) index++;
            SheetCategories.Insert(index, sub);
            return sub;
        }

        /// <summary>Migration des catégories (batch 31), idempotente — appelée
        /// au chargement. Un projet d'avant la v11 : les sept catégories
        /// livrées se créent, chacune adopte le modèle existant de même nom
        /// (les fiches gardent leurs valeurs) ou reçoit le modèle par défaut ;
        /// tout modèle restant devient sa propre catégorie personnalisée.
        /// Les fiches sans catégorie rejoignent celle de leur modèle.</summary>
        public void EnsureSheetCategories()
        {
            if (SheetCategories.Count == 0)
            {
                foreach (var name in SheetDefaults.CategoryNames)
                {
                    SheetTemplate adopted = null;
                    foreach (var template in Templates)
                        if (template.Name == name) { adopted = template; break; }
                    if (adopted == null)
                    {
                        adopted = SheetDefaults.TemplateFor(name);
                        Templates.Add(adopted);
                    }
                    SheetCategories.Add(new SheetCategory
                    {
                        Name = name,
                        TemplateId = adopted.Id
                    });
                }
                foreach (var template in Templates)
                {
                    var owned = false;
                    foreach (var category in SheetCategories)
                        if (category.TemplateId == template.Id) { owned = true; break; }
                    if (!owned)
                        SheetCategories.Add(new SheetCategory
                        {
                            Name = template.Name,
                            TemplateId = template.Id
                        });
                }
            }
            // 1.0.5 : une sous-catégorie dont le parent manque (ou se dit
            // lui-même sous-catégorie) redevient une catégorie — ses fiches
            // et ses champs propres ne se perdent pas.
            foreach (var category in SheetCategories)
                if (category.IsSub && ParentOf(category) == null) category.ParentId = null;
            foreach (var item in AllItems())
            {
                if (item.Kind != ItemKind.Sheet) continue;
                if (FindSheetCategory(item.CategoryId) != null) continue;
                var home = SheetCategoryOf(item);
                item.CategoryId = home != null ? home.Id
                    : SheetCategories.Count > 0 ? SheetCategories[0].Id : null;
            }
        }

        /// <summary>Le modèle de base de la catégorie « Personnage » (ou, à
        /// défaut, le modèle qui porte ce nom) — null s'il n'y en a pas.</summary>
        public SheetTemplate CharacterTemplate()
        {
            foreach (var category in SheetCategories)
                if (category.Name == "Personnage")
                {
                    var template = FindTemplate(category.TemplateId);
                    if (template != null) return template;
                }
            foreach (var template in Templates)
                if (template.Name == "Personnage") return template;
            return null;
        }

        /// <summary>Migration v30 (23/09 ; v16 avant) : les champs par défaut
        /// du modèle Personnage — voir SheetDefaults.UpgradeCharacterTemplate.
        /// Rend vrai si changé.</summary>
        /// <summary>Migration v35 (1.0.4) : les catégories ajoutées (Objet,
        /// Religion &amp; Croyances, Langue) rejoignent un projet d'avant, chacune
        /// avec son modèle livré — sauf si une catégorie de ce nom existe
        /// déjà (casse et accents ignorés). Idempotente. Rend vrai si changé.</summary>
        public bool AddCategoriesOfV35()
        {
            var changed = false;
            foreach (var name in SheetDefaults.CategoriesAddedInV35)
            {
                var present = false;
                foreach (var category in SheetCategories)
                    if (string.Equals(Correction.FrenchTokenizer.Fold(category.Name ?? ""), Correction.FrenchTokenizer.Fold(name), StringComparison.Ordinal))
                    { present = true; break; }
                if (present) continue;
                var template = SheetDefaults.TemplateFor(name);
                Templates.Add(template);
                SheetCategories.Add(new SheetCategory { Name = name, TemplateId = template.Id });
                changed = true;
            }
            return changed;
        }

        public bool UpgradeCharacterTemplate()
        {
            return SheetDefaults.UpgradeCharacterTemplate(CharacterTemplate());
        }

        /// <summary>First item whose title matches (case- and accent-insensitive),
        /// for [[wiki link]] navigation. Sheets win over other kinds.</summary>
        public BinderItem FindByTitle(string title)
        {
            BinderItem fallback = null;
            foreach (var item in AllItems())
            {
                if (item.IsCategory) continue;
                if (string.Compare(item.Title, title,
                    System.Globalization.CultureInfo.CurrentCulture,
                    System.Globalization.CompareOptions.IgnoreCase
                    | System.Globalization.CompareOptions.IgnoreNonSpace) != 0) continue;
                if (item.Kind == ItemKind.Sheet) return item;
                if (fallback == null) fallback = item;
            }
            return fallback;
        }

        public static Project CreateNew()
        {
            var project = new Project();
            SheetDefaults.Seed(project.Templates, project.SheetCategories);
            project.ReviewSheets.AddRange(ReviewSheet.Defaults()); // 2.0.0 : les deux fiches de relecture d'office
            project.Roots.Add(MakeCategory("Accueil", KeyHome)); // b41 : en premier
            project.Roots.Add(MakeCategory("Écrits", KeyWritings));
            project.Roots.Add(MakeCategory("Recherche", KeyResearch));
            project.Roots.Add(MakeCategory("Fiches", KeySheets));
            project.Roots.Add(MakeCategory("Plans", KeyPlans));
            project.Roots.Add(MakeCategory(TimelinesRootTitle, KeyTimelines)); // 1.2.0
            project.Roots.Add(MakeCategory("Cartes mentales", KeyMindMaps)); // 22/09
            project.Roots.Add(MakeCategory(AstrolabeRootTitle, KeyAstrolabe)); // 16/11
            project.Roots.Add(MakeCategory(MapsRootTitle, KeyMaps));           // 16/11
            project.Roots.Add(MakeCategory("Dictionnaire", KeyDictionary));
            project.Roots.Add(MakeCategory("Corbeille", KeyTrash));

            var first = new BinderItem();
            first.Kind = ItemKind.Text;
            first.Title = "Nouvel écrit";
            // Un document ne vit JAMAIS à zéro paragraphe (famille du crash
            // « Composition impossible » du batch 14 : les gardes aval
            // existaient, la source non). Le chargement normalise déjà ainsi.
            first.Document.Paragraphs.Add(new TextParagraph());
            var writings = project.Category(KeyWritings);
            first.Parent = writings;
            writings.Children.Add(first);
            return project;
        }

        private static BinderItem MakeCategory(string title, string key)
        {
            var category = new BinderItem();
            category.Kind = ItemKind.Category;
            category.Title = title;
            category.CategoryKey = key;
            category.Id = key; // stable id: categories are addressable across versions
            return category;
        }

        public BinderItem Category(string key)
        {
            foreach (var root in Roots)
                if (root.CategoryKey == key) return root;
            return null;
        }

        public BinderItem Trash { get { return Category(KeyTrash); } }

        /// <summary>Le plan dont une colonne est reliée à cet écrit (batch 35), ou null.</summary>
        public BinderItem PlanForText(string textId)
        {
            if (textId == null) return null;
            foreach (var item in AllItems())
                if (item.Kind == ItemKind.Plan && item.Plan != null && item.Plan.ColumnOf(textId) != null
                    && item.RootCategory().CategoryKey != KeyTrash)
                    return item;
            return null;
        }

        /// <summary>Le plan relié à ce livre ou dossier (batch 35), ou null.</summary>
        public BinderItem PlanForContainer(string itemId)
        {
            if (itemId == null) return null;
            foreach (var item in AllItems())
                if (item.Kind == ItemKind.Plan && item.Plan != null && item.Plan.LinkedItemId == itemId
                    && item.RootCategory().CategoryKey != KeyTrash)
                    return item;
            return null;
        }

        // L'INDEX PAR IDENTIFIANT (21/11). Avant : chaque recherche parcourait tout le projet —
        // des milliers d'éléments, des dizaines de fois par écran (liens, relations, frises,
        // rétroliens). Maintenant : une table id → élément, bâtie au premier besoin.
        // L'arbre se modifie librement (parent.Children.Add, sans passer par ici) : la table
        // n'est donc jamais crue sur parole. Une réponse n'est rendue que si l'élément porte
        // encore cet identifiant ET tient encore à l'arbre (chaque parent le compte parmi ses
        // enfants, jusqu'à une racine) ; sinon, et pour tout identifiant inconnu, la table est
        // refaite d'un seul parcours. Un identifiant introuvable coûte donc un parcours,
        // comme avant ; tous les autres, presque rien.
        private Dictionary<string, BinderItem> _byId;
        private readonly object _byIdLock = new object();
        /// <summary>Combien de fois la table a été refaite (tests, mesures).</summary>
        public int IndexRebuilds { get; private set; }

        public BinderItem FindById(string id)
        {
            if (id == null) return null;
            lock (_byIdLock)
            {
                BinderItem found;
                if (_byId != null && _byId.TryGetValue(id, out found) && found.Id == id && IsAttached(found)) return found;
                var index = new Dictionary<string, BinderItem>(StringComparer.Ordinal);
                foreach (var item in AllItems())
                    if (item.Id != null && !index.ContainsKey(item.Id)) index[item.Id] = item; // le premier rencontré, comme le parcours d'avant
                _byId = index;
                IndexRebuilds++;
                return index.TryGetValue(id, out found) ? found : null;
            }
        }

        /// <summary>L'élément tient-il encore à l'arbre du projet ?</summary>
        private bool IsAttached(BinderItem item)
        {
            var node = item;
            for (var depth = 0; depth < 256; depth++)
            {
                var parent = node.Parent;
                if (parent == null) return Roots.Contains(node);
                if (!parent.Children.Contains(node)) return false;
                node = parent;
            }
            return false;
        }

        /// <summary>Oublie la table (un projet rechargé, des identifiants réattribués en masse).</summary>
        public void ForgetIndex() { lock (_byIdLock) _byId = null; }

        public IEnumerable<BinderItem> AllItems()
        {
            var queue = new Queue<BinderItem>(Roots);
            while (queue.Count > 0)
            {
                var item = queue.Dequeue();
                yield return item;
                foreach (var child in item.Children) queue.Enqueue(child);
            }
        }

        /// <summary>Rebuilds Parent pointers after deserialization.</summary>
        public void RelinkParents()
        {
            foreach (var root in Roots)
            {
                root.Parent = null;
                root.RelinkChildren();
            }
        }
    }
}
