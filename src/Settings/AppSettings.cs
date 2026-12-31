using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Model;

namespace Marabook.Settings
{
    /// <summary>Les modificateurs d'un raccourci, sans System.Windows.Input
    /// (portage Avalonia, P0). La vue traduit ceux de sa plate-forme.</summary>
    [Flags]
    public enum KeyModifiers
    {
        None = 0,
        Control = 1,
        Shift = 2,
        Alt = 4
    }

    /// <summary>An action that can be rebound to a shortcut. The rebinding dialog
    /// itself arrives later; the table is the source of truth from day one
    /// (pattern ported from Mental-o's ParametresGlobaux).</summary>
    public class ActionDefinition
    {
        public string Id, Category, Name, DefaultGesture;

        public ActionDefinition(string id, string category, string name, string defaultGesture)
        {
            Id = id;
            Category = category;
            Name = name;
            DefaultGesture = defaultGesture;
        }
    }

    /// <summary>Application-wide settings, shared by all projects
    /// (%APPDATA%\Marabook\settings.json).</summary>
    public static class AppSettings
    {
        public static readonly ActionDefinition[] Actions =
        {
            new ActionDefinition("new", "Fichier", "Nouveau projet", null), // plus de Ctrl+N d'office (21/11, Rémi) : un faux mouvement coûtait trop cher
            new ActionDefinition("open", "Fichier", "Ouvrir", "Ctrl+O"),
            new ActionDefinition("save", "Fichier", "Enregistrer", "Ctrl+S"),
            new ActionDefinition("save-as", "Fichier", "Enregistrer sous", "Ctrl+Shift+S"),
            new ActionDefinition("undo", "Édition", "Annuler", "Ctrl+Z"),
            new ActionDefinition("redo", "Édition", "Rétablir", "Ctrl+Y"),
            // Ctrl+T est passé aux onglets (1.1.0, 28/10, Rémi) : « Nouvel
            // écrit » garde son T, avec Alt — un raccourci personnalisé
            // enregistré prime toujours.
            new ActionDefinition("new-text", "Pile", "Nouvel écrit", "Ctrl+Alt+T"),
            // Les ONGLETS (1.1.0) : Ctrl+T ouvre l'Accueil dans un onglet neuf,
            // Ctrl+W ferme l'actif (⌘W reste au système sur macOS : la croix
            // de l'onglet, ou un autre raccourci), PageDown/PageUp circulent.
            new ActionDefinition("new-tab", "Onglets", "Nouvel onglet", "Ctrl+T"),
            new ActionDefinition("close-tab", "Onglets", "Fermer l'onglet", "Ctrl+W"),
            new ActionDefinition("split-view", "Affichage", "Vue scindée", null), // 21/11
            new ActionDefinition("next-tab", "Onglets", "Onglet suivant", "Ctrl+PageDown"),
            new ActionDefinition("previous-tab", "Onglets", "Onglet précédent", "Ctrl+PageUp"),
            new ActionDefinition("new-folder", "Pile", "Nouveau dossier", "Ctrl+Shift+T"),
            new ActionDefinition("new-book", "Pile", "Nouveau livre", null),
            // Plus de F2 d'office (29/10, Rémi) : la touche est aux fiches
            // (Généalogie), F4 au mode wiki (F1 jusqu'au 26/11 : il servira à l'aide) — un geste personnalisé reste possible.
            new ActionDefinition("rename", "Pile", "Renommer", null),
            new ActionDefinition("delete", "Pile", "Supprimer vers la corbeille", "Delete"),
            new ActionDefinition("empty-trash", "Pile", "Vider la corbeille", null),
            new ActionDefinition("find", "Édition", "Rechercher dans l'écrit", "Ctrl+F"),
            new ActionDefinition("project-search", "Édition", "Rechercher dans le projet", "Ctrl+Shift+F"),
            // La palette « Ouvrir par le nom » (1.1.0, 29/10, Rémi) : une barre
            // au milieu de l'écran qui cherche les éléments de la Pile par
            // leur nom seul, et s'efface au clic ailleurs ou sur un résultat.
            new ActionDefinition("quick-open", "Édition", "Ouvrir par le nom", "Ctrl+OemComma"),
            new ActionDefinition("search-next", "Édition", "Occurrence suivante", "F3"),
            new ActionDefinition("search-previous", "Édition", "Occurrence précédente", "Shift+F3"),
            new ActionDefinition("versions-panel", "Édition", "Versions de l'écrit", "Ctrl+Shift+H"),
            new ActionDefinition("conjugator", "Édition", "Conjugueur", null), // 20/11
            new ActionDefinition("add-annotation", "Édition", "Annoter la sélection", null), // 02/12 : sans raccourci d'office
            new ActionDefinition("read-aloud", "Édition", "Lire à voix haute", null), // 21/11
            new ActionDefinition("new-sheet", "Pile", "Nouvelle fiche", "Ctrl+Shift+K"),
            new ActionDefinition("import-media", "Pile", "Importer dans Recherche", null),
            new ActionDefinition("insert-link", "Format", "Lien vers une fiche", "Ctrl+K"),
            new ActionDefinition("insert-time-link", "Format", "Lien vers la temporalité", "Ctrl+Oem8"), // Ctrl+! (1.2.0)
            new ActionDefinition("templates", "Format", "Modèles de fiches", null),
            new ActionDefinition("import-docs", "Fichier", "Importer des documents", null),
            new ActionDefinition("import-scrivener", "Fichier", "Importer un projet Scrivener", null),
            // La refonte de l'export (2.0.0, 18/11, Rémi) : Ctrl+E ouvre le
            // gestionnaire, Ctrl+Maj+E fait l'export rapide en Word ; « Compiler
            // les écrits » n'existe plus.
            new ActionDefinition("export-manager", "Fichier", "Gestionnaire d'export", "Ctrl+E"),
            new ActionDefinition("export-quick-docx", "Fichier", "Export rapide DOCX", "Ctrl+Shift+E"),
            new ActionDefinition("export-item", "Fichier", "Exporter l'écrit sélectionné (gestionnaire)", null),
            new ActionDefinition("export-pdf", "Fichier", "Export rapide PDF", null),
            new ActionDefinition("styles", "Format", "Gérer les styles", null),
            new ActionDefinition("insert-footnote", "Format", "Note de bas de page", "Ctrl+Shift+N"),
            new ActionDefinition("insert-image", "Format", "Insérer une image", null),
            new ActionDefinition("insert-rule", "Format", "Ligne horizontale", null),
            new ActionDefinition("insert-separator", "Format", "Séparateur de scène", null),
            new ActionDefinition("page-break", "Mise en page", "Saut de page", "Ctrl+Return"),
            new ActionDefinition("help", "Aide", "Aide de la page", "F1"), // la sainte touche (21/12, Rémi)
            new ActionDefinition("preferences", "Fichier", "Préférences de l'application", "F12"), // F12 d'office (29/10, Rémi)
            new ActionDefinition("print-preview", "Prépresse", "Aperçu des pages", "Ctrl+Alt+P"), // le ruban (onglet Prépresse, ex-Composition, 29/10), plus le menu (22/09)
            new ActionDefinition("print", "Fichier", "Imprimer", "Ctrl+P"),
            new ActionDefinition("export-epub", "Fichier", "Export rapide EPUB", null),
            new ActionDefinition("session-goal", "Écriture", "Lancer un sprint", null),
            new ActionDefinition("toggle-binder", "Affichage", "Afficher la Pile", "Ctrl+D1"),
            new ActionDefinition("toggle-inspector", "Affichage", "Afficher l'inspecteur", "Ctrl+D2"),
            new ActionDefinition("dark-theme", "Affichage", "Thème sombre", "Ctrl+Shift+L"),
            new ActionDefinition("toggle-rulers", "Affichage", "Règles", "Ctrl+R"),
            // L'éditeur (22/09) : les gestes de la surface composée, jusque-là
            // câblés (Ctrl+B/I/U), et des fonctions sans raccourci auxquelles
            // on peut en donner un. Résolus par EditorActionFor à la frappe.
            new ActionDefinition("bold", EditorCategory, "Gras", "Ctrl+B"),
            new ActionDefinition("italic", EditorCategory, "Italique", "Ctrl+I"),
            new ActionDefinition("underline", EditorCategory, "Souligné", "Ctrl+U"),
            new ActionDefinition("strike", EditorCategory, "Barré", null),
            new ActionDefinition("align-left", EditorCategory, "Aligner à gauche", null),
            new ActionDefinition("align-center", EditorCategory, "Centrer", null),
            new ActionDefinition("align-right", EditorCategory, "Aligner à droite", null),
            new ActionDefinition("align-justify", EditorCategory, "Justifier", null),
            new ActionDefinition("list-bullets", EditorCategory, "Liste à puces", null),
            new ActionDefinition("list-numbers", EditorCategory, "Liste numérotée", null),
            new ActionDefinition("list-indent", EditorCategory, "Liste : niveau suivant", "Tab"), // sous-puces (15/10, 1.0.6)
            new ActionDefinition("list-outdent", EditorCategory, "Liste : niveau précédent", "Shift+Tab"),
            new ActionDefinition("check-box", EditorCategory, "Case à cocher", null),
            new ActionDefinition("indent-add", EditorCategory, "Ajouter un décalage", null),
            new ActionDefinition("indent-remove", EditorCategory, "Retirer le décalage", null),
            new ActionDefinition("middle-dot", EditorCategory, "Point médian", null),
            new ActionDefinition("formatting-marks", EditorCategory, "Caractères d'impression", null),
            new ActionDefinition("loose-lines", EditorCategory, "Lignes lâches", "Ctrl+L"), // afficher / masquer (09/10)
        };

        /// <summary>La catégorie des actions que la surface composée résout
        /// elle-même (plus le saut de page, de « Mise en page »).</summary>
        public const string EditorCategory = "Éditeur";

        /// <summary>L'action de l'éditeur que cette touche déclenche, selon
        /// les raccourcis personnalisés puis les défauts — null si aucune.
        /// Les modificateurs doivent correspondre exactement (Ctrl+B ne
        /// répond pas à Ctrl+Maj+B).</summary>
        public static string EditorActionFor(string key, KeyModifiers modifiers)
        {
            if (string.IsNullOrEmpty(key) || SameKey(key, "None")) return null;
            modifiers &= KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt;
            foreach (var action in Actions)
            {
                if (action.Category != EditorCategory && action.Id != "page-break") continue;
                string wanted;
                KeyModifiers wantedModifiers;
                if (!ParseGesture(Gesture(action.Id), out wanted, out wantedModifiers)) continue;
                if (SameKey(wanted, key) && wantedModifiers == modifiers) return action.Id;
            }
            return null;
        }

        /// <summary>Deux noms de touche désignent-ils la même touche ? Les
        /// noms sont ceux de l'énumération Key de WPF (Avalonia reprend les
        /// mêmes), sans la casse ; les doublons de l'énumération (Return et
        /// Enter, Prior et PageUp…) sont réconciliés ici, là où Enum.Parse
        /// le faisait par la valeur.</summary>
        public static bool SameKey(string a, string b)
        {
            return string.Equals(CanonicalKey(a), CanonicalKey(b), StringComparison.OrdinalIgnoreCase);
        }

        private static readonly Dictionary<string, string> KeyAliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Enter", "Return" }, { "CapsLock", "Capital" }, { "PageUp", "Prior" },
                { "PageDown", "Next" }, { "PrintScreen", "Snapshot" }, { "Esc", "Escape" },
                { "Backspace", "Back" }, { "Del", "Delete" }, { "Ins", "Insert" },
                { "OemSemicolon", "Oem1" }, { "OemQuestion", "Oem2" }, { "OemTilde", "Oem3" },
                { "OemOpenBrackets", "Oem4" }, { "OemPipe", "Oem5" }, { "OemCloseBrackets", "Oem6" },
                { "OemQuotes", "Oem7" }, { "OemBackslash", "Oem102" }
            };

        private static string CanonicalKey(string name)
        {
            if (name == null) return "";
            name = name.Trim();
            string canonical;
            return KeyAliases.TryGetValue(name, out canonical) ? canonical : name;
        }

        public static Dictionary<string, string> Shortcuts = new Dictionary<string, string>();
        public static bool DarkTheme;
        public static bool BinderVisible = true;
        // La colonne de droite (batch 39) : UN champ, quatre panneaux qui
        // s'excluent — voir RightPanel.cs. L'inspecteur est le défaut d'un
        // settings.json neuf ; les anciennes clés inspectorVisible,
        // correctionPanel, searchPanel, versionsPanel sont migrées à la
        // lecture et ne sont plus écrites.
        public static RightPanel RightPanel = RightPanel.Inspector;
        // Le rail VERROUILLÉ (hotfix 1.0.3-a) : la colonne de droite ne
        // s'ouvre ni ne se replie plus d'elle-même (fiche cliquée, panneau
        // indisponible à la navigation) — ouvert ou fermé, c'est à la main.
        public static bool RailLocked;
        public static double BinderWidth = 260;
        public static double InspectorWidth = 260; // = BinderWidth à l'ouverture (b43)
        public static double PinnedWidth = 325;    // l'épinglé au rail : 1,25 × la Pile par défaut (14/09)
        public static double Zoom = 100; // page zoom, percent (50–300)
        public static bool ShowFormattingMarks; // ¶ printing characters
        public static bool ShowRulers;          // règles cm (Ctrl+R)
        // Les clés compositionMode et classicCompatibility ne sont plus lues :
        // le mode classique (RichTextBox) a été retiré le 13/09.
        public static bool DraftView; // axe d'affichage : Brouillon plutôt que Pages
        public static string AccentColor;    // "#RRGGBB", null = default indigo
        /// <summary>Le skin de l'application (2.0.0, 21/11) : une clé de Model.Skins ; null = « modern ».</summary>
        public static string Skin;
        /// <summary>La seconde couleur de « Gradient Garden » : "#RRGGBB", null = automatique.</summary>
        public static string SkinAccent2;
        /// <summary>Les options des skins « Museum » (24/11) : la couleur de fond ("#RRGGBB", null =
        /// celle du skin) et l'effet verre (0 à 100, -1 = celui du skin).</summary>
        public static string SkinBackground;
        public static int SkinGlass = -1;
        /// <summary>Le flou derrière le verre des skins « Museum » (24/11) : 0 à 24 px, -1 = celui du skin.</summary>
        public static int SkinBlur = -1;
        /// <summary>« Arrondi des angles » (24/11) : ce par quoi le rayon de chaque coin est multiplié — 0 (angles droits) à 2, 1 = le dessin d'origine.</summary>
        public static double CornerScale = 1.0;
        // Les styles globaux (22/09) : la feuille de Préférences › Styles
        // globaux (séparateur de scène compris) et son empreinte — null tant
        // qu'aucun projet ne l'a semée (Settings.GlobalStyles).
        public static Model.StyleSheet GlobalStyles;
        public static string GlobalStylesStamp = "";
        // Préférences › Auteur (22/09) : l'auteur·ice par défaut des documents
        // qui ne sont pas des livres, et les métadonnées générales par défaut.
        /// <summary>Le profil d'utilisation (1.1.0) : « ecrivain », « editeur »,
        /// « cingle », « perso » — null tant que rien n'est choisi (Profiles).</summary>
        public static string Profile;
        /// <summary>Les fonctionnalités décochées du profil « Moi-même » (clés de Profiles.Features).</summary>
        public static HashSet<string> HiddenFeatures = new HashSet<string>();
        /// <summary>Les sections de la Pile que l'utilisateur a laissées repliées (26/12). Null : il n'y a encore
        /// touché à aucune — toute première ouverture, ou réglages d'avant cette clé : « Outils » est alors repliée.
        /// Seul un clic sur le nom d'une section s'y range ; une section dépliée d'office pour montrer une page non.</summary>
        public static List<string> PileCollapsed;

        /// <summary>Les sections repliées au lancement : l'état laissé par l'utilisateur, sinon « Outils ».
        /// Un nom que cette version ne connaît pas est ignoré.</summary>
        public static List<string> PileCollapsedAtStart(IList<string> known)
        {
            var list = new List<string>();
            if (PileCollapsed == null) { if (known.Contains("Outils")) list.Add("Outils"); return list; }
            foreach (var name in PileCollapsed) if (known.Contains(name) && !list.Contains(name)) list.Add(name);
            return list;
        }

        /// <summary>Un clic sur le nom d'une section : son état, replié ou ouvert, se range (les autres gardent le leur).</summary>
        public static void RememberPileSection(string name, bool collapsed, IList<string> known)
        {
            var list = PileCollapsedAtStart(known);
            list.Remove(name);
            if (collapsed) list.Add(name);
            PileCollapsed = list;
        }

        /// <summary>L'Univers est ouvert pour de bon (26/12) : cinq fiches de personnages ont été créées en profil Écrivain·e (UniverseLock).</summary>
        public static bool UniverseUnlocked;
        public static string DefaultAuthor = "";
        public static string DefaultPublisher = "";
        public static string DefaultCollection = "";
        public static bool WhitePaperInDark; // keep white pages under the dark theme
        public static bool StatsExpanded;    // « Statistiques » accordion of the inspector

        /// <summary>Les sections DÉPLIÉES du panneau « Image » du rail (05/12),
        /// par leurs clés séparées de virgules : « Cadre » et « Légende et
        /// description » d'office, le reste se déplie à la demande.</summary>
        public static string ImageFolds = DefaultImageFolds;
        public const string DefaultImageFolds = "frame,texts";

        public static bool ImageFoldOpen(string key)
        {
            foreach (var open in (ImageFolds ?? "").Split(','))
                if (open.Length > 0 && open == key) return true;
            return false;
        }

        public static void SetImageFold(string key, bool open)
        {
            var keys = new List<string>();
            foreach (var kept in (ImageFolds ?? "").Split(','))
                if (kept.Length > 0 && kept != key && !keys.Contains(kept)) keys.Add(kept);
            if (open) keys.Add(key);
            ImageFolds = string.Join(",", keys.ToArray());
        }
        public static bool ShowAnnotations = true; // teintes + bulles de révision
        /// <summary>Le nom sous lequel on rend ses relectures (2.0.0) : demandé à la première
        /// relecture ouverte, proposé aux suivantes.</summary>
        public static string ReviewerName = "";
        /// <summary>Les largeurs des volets de la fenêtre de relecture (écrits à gauche, remarques à droite).</summary>
        public static double ReviewLeftWidth = 240, ReviewRightWidth = 340;
        public static bool ShowLooseLines;         // lignes lâches signalées à l'écran (09/10) — CACHÉES par défaut, opt-in (13/10) : clé « looseLinesVisible », l'ancienne « showLooseLines » (vraie d'office) est ignorée
        public static bool ShowWidowMarks = true;  // les marqueurs de veuves et d'orphelines (Mise en page › Veuves/Orphelines, 29/10) — visibles par défaut ; l'affichage seul, jamais la composition
        public static bool ImageGrid;               // grille de placement des images (0.50.0)
        /// <summary>LIER LES IMAGES INSÉRÉES À LEUR FICHIER (lot E, 07/12) : éteint d'office. Allumé, une image
        /// insérée dans un écrit depuis un fichier retient son chemin — Marabook voit quand il change.</summary>
        public static bool LinkImages;
        // Les [[liens]] du texte (18/09) : marques visibles et texte du lien
        // en évidence, ou marques masquées (défaut). Jamais persisté : chaque
        // session repart cachée, l'insertion d'un lien les montre.
        public static bool ShowLinks;
        public static bool LoadedFromFile; // vrai quand Load a lu un fichier (la sonde distingue un défaut d'un choix enregistré)
        public static bool CalculatorPinned;     // le Calculateur de dates tient un onglet du rail (14/11) — à la demande par défaut
        // La bibliothèque des fiches (21/11) : en liste compacte plutôt qu'en tuiles, et le tri
        // retenu PAR CATÉGORIE (clé = id de la catégorie d'ensemble ; "" = le tri d'office).
        // Les forces du Graphe relationnel (21/11) : 1 = d'office.
        public static double GraphSpacing = 1, GraphRepulsion = 1, GraphGravity = 1;
        public static GraphForces GraphForcesNow { get { return new GraphForces { Spacing = GraphSpacing, Repulsion = GraphRepulsion, Gravity = GraphGravity }.Clean(); } }
        public static bool LibraryList;
        // LE TABLEAU (outliner, 21/11) : montré à la place des cartes ; une ligne par scène.
        public static bool OutlinerShown;
        public static bool OutlinerScenes = true;
        public static Dictionary<string, int> LibrarySorts = new Dictionary<string, int>();
        public const int LibrarySortsKept = 200;

        public static int LibrarySortFor(string categoryId)
        {
            int index;
            if (categoryId != null && LibrarySorts.TryGetValue(categoryId, out index)) return index;
            return LibrarySorts.TryGetValue("", out index) ? index : 0;
        }

        public static void RememberLibrarySort(string categoryId, int index)
        {
            if (index < 0) return;
            if (LibrarySorts.Count >= LibrarySortsKept && !LibrarySorts.ContainsKey(categoryId ?? "")) return;
            LibrarySorts[categoryId ?? ""] = index;
        }
        public static bool LexiconPinned = true; // le panneau Lexique tient un onglet du rail (18/09) — épinglé par défaut (1.0.5-a)
        public static bool ProofEnabled = true; // vérification continue (Révision)
        public static int SnapshotCap = 20;        // instantanés gardés par item (b38, 5–100)
        // Les ONGLETS de la zone centrale (1.1.0, 28/10) : actifs par défaut,
        // au plus dix ouverts — plafond réglable entre WorkTabs.MinLimit et
        // MaxLimit (Préférences › Général › Onglets). Clés « tabsEnabled », « maxTabs ».
        public static bool TabsEnabled = true;
        public static int MaxTabs = Model.WorkTabs.DefaultLimit;
        // Les COPIES HORODATÉES du projet (1.1.0, 30/10) — Préférences › Général ›
        // Sauvegardes : à chaque enregistrement, une copie datée si la
        // dernière est plus vieille que l'intervalle ; cinq gardées, dans le
        // dossier de données de Marabook. Clés « backupsEnabled », « backupInterval ».
        public static bool BackupsEnabled = true;
        public static int BackupIntervalMinutes = Persistence.BackupPolicy.DefaultIntervalMinutes;

        /// <summary>La politique des copies, telle que réglée.</summary>
        public static Persistence.BackupPolicy BackupPolicy()
        {
            return new Persistence.BackupPolicy
            {
                Enabled = BackupsEnabled,
                IntervalMinutes = Persistence.BackupPolicy.ClampInterval(BackupIntervalMinutes)
            };
        }
        public static bool DailySnapshot = true;   // capture à la première modification du jour (b38)
        // L'auto-sélecteur de mot (0.50.0) : un cliquer-glisser qui déborde
        // du mot de départ sélectionne des mots entiers, façon Word.
        public static bool AutoSelectWord = true;
        // Glisser-déposer de la sélection de texte dans l'éditeur (1.0.3) :
        // tirer une sélection la déplace là où le caret de dépôt se pose.
        public static bool TextDragDrop = true;
        // La vitesse du défilement à la molette (0.50.0) : un multiplicateur
        // du pas de Windows, 0,25 à 3 — Préférences › Général (« Personnalisation » jusqu'à la 1.0.5).
        public static double ScrollSpeed = 1;
        // Les animations de l'interface (14/10, 1.0.6) — Préférences › Général :
        // l'entrée des tuiles, la glissade de la Pile et celle de la colonne de
        // droite. Décochée, tout se pose d'un coup.
        public static bool Animations = true;
        /// <summary>Le dernier onglet visité des Préférences (son titre) : elles rouvrent dessus (26/11).</summary>
        public static string PreferencesTab;
        /// <summary>Les réglages de chaque carte (lot 13, 16/11, Rémi : « que le logiciel se souvienne des
        /// outils et réglages de la carte entre les visites ») : par identifiant de carte, ce qui n'est pas
        /// le contenu du projet — l'outil en main, les filtres, le ciel, la vue. Les plus anciennes s'effacent.</summary>
        public static Dictionary<string, Dictionary<string, object>> MapStates = new Dictionary<string, Dictionary<string, object>>();
        public static List<string> MapStateOrder = new List<string>();
        public const int MapStatesKept = 120;

        public static void RememberMapState(string id, Dictionary<string, object> state)
        {
            if (string.IsNullOrEmpty(id) || state == null) return;
            MapStates[id] = state;
            MapStateOrder.Remove(id);
            MapStateOrder.Add(id);
            while (MapStateOrder.Count > MapStatesKept) { MapStates.Remove(MapStateOrder[0]); MapStateOrder.RemoveAt(0); }
        }
        public static bool SoundsEnabled = true; // les trois sons (succès, enregistrement, rapport d'erreur) — 1.1.0, 31/10
        /// <summary>« Augmenter le contraste » (Préférences › Accessibilité, 22/11) : encres, filets et accent renforcés.</summary>
        public static bool HighContrast;
        // Les autres réglages d'accessibilité (22/11, Rémi) — TOUS éteints d'office.
        /// <summary>Le zoom de toute l'interface : 1 (d'office) à 2.</summary>
        public static double UiZoom = 1.0;
        public const double UiZoomMin = 1.0, UiZoomMax = 2.0;
        /// <summary>Un cadre épais autour de ce qui a le clavier, quand on navigue au clavier.</summary>
        public static bool FocusVisible;
        /// <summary>Le texte de l'éditeur dit à un lecteur d'écran (annonces au fil du curseur).</summary>
        public static bool ScreenReader;
        /// <summary>Vert, orange et rouge « de sens » remplacés par des teintes que les daltoniens distinguent, doublées d'un signe.</summary>
        public static bool ColorBlindSafe;
        /// <summary>La police de l'interface, parmi celles du système ; null = celle de Marabook (ou du skin).</summary>
        public static string UiFont;
        /// <summary>Le curseur de l'éditeur, plus épais.</summary>
        /// <summary>« Lire à voix haute » dans le clic droit du texte (30/11,
        /// Rémi) : éteint d'office — l'entrée du menu Édition reste.</summary>
        public static bool ReadAloudInMenu;
        public static bool ThickCaret;
        /// <summary>Le curseur de l'éditeur ne clignote pas.</summary>
        public static bool SteadyCaret;
        /// <summary>Les liens du texte (fiches, dates) soulignés à l'écran, en plus de leur couleur.</summary>
        public static bool UnderlineLinks;

        public static double ClampZoom(double zoom)
        {
            if (double.IsNaN(zoom) || zoom < UiZoomMin) return UiZoomMin;
            if (zoom > UiZoomMax) return UiZoomMax;
            return Math.Round(zoom * 20) / 20; // par pas de 5 %
        }
        /// <summary>Les « Liens utiles » ajoutés par l'auteur dans WGYC (Atelier, 22/11) : { titre, adresse }.</summary>
        public static List<string[]> UsefulLinks = new List<string[]>();
        // Les derniers caractères spéciaux insérés (tiroir du ruban, 0.50.0).
        public static List<string> RecentSpecialChars = new List<string>();

        public static void NoteSpecialChar(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            RecentSpecialChars.Remove(text);
            RecentSpecialChars.Insert(0, text);
            while (RecentSpecialChars.Count > 12) RecentSpecialChars.RemoveAt(RecentSpecialChars.Count - 1);
            Save();
        }
        // La grammaire (batch 29) : interrupteur maître de Grammalecte, et
        // les choix d'options de l'utilisateur PAR-DESSUS la politique de
        // recouvrement du lot C (clé = nom d'option Grammalecte). Une entrée
        // absente = le défaut Marabook s'applique.
        //
        // 2.2.0, lot 1 : toutes ces options vivent désormais dans UN objet, le PROFIL DE CORRECTION
        // (Correction.ProofProfile). Les noms d'avant restent, comme des lectures du profil en vigueur —
        // celui du projet ouvert s'il a le sien, sinon celui de l'application : il n'y a plus qu'une source.
        /// <summary>Le profil de correction de l'application : celui que suit un projet sans profil.</summary>
        public static Correction.ProofProfile AppCorrection = DefaultCorrection();
        /// <summary>Le profil du projet ouvert, ou null : posé par la fenêtre à l'ouverture d'un projet.</summary>
        public static Correction.ProofProfile ProjectCorrection;
        /// <summary>Les profils enregistrés par l'auteur (« Enregistrer sous… »).</summary>
        public static List<Correction.ProofProfile> CorrectionProfiles = new List<Correction.ProofProfile>();
        /// <summary>Le profil EN VIGUEUR.</summary>
        public static Correction.ProofProfile EffectiveCorrection { get { return ProjectCorrection ?? AppCorrection; } }

        /// <summary>Les réglages d'office : ceux d'avant la 2.2, tels quels (orthographe, grammaire, familier
        /// et néologismes allumés ; typographie et style à la demande).</summary>
        public static Correction.ProofProfile DefaultCorrection()
        {
            return Correction.ProofProfile.FromLegacy(true, true, false, false, true, true, true, true, true, true, 100, null, null);
        }

        private static void SetFamily(Correction.ProofFamily family, bool on, Correction.ProofLevel level)
        {
            var profile = EffectiveCorrection;
            if (!on) profile.SetLevel(family, Correction.ProofLevel.None);
            else if (profile.Level(family) == Correction.ProofLevel.None) profile.SetLevel(family, level);
        }

        private static void SetFamiliarSub(string sub, bool on)
        {
            var profile = EffectiveCorrection;
            profile.SetOff(sub, !on);
            var any = !profile.IsOff(Correction.ProofProfile.SubFamiliar) || !profile.IsOff(Correction.ProofProfile.SubNeologisms);
            SetFamily(Correction.ProofFamily.Familiar, any, Correction.ProofLevel.Style);
        }

        public static bool GrammarEnabled
        {
            get { return EffectiveCorrection.GrammarOn; }
            set { SetFamily(Correction.ProofFamily.Grammar, value, Correction.ProofLevel.Fault); }
        }
        // Options du correcteur (batch 33) : ce qu'il RELÈVE — orthographe et
        // grammaire actives par défaut, typographie et style à la demande.
        public static bool SpellEnabled
        {
            get { return EffectiveCorrection.SpellingOn; }
            set { SetFamily(Correction.ProofFamily.Spelling, value, Correction.ProofLevel.Fault); }
        }
        // Le familier et les néologismes (1.0.5) : deux catégories en indice,
        // actives par défaut — le familier a son vérificateur, les
        // néologismes sont une lecture de l'orthographe (un mot inconnu bien
        // formé n'est plus une faute ; coupé, il rougit comme avant).
        public static bool FamiliarEnabled
        {
            get { return EffectiveCorrection.FamiliarOn; }
            set { SetFamiliarSub(Correction.ProofProfile.SubFamiliar, value); }
        }
        public static bool NeologismsEnabled
        {
            get { return EffectiveCorrection.NeologismsOn; }
            set { SetFamiliarSub(Correction.ProofProfile.SubNeologisms, value); }
        }
        public static bool TypographyEnabled
        {
            get { return EffectiveCorrection.TypographyOn; }
            set { SetFamily(Correction.ProofFamily.Typography, value, Correction.ProofLevel.Verify); }
        }
        public static bool StyleEnabled
        {
            get { return EffectiveCorrection.StyleOn; }
            set { SetFamily(Correction.ProofFamily.StyleMarks, value, Correction.ProofLevel.Style); }
        }
        // L'étage style (batch 44) : sous l'interrupteur Style, ce qu'il
        // relève — répétitions (les nôtres), adverbes en -ment et verbes
        // ternes (le dictionnaire morphologique de Grammalecte) ; la liste
        // des verbes ternes appartient à l'auteur.
        public static bool StyleRepetitions
        {
            get { return !EffectiveCorrection.IsOff(Correction.ProofProfile.SubRepetitions); }
            set { EffectiveCorrection.SetOff(Correction.ProofProfile.SubRepetitions, !value); }
        }
        public static bool StyleAdverbs
        {
            get { return !EffectiveCorrection.IsOff(Correction.ProofProfile.SubAdverbs); }
            set { EffectiveCorrection.SetOff(Correction.ProofProfile.SubAdverbs, !value); }
        }
        public static bool StyleDullVerbs
        {
            get { return !EffectiveCorrection.IsOff(Correction.ProofProfile.SubDullVerbs); }
            set { EffectiveCorrection.SetOff(Correction.ProofProfile.SubDullVerbs, !value); }
        }
        public static List<string> DullVerbs
        {
            get { return EffectiveCorrection.DullVerbs; }
            set { EffectiveCorrection.DullVerbs = value ?? new List<string>(Correction.Grammalecte.StyleChecker.DefaultDullVerbs); }
        }
        // b45 : les verbes de dialogue (incises), le rayon des répétitions
        // (en mots), et la typographie À LA FRAPPE — ses propres règles,
        // à côté de celles de la passe.
        public static bool StyleDialogue
        {
            get { return !EffectiveCorrection.IsOff(Correction.ProofProfile.SubDialogueVerbs); }
            set { EffectiveCorrection.SetOff(Correction.ProofProfile.SubDialogueVerbs, !value); }
        }
        public static int RepetitionRadius
        {
            get { return EffectiveCorrection.RepetitionRadius; }
            set { EffectiveCorrection.RepetitionRadius = Correction.ProofProfile.ClampRadius(value); }
        }
        public static bool TypographyLiveEnabled = true;
        // La majuscule automatique en début de phrase (24/10, 1.0.6) : la
        // lettre d'un mot tapé en tête de phrase prend sa capitale (accents
        // compris) ; Ctrl+Z la refuse. Vrai par défaut ("autoCapitalize").
        public static bool AutoCapitalize = true;
        public static Correction.TypographyOptions TypographyLive = DefaultLiveTypography();

        /// <summary>Les règles retenues à la frappe par défaut : tout sauf
        /// les espaces (un second espace, un espace en fin de ligne : on ne
        /// l'efface pas sous les doigts) et les majuscules à accentuer (un
        /// signalement, pas une correction).</summary>
        public static Correction.TypographyOptions DefaultLiveTypography()
        {
            var live = new Correction.TypographyOptions();
            live.Spaces = false;
            live.FlagCapitals = false;
            return live;
        }
        // La passe typographique (batch 34, port de Typonanny) : préréglage et règles.
        public static Correction.TypographyOptions Typography = new Correction.TypographyOptions();
        public static Dictionary<string, bool> GrammarOptions
        {
            get { return EffectiveCorrection.GrammarOptions; }
            set { EffectiveCorrection.GrammarOptions = value ?? new Dictionary<string, bool>(); }
        }
        // Mots ignorés par les correcteurs sur TOUS les projets (« ignorer
        // partout ») — le pendant global de Project.ProofIgnored.
        public static List<string> ProofIgnored = new List<string>();
        // Dictionnaire personnel GLOBAL : mots enseignés pour tous les
        // projets — le pendant de Project.LearnedWords.
        public static List<Model.LexiconEntry> Lexicon = new List<Model.LexiconEntry>();
        public static List<string> RecentFiles = new List<string>(); // last 5 .plot files
        /// <summary>La signature de chaque projet récent, par chemin (1.1.1) :
        /// de quoi reconnaître le fichier quand l'auteur relie un projet
        /// introuvable (ProjectSignature).</summary>
        public static Dictionary<string, Model.ProjectSignature> RecentSignatures = new Dictionary<string, Model.ProjectSignature>(StringComparer.OrdinalIgnoreCase);

        public static void RememberSignature(string path, Model.Project project)
        {
            if (string.IsNullOrEmpty(path) || project == null) return;
            RecentSignatures[path] = Model.ProjectSignature.Of(project);
        }

        /// <summary>La signature retenue pour un chemin ; vide sans rien de retenu.</summary>
        public static Model.ProjectSignature SignatureOf(string path)
        {
            Model.ProjectSignature signature;
            return path != null && RecentSignatures.TryGetValue(path, out signature) && signature != null ? signature : new Model.ProjectSignature();
        }

        private static bool SamePath(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Retire un projet des récents (1.1.1 : la croix d'une tuile introuvable).</summary>
        public static void RemoveRecentFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            RecentFiles.RemoveAll(delegate(string existing) { return SamePath(existing, path); });
            RecentSignatures.Remove(path);
        }

        /// <summary>Remplace le chemin d'un récent par son nouvel emplacement,
        /// à la même place, la signature suivant (1.1.1).</summary>
        public static void RelinkRecentFile(string oldPath, string newPath)
        {
            if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath)) return;
            var signature = SignatureOf(oldPath);
            var index = RecentFiles.FindIndex(delegate(string existing) { return SamePath(existing, oldPath); });
            RecentFiles.RemoveAll(delegate(string existing) { return SamePath(existing, oldPath) || SamePath(existing, newPath); });
            if (index < 0) index = 0;
            RecentFiles.Insert(Math.Min(index, RecentFiles.Count), newPath);
            RecentSignatures.Remove(oldPath);
            RecentSignatures[newPath] = signature;
        }
        // Les dernières polices employées (0.50.0) : la tête de liste du
        // sélecteur de police, 5 au plus, la plus récente d'abord.
        public static List<string> RecentFonts = new List<string>();

        // Le catalogue de polices (0.50.0) : les FAVORITES (un doublon en tête
        // de chaque sélecteur) et les EXCLUES (retirées des sélecteurs) —
        // réglages de l'utilisateur, conservés entre les projets.
        public static List<string> FavoriteFonts = new List<string>();
        public static List<string> ExcludedFonts = new List<string>();

        /// <summary>Les remplacements de polices MANQUANTES (07/10) : famille
        /// demandée (absente de cette machine) → famille installée qui la
        /// remplace partout où elle est demandée (composition, PDF,
        /// impression). Réglage de la machine, pas du projet : la police
        /// manque ICI, le .plot ne change pas. Clés sans casse.</summary>
        public static Dictionary<string, string> FontSubstitutions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // LA PILE DÉPLIÉE, PAR PROJET (1.1.0, 31/10, Rémi : « 3 km de fiches à
        // chaque ouverture ») : pour chaque projet (son chemin), les ids des
        // nœuds ouverts — ce qui est replié le reste d'une session à l'autre.
        // Trente projets au plus, les plus anciens tombent ; jamais dans le
        // .plot (ne salit pas le projet, propre à cette machine).
        public static Dictionary<string, List<string>> BinderExpanded = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private const int BinderExpandedLimit = 30;

        public static void RememberBinderExpanded(string projectPath, IEnumerable<string> expandedIds)
        {
            if (string.IsNullOrEmpty(projectPath)) return;
            if (!BinderExpanded.ContainsKey(projectPath) && BinderExpanded.Count >= BinderExpandedLimit)
            {
                string oldest = null;
                foreach (var key in BinderExpanded.Keys) { oldest = key; break; }
                if (oldest != null) BinderExpanded.Remove(oldest);
            }
            BinderExpanded[projectPath] = new List<string>(expandedIds);
        }

        /// <summary>La famille à employer pour ce nom : son remplacement s'il
        /// en a un, sinon lui-même.</summary>
        public static string SubstituteFont(string family)
        {
            string replacement;
            if (family != null && FontSubstitutions.TryGetValue(family.Trim(), out replacement) && !string.IsNullOrEmpty(replacement))
                return replacement;
            return family;
        }

        /// <summary>Favorites ou exclusions changées : les sélecteurs se rebâtissent.</summary>
        public static event Action FontPrefsChanged;

        private static bool ContainsFont(List<string> list, string name)
        {
            foreach (var existing in list)
                if (string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsFavoriteFont(string name) { return name != null && ContainsFont(FavoriteFonts, name); }
        public static bool IsExcludedFont(string name) { return name != null && ContainsFont(ExcludedFonts, name); }

        /// <summary>Ajoute ou retire une police des favorites ; rend le nouvel état.</summary>
        public static bool ToggleFavoriteFont(string name)
        {
            return ToggleFont(FavoriteFonts, name);
        }

        /// <summary>Exclut ou réintègre une police ; rend le nouvel état (exclue ?).</summary>
        public static bool ToggleExcludedFont(string name)
        {
            return ToggleFont(ExcludedFonts, name);
        }

        private static bool ToggleFont(List<string> list, string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var present = ContainsFont(list, name);
            if (present)
                list.RemoveAll(delegate(string existing) { return string.Equals(existing, name, StringComparison.OrdinalIgnoreCase); });
            else list.Add(name);
            Save();
            var handler = FontPrefsChanged;
            if (handler != null) handler();
            return !present;
        }

        public static void NoteRecentFont(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            RecentFonts.RemoveAll(delegate(string existing)
            {
                return string.Equals(existing, name, StringComparison.OrdinalIgnoreCase);
            });
            RecentFonts.Insert(0, name);
            while (RecentFonts.Count > 5) RecentFonts.RemoveAt(RecentFonts.Count - 1);
            Save();
        }
        // Les succès (12/09/2026) : GLOBAUX à l'utilisateur, id → date
        // d'obtention « yyyy-MM-dd HH:mm » ; plus les compteurs que le projet
        // ne porte pas (suppressions, jours d'usage consécutifs).
        public static Dictionary<string, string> Achievements = new Dictionary<string, string>();
        /// <summary>LE SÉSAME dit (25/11/2026) : tous les skins — et, à terme, tout ce qui se débloque hors
        /// succès — sont ouverts. Ce n'est pas un succès : « Réinitialiser les succès » n'y touche pas.</summary>
        public static bool EverythingUnlocked;
        /// <summary>Vrai tant que ce skin est verrouillé pour l'auteur.</summary>
        public static bool SkinLocked(string id) { return Model.Skins.Locked(id, Achievements.Keys, EverythingUnlocked); }
        public static int PermanentlyDeleted; // corbeille vidée, descendants compris
        public static string UsageLastDay; // "yyyy-MM-dd"
        public static int UsageStreak;
        public static int WordsAtMaxZoom;  // mots écrits à 300 %
        public static int WordsInCalm;     // mots écrits en mode calme
        // Écrits vierges : id → premier jour vu vierge (« Page blanche »).
        public static Dictionary<string, string> BlankSince = new Dictionary<string, string>();

        /// <summary>L'état d'origine des succès (Aide › Réinitialiser les
        /// succès, 22/09) : la liste vidée, et les compteurs qui n'existent
        /// que pour eux remis à zéro. L'appelant enregistre.</summary>
        public static void ResetAchievements()
        {
            Achievements.Clear();
            PermanentlyDeleted = 0;
            UsageLastDay = null;
            UsageStreak = 0;
            WordsAtMaxZoom = 0;
            WordsInCalm = 0;
            BlankSince.Clear();
        }

        /// <summary>À chaque lancement : prolonge la série de jours d'usage
        /// consécutifs, ou la fait repartir de un.</summary>
        public static void NoteUsage(DateTime now)
        {
            var today = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var yesterday = now.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (UsageLastDay == today) return;
            UsageStreak = UsageLastDay == yesterday ? UsageStreak + 1 : 1;
            UsageLastDay = today;
        }

        public static void AddRecentFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            RecentFiles.RemoveAll(delegate(string existing)
            {
                return string.Equals(existing, path, StringComparison.OrdinalIgnoreCase);
            });
            RecentFiles.Insert(0, path);
            while (RecentFiles.Count > 5)
                RecentFiles.RemoveAt(RecentFiles.Count - 1);
        }

        /// <summary>Une liste de noms de polices du fichier (sans doublon ni vide).</summary>
        private static List<string> ReadFontList(Dictionary<string, object> root, string key)
        {
            var result = new List<string>();
            var list = Json.AsList(Json.Field(root, key));
            if (list == null) return result;
            foreach (var entry in list)
            {
                var name = Json.AsString(entry);
                if (!string.IsNullOrEmpty(name) && !ContainsFont(result, name)) result.Add(name);
            }
            return result;
        }

        /// <summary>Les tests : un autre fichier que celui de l'utilisateur.</summary>
        public static string PathOverride;

        /// <summary>Ce que le lancement doit dire une fois : réglages repris
        /// de la copie de secours, ou illisibles et mis de côté.</summary>
        public static string LoadNotice = "";

        /// <summary>Le dossier des réglages (26/10) : un module à code y range les siens ; suit --settings.</summary>
        public static string SettingsFolder() { return Path.GetDirectoryName(SettingsPath()); }

        private static string SettingsPath()
        {
            if (!string.IsNullOrEmpty(PathOverride)) return PathOverride;
            return Path.Combine(Platform.Current.DataFolder, "settings.json");
        }

        public static ActionDefinition Definition(string id)
        {
            foreach (var action in Actions)
                if (action.Id == id) return action;
            return null;
        }

        /// <summary>The effective gesture of an action: customized, else default.</summary>
        public static string Gesture(string id)
        {
            string gesture;
            if (Shortcuts.TryGetValue(id, out gesture)) return gesture;
            var definition = Definition(id);
            return definition == null ? null : definition.DefaultGesture;
        }

        /// <summary>Les défauts de l'auteur, recopiés vers le modèle (qui ne
        /// lit jamais les réglages).</summary>
        public static void PublishDefaults()
        {
            Model.Defaults.Author = DefaultAuthor ?? "";
            Model.Defaults.Publisher = DefaultPublisher ?? "";
            Model.Defaults.Collection = DefaultCollection ?? "";
        }

        /// <summary>Lit settings.json ; s'il est illisible (écriture coupée,
        /// disque plein), la copie de secours .bak ; si tout échoue, le fichier
        /// fautif est mis de côté (.corrompu-date) plutôt qu'écrasé par des
        /// défauts à la prochaine sauvegarde (revue 22/09).</summary>
        public static void Load()
        {
            LoadNotice = "";
            var path = SettingsPath();
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return;
            if (TryLoad(path)) return;
            if (TryLoad(path + ".bak"))
            {
                LoadNotice = "Le fichier des réglages était illisible : les réglages ont été repris de sa copie de secours (dernier enregistrement précédent).";
                return;
            }
            if (File.Exists(path))
            {
                var aside = path + ".corrompu-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
                try { File.Move(path, aside); } catch { }
                LoadNotice = "Le fichier des réglages était illisible et sa copie de secours aussi : ils ont été mis de côté (" + Path.GetFileName(aside) + ") et les réglages repartent des défauts. Dictionnaire personnel global, raccourcis et succès sont à retrouver dans ce fichier.";
            }
        }

        private static bool TryLoad(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                var root = Json.AsObject(Json.Parse(File.ReadAllText(path, Encoding.UTF8)));
                if (root == null) return false;

                var shortcuts = Json.AsObject(Json.Field(root, "shortcuts"));
                if (shortcuts != null)
                {
                    Shortcuts = new Dictionary<string, string>();
                    foreach (var kv in shortcuts)
                        if (kv.Value is string) Shortcuts[kv.Key] = (string)kv.Value;
                    // « Compiler les écrits » n'existe plus (refonte de l'export, 18/11) : son raccourci personnalisé non plus.
                    Shortcuts.Remove("compile");
                }
                DarkTheme =Json.AsBool(Json.Field(root, "darkTheme"), false);
                BinderVisible = Json.AsBool(Json.Field(root, "binderVisible"), true);
                RailLocked = Json.AsBool(Json.Field(root, "railLocked"), false);
                var rightPanel = Json.AsString(Json.Field(root, "rightPanel"));
                RightPanel = rightPanel != null
                    ? RightPanels.Parse(rightPanel)
                    : RightPanels.Migrate(
                        Json.AsBool(Json.Field(root, "inspectorVisible"), true),
                        Json.AsBool(Json.Field(root, "correctionPanel"), false),
                        Json.AsBool(Json.Field(root, "searchPanel"), false),
                        Json.AsBool(Json.Field(root, "versionsPanel"), false));
                BinderWidth = Json.AsDouble(Json.Field(root, "binderWidth"), 260);
                // La colonne de droite a sa largeur à elle (30/09) : celle que
                // l'utilisateur a réglée, persistée — la Pile par défaut.
                InspectorWidth = Json.AsDouble(Json.Field(root, "inspectorWidth"), BinderWidth);
                if (InspectorWidth < 120) InspectorWidth = BinderWidth;
                PinnedWidth = Json.AsDouble(Json.Field(root, "pinnedWidth"), BinderWidth * 1.25);
                if (PinnedWidth < 200) PinnedWidth = BinderWidth * 1.25;
                Zoom = Json.AsDouble(Json.Field(root, "zoom"), 100);
                if (Zoom < 50) Zoom = 50;
                if (Zoom > 300) Zoom = 300;
                ShowFormattingMarks = Json.AsBool(Json.Field(root, "formattingMarks"), false);
                ShowRulers = Json.AsBool(Json.Field(root, "rulers"), false);
                DraftView = Json.AsBool(Json.Field(root, "draftView"), false);
                AccentColor = Json.AsString(Json.Field(root, "accentColor"));
                Skin = Json.AsString(Json.Field(root, "skin"));
                if (Skin != null && Model.Skins.Normalize(Skin) == Model.Skins.Modern) Skin = null;
                SkinAccent2 = Json.AsString(Json.Field(root, "skinAccent2"));
                if (!Model.Skins.IsHex(SkinAccent2)) SkinAccent2 = null;
                SkinBackground = Json.AsString(Json.Field(root, "skinBackground"));
                if (!Model.Skins.IsHex(SkinBackground)) SkinBackground = null;
                SkinGlass = Json.AsInt(Json.Field(root, "skinGlass"), -1);
                if (SkinGlass < 0 || SkinGlass > 100) SkinGlass = -1;
                SkinBlur = Json.AsInt(Json.Field(root, "skinBlur"), -1);
                if (SkinBlur < 0 || SkinBlur > 24) SkinBlur = -1;
                CornerScale = Json.AsDouble(Json.Field(root, "cornerScale"), 1.0);
                if (double.IsNaN(CornerScale) || CornerScale < 0 || CornerScale > 2) CornerScale = 1.0;
                var globalStyles = Json.Field(root, "globalStyles");
                GlobalStyles = globalStyles != null ? Persistence.PlotFile.ReadStylesNode(globalStyles) : null;
                if (GlobalStyles != null) GlobalStyles.EnsureFootnoteStyle(); // réglages d'avant la 0.50.0
                GlobalStylesStamp = Json.AsString(Json.Field(root, "globalStylesStamp")) ?? "";
                var profile = Json.AsString(Json.Field(root, "profile"));
                Profile = profile != null && Profiles.Find(profile) != null ? profile : null;
                Profiles.LoadHidden(Json.AsStringList(Json.Field(root, "hiddenFeatures")));
                UniverseUnlocked = Json.AsBool(Json.Field(root, "universeUnlocked"), false);
                PileCollapsed = Json.Field(root, "pileCollapsed") == null ? null : Json.AsStringList(Json.Field(root, "pileCollapsed")) ?? new List<string>();
                DefaultAuthor = Json.AsString(Json.Field(root, "defaultAuthor")) ?? "";
                DefaultPublisher = Json.AsString(Json.Field(root, "defaultPublisher")) ?? "";
                DefaultCollection = Json.AsString(Json.Field(root, "defaultCollection")) ?? "";
                PublishDefaults();
                WhitePaperInDark = Json.AsBool(Json.Field(root, "whitePaperInDark"), false);
                StatsExpanded = Json.AsBool(Json.Field(root, "statsExpanded"), false);
                ImageFolds = Json.AsString(Json.Field(root, "imageFolds")) ?? DefaultImageFolds;
                ShowAnnotations = Json.AsBool(Json.Field(root, "showAnnotations"), true);
                ReviewerName = Json.AsString(Json.Field(root, "reviewerName")) ?? "";
                ReviewLeftWidth = Json.AsDouble(Json.Field(root, "reviewLeftWidth"), 240);
                ReviewRightWidth = Json.AsDouble(Json.Field(root, "reviewRightWidth"), 340);
                ShowLooseLines = Json.AsBool(Json.Field(root, "looseLinesVisible"), false);
                ShowWidowMarks = Json.AsBool(Json.Field(root, "widowMarksVisible"), true);
                Animations = Json.AsBool(Json.Field(root, "animations"), true);
                PreferencesTab = Json.AsString(Json.Field(root, "preferencesTab"));
                MapStates = new Dictionary<string, Dictionary<string, object>>();
                MapStateOrder = new List<string>();
                var mapStates = Json.AsList(Json.Field(root, "mapStates"));
                if (mapStates != null)
                    foreach (var entry in mapStates)
                    {
                        var state = Json.AsObject(entry);
                        var mapId = state == null ? null : Json.AsString(Json.Field(state, "id"));
                        if (string.IsNullOrEmpty(mapId) || MapStates.ContainsKey(mapId)) continue;
                        MapStates[mapId] = state;
                        MapStateOrder.Add(mapId);
                    }
                SoundsEnabled = Json.AsBool(Json.Field(root, "sounds"), true);
                HighContrast = Json.AsBool(Json.Field(root, "highContrast"), false);
                UiZoom = ClampZoom(Json.AsDouble(Json.Field(root, "uiZoom"), 1.0));
                FocusVisible = Json.AsBool(Json.Field(root, "focusVisible"), false);
                ScreenReader = Json.AsBool(Json.Field(root, "screenReader"), false);
                ColorBlindSafe = Json.AsBool(Json.Field(root, "colorBlindSafe"), false);
                UiFont = Json.AsString(Json.Field(root, "uiFont"));
                if (string.IsNullOrWhiteSpace(UiFont)) UiFont = null;
                ThickCaret = Json.AsBool(Json.Field(root, "thickCaret"), false);
                ReadAloudInMenu = Json.AsBool(Json.Field(root, "readAloudInMenu"), false);
                SteadyCaret = Json.AsBool(Json.Field(root, "steadyCaret"), false);
                UnderlineLinks = Json.AsBool(Json.Field(root, "underlineLinks"), false);
                Model.ColorPalette.FromJson(Json.Field(root, "palette"), Json.Field(root, "paletteDismissed"));
                UsefulLinks = new List<string[]>();
                var usefulLinks = Json.AsList(Json.Field(root, "usefulLinks"));
                if (usefulLinks != null)
                    foreach (var link in usefulLinks)
                    {
                        var linkTitle = Json.AsString(Json.Field(link, "title"));
                        var linkUrl = Json.AsString(Json.Field(link, "url"));
                        if (!string.IsNullOrWhiteSpace(linkTitle) && !string.IsNullOrWhiteSpace(linkUrl)) UsefulLinks.Add(new[] { linkTitle.Trim(), linkUrl.Trim() });
                    }
                ImageGrid = Json.AsBool(Json.Field(root, "imageGrid"), false);
                LinkImages = Json.AsBool(Json.Field(root, "linkImages"), false);
                LexiconPinned = Json.AsBool(Json.Field(root, "lexiconPinned"), true);
                CalculatorPinned = Json.AsBool(Json.Field(root, "calculatorPinned"), false);
                LibraryList = Json.AsBool(Json.Field(root, "libraryList"), false);
                OutlinerShown = Json.AsBool(Json.Field(root, "outlinerShown"), false);
                OutlinerScenes = Json.AsBool(Json.Field(root, "outlinerScenes"), true);
                GraphSpacing = GraphForces.Clamp(Json.AsDouble(Json.Field(root, "graphSpacing"), 1));
                GraphRepulsion = GraphForces.Clamp(Json.AsDouble(Json.Field(root, "graphRepulsion"), 1));
                GraphGravity = GraphForces.Clamp(Json.AsDouble(Json.Field(root, "graphGravity"), 1));
                LibrarySorts = new Dictionary<string, int>();
                var librarySorts = Json.AsObject(Json.Field(root, "librarySorts"));
                if (librarySorts != null)
                    foreach (var pair in librarySorts)
                    {
                        var sortIndex = (int)Json.AsDouble(pair.Value, 0);
                        if (sortIndex >= 0 && sortIndex < 16 && LibrarySorts.Count < LibrarySortsKept) LibrarySorts[pair.Key] = sortIndex;
                    }
                LoadedFromFile = true;
                ProofEnabled = Json.AsBool(Json.Field(root, "proofEnabled"), true);
                SnapshotCap = (int)Json.AsDouble(Json.Field(root, "snapshotCap"), 20);
                if (SnapshotCap < 5) SnapshotCap = 5;
                if (SnapshotCap > 100) SnapshotCap = 100;
                TabsEnabled = Json.AsBool(Json.Field(root, "tabsEnabled"), true);
                MaxTabs = Model.WorkTabs.Clamp((int)Json.AsDouble(Json.Field(root, "maxTabs"), Model.WorkTabs.DefaultLimit));
                BackupsEnabled = Json.AsBool(Json.Field(root, "backupsEnabled"), true);
                BackupIntervalMinutes = Persistence.BackupPolicy.ClampInterval((int)Json.AsDouble(Json.Field(root, "backupInterval"), Persistence.BackupPolicy.DefaultIntervalMinutes));
                DailySnapshot = Json.AsBool(Json.Field(root, "dailySnapshot"), true);
                AutoSelectWord = Json.AsBool(Json.Field(root, "autoSelectWord"), true);
                TextDragDrop = Json.AsBool(Json.Field(root, "textDragDrop"), true);
                ScrollSpeed = Json.AsDouble(Json.Field(root, "scrollSpeed"), 1);
                if (ScrollSpeed < 0.25 || ScrollSpeed > 3) ScrollSpeed = 1;
                var specials = Json.AsList(Json.Field(root, "recentSpecialChars"));
                if (specials != null)
                {
                    RecentSpecialChars = new List<string>();
                    foreach (var entry in specials)
                    {
                        var text = Json.AsString(entry);
                        if (!string.IsNullOrEmpty(text) && RecentSpecialChars.Count < 12) RecentSpecialChars.Add(text);
                    }
                }
                // 2.2.0 : les clés d'avant se lisent d'abord, dans un profil neuf (la REPRISE — rien ne se rallume,
                // rien ne s'éteint) ; puis le profil enregistré, s'il existe, l'emporte.
                ProjectCorrection = null;
                AppCorrection = DefaultCorrection();
                GrammarEnabled = Json.AsBool(Json.Field(root, "grammarEnabled"), true);
                SpellEnabled = Json.AsBool(Json.Field(root, "spellEnabled"), true);
                FamiliarEnabled = Json.AsBool(Json.Field(root, "familiarEnabled"), true);
                NeologismsEnabled = Json.AsBool(Json.Field(root, "neologismsEnabled"), true);
                TypographyEnabled = Json.AsBool(Json.Field(root, "typographyEnabled"), false);
                StyleEnabled = Json.AsBool(Json.Field(root, "styleEnabled"), false);
                StyleRepetitions = Json.AsBool(Json.Field(root, "styleRepetitions"), true);
                StyleAdverbs = Json.AsBool(Json.Field(root, "styleAdverbs"), true);
                StyleDullVerbs = Json.AsBool(Json.Field(root, "styleDullVerbs"), true);
                // Repliés en minuscules : le pont compare les lemmes tels
                // quels, un « Être » tapé à la main ne relèverait rien.
                var dullVerbs = Correction.Grammalecte.StyleChecker.ParseDullVerbs(
                    string.Join(",", Json.AsStringList(Json.Field(root, "dullVerbs")).ToArray()));
                if (dullVerbs.Count > 0) DullVerbs = dullVerbs;
                Typography = Correction.TypographyOptions.FromJson(Json.AsObject(Json.Field(root, "typography")));
                StyleDialogue = Json.AsBool(Json.Field(root, "styleDialogue"), true);
                // La clé d'avant la 2.2, dans l'ancienne unité (mots retenus) : convertie. Le profil de
                // correction, s'il est enregistré, l'emporte plus bas.
                RepetitionRadius = Correction.ProofProfile.ConvertRadius((int)Json.AsDouble(Json.Field(root, "repetitionRadius"), 100));
                TypographyLiveEnabled = Json.AsBool(Json.Field(root, "typographyLiveEnabled"), true);
                AutoCapitalize = Json.AsBool(Json.Field(root, "autoCapitalize"), true);
                var live = Json.AsObject(Json.Field(root, "typographyLive"));
                TypographyLive = live == null ? DefaultLiveTypography() : Correction.TypographyOptions.FromJson(live);
                var grammarOptions = Json.AsObject(Json.Field(root, "grammarOptions"));
                if (grammarOptions != null)
                {
                    GrammarOptions = new Dictionary<string, bool>();
                    foreach (var pair in grammarOptions)
                        if (pair.Value is bool)
                            GrammarOptions[pair.Key] = (bool)pair.Value;
                }
                var savedCorrection = Correction.ProofProfile.FromJson(Json.Field(root, "correctionProfile"));
                if (savedCorrection != null) AppCorrection = savedCorrection;
                CorrectionProfiles = new List<Correction.ProofProfile>();
                var savedProfiles = Json.AsList(Json.Field(root, "correctionProfiles"));
                if (savedProfiles != null)
                    foreach (var entry in savedProfiles)
                    {
                        var savedProfile = Correction.ProofProfile.FromJson(entry);
                        if (savedProfile != null) CorrectionProfiles.Add(savedProfile);
                    }
                var proofIgnored = Json.AsList(Json.Field(root, "proofIgnored"));
                if (proofIgnored != null)
                {
                    ProofIgnored = new List<string>();
                    foreach (var entry in proofIgnored)
                        if (entry is string) ProofIgnored.Add((string)entry);
                }
                Lexicon = Model.LexiconEntry.FromJsonList(Json.AsList(Json.Field(root, "lexicon")));
                var learnedWords = Json.AsList(Json.Field(root, "learnedWords"));
                if (learnedWords != null) // réglages d'avant le batch 33
                {
                    var words = new List<string>();
                    foreach (var entry in learnedWords)
                        if (entry is string) words.Add((string)entry);
                    Model.LexiconEntry.MergeWords(Lexicon, words);
                }
                var recentFonts = Json.AsList(Json.Field(root, "recentFonts")); // 0.50.0
                if (recentFonts != null)
                {
                    RecentFonts = new List<string>();
                    foreach (var entry in recentFonts)
                    {
                        var name = Json.AsString(entry);
                        if (!string.IsNullOrEmpty(name) && RecentFonts.Count < 5) RecentFonts.Add(name);
                    }
                }
                FavoriteFonts = ReadFontList(root, "favoriteFonts"); // 0.50.0, catalogue de polices
                ExcludedFonts = ReadFontList(root, "excludedFonts");
                BinderExpanded = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                var expanded = Json.AsObject(Json.Field(root, "binderExpanded")); // 1.1.0 (31/10)
                if (expanded != null)
                    foreach (var kv in expanded)
                    {
                        var ids = Json.AsList(kv.Value);
                        if (ids == null || string.IsNullOrEmpty(kv.Key)) continue;
                        var list = new List<string>();
                        foreach (var id in ids) if (id is string && ((string)id).Length > 0) list.Add((string)id);
                        BinderExpanded[kv.Key] = list;
                    }
                FontSubstitutions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var substitutions = Json.AsObject(Json.Field(root, "fontSubstitutions"));
                if (substitutions != null)
                    foreach (var kv in substitutions)
                        if (kv.Value is string && !string.IsNullOrEmpty(kv.Key)) FontSubstitutions[kv.Key] = (string)kv.Value;
                var recents = Json.AsList(Json.Field(root, "recentFiles"));
                if (recents != null)
                {
                    RecentFiles = new List<string>();
                    foreach (var entry in recents)
                        if (entry is string) RecentFiles.Add((string)entry);
                }
                RecentSignatures = new Dictionary<string, Model.ProjectSignature>(StringComparer.OrdinalIgnoreCase);
                var signatures = Json.AsObject(Json.Field(root, "recentSignatures"));
                if (signatures != null)
                    foreach (var pair in signatures)
                        if (!string.IsNullOrEmpty(pair.Key)) RecentSignatures[pair.Key] = Model.ProjectSignature.FromJson(pair.Value);
                var achievements = Json.AsObject(Json.Field(root, "achievements"));
                if (achievements != null)
                {
                    Achievements = new Dictionary<string, string>();
                    foreach (var pair in achievements)
                    {
                        if (!(pair.Value is string)) continue;
                        string renamed; // la première liste du 12/09 avait d'autres ids
                        var id = Model.Achievements.RenamedIds.TryGetValue(pair.Key, out renamed) ? renamed : pair.Key;
                        Achievements[id] = (string)pair.Value;
                    }
                    // L'ancien « complexe-de-dieu » valait pour deux succès (01/12/2026) : sans le nom
                    // d'auteur du secret, c'est le classique qui avait été gagné — « Doppelgänger ».
                    string godDate;
                    if (Achievements.TryGetValue(Model.Achievements.GodComplex, out godDate) && !Model.Achievements.IsGodName(DefaultAuthor))
                    {
                        Achievements.Remove(Model.Achievements.GodComplex);
                        Achievements[Model.Achievements.Doppelganger] = godDate;
                    }
                }
                EverythingUnlocked = Json.AsBool(Json.Field(root, "everythingUnlocked"), false);
                PermanentlyDeleted = (int)Json.AsDouble(Json.Field(root, "permanentlyDeleted"), 0);
                UsageLastDay = Json.AsString(Json.Field(root, "usageLastDay"));
                UsageStreak = (int)Json.AsDouble(Json.Field(root, "usageStreak"), 0);
                WordsAtMaxZoom = (int)Json.AsDouble(Json.Field(root, "wordsAtMaxZoom"), 0);
                WordsInCalm = (int)Json.AsDouble(Json.Field(root, "wordsInCalm"), 0);
                var blank = Json.AsObject(Json.Field(root, "blankSince"));
                if (blank != null)
                {
                    BlankSince = new Dictionary<string, string>();
                    foreach (var pair in blank)
                        if (pair.Value is string) BlankSince[pair.Key] = (string)pair.Value;
                }
                return true;
            }
            catch { return false; }
        }

        public static void Save()
        {
            try
            {
                var root = new Dictionary<string, object>();
                root["shortcuts"] = new Dictionary<string, object>(ToObjectDict(Shortcuts));
                root["darkTheme"] = DarkTheme;
                root["binderVisible"] = BinderVisible;
                root["railLocked"] = RailLocked;
                root["rightPanel"] = RightPanels.Name(RightPanel);
                root["binderWidth"] = BinderWidth;
                root["inspectorWidth"] = InspectorWidth;
                root["pinnedWidth"] = PinnedWidth;
                root["zoom"] = Zoom;
                root["formattingMarks"] = ShowFormattingMarks;
                root["rulers"] = ShowRulers;
                root["draftView"] = DraftView;
                if (AccentColor != null) root["accentColor"] = AccentColor;
                if (Skin != null) root["skin"] = Skin;
                if (SkinAccent2 != null) root["skinAccent2"] = SkinAccent2;
                if (SkinBackground != null) root["skinBackground"] = SkinBackground;
                if (SkinGlass >= 0) root["skinGlass"] = SkinGlass;
                if (SkinBlur >= 0) root["skinBlur"] = SkinBlur;
                if (Math.Abs(CornerScale - 1.0) > 0.001) root["cornerScale"] = CornerScale;
                if (GlobalStyles != null) root["globalStyles"] = Persistence.PlotFile.BuildStyles(GlobalStyles);
                if (GlobalStylesStamp.Length > 0) root["globalStylesStamp"] = GlobalStylesStamp;
                if (Profile != null) root["profile"] = Profile;
                if (UniverseUnlocked) root["universeUnlocked"] = true;
                if (PileCollapsed != null) root["pileCollapsed"] = new List<object>(PileCollapsed.ToArray()); // même vide : « tout ouvert » est un état laissé
                if (HiddenFeatures.Count > 0) root["hiddenFeatures"] = new List<object>(new List<string>(HiddenFeatures).ToArray());
                if (DefaultAuthor.Length > 0) root["defaultAuthor"] = DefaultAuthor;
                if (DefaultPublisher.Length > 0) root["defaultPublisher"] = DefaultPublisher;
                if (DefaultCollection.Length > 0) root["defaultCollection"] = DefaultCollection;
                PublishDefaults();
                root["whitePaperInDark"] = WhitePaperInDark;
                root["statsExpanded"] = StatsExpanded;
                root["imageFolds"] = ImageFolds ?? "";
                root["showAnnotations"] = ShowAnnotations;
                if (!string.IsNullOrEmpty(ReviewerName)) root["reviewerName"] = ReviewerName;
                root["reviewLeftWidth"] = ReviewLeftWidth;
                root["reviewRightWidth"] = ReviewRightWidth;
                root["looseLinesVisible"] = ShowLooseLines;
                root["widowMarksVisible"] = ShowWidowMarks;
                root["animations"] = Animations;
                if (!string.IsNullOrEmpty(PreferencesTab)) root["preferencesTab"] = PreferencesTab;
                if (MapStateOrder.Count > 0)
                {
                    var mapStates = new List<object>();
                    foreach (var mapId in MapStateOrder)
                    {
                        Dictionary<string, object> state;
                        if (!MapStates.TryGetValue(mapId, out state)) continue;
                        state["id"] = mapId;
                        mapStates.Add(state);
                    }
                    root["mapStates"] = mapStates;
                }
                root["sounds"] = SoundsEnabled;
                if (HighContrast) root["highContrast"] = true;
                if (UiZoom > 1.001) root["uiZoom"] = UiZoom;
                if (FocusVisible) root["focusVisible"] = true;
                if (ScreenReader) root["screenReader"] = true;
                if (ColorBlindSafe) root["colorBlindSafe"] = true;
                if (UiFont != null) root["uiFont"] = UiFont;
                if (ThickCaret) root["thickCaret"] = true;
                if (ReadAloudInMenu) root["readAloudInMenu"] = true;
                if (SteadyCaret) root["steadyCaret"] = true;
                if (UnderlineLinks) root["underlineLinks"] = true;
                if (Model.ColorPalette.Custom.Count > 0) root["palette"] = Model.ColorPalette.ToJson();
                if (Model.ColorPalette.Dismissed.Count > 0) root["paletteDismissed"] = new List<object>(new List<string>(Model.ColorPalette.Dismissed).ToArray());
                if (UsefulLinks.Count > 0)
                {
                    var usefulLinks = new List<object>();
                    foreach (var link in UsefulLinks) usefulLinks.Add(new Dictionary<string, object> { { "title", link[0] }, { "url", link[1] } });
                    root["usefulLinks"] = usefulLinks;
                }
                root["imageGrid"] = ImageGrid;
                if (LinkImages) root["linkImages"] = true;
                root["lexiconPinned"] = LexiconPinned;
                if (CalculatorPinned) root["calculatorPinned"] = true;
                if (LibraryList) root["libraryList"] = true;
                if (OutlinerShown) root["outlinerShown"] = true;
                if (!OutlinerScenes) root["outlinerScenes"] = false;
                if (!GraphForcesNow.IsDefault) { root["graphSpacing"] = GraphSpacing; root["graphRepulsion"] = GraphRepulsion; root["graphGravity"] = GraphGravity; }
                if (LibrarySorts.Count > 0)
                {
                    var librarySorts = new Dictionary<string, object>();
                    foreach (var pair in LibrarySorts) librarySorts[pair.Key] = pair.Value;
                    root["librarySorts"] = librarySorts;
                }
                root["proofEnabled"] = ProofEnabled;
                root["snapshotCap"] = SnapshotCap;
                root["tabsEnabled"] = TabsEnabled;
                root["maxTabs"] = MaxTabs;
                root["backupsEnabled"] = BackupsEnabled;
                root["backupInterval"] = BackupIntervalMinutes;
                root["dailySnapshot"] = DailySnapshot;
                root["autoSelectWord"] = AutoSelectWord;
                root["textDragDrop"] = TextDragDrop;
                if (Math.Abs(ScrollSpeed - 1) > 0.001) root["scrollSpeed"] = ScrollSpeed;
                if (RecentSpecialChars.Count > 0) root["recentSpecialChars"] = new List<object>(RecentSpecialChars.ToArray());
                // Le profil de correction (2.2.0) — et, en MIROIR, les clés d'avant : une 2.1.1 relancée sur ces
                // réglages retrouve ses options. Toujours le profil de l'APPLICATION, jamais celui d'un projet.
                var correction = AppCorrection;
                root["correctionProfile"] = correction.ToJson();
                if (CorrectionProfiles.Count > 0)
                {
                    var saved = new List<object>();
                    foreach (var savedProfile in CorrectionProfiles) saved.Add(savedProfile.ToJson());
                    root["correctionProfiles"] = saved;
                }
                root["grammarEnabled"] = correction.GrammarOn;
                root["spellEnabled"] = correction.SpellingOn;
                root["familiarEnabled"] = correction.FamiliarOn;
                root["neologismsEnabled"] = correction.NeologismsOn;
                root["typographyEnabled"] = correction.TypographyOn;
                root["styleEnabled"] = correction.StyleOn;
                root["styleRepetitions"] = !correction.IsOff(Correction.ProofProfile.SubRepetitions);
                root["styleAdverbs"] = !correction.IsOff(Correction.ProofProfile.SubAdverbs);
                root["styleDullVerbs"] = !correction.IsOff(Correction.ProofProfile.SubDullVerbs);
                root["dullVerbs"] = new List<object>(correction.DullVerbs.ToArray());
                root["typography"] = Typography.ToJson();
                root["styleDialogue"] = !correction.IsOff(Correction.ProofProfile.SubDialogueVerbs);
                root["repetitionRadius"] = Correction.ProofProfile.LegacyRadius(correction.RepetitionRadius);
                root["typographyLiveEnabled"] = TypographyLiveEnabled;
                root["autoCapitalize"] = AutoCapitalize;
                root["typographyLive"] = TypographyLive.ToJson();
                if (correction.GrammarOptions.Count > 0)
                {
                    var grammarOptions = new Dictionary<string, object>();
                    foreach (var pair in correction.GrammarOptions)
                        grammarOptions[pair.Key] = pair.Value;
                    root["grammarOptions"] = grammarOptions;
                }
                if (ProofIgnored.Count > 0)
                    root["proofIgnored"] = new List<object>(ProofIgnored.ToArray());
                if (Lexicon.Count > 0)
                    root["lexicon"] = Model.LexiconEntry.ToJsonList(Lexicon);
                root["recentFiles"] = new List<object>(RecentFiles.ToArray());
                var recentSignatures = new Dictionary<string, object>();
                foreach (var recent in RecentFiles)
                {
                    Model.ProjectSignature signature;
                    if (RecentSignatures.TryGetValue(recent, out signature) && signature != null && !signature.IsEmpty) recentSignatures[recent] = signature.ToJson();
                }
                if (recentSignatures.Count > 0) root["recentSignatures"] = recentSignatures;
                if (RecentFonts.Count > 0) root["recentFonts"] = new List<object>(RecentFonts.ToArray());
                if (FavoriteFonts.Count > 0) root["favoriteFonts"] = new List<object>(FavoriteFonts.ToArray());
                if (ExcludedFonts.Count > 0) root["excludedFonts"] = new List<object>(ExcludedFonts.ToArray());
                if (FontSubstitutions.Count > 0) root["fontSubstitutions"] = new Dictionary<string, object>(ToObjectDict(FontSubstitutions));
                if (BinderExpanded.Count > 0)
                {
                    var expanded = new Dictionary<string, object>();
                    foreach (var kv in BinderExpanded) expanded[kv.Key] = new List<object>(kv.Value.ToArray());
                    root["binderExpanded"] = expanded;
                }
                if (Achievements.Count > 0)
                    root["achievements"] = new Dictionary<string, object>(ToObjectDict(Achievements));
                if (EverythingUnlocked) root["everythingUnlocked"] = true;
                if (PermanentlyDeleted > 0) root["permanentlyDeleted"] = PermanentlyDeleted;
                if (UsageLastDay != null) root["usageLastDay"] = UsageLastDay;
                if (UsageStreak > 0) root["usageStreak"] = UsageStreak;
                if (WordsAtMaxZoom > 0) root["wordsAtMaxZoom"] = WordsAtMaxZoom;
                if (WordsInCalm > 0) root["wordsInCalm"] = WordsInCalm;
                if (BlankSince.Count > 0)
                    root["blankSince"] = new Dictionary<string, object>(ToObjectDict(BlankSince));
                // Fichier temporaire puis bascule : une coupure en pleine
                // écriture laisse l'ancien fichier intact, et le précédent
                // devient .bak (revue 22/09).
                var path = SettingsPath();
                var temp = path + ".tmp";
                File.WriteAllText(temp, Json.Write(root), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
            }
            catch { }
        }

        private static Dictionary<string, object> ToObjectDict(Dictionary<string, string> source)
        {
            var result = new Dictionary<string, object>();
            foreach (var kv in source) result[kv.Key] = kv.Value;
            return result;
        }

        // ------------------------------------------------------- gestures

        /// <summary>Les raccourcis s'affichent à la manière de macOS (02/10) :
        /// « Ctrl » des réglages y est la touche Commande, rendue « ⌘ », avec
        /// « ⇧ » et « ⌥ », sans « + » (« ⇧⌘S »). Posé par la vue au démarrage ;
        /// le format ENREGISTRÉ reste « Ctrl+Shift+S » sur les trois systèmes.</summary>
        public static bool MacKeys;

        /// <summary>Invariant storage ("Ctrl+Shift+G") to French display ("Ctrl+Maj+G"),
        /// or macOS display ("⇧⌘G") when MacKeys is set.</summary>
        public static string DisplayGesture(string gesture)
        {
            if (string.IsNullOrEmpty(gesture)) return "";
            if (MacKeys) return DisplayMacGesture(gesture);
            var parts = gesture.Split('+');
            for (var i = 0; i < parts.Length; i++)
            {
                var p = parts[i];
                if (p == "Shift") parts[i] = "Maj";
                else if (p == "Delete") parts[i] = "Suppr";
                else if (p == "Return") parts[i] = "Entrée";
                else if (p == "Add") parts[i] = "+ (pavé)";
                else if (p == "Subtract") parts[i] = "- (pavé)";
                else if (p == "OemPlus") parts[i] = "=";
                else if (p == "OemMinus") parts[i] = "-";
                else if (p == "OemComma") parts[i] = ",";
                else if (p == "OemPeriod") parts[i] = ".";
                else if (p == "Oem8") parts[i] = "!";
                else if (p.Length == 2 && p[0] == 'D' && char.IsDigit(p[1])) parts[i] = p[1].ToString();
            }
            return string.Join("+", parts);
        }

        /// <summary>« Ctrl+Shift+G » → « ⇧⌘G » : les modificateurs dans l'ordre
        /// de macOS (⌥ ⇧ ⌘), collés à la touche, qui garde ses noms français.</summary>
        private static string DisplayMacGesture(string gesture)
        {
            bool alt = false, shift = false, command = false;
            var key = "";
            foreach (var raw in gesture.Split('+'))
            {
                var p = raw.Trim();
                if (p == "Alt") alt = true;
                else if (p == "Shift" || p == "Maj") shift = true;
                else if (p == "Ctrl") command = true;
                else if (p == "Delete") key = "Suppr";
                else if (p == "Return") key = "Entrée";
                else if (p == "Add") key = "+ (pavé)";
                else if (p == "Subtract") key = "- (pavé)";
                else if (p == "OemPlus") key = "=";
                else if (p == "OemMinus") key = "-";
                else if (p == "OemComma") key = ",";
                else if (p == "OemPeriod") key = ".";
                else if (p == "Oem8") key = "!";
                else if (p.Length == 2 && p[0] == 'D' && char.IsDigit(p[1])) key = p[1].ToString();
                else if (p.Length > 0) key = p;
            }
            return (alt ? "⌥" : "") + (shift ? "⇧" : "") + (command ? "⌘" : "") + key;
        }

        /// <summary>« Ctrl+Shift+G » → la touche (le nom WPF, tel quel) et ses
        /// modificateurs. La validité du nom de touche est l'affaire de la
        /// vue (MainWindow.TryKey) : le cœur ne connaît pas l'énumération.</summary>
        public static bool ParseGesture(string gesture, out string key, out KeyModifiers modifiers)
        {
            key = null;
            modifiers = KeyModifiers.None;
            if (string.IsNullOrEmpty(gesture)) return false;
            var parts = gesture.Split('+');
            foreach (var raw in parts)
            {
                var part = raw.Trim();
                if (part == "Ctrl") modifiers |= KeyModifiers.Control;
                else if (part == "Shift" || part == "Maj") modifiers |= KeyModifiers.Shift;
                else if (part == "Alt") modifiers |= KeyModifiers.Alt;
                else if (part.Length > 0)
                {
                    if (key != null) return false; // deux touches : geste mal formé
                    key = part;
                }
            }
            return key != null && !SameKey(key, "None");
        }
    }
}
