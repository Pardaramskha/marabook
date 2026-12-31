using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Model;

namespace Marabook.Persistence
{
    /// <summary>Reads/writes .plot files: a ZIP archive holding manifest.json
    /// (version, metadata, Binder tree), styles.json (the project style sheet)
    /// and one texts/&lt;id&gt;.json pivot document per text item.
    /// v1 stored plain .txt texts and no styles — still loads forever.
    /// Doctrine inherited from Mental-o's .tea: integer version field, perpetual
    /// backward compatibility, atomic writes with a rolling .bak — and, since
    /// 1.1.0 (30/10), timestamped copies (Backups) and a differential write
    /// (PlotZip + ArchiveIndex: unchanged entries are copied verbatim from the
    /// previous .plot, only what changed is deflated again).</summary>
    public static class PlotFile
    {
        public const string Extension = ".plot";
        public const string OpenFilter = "Projets Marabook (*.plot)|*.plot|Tous les fichiers (*.*)|*.*";
        public const string SaveFilter = "Projet Marabook (*.plot)|*.plot|Tous les fichiers (*.*)|*.*";
        // DOCTRINE DU FORMAT — tout changement de format passe par ici :
        //   1. incrémenter FormatVersion ;
        //   2. documenter ci-dessous ce que la version AJOUTE ;
        //   3. donner un défaut à chaque nouveau champ (rétrocompatibilité
        //      descendante perpétuelle : un vieux .plot se charge toujours) ;
        //   4. ne JAMAIS réutiliser une clé existante pour un autre sens.
        // À l'ouverture, un manifeste de version SUPÉRIEURE passe le projet en
        // lecture seule (Project.ReadOnlyNewerFormat) : le réécrire avec cette
        // version détruirait silencieusement les champs inconnus.
        // v2: pivot + styles; v3: sheets, templates, media;
        // v4: notes, per-item icons, image store, lists, page breaks, page setup;
        // v5: books (metadata + gabarit), per-document page setup;
        // v6: en-têtes/pieds, gabarits de pages, veuves/orphelines débrayées;
        // v7: exceptions de césure du projet (hyphenExceptions);
        // v8: « ne pas corriger » sur les runs (np) + ignorés de correction
        //     du projet (proofIgnored);
        // v9: dictionnaire personnel du projet (learnedWords);
        // v10: règles de correction ignorées du projet (ignoredRules —
        //      « ignorer cette règle » d'un signalement Grammalecte).
        // v11: catégories de fiches (sheets/templates.json : "categories",
        //      chacune {id, name, template}) ; groupe d'affichage des champs
        //      de modèle ("group") ; catégorie d'une fiche ("sheetCategory").
        //      Un .plot d'avant est migré au chargement par
        //      Project.EnsureSheetCategories (défauts + adoption par nom).
        // v12: objectif de chapitres d'un livre (book.chapterGoal, 0 = aucun —
        //      la barre de progression de l'inspecteur).
        // v13: dictionnaire personnel à ENTRÉES (manifeste "lexicon" : {word,
        //      class, gender, plural, feminine, note}) — l'ancienne liste
        //      "learnedWords" est lue et migrée en entrées « autre » ; racine
        //      « Dictionnaire » de la Pile (category "dictionary", créée au
        //      chargement avant la Corbeille par EnsureCategory).
        // v14: fiches — groupe d'un champ libre ("group" d'une entrée "info",
        //      "" = Informations, "Physique" = Apparence) et RELATIONS
        //      ("relations" : {id, kind, target, name}).
        // v15: les PLANS (batch 35) — racine « Plans » (category "plans",
        //      créée au chargement après Fiches), items kind "plan" avec
        //      "plan" : {link, columnWord, columns:[{id, title, text,
        //      entries:[{id, kind, text, color, intensity}]}]}.
        // v16: généalogie (batch 36) — natures de relation personnalisées du
        //      projet (manifeste "relationKinds" : [string]) ; le modèle de
        //      base Personnage d'un .plot d'avant est migré au chargement
        //      (Project.UpgradeCharacterTemplate : « Âge » sous la date de
        //      naissance, apparence Taille/Poids/Peau/Yeux/Traits/
        //      Particularités) — une seule fois, gardé par la version lue.
        // v17: INSTANTANÉS (batch 38) — chaque instantané est SA PROPRE ENTRÉE
        //      snapshots/<itemId>/<id>.json : une ligne de métadonnées JSON
        //      {id, item, date, label, origin, words, fingerprint}, un saut de
        //      ligne, puis le document sérialisé (même forme que texts/) —
        //      jamais dans le manifeste (sinon chaque autosauvegarde
        //      réécrirait l'historique entier). Immuable : le JSON du document
        //      est écrit tel quel. Un .plot d'avant s'ouvre sans instantané ;
        //      un instantané dont l'item n'existe plus à l'ouverture est
        //      abandonné (jamais purgé à la sauvegarde — A1 du batch 38).
        // v18: L'ACCUEIL (batch 41) — "pinned": true sur un item épinglé (clé
        //      omise au défaut, comme "wo") ; manifeste "recents" : au plus
        //      dix {id, date}, le plus récent en tête, alimenté à l'OUVERTURE
        //      d'un item ; une entrée dont l'item n'existe plus est ignorée à
        //      l'affichage et purgée au chargement seulement (doctrine b38).
        //      Racine « Accueil » (category "home"), créée au chargement en
        //      premier, avant Écrits. Un .plot d'avant s'ouvre sans épingle
        //      ni récent.
        // v19: SECTIONS DE FICHE (batch 42) — un modèle porte ses sections
        //      nommées ("sections" : [string], « Informations » = groupe vide
        //      implicite) et son paper Relations ("relations": true, omis
        //      faux). Les groupes « Physique » deviennent « Apparence » et
        //      « Infos » rejoint Informations, sur les champs de modèle comme
        //      sur les infos libres des fiches ; les sections sont dérivées
        //      des groupes présents, Relations n'est gardé que par le
        //      Personnage (SheetDefaults.UpgradeSections, au chargement).
        // v20: BATCH 43 — définition d'une entrée du dictionnaire
        //      ("definition" dans le manifeste "lexicon", omise si vide) ;
        //      édition d'un livre ("book" : genre, audience, themes:[string],
        //      pitch, backCover — omis si vides) ; nom du projet renommable
        //      (manifeste "name" : prime sur le nom du fichier quand présent).
        // v21: BATCH 47 — évolution d'une fiche ("evolution" : [{id, text,
        //      note}], text = id de l'écrit, omis pour une étape libre) ;
        //      élément épinglé sur le côté (manifeste "sidePin" : id, omis
        //      sans épingle — un id mort est ignoré à l'affichage).
        // v22: BATCH 47 bis — NATURES DE CHAMP : "kind" d'un champ de modèle
        //      prend number/date/rating/list/choice/sheet (les valeurs restent
        //      des chaînes), "options" : [string] pour un « choice » ; "kind"
        //      et "options" sur une info libre ; RADAR d'un modèle ("radar" :
        //      {max, axes:[{id, name}]}, omis si désactivé) et valeurs d'une
        //      fiche ("radar" : {axeId: entier}, omis si vide).
        // v23: BATCH 48 — objectifs et temps : échéance et objectif de taille
        //      d'un livre ("book" : deadline « yyyy-MM-dd », sizeGoal, sizeUnit
        //      "words"|"chars" — omis aux défauts) ; sprints du journal
        //      ("journal" : "sprints" : [{d, m, e, w, g}]).
        // v24: décalage d'un paragraphe ("indent" : retrait gauche uniforme en
        //      px, omis quand le style décide ; 0 = tout au bord de la marge).
        // v25: 21/09 — décalage de la première ligne seule ("firstIndent" : sa
        //      position depuis la marge en px, omis quand elle suit le bloc ou
        //      l'alinéa du style) ; SECTIONS EXTRAS d'un modèle de fiche :
        //      "tracking" : {on, scope:[ids d'écrits/groupes/livres]} (le suivi
        //      des noms, désactivé par défaut, amplitude vide = tous les
        //      écrits) et "evolution" : true (la section Évolution, désactivée
        //      par défaut) ; "title" d'une étape libre d'évolution ; le nom par
        //      défaut du graph statistique (ex-radar) devient « Statistiques ».
        // v26: b49 suite — SECTIONS des pages extra d'un livre ("extraSection" :
        //      front | back | annex, absent = liminaire) et leur sorte
        //      ("extraKind" : ExtraPages.Kind*, absent = libre ; les pages
        //      dynamiques — table des matières, index, notes de fin, glossaire
        //      — s'y reconnaissent).
        //      (02/12/2026, sans changer de version : LE CHAPITRAGE — "extra" n'est plus écrit ;
        //      à sa place l'objet "chaptering" { offPagination, noFolio, notChapter, offToc,
        //      offStory, offCharts }, où ne figurent que les réglages posés. "extraSection"
        //      devient la PLACE de n'importe quel écrit d'un livre, absent = corps du texte.
        //      Un "extra" : true relu est converti — Model/Chaptering.Legacy.)
        // v27: MODULES (DLC, 22/09) — les fiches de module d'une fiche
        //      ("modules" : {idModule: {idChamp: valeur}}, une entrée présente
        //      même vide = fiche de module créée ; omis sans module).
        // v28: REFONTE du 22/09 — l'interligne du document ("leading" à la
        //      racine d'un document : multiplicateur, omis à 1) ; la portée
        //      d'un style ("scope" : global | book | document, "owner" = id du
        //      livre ou de l'écrit, "content" = texte d'un style séparateur) ;
        //      le séparateur de scène du projet (separatorText/Font/SizePt)
        //      migre en style « separator » ; l'auteur par défaut et le
        //      séparateur global vivent dans settings.json.
        // v29: CARTES MENTALES (22/09) — la racine "mindmaps" (« Cartes
        //      mentales »), les items de kind "mindmap" dont le .tea complet
        //      de Mental-o est une entrée maps/<id>.tea de l'archive.
        // v30: REFONTE DES FICHES (23/09) — rien de neuf dans le JSON ; le
        //      modèle de base Personnage d'un .plot d'avant est réaligné au
        //      chargement (SheetDefaults.UpgradeCharacterTemplate : Infos /
        //      Apparence / Personnalité, renommages à id constant, genre de
        //      naissance et genre « si différent » en choix) — une seule fois,
        //      gardé par la version lue. Les autres catégories d'un projet
        //      existant ne bougent pas ; un projet neuf reçoit les huit
        //      catégories de la liste du 23/09.
        // v31: NOTES DE BAS DE PAGE MISES EN FORME (0.50.0) — une note porte
        //      "runs" (mêmes clés que les runs d'un paragraphe) dès qu'elle a
        //      un format ; "text" reste toujours écrit (la projection plate,
        //      lue par les Marabook d'avant et par défaut). La feuille gagne
        //      le style « footnote » (« Notes de bas de page »), créé au
        //      chargement s'il manque, dérivé du corps (85 %).
        // v32: PETITES MAJUSCULES (0.50.0) — la clé "sc" (booléen) sur un run,
        //      absente = non ; rendues par le compositeur (bas-de-casse en
        //      capitales à 78 %), par WPF (Typography.Capitals) et exportées
        //      (w:smallCaps, fo:font-variant, font-variant CSS).
        // v33: PLACEMENT DES IMAGES (0.50.0) — sur un run image ("img"), les
        //      clés "iname" (nom de fichier), "iw"/"ih" (taille affichée en px,
        //      absentes = naturelle), "ix"/"iy" (position dans la zone de
        //      texte, absentes = centrée / attachée à la ligne de l'ancre),
        //      "iwrap" ("wrap" = texte de part et d'autre ; absente = texte
        //      au-dessus et en dessous), "ifree" (placement libre). Un run
        //      image d'avant (sans ces clés) reste attaché, centré, réduit à
        //      la colonne.
        // v34: HORS-LIVRE (29/09) — "outOfBook": true sur le dossier
        //      « Hors-livre » d'un livre (omis au défaut) : ses documents ne
        //      comptent ni dans le livre, ni dans l'export ou la publication.
        // v35: FICHES 1.0.4 (06/10) — rien de neuf dans le JSON ; au
        //      chargement d'un .plot d'avant, UNE fois : le modèle Personnage
        //      reçoit sa section « Narration » (Rôle, Objectif, Défaut central,
        //      Expression typique, Niveau de langue — UpgradeCharacterTemplate,
        //      idempotente) et les catégories Objet, Religion & Croyances et
        //      Langue sont ajoutées si leur nom manque (AddCategoriesOfV35).
        // v36: CÉSURE (09/10) — rien de neuf dans le JSON ; la clé
        //      « hyphenation » des pages (projet, écrits, gabarits) n'a PLUS
        //      D'EFFET : la césure se règle par style (réglage « césure » de
        //      chaque style), le bouton « Césure » du ruban est retiré — deux
        //      commandes qui s'additionnaient pour un seul effet, et le défaut
        //      muet du bouton (non) rendait le style Corps inopérant. La clé
        //      reste écrite (vrai) pour les Marabook d'avant.
        // v37: SOUS-CATÉGORIES de fiches (1.0.5, 10/10) — sur une entrée de
        //      "categories" : "parent" (l'id de la catégorie d'ensemble ; omis
        //      = catégorie) et "fields" (ses champs propres, même forme que
        //      ceux d'un modèle ; omis = aucun). Une sous-catégorie n'a pas
        //      de "template" : ses fiches naissent sur le modèle de base de
        //      la catégorie d'ensemble, et le modèle effectif d'une fiche =
        //      son modèle + ces champs (Project.TemplateOf). Un Marabook
        //      d'avant lit l'entrée comme une catégorie ordinaire sans
        //      modèle : les fiches gardent leurs valeurs (rangées par id de
        //      champ), seuls les champs propres ne s'affichent pas.
        // v38: MACROS DE STYLES (1.0.5, 10/10) — "shortcut" sur un style
        //      (la notation des réglages : « Ctrl+D1 ») : la combinaison
        //      applique le style dans l'éditeur. Omis = aucun. Vaut aussi
        //      pour les styles globaux des réglages (même écriture).
        // v39: 1.0.5-patch-a (12/10) — "color" sur une sous-catégorie de
        //      fiches (« #RRGGBB », omis = neutre) ; "activeProject" dans le
        //      manifeste : l'id de l'écrit, du dossier ou du livre déclaré
        //      « Projet actif » (le spectre par défaut des relevés — mots
        //      inconnus, fiches manquantes), omis = aucun.
        // v40: 1.0.6 (15/10) — "listLevel" sur un paragraphe de liste : le
        //      niveau (Tab dans l'éditeur ; sous-puces, sous-numéros), omis
        //      = 0. Un Marabook d'avant l'ignore : l'article reste une puce
        //      de premier niveau. "flowWarnings" sur un livre (18/10) : faux
        //      = avertissements d'enchaînement des pages débrayés, omis = vrai.
        // v41: 1.1.0 (26/10) — "tags" sur une fiche (la liste de ses tags,
        //      omise si vide) ; "goal" / "goalUnit" et "limit" / "limitUnit"
        //      sur un écrit (l'objectif et la limite du texte, en mots,
        //      signes ou pages — omis = aucun, unité « words » par défaut) ;
        //      "icon" sur une catégorie de fiches (le nom de l'icône choisie,
        //      omis = celle de son nom). Le modèle Personnage d'un projet
        //      d'avant reçoit « Date de décès » sous le lieu de naissance
        //      (UpgradeCharacterTemplate, une fois, gardé par la version lue).
        // v42: 1.1.0 (28/10) — ONGLETS : manifeste "tabs" (les ids des éléments
        //      ouverts dans la rangée d'onglets, dans l'ordre, omis si vide) et
        //      "activeTab" (l'index de l'actif, 0 par défaut). Un id disparu
        //      est écarté à la reprise ; un vieux Marabook ignore les deux.
        // v43: 1.1.0 (28/10) — GRAPHE RELATIONNEL : manifeste "graphLayout"
        //      (la position de chaque nœud : [{id, x, y, pin}], omis si vide ;
        //      "pin" présent et vrai = tiré par l'auteur, fixé). Un id disparu
        //      est ignoré ; un vieux Marabook ignore le tout.
        // v44: 1.1.0 (30/10) — « IGNORER PARTOUT » par écrit : "proofIgnored"
        //      sur un écrit ou une fiche (les mots, et les règles « règle:id »,
        //      que le correcteur tait dans ce document seul ; omis si vide).
        //      Un vieux Marabook l'ignore : les relevés reviennent, rien ne
        //      se perd.
        // v45: 1.1.0 (31/10) — ENCYCLOPÉDIE : manifeste "encyclopedia" (les
        //      options de l'export des fiches : format, titre, sous-titre,
        //      auteur, polices, taille, accent, sombre, portrait, encarts,
        //      lexique, fiches vides, couverture ; omis tant que jamais
        //      réglées). Un vieux Marabook ignore la clé.
        // v46: 1.2.0 (12/11) — FRISES : la racine « Frises » (catégorie
        //      "timelines"), le genre d'élément "timeline" et sa clé "timeline"
        //      (le système visé, les types d'événement, les briques : titre,
        //      texte, type, début, fin facultative, élément assigné) ; au
        //      manifeste, "timeSystems" (les systèmes temporels : segments,
        //      notation, mois, bissextiles, semaine, horloge ; omis si vide)
        //      et "epoch" (l'époque de la bibliothèque des fiches : frise,
        //      date, active ; omise tant que jamais réglée) ; sur une fiche,
        //      "dissonances" ({id, kind "exclusion" | "reference", system,
        //      from, to ou age} ; omise si vide). Un vieux
        //      Marabook ouvre le fichier en lecture seule (version supérieure).
        //      (21/11, même v46, jamais publiée) — FICHES DE SCÈNE : sur un
        //      écrit, "scenes" = une entrée par scène, dans l'ordre du texte
        //      (le découpage suit les séparateurs de scène) : {pov, place,
        //      placeMap, placeShape, timeline, when, characters [ids], note,
        //      anchor = les premiers mots de la scène} ; chaque clé omise si
        //      vide, la liste omise si rien n'est renseigné.
        // v47: 2.0.0 (02/12) — RELECTURES : sur une annotation, "author" (le
        //      relecteur, omis = l'auteur du projet), "kind" (sa nature :
        //      typo, language, repetition, inconsistency, length, question,
        //      love, other ; omise = un commentaire ordinaire) et "source"
        //      (l'envoi dont elle revient) ; l'entrée "reviews/reviews.json"
        //      { sheets = les modèles de fiche de relecture, sendings = les
        //      envois (écrits, version de chacun, fiche figée), returns = les
        //      retours rapatriés (relecteur, fiche remplie, remarques à leur
        //      place dans le texte envoyé) }, absente tant que rien n'existe ;
        //      l'origine d'instantané "review:send" (le texte tel qu'il est
        //      parti, jamais évincé). Un vieux Marabook ouvre en lecture seule.
        // v48: 2.0.0 (04/12) — L'INCORPORATION DES POLICES : au manifeste,
        //      "embedFonts" (vrai : le projet emporte ses polices ; omis =
        //      faux) et "fonts" = la liste des faces incorporées { family,
        //      weight (omis = 400), italic, variable, file } ; les entrées
        //      "fonts/<file>" = les fichiers de police tels quels (TrueType
        //      ou OpenType ; leur nom est le début de leur empreinte). À
        //      l'ouverture, Marabook compose avec ces fichiers avant toute
        //      police du poste. Un vieux Marabook ouvre en lecture seule
        //      (réécrit, le projet perdrait ses polices).
        // v49: 2.1.0 (28/12) — LA TABLE DES MATIÈRES RÉGLABLE : sur l'élément
        //      d'une table, "tocSettings" = { title, titleCaps, titleFont,
        //      titleSize, font, size, bold, leading, gap, leader, parts, auto }
        //      (chaque clé omise à son défaut ; l'objet omis = tout au défaut) ;
        //      sur un style, "tabLeader" = le motif de la tabulation de
        //      conduite (omis = aucune). Les styles d'une table portent les
        //      ids "toc-title-<id>", "toc-entry-<id>", "toc-part-<id>" (portée
        //      document), réécrits d'après les réglages. Un vieux Marabook
        //      ouvre en lecture seule (réécrite, la table perdrait ses réglages).
        //  50. LA CORRECTION DE LA 2.2.0 (31/12/2026, décidé par Rémi) : aucune clé nouvelle au-delà de
        //      celles que la 2.2 écrivait déjà en v49, toutes facultatives et omises tant qu'elles ne
        //      servent pas — le carnet de corrections, les paires de cohérence gardées, le glossaire du
        //      livre, les points écartés du contrôle avant impression, et sur un livre "proofExcluded" =
        //      les ids des écrits exclus des relevés de correction. La version monte pour qu'un Marabook
        //      d'avant ouvre en lecture seule : réécrit par lui, le projet les perdrait sans rien dire.
        private const int FormatVersion = 50;

        private static Dictionary<string, object> BuildTocSettings(TocSettings toc)
        {
            var defaults = new TocSettings();
            var node = new Dictionary<string, object>();
            if (toc.Title != defaults.Title) node["title"] = toc.Title ?? "";
            if (toc.TitleCaps != defaults.TitleCaps) node["titleCaps"] = toc.TitleCaps;
            if (toc.TitleFont != null) node["titleFont"] = toc.TitleFont;
            if (toc.TitleSize != defaults.TitleSize) node["titleSize"] = toc.TitleSize;
            if (toc.Font != null) node["font"] = toc.Font;
            if (toc.Size != defaults.Size) node["size"] = toc.Size;
            if (toc.Bold != defaults.Bold) node["bold"] = toc.Bold;
            if (toc.Leading != defaults.Leading) node["leading"] = toc.Leading;
            if (toc.Gap != defaults.Gap) node["gap"] = toc.Gap;
            if (toc.Leader != defaults.Leader) node["leader"] = toc.Leader;
            if (toc.ShowParts != defaults.ShowParts) node["parts"] = toc.ShowParts;
            if (toc.Auto != defaults.Auto) node["auto"] = toc.Auto;
            return node;
        }

        private static TocSettings ReadTocSettings(Dictionary<string, object> node)
        {
            if (node == null) return null;
            var toc = new TocSettings();
            toc.Title = Json.AsString(Json.Field(node, "title")) ?? toc.Title;
            toc.TitleCaps = Json.AsBool(Json.Field(node, "titleCaps"), toc.TitleCaps);
            toc.TitleFont = Json.AsString(Json.Field(node, "titleFont"));
            toc.TitleSize = Json.AsDouble(Json.Field(node, "titleSize"), toc.TitleSize);
            toc.Font = Json.AsString(Json.Field(node, "font"));
            toc.Size = Json.AsDouble(Json.Field(node, "size"), toc.Size);
            toc.Bold = Json.AsBool(Json.Field(node, "bold"), toc.Bold);
            toc.Leading = Json.AsDouble(Json.Field(node, "leading"), toc.Leading);
            toc.Gap = Json.AsDouble(Json.Field(node, "gap"), toc.Gap);
            toc.Leader = Json.AsString(Json.Field(node, "leader")) ?? toc.Leader;
            toc.ShowParts = Json.AsBool(Json.Field(node, "parts"), toc.ShowParts);
            toc.Auto = Json.AsBool(Json.Field(node, "auto"), toc.Auto);
            toc.Clamp();
            return toc;
        }

        private static List<object> SceneNodes(List<SceneMeta> scenes)
        {
            var list = new List<object>();
            foreach (var scene in scenes)
            {
                var node = new Dictionary<string, object>();
                if (!string.IsNullOrEmpty(scene.PovId)) node["pov"] = scene.PovId;
                if (!string.IsNullOrEmpty(scene.PlaceSheetId)) node["place"] = scene.PlaceSheetId;
                if (!string.IsNullOrEmpty(scene.PlaceShapeId)) { node["placeMap"] = scene.PlaceMapId ?? ""; node["placeShape"] = scene.PlaceShapeId; }
                if (!string.IsNullOrEmpty(scene.TimelineId)) node["timeline"] = scene.TimelineId;
                if (!string.IsNullOrWhiteSpace(scene.When)) node["when"] = scene.When;
                if (scene.CharacterIds.Count > 0) node["characters"] = new List<object>(scene.CharacterIds.ToArray());
                if (!string.IsNullOrWhiteSpace(scene.Note)) node["note"] = scene.Note;
                if (!string.IsNullOrEmpty(scene.Anchor)) node["anchor"] = scene.Anchor;
                list.Add(node);
            }
            return list;
        }

        private static void ReadScenes(BinderItem item, List<object> list)
        {
            if (list == null) return;
            foreach (var entry in list)
            {
                var node = entry as Dictionary<string, object>;
                if (node == null) continue;
                var scene = new SceneMeta
                {
                    PovId = Json.AsString(Json.Field(node, "pov")),
                    PlaceSheetId = Json.AsString(Json.Field(node, "place")),
                    PlaceMapId = Json.AsString(Json.Field(node, "placeMap")),
                    PlaceShapeId = Json.AsString(Json.Field(node, "placeShape")),
                    TimelineId = Json.AsString(Json.Field(node, "timeline")),
                    When = Json.AsString(Json.Field(node, "when")) ?? "",
                    Note = Json.AsString(Json.Field(node, "note")) ?? "",
                    Anchor = Json.AsString(Json.Field(node, "anchor")) ?? ""
                };
                if (string.IsNullOrEmpty(scene.PlaceShapeId)) { scene.PlaceShapeId = null; scene.PlaceMapId = null; }
                var characters = Json.AsList(Json.Field(node, "characters"));
                if (characters != null)
                    foreach (var id in characters) { var text = Json.AsString(id); if (!string.IsNullOrEmpty(text) && !scene.CharacterIds.Contains(text)) scene.CharacterIds.Add(text); }
                item.Scenes.Add(scene);
            }
        }

        // La voie d'une nature de relation dans le .plot (1.1.0, schéma des relations).
        private static string LaneName(RelationLane lane)
        {
            switch (lane)
            {
                case RelationLane.Direct: return "direct";
                case RelationLane.Side: return "side";
                case RelationLane.Partner: return "partner";
                default: return "other";
            }
        }

        private static RelationLane LaneOf(string name)
        {
            switch (name)
            {
                case "direct": return RelationLane.Direct;
                case "side": return RelationLane.Side;
                case "partner": return RelationLane.Partner;
                default: return RelationLane.Other;
            }
        }

        // Garde symétrique de Json.MaxDepth : l'arborescence de la Pile est
        // récursive à l'écriture (BuildNode) comme à la lecture.
        private const int MaxTreeDepth = 256;

        // ------------------------------------------------------- writing

        /// <summary>textsOnly (18/09) : la sauvegarde de SECOURS — manifeste,
        /// styles, modèles et textes seulement ; ni images, ni fichiers de
        /// recherche, ni instantanés (ce qui pèse et se retrouve dans le .plot
        /// d'origine). Un tel fichier se rouvre comme un .plot ordinaire.</summary>
        public static void Save(Project project, string path, bool textsOnly = false)
        {
            Write(Prepare(project, textsOnly), path, textsOnly);
        }

        /// <summary>Un enregistrement PRÉPARÉ (01/10, performance) : toutes
        /// les entrées de l'archive, déjà sérialisées en octets, dans l'ordre.
        /// Prepare() le bâtit sur le fil de l'interface (il lit le modèle) ;
        /// Write() le compresse et l'écrit, et peut tourner sur un fil de
        /// fond : le modèle n'est plus lu, l'auteur reprend la frappe pendant
        /// que le deflate et le disque travaillent.</summary>
        public sealed class SavePlan
        {
            internal sealed class Entry
            {
                public string Name;
                public byte[] Bytes;
                public CompressionLevel Level = CompressionLevel.Optimal;
                public byte[] Tail; // les instantanés : en-tête JSON + données telles quelles
                // Une tuile de carte (lot 12). Bytes null = elle dort dans SourcePath, entrée
                // SourceName (CRC et taille connus) : recopiée par bloc, jamais relue en mémoire.
                public MapTileSet Tiles;
                public string TileKey, SourcePath, SourceName;
                public uint Crc;
                public long Size;
                // Une image, ou son original d'imprimeur (A10 b, 06/12). Bytes null = elle dort
                // dans SourcePath, comme une tuile : recopiée par bloc, puis reliée au fichier écrit.
                public StoredBytes Stored;
            }
            internal readonly List<Entry> Entries = new List<Entry>();
            internal readonly HashSet<MapTileSet> TileSets = new HashSet<MapTileSet>();
            public int Count { get { return Entries.Count; } }
            /// <summary>L'empreinte écrite dans ce plan (1.0.3).</summary>
            public string SaveId = "";
        }

        /// <summary>Le .plot a changé sous nos pieds entre la préparation et
        /// l'échange des fichiers (1.0.3) : rien n'a été écrasé. Une IOException,
        /// pour que l'échec se dise sans rapport de plantage.</summary>
        public class PlotConflictException : IOException
        {
            public readonly string OnDiskSaveId;
            public PlotConflictException(string path, string onDiskSaveId)
                : base("Le fichier « " + Path.GetFileName(path) + " » a été modifié par un autre programme pendant l'enregistrement "
                      + "(synchronisation, autre machine) : rien n'a été écrasé. Réessayez Fichier › Enregistrer pour choisir.")
            {
                OnDiskSaveId = onDiskSaveId;
            }
        }

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// <summary>Le compte rendu d'une écriture (1.1.0, 30/10) : l'index du
        /// fichier qui vient d'être écrit (à garder pour l'écriture suivante),
        /// et le partage entre entrées recopiées telles quelles et entrées
        /// recompressées.</summary>
        public sealed class WriteResult
        {
            public ArchiveIndex Index;
            public int Copied;
            public int Packed;
            /// <summary>Les tuiles de carte qui n'ont pas pu être reprises de leur .plot d'origine
            /// (fichier disparu ou remplacé pendant la session) : absentes du fichier écrit.</summary>
            public int LostTiles;
            /// <summary>Les images qui dormaient dans un .plot et n'ont pu être ni recopiées ni relues
            /// (fichier disparu ou remplacé pendant la session, sa copie « .bak » aussi) : absentes du fichier écrit.</summary>
            public int LostImages;
        }

        /// <summary>L'entrée d'une image : ses octets s'ils sont en mémoire, sinon l'adresse où ils dorment.</summary>
        private static SavePlan.Entry StoredEntry(string name, StoredBytes data, CompressionLevel level)
        {
            var entry = new SavePlan.Entry { Name = name, Level = level, Stored = data };
            string path, source;
            uint crc;
            long size;
            if (data.Asleep(out path, out source, out crc, out size))
            {
                entry.SourcePath = path;
                entry.SourceName = source;
                entry.Crc = crc;
                entry.Size = size;
            }
            else entry.Bytes = data.Value;
            return entry;
        }

        /// <summary>Sérialise le projet en entrées prêtes à écrire — sur le fil
        /// qui possède le modèle. Lève si deux items partagent un id.</summary>
        public static SavePlan Prepare(Project project, bool textsOnly = false)
        {
            var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            if (string.IsNullOrEmpty(project.CreatedAt)) project.CreatedAt = now;
            project.ModifiedAt = now;
            project.SaveId = Guid.NewGuid().ToString("N"); // l'empreinte de CET enregistrement (1.0.3)

            // Les images que plus rien ne cite ne sont pas écrites — mais elles
            // restent en mémoire : un Ctrl+Z après une sauvegarde automatique
            // les retrouve intactes (revue 22/09 ; la purge en mémoire cassait
            // l'image restaurée).
            var usedImages = project.UsedImageIds();

            // Deux items de même id créeraient deux entrées texts/<id>.json :
            // le zip les accepte, GetEntry n'en relit qu'une — un document
            // serait perdu SANS ERREUR. C'est toujours un bug en amont :
            // refuser d'écrire plutôt que de persister la perte.
            var ids = new HashSet<string>();
            foreach (var item in project.AllItems())
                if (!ids.Add(item.Id))
                    throw new InvalidOperationException(
                        "Bug interne : deux éléments partagent l'identifiant « "
                        + item.Id + " » (dont « " + item.Title + " »). "
                        + "Enregistrement refusé pour ne perdre aucun document.");

            var plan = new SavePlan { SaveId = project.SaveId };
            plan.Entries.Add(Text("manifest.json", Json.Write(BuildManifest(project))));
            plan.Entries.Add(Text(PlotReadme.EntryName, PlotReadme.Text(FormatVersion))); // 21/11 : comment relire le projet sans Marabook
            plan.Entries.Add(Text("styles.json", Json.Write(BuildStyles(project.Styles))));
            plan.Entries.Add(Text("sheets/templates.json", Json.Write(BuildTemplates(project))));
            if (ReviewJson.HasReviews(project)) // v47 — les relectures
                plan.Entries.Add(Text(ReviewsEntry, Json.Write(ReviewJson.BuildProject(project))));
            // v48 — les polices incorporées : jamais dans le secours (comme les images).
            if (project.EmbedFonts && !textsOnly)
                foreach (var kv in project.FontFiles)
                {
                    var referenced = false;
                    foreach (var face in project.FontFaces) if (face.File == kv.Key) { referenced = true; break; }
                    if (!referenced || kv.Value == null || !IsFontEntryName(kv.Key)) continue;
                    plan.Entries.Add(new SavePlan.Entry { Name = FontsFolder + kv.Key, Bytes = kv.Value, Level = CompressionLevel.Optimal });
                }
            foreach (var kv in project.Images)
            {
                // Son poids, jamais ses octets : une image qui dort dans le .plot n'est pas relue pour être enregistrée (A10 b, 06/12).
                if (kv.Value == null || kv.Value.Length == 0 || textsOnly || !usedImages.Contains(kv.Key)) continue;
                // Un PNG, un JPEG ou un GIF est déjà compressé : le
                // recompresser coûte des secondes par enregistrement sur
                // un projet illustré et ne gagne rien (23/09). PIÈGE .NET 4 :
                // NoCompression = Deflate à blocs stockés (pas d'entrée
                // Stored), ce qui suffit — c'est la recherche LZ77 qui coûte.
                var extension = kv.Value.Extension ?? "";
                var packed = extension == ".png" || extension == ".jpg" || extension == ".jpeg" || extension == ".gif";
                plan.Entries.Add(StoredEntry("images/" + kv.Key + extension, kv.Value.Data, packed ? CompressionLevel.NoCompression : CompressionLevel.Optimal));
                // L'aperçu basse qualité de l'image (05/12) : affiché pendant que la vraie se décode.
                if (kv.Value.Preview != null && kv.Value.Preview.Length > 0)
                    plan.Entries.Add(new SavePlan.Entry { Name = PreviewsFolder + kv.Key + ".webp", Bytes = kv.Value.Preview, Level = CompressionLevel.NoCompression });
                // L'original d'imprimeur (A8, 06/12) : le TIFF CMJN dont l'image vient.
                if (kv.Value.HasOriginal)
                    plan.Entries.Add(StoredEntry(OriginalsFolder + kv.Key + OriginalExtensionOf(kv.Value), kv.Value.PrintData, CompressionLevel.Fastest));
            }
            foreach (var item in project.AllItems())
            {
                if (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet)
                    plan.Entries.Add(Text("texts/" + item.Id + ".json", Json.Write(BuildDocument(item.Document))));
                if (item.Kind == ItemKind.Media && item.MediaBytes != null && !textsOnly)
                    plan.Entries.Add(new SavePlan.Entry { Name = "research/" + item.Id + (item.MediaExtension ?? ""), Bytes = item.MediaBytes });
                // Les cartes mentales suivent aussi le secours (quelques Ko,
                // à la différence des médias) — revue 22/09.
                if (item.Kind == ItemKind.MindMap && item.MapBytes != null) // v29
                    plan.Entries.Add(new SavePlan.Entry { Name = "maps/" + item.Id + ".tea", Bytes = item.MapBytes });
                // Les tuiles d'une carte (16/11) : déjà compressées (JPEG ou PNG), donc stockées
                // telles quelles ; inchangées d'un enregistrement à l'autre, elles sont recopiées
                // par bloc (PlotZip). Comme les médias, hors du secours « textes seuls ».
                if (item.Kind == ItemKind.Map && item.Map != null && !textsOnly)
                {
                    // Lot 12 : une tuile qui dort dans un .plot n'est PAS relue — son entrée sera
                    // recopiée par bloc depuis le fichier où elle est (Bytes null, Source*).
                    var prefix = MapJson.TilePrefix(item.Id);
                    plan.TileSets.Add(item.Map.Tiles);
                    foreach (var key in item.Map.Tiles.Keys)
                    {
                        var info = item.Map.Tiles.Describe(key);
                        if (info.Bytes == null && info.Path == null) continue;
                        plan.Entries.Add(new SavePlan.Entry
                        {
                            Name = prefix + key + item.Map.Extension, Bytes = info.Bytes, Level = CompressionLevel.NoCompression,
                            Tiles = item.Map.Tiles, TileKey = key, SourcePath = info.Path, SourceName = info.Entry, Crc = info.Crc, Size = info.Size
                        });
                    }
                }
            }
            // Les instantanés (v17) : une entrée chacun, JSON du document
            // écrit tel quel — jamais resérialisé, jamais purgé ici.
            foreach (var snapshot in project.Snapshots)
            {
                if (textsOnly) break;
                // Compression rapide : un instantané se relit rarement, et
                // c'est le deflate qui coûte à chaque sauvegarde (A3).
                plan.Entries.Add(new SavePlan.Entry
                {
                    Name = "snapshots/" + snapshot.ItemId + "/" + snapshot.Id + ".json",
                    Bytes = Utf8.GetBytes(Json.Write(BuildSnapshotMeta(snapshot)) + "\n"),
                    Tail = snapshot.Data,
                    Level = CompressionLevel.Fastest
                });
            }
            return plan;
        }

        private const string ReviewsEntry = "reviews/reviews.json";
        public const string PreviewsFolder = "previews/"; // les aperçus basse qualité des images (05/12)
        public const string FontsFolder = "fonts/"; // v48
        public const string OriginalsFolder = "originals/"; // les originaux d'imprimeur des images (TIFF CMJN, 06/12)

        private static string OriginalExtensionOf(ProjectImage image)
        {
            var extension = image.OriginalExtension ?? "";
            if (extension.Length < 2 || extension.Length > 6 || extension[0] != '.') return ".tif";
            for (var i = 1; i < extension.Length; i++) if (!char.IsLetterOrDigit(extension[i])) return ".tif";
            return extension;
        }

        /// <summary>Un nom d'entrée de police sûr : un simple nom de fichier, sans chemin.</summary>
        private static bool IsFontEntryName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 80) return false;
            foreach (var c in name)
                if (!(char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_')) return false;
            return name[0] != '.';
        }

        /// <summary>La mise en page sous sa forme .plot (le .beta l'emporte).</summary>
        public static string SerializePageSetup(PageSetup page)
        {
            return Json.Write(BuildPageSetup(page ?? new PageSetup()));
        }

        public static PageSetup DeserializePageSetup(string json)
        {
            var node = Json.AsObject(Json.Parse(json ?? "{}"));
            return node == null ? new PageSetup() : ReadPageSetup(node);
        }

        private static SavePlan.Entry Text(string name, string content)
        {
            return new SavePlan.Entry { Name = name, Bytes = Utf8.GetBytes(content) };
        }

        /// <summary>Compresse et écrit un enregistrement préparé — sur
        /// n'importe quel fil. Écrit d'abord un fichier temporaire, puis
        /// l'échange atomiquement : un plantage en pleine écriture ne corrompt
        /// jamais le projet ; la version d'avant devient .bak.</summary>
        public static WriteResult Write(SavePlan plan, string path, bool textsOnly = false)
        {
            return Write(plan, path, textsOnly, null, null);
        }

        /// <summary>Même écriture, GARDÉE (1.0.3) : <paramref name="expectedSaveId"/>
        /// non null = l'empreinte que le fichier sur le disque doit encore
        /// porter juste avant l'échange ; une autre (ou un fichier devenu
        /// illisible) → PlotConflictException, le .tmp retiré, le .plot intact.
        /// Un fichier sans empreinte (version d'avant) vaut « ».</summary>
        public static WriteResult Write(SavePlan plan, string path, bool textsOnly, string expectedSaveId)
        {
            return Write(plan, path, textsOnly, expectedSaveId, null);
        }

        /// <summary>Même écriture, DIFFÉRENTIELLE (1.1.0, 30/10) : avec
        /// <paramref name="previous"/>, l'index du .plot tel qu'il a été lu ou
        /// écrit la dernière fois, chaque entrée dont l'empreinte n'a pas bougé
        /// est RECOPIÉE telle quelle de l'ancien fichier (octets deflate
        /// compris), sans décompression ni recompression ; seules les entrées
        /// changées (le manifeste, les chapitres touchés) passent par le
        /// deflate. Le .tmp reste écrit en entier puis échangé atomiquement :
        /// un plantage en pleine écriture ne touche jamais au projet. Un index
        /// qui ne désigne plus le fichier présent (autre chemin, fichier bougé
        /// par une synchronisation) est ignoré : tout est recompressé, rien
        /// n'est périmé. Rend l'index du fichier écrit.</summary>
        public static WriteResult Write(SavePlan plan, string path, bool textsOnly, string expectedSaveId, ArchiveIndex previous)
        {
            var tempPath = path + ".tmp";
            var index = new ArchiveIndex { Path = path, SaveId = plan.SaveId };
            var result = new WriteResult { Index = index };
            var digests = new EntryDigest[plan.Entries.Count];
            for (var i = 0; i < digests.Length; i++)
            {
                var entry = plan.Entries[i];
                // Une tuile qui dort sur le disque : son CRC et sa taille sont connus, ses octets jamais lus.
                digests[i] = entry.Bytes == null ? new EntryDigest { Crc = entry.Crc, Size = entry.Size } : Digest.Of(entry.Bytes, 0, entry.Bytes.Length, entry.Tail);
                index.Entries[entry.Name] = digests[i];
            }
            // Les .plot où dorment des tuiles à reprendre (le plus souvent : celui qu'on réécrit).
            var tileSources = new Dictionary<string, TileSource>(StringComparer.OrdinalIgnoreCase);

            // L'ancien fichier, s'il est bien celui que l'index décrit.
            FileStream source = null;
            Dictionary<string, PlotZip.Located> located = null;
            try
            {
                if (previous != null && !textsOnly && previous.Describes(path))
                {
                    try
                    {
                        source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        located = PlotZip.ReadDirectory(source);
                    }
                    catch (IOException) { located = null; }
                    catch (UnauthorizedAccessException) { located = null; }
                }
                try
                {
                    using (var stream = new FileStream(tempPath, FileMode.Create))
                    {
                        var writer = new PlotZip.Writer(stream);
                        for (var i = 0; i < digests.Length; i++)
                        {
                            var entry = plan.Entries[i];
                            var digest = digests[i];
                            var copied = false;
                            PlotZip.Located old;
                            EntryDigest known;
                            if (entry.Bytes == null)
                            {
                                var from = OpenTileSource(tileSources, entry.SourcePath);
                                if (from != null && from.Entries.TryGetValue(entry.SourceName, out old) && old.Crc == entry.Crc && old.Size == entry.Size)
                                    copied = writer.Copy(entry.Name, from.Stream, old);
                                if (!copied && entry.Stored != null)
                                {
                                    // Une image qui ne se recopie pas (son fichier a bougé) : la relire — sa copie « .bak » est essayée aussi.
                                    var awake = entry.Stored.Value;
                                    if (awake != null)
                                    {
                                        digest = Digest.Of(awake, 0, awake.Length, null);
                                        index.Entries[entry.Name] = digest;
                                        writer.Add(entry.Name, awake, null, entry.Level, digest.Crc, digest.Size);
                                        copied = true;
                                    }
                                }
                                if (!copied)
                                {
                                    if (entry.Stored != null) result.LostImages++; else result.LostTiles++;
                                    index.Entries.Remove(entry.Name);
                                }
                                continue;
                            }
                            if (located != null && located.TryGetValue(entry.Name, out old)
                                && previous.Entries.TryGetValue(entry.Name, out known)
                                && known.Same(digest) && old.Crc == digest.Crc && old.Size == digest.Size)
                                copied = writer.Copy(entry.Name, source, old);
                            if (!copied) writer.Add(entry.Name, entry.Bytes, entry.Tail, entry.Level, digest.Crc, digest.Size);
                        }
                        writer.Finish();
                        result.Copied = writer.Copied;
                        result.Packed = writer.Packed;
                    }
                }
                catch (NotSupportedException)
                {
                    // Au-delà de 4 Go (zip64) : ZipArchive sait, le copieur non.
                    result.LostImages = 0;
                    result.LostTiles = WriteWithZipArchive(plan, tempPath, index, ref result.LostImages);
                    result.Copied = 0;
                    result.Packed = plan.Entries.Count;
                }
            }
            finally
            {
                if (source != null) source.Dispose();
                foreach (var from in tileSources.Values) if (from != null) from.Stream.Dispose();
            }

            // L'ÉCHANGE, sous le verrou des tuiles (lot 12) : aucune tuile n'est lue pendant que
            // le fichier change, et les cartes sont reliées au fichier neuf avant toute autre lecture.
            lock (PlotTiles.Gate)
            {
                // Une table de tuiles que le projet n'écrit plus mais que l'historique tient encore
                // (image remplacée, carte supprimée) et qui dort dans CE fichier : ramenée en mémoire
                // avant qu'il ne soit réécrit sans elle — un Ctrl+Z la retrouvera entière.
                if (!textsOnly && HasOrphanTiles(plan, path))
                {
                    // Une table que plus rien ne tient (un projet refermé, une sonde) n'a pas à être relue :
                    // le ramasse-miettes passe d'abord — ce cas est rare, son coût aussi.
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    foreach (var orphan in MapTileSet.Live())
                        if (!plan.TileSets.Contains(orphan) && orphan.StoredIn(path, PlotTiles.SamePath)) orphan.Materialize(path, PlotTiles.SamePath);
                }

                // De même pour les images (A10 b, 06/12) : celles qui dorment dans ce fichier — ou dans sa
                // copie « .bak », que l'échange va remplacer — et que ce plan n'écrit pas (retirées du texte,
                // mais qu'un Ctrl+Z ramènerait) sont réveillées avant que le fichier ne change.
                if (!textsOnly) WakeUnwrittenImages(plan, index, path);

                PlotHold.Pause(path); // la prise sur le fichier ouvert se relâche le temps de l'échange (24/12)
                try
                {
                if (File.Exists(path))
                {
                    if (expectedSaveId != null)
                    {
                        var onDisk = ReadSaveId(path);
                        if (onDisk == null || onDisk != expectedSaveId)
                        {
                            try { File.Delete(tempPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                            throw new PlotConflictException(path, onDisk);
                        }
                    }
                    File.Replace(tempPath, path, textsOnly ? null : path + ".bak"); // pas de .bak pour le secours
                    if (!textsOnly) Backups.HideRollingBak(path); // caché, non indexé (30/10)
                }
                else
                    File.Move(tempPath, path);
                }
                finally { PlotHold.Resume(path); }
                index.Stamp = Stamp(path);

                // Chaque tuile écrite dort désormais ICI : ses octets en mémoire sont rendus.
                if (!textsOnly)
                    foreach (var entry in plan.Entries)
                    {
                        EntryDigest written;
                        if (entry.Tiles != null && index.Entries.TryGetValue(entry.Name, out written))
                            entry.Tiles.MarkStored(entry.TileKey, path, entry.Name, written.Crc, written.Size);
                        // Chaque image écrite est reliée au fichier neuf ; ses octets, s'ils sont en mémoire, y restent.
                        if (entry.Stored != null && index.Entries.TryGetValue(entry.Name, out written))
                            entry.Stored.MarkStored(path, entry.Name, written.Crc, written.Size);
                    }
            }
            return result;
        }

        /// <summary>Réveille les images qui dorment dans le fichier qu'on va remplacer (ou dans sa
        /// copie « .bak ») et que ce plan n'y réécrit pas. Appelé sous le verrou des lectures.</summary>
        private static void WakeUnwrittenImages(SavePlan plan, ArchiveIndex index, string path)
        {
            var written = new HashSet<StoredBytes>();
            foreach (var entry in plan.Entries)
                if (entry.Stored != null && index.Entries.ContainsKey(entry.Name)) written.Add(entry.Stored);
            var backup = path + ".bak";
            Func<List<StoredBytes>> orphans = delegate
            {
                var list = new List<StoredBytes>();
                foreach (var stored in StoredBytes.Sleeping())
                    if (!written.Contains(stored) && (stored.SleepsIn(path, PlotTiles.SamePath) || stored.SleepsIn(backup, PlotTiles.SamePath))) list.Add(stored);
                return list;
            };
            if (orphans().Count == 0) return;
            // Les images d'un projet refermé n'ont pas à être relues : le ramasse-miettes passe d'abord.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            foreach (var stored in orphans()) stored.Materialize();
        }

        /// <summary>Une table de tuiles vivante, hors de ce plan, dort-elle dans le fichier qu'on va réécrire ?</summary>
        private static bool HasOrphanTiles(SavePlan plan, string path)
        {
            foreach (var orphan in MapTileSet.Live())
                if (!plan.TileSets.Contains(orphan) && orphan.StoredIn(path, PlotTiles.SamePath)) return true;
            return false;
        }

        private sealed class TileSource
        {
            public FileStream Stream;
            public Dictionary<string, PlotZip.Located> Entries;
        }

        private static TileSource OpenTileSource(Dictionary<string, TileSource> opened, string path)
        {
            if (path == null) return null;
            TileSource from;
            if (opened.TryGetValue(path, out from)) return from;
            try
            {
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var entries = PlotZip.ReadDirectory(stream);
                if (entries == null) stream.Dispose();
                else from = new TileSource { Stream = stream, Entries = entries };
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (NotSupportedException) { }
            catch (ArgumentException) { }
            opened[path] = from;
            return from;
        }

        /// <summary>L'écrivain d'avant le copieur : tout recompressé par
        /// ZipArchive. Gardé pour les archives hors de portée du copieur.</summary>
        private static int WriteWithZipArchive(SavePlan plan, string tempPath, ArchiveIndex index, ref int lostImages)
        {
            var lost = 0;
            using (var stream = new FileStream(tempPath, FileMode.Create))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                foreach (var entry in plan.Entries)
                {
                    // Une tuile qui dort sur le disque : ici, il faut bien la relire.
                    var bytes = entry.Bytes ?? (entry.Stored != null ? entry.Stored.Value : PlotTiles.Read(entry.SourcePath, entry.SourceName, entry.Crc, entry.Size));
                    if (bytes == null) { if (entry.Stored != null) lostImages++; else lost++; index.Entries.Remove(entry.Name); continue; }
                    var zipEntry = archive.CreateEntry(entry.Name, entry.Level);
                    using (var entryStream = zipEntry.Open())
                    {
                        entryStream.Write(bytes, 0, bytes.Length);
                        if (entry.Tail != null) entryStream.Write(entry.Tail, 0, entry.Tail.Length);
                    }
                }
            return lost;
        }

        /// <summary>L'empreinte d'enregistrement d'un .plot sans le charger
        /// (1.0.3) : « » pour un fichier d'avant l'empreinte, null si le
        /// fichier manque ou ne se lit pas.</summary>
        public static string ReadSaveId(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    var entry = archive.GetEntry("manifest.json");
                    if (entry == null) return null;
                    var manifest = Json.AsObject(Json.Parse(ReadEntry(entry)));
                    if (manifest == null) return null;
                    return Json.AsString(Json.Field(manifest, "saveId")) ?? "";
                }
            }
            catch { return null; }
        }

        /// <summary>Date de modification et taille du fichier, en une chaîne :
        /// le test rapide d'un changement avant de relire l'empreinte. Null
        /// si le fichier manque.</summary>
        public static string Stamp(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return null;
                return info.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + info.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { return null; }
        }

        private static Dictionary<string, object> BuildSnapshotMeta(Snapshot snapshot)
        {
            var meta = new Dictionary<string, object>();
            meta["id"] = snapshot.Id;
            meta["item"] = snapshot.ItemId;
            meta["date"] = snapshot.Date;
            if (snapshot.Label.Length > 0) meta["label"] = snapshot.Label;
            meta["origin"] = snapshot.Origin;
            meta["words"] = snapshot.Words;
            meta["fingerprint"] = snapshot.Fingerprint.ToString();
            return meta;
        }

        /// <summary>Le document d'un item sous sa forme .plot (texts/) — LA
        /// sérialisation, aussi celle des instantanés (produite une fois).</summary>
        public static string SerializeDocument(TextDocument document)
        {
            return Json.Write(BuildDocument(document ?? new TextDocument()));
        }

        /// <summary>L'inverse : un document depuis son JSON (instantané décodé
        /// paresseusement).</summary>
        public static TextDocument DeserializeDocument(string json)
        {
            return ParseDocument(json ?? "");
        }

        /// <summary>Le paquet du presse-papiers (hotfix 1.0.3-a) : le document
        /// du fragment (paragraphes, notes, annotations) et les octets des
        /// images qu'il cite, en base64 — { "fragment": 2, "document": {…},
        /// "images": [{ "id", "ext", "data" }] }.</summary>
        public static string SerializeFragment(TextFragment.Package package)
        {
            var root = new Dictionary<string, object>();
            root["fragment"] = 2;
            root["document"] = BuildDocument(package == null || package.Document == null ? new TextDocument() : package.Document);
            var images = new List<object>();
            if (package != null)
                foreach (var image in package.Images)
                {
                    if (image.Id == null || image.Bytes == null) continue;
                    var node = new Dictionary<string, object>();
                    node["id"] = image.Id;
                    node["ext"] = image.Extension ?? ".png";
                    node["data"] = Convert.ToBase64String(image.Bytes);
                    images.Add(node);
                }
            if (images.Count > 0) root["images"] = images;
            return Json.Write(root);
        }

        /// <summary>L'inverse ; relit aussi le JSON d'un document nu (le format
        /// d'avant le paquet, sans images). Null si rien n'est lisible.</summary>
        public static TextFragment.Package DeserializeFragment(string json)
        {
            var root = Json.Parse(json ?? "");
            var package = new TextFragment.Package();
            var documentNode = Json.Field(root, "document");
            package.Document = ParseDocumentNode(documentNode ?? root);
            var images = Json.AsList(Json.Field(root, "images"));
            if (images != null)
                foreach (var entry in images)
                {
                    var node = Json.AsObject(entry);
                    if (node == null) continue;
                    var id = Json.AsString(Json.Field(node, "id"));
                    var data = Json.AsString(Json.Field(node, "data"));
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(data)) continue;
                    byte[] bytes;
                    try { bytes = Convert.FromBase64String(data); } catch (FormatException) { continue; }
                    package.Images.Add(new TextFragment.PackedImage
                    {
                        Id = id,
                        Extension = Json.AsString(Json.Field(node, "ext")) ?? ".png",
                        Bytes = bytes
                    });
                }
            return package;
        }

        /// <summary>Lit les entrées snapshots/ d'une archive (v17). Un
        /// instantané dont l'item n'existe pas dans le projet est abandonné.</summary>
        private static void ReadSnapshots(ZipArchive archive, Project project, List<string> warnings, ArchiveIndex index)
        {
            var known = new HashSet<string>();
            foreach (var item in project.AllItems()) known.Add(item.Id);
            var loaded = new List<Snapshot>();
            foreach (var entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith("snapshots/", StringComparison.Ordinal)) continue;
                try
                {
                    var bytes = ReadBytes(entry, index);
                    var cut = Array.IndexOf(bytes, (byte)'\n');
                    if (cut < 0) continue;
                    var meta = Json.AsObject(Json.Parse(Encoding.UTF8.GetString(bytes, 0, cut)));
                    if (meta == null) continue;
                    var data = new byte[bytes.Length - cut - 1];
                    Array.Copy(bytes, cut + 1, data, 0, data.Length);
                    var snapshot = new Snapshot
                    {
                        ItemId = Json.AsString(Json.Field(meta, "item")) ?? "",
                        Date = Json.AsString(Json.Field(meta, "date")) ?? "",
                        Label = Json.AsString(Json.Field(meta, "label")) ?? "",
                        Origin = Json.AsString(Json.Field(meta, "origin")) ?? SnapshotOrigin.Manual,
                        Words = (int)Json.AsDouble(Json.Field(meta, "words"), 0),
                        Data = data
                    };
                    var id = Json.AsString(Json.Field(meta, "id"));
                    if (!string.IsNullOrEmpty(id)) snapshot.Id = id;
                    long fingerprint;
                    if (long.TryParse(Json.AsString(Json.Field(meta, "fingerprint")) ?? "", out fingerprint)) snapshot.Fingerprint = fingerprint;
                    if (!known.Contains(snapshot.ItemId))
                    {
                        Warn(warnings, "Un instantané (" + snapshot.Date + ") appartient à un élément qui n'existe plus : abandonné.");
                        continue;
                    }
                    loaded.Add(snapshot);
                }
                catch (Exception error)
                {
                    Warn(warnings, "Instantané « " + entry.FullName + " » illisible : " + error.Message);
                }
            }
            // L'ordre chronologique (l'ordre des entrées du zip n'en garantit aucun).
            loaded.Sort(delegate(Snapshot a, Snapshot b) { return string.CompareOrdinal(a.Date, b.Date); });
            project.Snapshots.AddRange(loaded);
        }

        private static Dictionary<string, object> BuildManifest(Project project)
        {
            var manifest = new Dictionary<string, object>();
            manifest["version"] = FormatVersion;
            manifest["name"] = project.Name;
            manifest["author"] = project.Author;
            if (project.GlobalStylesStamp.Length > 0) manifest["globalStylesStamp"] = project.GlobalStylesStamp; // v28
            if (project.CustomColors.Count > 0)
                manifest["customColors"] = new List<object>(project.CustomColors.ToArray());
            if (project.HyphenExceptions.Count > 0)
                manifest["hyphenExceptions"] = new List<object>(project.HyphenExceptions.ToArray());
            if (project.ProofIgnored.Count > 0)
                manifest["proofIgnored"] = new List<object>(project.ProofIgnored.ToArray());
            if (project.EmbedFonts) // v48
            {
                manifest["embedFonts"] = true;
                var fonts = new List<object>();
                foreach (var face in project.FontFaces)
                {
                    if (!project.FontFiles.ContainsKey(face.File) || !IsFontEntryName(face.File)) continue;
                    var node = new Dictionary<string, object>();
                    node["family"] = face.Family;
                    if (face.Weight != 400) node["weight"] = face.Weight;
                    if (face.Italic) node["italic"] = true;
                    if (face.Variable) node["variable"] = true;
                    node["file"] = face.File;
                    fonts.Add(node);
                }
                if (fonts.Count > 0) manifest["fonts"] = fonts;
            }
            // Les images liées à leur fichier (lot E, 07/12) : clé facultative — un projet sans lien ne change pas d'un octet.
            var imageLinks = new List<object>();
            foreach (var kv in project.Images)
            {
                if (kv.Value == null || !kv.Value.IsLinked) continue;
                var node = new Dictionary<string, object>();
                node["id"] = kv.Key;
                node["path"] = kv.Value.LinkPath;
                node["time"] = kv.Value.LinkTime.ToString(System.Globalization.CultureInfo.InvariantCulture); // en texte : des ticks ne tiennent pas dans un nombre JSON sans perte
                node["size"] = (double)kv.Value.LinkSize;
                imageLinks.Add(node);
            }
            if (imageLinks.Count > 0) manifest["imageLinks"] = imageLinks;
            if (project.Lexicon.Count > 0)
                manifest["lexicon"] = LexiconEntry.ToJsonList(project.Lexicon);
            if (project.TimeSystems.Count > 0) manifest["timeSystems"] = TimelineJson.BuildSystems(project.TimeSystems); // v46
            if (project.Worlds.Count > 0) manifest["worlds"] = TimelineJson.BuildWorlds(project.Worlds); // v46 (14/11) : les mondes de l'Astrolabe
            var epoch = TimelineJson.BuildEpoch(project.Epoch);
            if (epoch != null) manifest["epoch"] = epoch; // v46
            if (project.IgnoredRules.Count > 0)
                manifest["ignoredRules"] = new List<object>(project.IgnoredRules.ToArray());
            // Les paires gardées de la cohérence (2.2.0) : écrites seulement s'il y en a.
            if (project.CoherenceKept.Count > 0)
                manifest["coherenceKept"] = new List<object>(project.CoherenceKept.ToArray());
            // Le glossaire du livre (2.2.0) : écrit seulement s'il a des entrées.
            if (project.Glossary.Count > 0)
            {
                var glossary = new List<object>();
                foreach (var entry in project.Glossary)
                    glossary.Add(new Dictionary<string, object> { { "ecrire", entry.Right ?? "" }, { "pas", entry.Wrong ?? "" } });
                manifest["glossary"] = glossary;
            }
            // Le carnet de corrections (2.2.0) : écrit seulement s'il a des lignes.
            if (project.Notebook.Count > 0)
            {
                var notebook = new List<object>();
                foreach (var entry in project.Notebook)
                {
                    var line = new Dictionary<string, object>();
                    line["id"] = entry.Id;
                    line["item"] = entry.ItemId;
                    if (entry.ItemTitle.Length > 0) line["title"] = entry.ItemTitle;
                    line["passage"] = entry.Passage;
                    if (entry.Before.Length > 0) line["before"] = entry.Before;
                    if (entry.After.Length > 0) line["after"] = entry.After;
                    if (entry.Rank > 0) line["rank"] = entry.Rank;
                    if (entry.Twins > 1) line["twins"] = entry.Twins;
                    if (entry.Proposal.Length > 0) line["proposal"] = entry.Proposal;
                    if (entry.Note.Length > 0) line["note"] = entry.Note;
                    if (entry.Author.Length > 0) line["author"] = entry.Author;
                    if (entry.Origin.Length > 0) line["origin"] = entry.Origin;
                    if (entry.Rule.Length > 0) line["rule"] = entry.Rule;
                    if (entry.NoteId.Length > 0) line["noteId"] = entry.NoteId;
                    line["state"] = entry.State;
                    if (entry.Manual) line["manual"] = true;
                    if (entry.Created.Length > 0) line["created"] = entry.Created;
                    notebook.Add(line);
                }
                manifest["notebook"] = notebook;
            }
            // Ce que la dernière analyse a vu (2.2.0) : des empreintes, par écrit.
            if (project.ProofSeen.Count > 0)
            {
                var seen = new Dictionary<string, object>();
                foreach (var pair in project.ProofSeen)
                {
                    var one = new Dictionary<string, object>();
                    one["p"] = string.Join(",", new List<string>(pair.Value.Paragraphs).ToArray());
                    one["a"] = string.Join(",", new List<string>(pair.Value.Alerts).ToArray());
                    seen[pair.Key] = one;
                }
                manifest["proofSeen"] = seen;
            }
            // Le profil de correction (2.2.0) : écrit seulement si le projet a le sien.
            if (project.ProofProfile != null) manifest["proofProfile"] = project.ProofProfile.ToJson();
            // Les natures libres pour les Marabook d'avant le schéma (1.1.0) : celles
            // du schéma hors livrées, plus l'ancienne liste.
            var legacyKinds = project.RelationSchema.FreeNames();
            foreach (var kind in project.RelationKinds) if (!legacyKinds.Contains(kind)) legacyKinds.Add(kind);
            if (legacyKinds.Count > 0)
                manifest["relationKinds"] = new List<object>(legacyKinds.ToArray());
            // Le schéma des relations (1.1.0) : écrit seulement s'il diffère du livré.
            if (!project.RelationSchema.SameAs(RelationSchema.Defaults()))
            {
                var kinds = new List<object>();
                foreach (var kind in project.RelationSchema.Kinds)
                {
                    var k = new Dictionary<string, object>();
                    k["name"] = kind.Name ?? "";
                    k["family"] = kind.Family ?? "";
                    k["gender"] = kind.Gender.ToString();
                    k["generation"] = kind.Generation;
                    k["lane"] = LaneName(kind.Lane);
                    k["slot"] = kind.Slot;
                    if (!string.IsNullOrEmpty(kind.Reciprocal)) k["reciprocal"] = kind.Reciprocal;
                    kinds.Add(k);
                }
                manifest["relationSchema"] = kinds;
            }
            if (project.Recents.Count > 0) // v18 — tels quels, morts compris (purge au chargement)
            {
                var recents = new List<object>();
                foreach (var recent in project.Recents)
                {
                    var r = new Dictionary<string, object>();
                    r["id"] = recent.ItemId;
                    r["date"] = recent.Date;
                    recents.Add(r);
                }
                manifest["recents"] = recents;
            }
            if (!string.IsNullOrEmpty(project.SidePinId)) manifest["sidePin"] = project.SidePinId; // v21
            if (!string.IsNullOrEmpty(project.ActiveScopeId)) manifest["activeProject"] = project.ActiveScopeId; // v39
            if (project.OpenTabs.Count > 0) // v42 — la rangée d'onglets telle quelle
            {
                manifest["tabs"] = new List<object>(project.OpenTabs.ToArray());
                if (project.ActiveTab > 0) manifest["activeTab"] = project.ActiveTab;
            }
            if (project.GraphLayout.Count > 0) // v43 — la disposition du graphe relationnel
            {
                var layout = new List<object>();
                foreach (var pair in project.GraphLayout)
                {
                    var g = new Dictionary<string, object>();
                    g["id"] = pair.Key;
                    g["x"] = pair.Value.X;
                    g["y"] = pair.Value.Y;
                    if (pair.Value.Pinned) g["pin"] = true;
                    layout.Add(g);
                }
                manifest["graphLayout"] = layout;
            }
            if (project.Encyclopedia != null) // v45 — les options de l'Encyclopédie
            {
                var e = project.Encyclopedia;
                var o = new Dictionary<string, object>();
                o["format"] = e.Format ?? EncyclopediaOptions.FormatHtml;
                o["title"] = e.Title ?? "";
                o["subtitle"] = e.Subtitle ?? "";
                o["author"] = e.Author ?? "";
                o["bodyFont"] = e.BodyFont ?? "";
                o["headingFont"] = e.HeadingFont ?? "";
                o["baseSize"] = e.BaseSize;
                o["accent"] = e.Accent ?? "";
                o["dark"] = e.Dark;
                o["portraitSide"] = e.PortraitSide ?? "right";
                o["showInfobox"] = e.ShowInfobox;
                o["showRelations"] = e.ShowRelations;
                o["showPresence"] = e.ShowPresence;
                o["showRadar"] = e.ShowRadar;
                o["showTags"] = e.ShowTags;
                o["showDates"] = e.ShowDates;
                o["includeLexicon"] = e.IncludeLexicon;
                o["lexiconUndefined"] = e.LexiconUndefined;       // 1/11 (remplace « lexiconOnlyDefined », relu à l'envers)
                o["lexiconExcludeNames"] = e.LexiconExcludeNames; // 1/11
                o["lexiconAllProjects"] = e.LexiconAllProjects;
                o["includeEmptySheets"] = e.IncludeEmptySheets;
                if (!string.IsNullOrEmpty(e.ExceptTag)) o["exceptTag"] = e.ExceptTag; // 20/11
                if (!e.IncludeMaps) o["includeMaps"] = false; // 20/11 : clé facultative, vraie d'office
                if (!string.IsNullOrEmpty(e.CoverImageId)) o["coverImageId"] = e.CoverImageId;
                o["openAfter"] = e.OpenAfter; // 1/11 : ce qui est entré dans la fenêtre est gardé (clés additives)
                if (e.SheetIds != null && e.SheetIds.Count > 0) o["sheetIds"] = new List<object>(e.SheetIds.ToArray());
                manifest["encyclopedia"] = o;
            }
            manifest["createdAt"] = project.CreatedAt;
            manifest["modifiedAt"] = project.ModifiedAt;
            if (!string.IsNullOrEmpty(project.SaveId)) manifest["saveId"] = project.SaveId; // l'empreinte (1.0.3, clé additive : les versions d'avant l'ignorent)
            manifest["page"] = BuildPageSetup(project.Page);
            if (project.Journal.DailyGoal > 0 || project.Journal.Days.Count > 0 || project.Journal.Sprints.Count > 0)
            {
                var journal = new Dictionary<string, object>();
                if (project.Journal.DailyGoal > 0)
                    journal["goal"] = (double)project.Journal.DailyGoal;
                if (project.Journal.LastCelebrated != null)
                    journal["praised"] = project.Journal.LastCelebrated;
                var days = new List<object>();
                foreach (var day in project.Journal.Days)
                {
                    if (day.Words <= 0) continue;
                    var entry = new Dictionary<string, object>();
                    entry["d"] = day.Date;
                    entry["w"] = (double)day.Words;
                    days.Add(entry);
                }
                if (days.Count > 0) journal["days"] = days;
                if (project.Journal.Sprints.Count > 0) // v23
                {
                    var sprints = new List<object>();
                    foreach (var sprint in project.Journal.Sprints)
                    {
                        var s = new Dictionary<string, object>();
                        s["d"] = sprint.Date;
                        s["m"] = sprint.Minutes;
                        s["e"] = sprint.Elapsed;
                        s["w"] = sprint.Words;
                        s["g"] = sprint.Goal;
                        sprints.Add(s);
                    }
                    journal["sprints"] = sprints;
                }
                manifest["journal"] = journal;
            }
            var roots = new List<object>();
            foreach (var root in project.Roots) roots.Add(BuildNode(root, 0));
            manifest["binder"] = roots;
            return manifest;
        }

        private static Dictionary<string, object> BuildPageSetup(PageSetup page)
        {
            var p = new Dictionary<string, object>();
            p["widthMm"] = page.PageWidthMm;
            p["heightMm"] = page.PageHeightMm;
            p["marginTopMm"] = page.MarginTopMm;
            p["marginBottomMm"] = page.MarginBottomMm;
            p["marginLeftMm"] = page.MarginLeftMm;
            p["marginRightMm"] = page.MarginRightMm;
            p["columns"] = (double)page.Columns;
            // Lot D (05/12) : la gouttière n'est écrite que si elle n'est pas celle d'office.
            if (Math.Abs(page.ColumnGapMm - PageSetup.DefaultColumnGapMm) > 0.001) p["columnGapMm"] = page.ColumnGapMm;
            if (page.BaselineGrid) p["baselineGrid"] = true;
            if (page.BaselineStepPt > 0) p["baselineStepPt"] = page.BaselineStepPt;
            if (page.ShowBaselineGrid) p["showBaselineGrid"] = true;
            p["showMargins"] = page.ShowMarginGuides;
            if (page.ShowBleed) p["showBleed"] = true;
            p["lineNumbers"] = page.LineNumbers;
            p["hyphenation"] = page.Hyphenation;
            p["footerNumbers"] = page.FooterPageNumbers;
            p["footerFont"] = page.FooterFont;
            p["footerSizePt"] = page.FooterSizePt;
            return p;
        }

        private static Dictionary<string, object> BuildNode(BinderItem item, int depth)
        {
            // Une arborescence pathologique (cycle Parent/Children, fichier
            // trafiqué) ferait déborder la pile — irrattrapable en .NET : le
            // processus meurt sans message ET sans sauvegarde. On lève propre.
            if (depth > MaxTreeDepth)
                throw new InvalidOperationException(
                    "L'arborescence de la Pile dépasse " + MaxTreeDepth
                    + " niveaux : probable cycle. Enregistrement interrompu.");
            var node = new Dictionary<string, object>();
            node["id"] = item.Id;
            node["title"] = item.Title;
            node["kind"] = item.Kind == ItemKind.Category ? "category"
                         : item.Kind == ItemKind.Folder ? "folder"
                         : item.Kind == ItemKind.Sheet ? "sheet"
                         : item.Kind == ItemKind.Media ? "media"
                         : item.Kind == ItemKind.Book ? "book"
                         : item.Kind == ItemKind.Plan ? "plan"
                         : item.Kind == ItemKind.MindMap ? "mindmap"
                         : item.Kind == ItemKind.Timeline ? "timeline"
                         : item.Kind == ItemKind.Map ? "worldmap"
                         : item.Kind == ItemKind.PageTemplate ? "pagetpl" : "text";
            if (item.CategoryKey != null) node["category"] = item.CategoryKey;
            if (item.Page != null) node["page"] = BuildPageSetup(item.Page);
            if (item.Header != null) node["header"] = GabaritFile.BuildHeaderFooter(item.Header);
            if (item.Footer != null) node["footer"] = GabaritFile.BuildHeaderFooter(item.Footer);
            if (item.PageTemplateId != null) node["pageTemplate"] = item.PageTemplateId;
            // LE CHAPITRAGE (02/12) : "chaptering" remplace "extra" — un objet où ne figurent que
            // les réglages posés ; omis sur un chapitre ordinaire. Une table des matières l'écrit
            // toujours (même vide) : sans lui, c'est une page d'AVANT le chapitrage, à convertir.
            var chaptering = new Dictionary<string, object>();
            if (item.OffPagination) chaptering["offPagination"] = true;
            if (item.NoFolio) chaptering["noFolio"] = true;
            if (item.NotChapter) chaptering["notChapter"] = true;
            if (item.OffToc) chaptering["offToc"] = true;
            if (item.OffStory) chaptering["offStory"] = true;
            if (item.OffCharts) chaptering["offCharts"] = true;
            if (chaptering.Count > 0 || item.IsToc) node["chaptering"] = chaptering;
            if (item.IsToc) node["toc"] = true;
            if (item.Toc != null && !item.Toc.IsDefault) node["tocSettings"] = BuildTocSettings(item.Toc); // v49
            if (item.ExtraSection != null) node["extraSection"] = item.ExtraSection; // v26
            if (item.ExtraKind != null) node["extraKind"] = item.ExtraKind;          // v26
            if (item.IsOutOfBook) node["outOfBook"] = true; // v34 (29/09) : le dossier « Hors-livre » d'un livre — omis au défaut
            if (item.Kind == ItemKind.PageTemplate)
            {
                if (item.TemplateColor != null) node["chip"] = item.TemplateColor;
                if (item.HeaderRecto != null) node["headerRecto"] = GabaritFile.BuildHeaderFooter(item.HeaderRecto);
                if (item.FooterRecto != null) node["footerRecto"] = GabaritFile.BuildHeaderFooter(item.FooterRecto);
                if (item.HeaderVerso != null) node["headerVerso"] = GabaritFile.BuildHeaderFooter(item.HeaderVerso);
                if (item.FooterVerso != null) node["footerVerso"] = GabaritFile.BuildHeaderFooter(item.FooterVerso);
                if (item.HeaderGapMm != 0) node["headerGapMm"] = item.HeaderGapMm;
                if (item.FooterGapMm != 0) node["footerGapMm"] = item.FooterGapMm;
                if (item.HeaderHideFirst) node["headerHideFirst"] = true;
                if (item.FooterHideFirst) node["footerHideFirst"] = true;
                if (item.HeaderHideEmpty) node["headerHideEmpty"] = true; // 2.1.0 (29/12) : champs facultatifs, pas de saut de version
                if (item.FooterHideEmpty) node["footerHideEmpty"] = true;
            }
            if (item.Kind == ItemKind.Timeline && item.Timeline != null) node["timeline"] = TimelineJson.BuildTimeline(item.Timeline); // v46
            if (item.Kind == ItemKind.Map && item.Map != null) node["map"] = MapJson.Build(item.Map); // v46 (16/11)
            if (item.Kind == ItemKind.Plan && item.Plan != null)
            {
                var plan = new Dictionary<string, object>();
                if (item.Plan.LinkedItemId != null) plan["link"] = item.Plan.LinkedItemId;
                if (item.Plan.ColumnWord != PlanInfo.DefaultColumnWord) plan["columnWord"] = item.Plan.ColumnWord;
                var columns = new List<object>();
                foreach (var column in item.Plan.Columns)
                {
                    var c = new Dictionary<string, object>();
                    c["id"] = column.Id;
                    c["title"] = column.Title;
                    if (column.LinkedTextId != null) c["text"] = column.LinkedTextId;
                    var entries = new List<object>();
                    foreach (var entry in column.Entries)
                    {
                        var e = new Dictionary<string, object>();
                        e["id"] = entry.Id;
                        e["kind"] = entry.Kind;
                        e["text"] = entry.Text;
                        if (entry.Color != null) e["color"] = entry.Color;
                        e["intensity"] = entry.Intensity;
                        entries.Add(e);
                    }
                    c["entries"] = entries;
                    columns.Add(c);
                }
                plan["columns"] = columns;
                node["plan"] = plan;
            }
            if (item.Kind == ItemKind.Book && item.Book != null)
            {
                var book = new Dictionary<string, object>();
                if (item.Book.Title.Length > 0) book["title"] = item.Book.Title; // 01/10
                if (item.Book.Series) book["series"] = true;
                if (item.Book.SeriesNumber.Length > 0) book["seriesNumber"] = item.Book.SeriesNumber;
                if (item.Book.Subtitle.Length > 0) book["subtitle"] = item.Book.Subtitle;
                if (item.Book.AuthorOverride.Length > 0) book["author"] = item.Book.AuthorOverride;
                if (item.Book.Publisher.Length > 0) book["publisher"] = item.Book.Publisher;
                if (item.Book.Collection.Length > 0) book["collection"] = item.Book.Collection;
                if (item.Book.Isbn.Length > 0) book["isbn"] = item.Book.Isbn;
                if (item.Book.Year.Length > 0) book["year"] = item.Book.Year;
                if (item.Book.Genre.Length > 0) book["genre"] = item.Book.Genre;
                if (item.Book.Audience.Length > 0) book["audience"] = item.Book.Audience;
                if (item.Book.Themes.Count > 0) book["themes"] = new List<object>(item.Book.Themes.ToArray());
                if (item.Book.Pitch.Length > 0) book["pitch"] = item.Book.Pitch;
                if (item.Book.BackCover.Length > 0) book["backCover"] = item.Book.BackCover;
                book["bleedMm"] = item.Book.BleedMm;
                if (item.Book.ChapterGoal > 0) book["chapterGoal"] = item.Book.ChapterGoal;
                if (!item.Book.FlowWarnings) book["flowWarnings"] = false; // v40 : avertissements d'enchaînement débrayés
                if (item.Book.ChartExcluded.Count > 0) book["chartExcluded"] = new List<object>(item.Book.ChartExcluded.ToArray()); // 2.0.0 : textes écartés du graphique des statistiques
                if (item.Book.ProofExcluded.Count > 0) book["proofExcluded"] = new List<object>(item.Book.ProofExcluded.ToArray()); // 2.2.0 : écrits exclus des relevés de correction
                if (item.Book.PrintDismissed.Count > 0) book["printDismissed"] = new List<object>(item.Book.PrintDismissed.ToArray()); // 2.2.0 : points écartés du contrôle avant impression (clé facultative)
                if (item.Book.Deadline.Length > 0) book["deadline"] = item.Book.Deadline; // v23
                if (item.Book.SizeGoal > 0) book["sizeGoal"] = item.Book.SizeGoal;
                if (item.Book.SizeUnit != "words") book["sizeUnit"] = item.Book.SizeUnit;
                book["template"] = BuildPageSetup(item.Book.Template);
                node["book"] = book;
            }
            if (!string.IsNullOrEmpty(item.Synopsis)) node["synopsis"] = item.Synopsis;
            if (!string.IsNullOrEmpty(item.Notes)) node["notes"] = item.Notes;
            if (item.Icon != null) node["icon"] = item.Icon;
            if (item.Status != null) node["status"] = item.Status;
            if (!string.IsNullOrEmpty(item.Author)) node["author"] = item.Author; // 2.2.0 : l'auteur de l'écrit, s'il a le sien
            if (item.CardColor != null) node["cardColor"] = item.CardColor;
            if (item.Pinned) node["pinned"] = true; // v18 — omis au défaut
            if (item.ImageId != null) node["image"] = item.ImageId;
            // L'objectif et la limite d'un écrit (v41) — omis sans valeur ; l'unité
            // telle quelle (TextGoal.Normalize à la lecture d'usage), omise en mots.
            if (item.Goal > 0) node["goal"] = item.Goal;
            if (!string.IsNullOrEmpty(item.GoalUnit) && item.GoalUnit != TextGoal.Words) node["goalUnit"] = item.GoalUnit;
            if (item.Limit > 0) node["limit"] = item.Limit;
            if (!string.IsNullOrEmpty(item.LimitUnit) && item.LimitUnit != TextGoal.Words) node["limitUnit"] = item.LimitUnit;
            if (item.Tags.Count > 0) node["tags"] = new List<object>(item.Tags.ToArray()); // v41 — les fiches, mais rien ne se perd ailleurs
            if (item.ProofIgnored.Count > 0) node["proofIgnored"] = new List<object>(item.ProofIgnored.ToArray()); // v44
            if (item.ProofHere.Count > 0) // 01/12 — les « ignorés ici », champ optionnel sans changement de version
            {
                var spots = new List<object>();
                foreach (var spot in item.ProofHere)
                {
                    var spotNode = new Dictionary<string, object>();
                    spotNode["rule"] = spot.Rule;
                    if (spot.Word.Length > 0) spotNode["word"] = spot.Word;
                    spotNode["start"] = spot.Start;
                    spotNode["anchor"] = spot.Anchor;
                    if (spot.Excerpt.Length > 0) spotNode["excerpt"] = spot.Excerpt;
                    if (spot.Message.Length > 0) spotNode["message"] = spot.Message;
                    spots.Add(spotNode);
                }
                node["proofHere"] = spots;
            }
            if (item.View != null && item.View.Length == 5) // 02/12 — où l'on a laissé l'écrit
            {
                var view = new List<object>();
                foreach (var value in item.View) view.Add(value);
                node["view"] = view;
            }
            if (item.Kind == ItemKind.Text && Scenes.HasAny(item)) node["scenes"] = SceneNodes(item.Scenes); // v46, 21/11
            if (item.Kind == ItemKind.Sheet)
            {
                if (item.TemplateId != null) node["template"] = item.TemplateId;
                if (item.CategoryId != null) node["sheetCategory"] = item.CategoryId;
                if (item.FieldValues.Count > 0)
                {
                    var fields = new Dictionary<string, object>();
                    foreach (var kv in item.FieldValues)
                        if (!string.IsNullOrEmpty(kv.Value)) fields[kv.Key] = kv.Value;
                    if (fields.Count > 0) node["fields"] = fields;
                }
                if (item.ModuleValues.Count > 0) // v27
                {
                    var modules = new Dictionary<string, object>();
                    foreach (var module in item.ModuleValues)
                    {
                        var values = new Dictionary<string, object>();
                        foreach (var kv in module.Value)
                            if (!string.IsNullOrEmpty(kv.Value)) values[kv.Key] = kv.Value;
                        modules[module.Key] = values;
                    }
                    node["modules"] = modules;
                }
                if (item.FreeInfo.Count > 0)
                {
                    var info = new List<object>();
                    foreach (var entry in item.FreeInfo)
                    {
                        var e = new Dictionary<string, object>();
                        e["id"] = entry.Id;
                        e["title"] = entry.Title;
                        e["value"] = entry.Value;
                        if (entry.Group.Length > 0) e["group"] = entry.Group;
                        if (entry.Kind != "text") e["kind"] = entry.Kind; // v22
                        if (entry.Options.Count > 0) e["options"] = new List<object>(entry.Options.ToArray());
                        info.Add(e);
                    }
                    node["info"] = info;
                }
                if (item.Relations.Count > 0)
                {
                    var relations = new List<object>();
                    foreach (var relation in item.Relations)
                    {
                        var r = new Dictionary<string, object>();
                        r["id"] = relation.Id;
                        r["kind"] = relation.Kind;
                        if (relation.TargetId != null) r["target"] = relation.TargetId;
                        if (relation.Name.Length > 0) r["name"] = relation.Name;
                        relations.Add(r);
                    }
                    node["relations"] = relations;
                }
                if (item.Dissonances.Count > 0) // v46 : sauts dans le temps et points de référence
                {
                    var dissonances = new List<object>();
                    foreach (var entry in item.Dissonances)
                    {
                        var d = new Dictionary<string, object>();
                        d["id"] = entry.Id;
                        d["kind"] = entry.Kind;
                        if (entry.SystemId != null) d["system"] = entry.SystemId;
                        d["from"] = entry.From;
                        if (entry.IsReference) d["age"] = (double)entry.Age; else d["to"] = entry.To;
                        dissonances.Add(d);
                    }
                    node["dissonances"] = dissonances;
                }
                if (item.RadarValues.Count > 0) // v22
                {
                    var radar = new Dictionary<string, object>();
                    foreach (var kv in item.RadarValues) if (kv.Value != 0) radar[kv.Key] = kv.Value;
                    if (radar.Count > 0) node["radar"] = radar;
                }
                if (item.Evolution.Count > 0) // v21
                {
                    var steps = new List<object>();
                    foreach (var step in item.Evolution)
                    {
                        var s = new Dictionary<string, object>();
                        s["id"] = step.Id;
                        if (step.TextId != null) s["text"] = step.TextId;
                        if (!string.IsNullOrEmpty(step.Title)) s["title"] = step.Title; // v25
                        s["note"] = step.Note ?? "";
                        steps.Add(s);
                    }
                    node["evolution"] = steps;
                }
            }
            if (item.Kind == ItemKind.Media && item.MediaExtension != null)
                node["mediaExt"] = item.MediaExtension;
            if (item.Children.Count > 0)
            {
                var children = new List<object>();
                foreach (var child in item.Children) children.Add(BuildNode(child, depth + 1));
                node["children"] = children;
            }
            return node;
        }

        public static Dictionary<string, object> BuildStyles(StyleSheet sheet)
        {
            var root = new Dictionary<string, object>();
            var list = new List<object>();
            foreach (var style in sheet.Styles)
            {
                var s = new Dictionary<string, object>();
                s["id"] = style.Id;
                s["name"] = style.Name;
                if (style.Scope != ParagraphStyle.ScopeGlobal) s["scope"] = style.Scope; // v28
                if (style.OwnerId != null) s["owner"] = style.OwnerId;
                if (style.Content != null) s["content"] = style.Content;
                if (!string.IsNullOrEmpty(style.Shortcut)) s["shortcut"] = style.Shortcut; // v38
                s["font"] = style.FontFamily;
                s["size"] = style.FontSize;
                if (style.Bold) s["bold"] = true;
                if (style.Italic) s["italic"] = true;
                if (style.Weight != null) s["weight"] = style.Weight; // la variante de police (01/10)
                if (style.Color != null) s["color"] = style.Color;
                s["align"] = style.Align;
                if (style.SpaceBefore != 0) s["spaceBefore"] = style.SpaceBefore;
                if (style.SpaceAfter != 0) s["spaceAfter"] = style.SpaceAfter;
                if (style.FirstLineIndent != 0) s["firstIndent"] = style.FirstLineIndent;
                if (style.LeftIndent != 0) s["leftIndent"] = style.LeftIndent;
                if (style.RightIndent != 0) s["rightIndent"] = style.RightIndent;
                if (style.LastLineIndent != 0) s["lastIndent"] = style.LastLineIndent;
                s["lineHeight"] = style.LineHeight;
                if (!style.Ligatures) s["ligatures"] = false;
                if (!style.Kerning) s["kerning"] = false; // 20/11
                if (!style.HyphenationEnabled) s["hyphen"] = false;
                if (style.HyphenMinWordLength != 5) s["hyphenWord"] = (double)style.HyphenMinWordLength;
                if (style.HyphenMinBefore != 2) s["hyphenBefore"] = (double)style.HyphenMinBefore;
                if (style.HyphenMinAfter != 2) s["hyphenAfter"] = (double)style.HyphenMinAfter;
                if (style.HyphenConsecutiveLimit != 3) s["hyphenLimit"] = (double)style.HyphenConsecutiveLimit;
                if (style.JustifyWordMin != 80) s["jWordMin"] = style.JustifyWordMin;
                if (style.JustifyWordOpt != 100) s["jWordOpt"] = style.JustifyWordOpt;
                if (style.JustifyWordMax != 115) s["jWordMax"] = style.JustifyWordMax;
                if (style.JustifyLetterMin != 0) s["jLetterMin"] = style.JustifyLetterMin;
                if (style.JustifyLetterOpt != 0) s["jLetterOpt"] = style.JustifyLetterOpt;
                if (style.JustifyLetterMax != 0) s["jLetterMax"] = style.JustifyLetterMax;
                if (style.JustifyGlyphMin != 100) s["jGlyphMin"] = style.JustifyGlyphMin;
                if (style.JustifyGlyphOpt != 100) s["jGlyphOpt"] = style.JustifyGlyphOpt;
                if (style.JustifyGlyphMax != 100) s["jGlyphMax"] = style.JustifyGlyphMax;
                if (style.AutoLeadingPercent != 120) s["autoLeading"] = style.AutoLeadingPercent;
                if (!style.KeepWithPrevious) s["keepPrev"] = false;
                if (style.KeepNextLines != 0) s["keepNext"] = (double)style.KeepNextLines;
                if (style.KeepLinesTogether) s["keepLines"] = true;
                if (style.TabLeader != null) s["tabLeader"] = style.TabLeader; // v49 : la tabulation de conduite
                list.Add(s);
            }
            root["styles"] = list;
            return root;
        }

        private static Dictionary<string, object> BuildTemplates(Project project)
        {
            var root = new Dictionary<string, object>();
            var list = new List<object>();
            foreach (var template in project.Templates)
            {
                var t = new Dictionary<string, object>();
                t["id"] = template.Id;
                t["name"] = template.Name;
                t["fields"] = BuildFields(template.Fields);
                if (template.Sections.Count > 0) // v19
                    t["sections"] = new List<object>(template.Sections.ToArray());
                if (template.Relations) t["relations"] = true; // v19 — omis faux
                if (template.Tracking || template.TrackingScope.Count > 0) // v25 — le suivi et son amplitude
                {
                    var tracking = new Dictionary<string, object>();
                    tracking["on"] = template.Tracking;
                    if (template.TrackingScope.Count > 0)
                        tracking["scope"] = new List<object>(template.TrackingScope.ToArray());
                    t["tracking"] = tracking;
                }
                if (template.Evolution) t["evolution"] = true; // v25 — omis faux
                if (template.Radar || template.RadarAxes.Count > 0) // v22
                {
                    var radar = new Dictionary<string, object>();
                    radar["on"] = template.Radar;
                    radar["max"] = template.RadarMax;
                    if (template.RadarName != SheetTemplate.DefaultRadarName) radar["name"] = template.RadarName;
                    var axes = new List<object>();
                    foreach (var axis in template.RadarAxes)
                    {
                        var a = new Dictionary<string, object>();
                        a["id"] = axis.Id;
                        a["name"] = axis.Name;
                        axes.Add(a);
                    }
                    radar["axes"] = axes;
                    t["radar"] = radar;
                }
                list.Add(t);
            }
            root["templates"] = list;
            // v11 — les catégories de fiches, dans leur ordre d'affichage.
            var categories = new List<object>();
            foreach (var category in project.SheetCategories)
            {
                var c = new Dictionary<string, object>();
                c["id"] = category.Id;
                c["name"] = category.Name;
                if (category.TemplateId != null) c["template"] = category.TemplateId;
                if (category.IsSub) c["parent"] = category.ParentId; // v37
                if (category.ExtraFields.Count > 0) c["fields"] = BuildFields(category.ExtraFields); // v37
                if (!string.IsNullOrEmpty(category.Color)) c["color"] = category.Color; // v39
                if (!string.IsNullOrEmpty(category.Icon)) c["icon"] = category.Icon; // v41
                categories.Add(c);
            }
            root["categories"] = categories;
            return root;
        }

        /// <summary>Les champs d'un modèle — ou les champs propres d'une
        /// sous-catégorie (v37), même forme.</summary>
        private static List<object> BuildFields(List<SheetField> source)
        {
            var fields = new List<object>();
            foreach (var field in source)
            {
                var f = new Dictionary<string, object>();
                f["id"] = field.Id;
                f["name"] = field.Name;
                if (field.Kind != "text") f["kind"] = field.Kind;
                if (field.Group.Length > 0) f["group"] = field.Group;
                if (field.Options.Count > 0) f["options"] = new List<object>(field.Options.ToArray()); // v22
                fields.Add(f);
            }
            return fields;
        }

        private static void ReadFields(object node, List<SheetField> into)
        {
            var fields = Json.AsList(node);
            if (fields == null) return;
            foreach (var fieldEntry in fields)
            {
                var f = Json.AsObject(fieldEntry);
                if (f == null) continue;
                var field = new SheetField();
                var fieldId = Json.AsString(Json.Field(f, "id"));
                if (!string.IsNullOrEmpty(fieldId)) field.Id = fieldId;
                field.Name = Json.AsString(Json.Field(f, "name")) ?? "Champ";
                field.Kind = Json.AsString(Json.Field(f, "kind")) ?? "text"; // brut : Normalize à l'usage (une nature inconnue vaut texte)
                field.Group = Json.AsString(Json.Field(f, "group")) ?? "";
                var options = Json.AsList(Json.Field(f, "options")); // v22
                if (options != null)
                    foreach (var option in options)
                        if (option is string && ((string)option).Length > 0) field.Options.Add((string)option);
                into.Add(field);
            }
        }

        private static Dictionary<string, object> BuildDocument(TextDocument document)
        {
            var root = new Dictionary<string, object>();
            var paragraphs = new List<object>();
            foreach (var paragraph in document.Paragraphs)
            {
                var p = new Dictionary<string, object>();
                if (paragraph.StyleId != "body") p["style"] = paragraph.StyleId;
                if (paragraph.AlignOverride != null) p["align"] = paragraph.AlignOverride;
                if (paragraph.ListKind != null) p["list"] = paragraph.ListKind;
                if (paragraph.ListKind != null && paragraph.ListLevel > 0) p["listLevel"] = paragraph.ListLevel; // v40
                if (paragraph.Indent.HasValue) p["indent"] = paragraph.Indent.Value;
                if (paragraph.FirstIndent.HasValue) p["firstIndent"] = paragraph.FirstIndent.Value; // v25
                if (paragraph.PageBreakBefore) p["pb"] = true;
                if (paragraph.AllowWidows) p["wo"] = true; // veuves/orphelines autorisées ici
                var runs = new List<object>();
                foreach (var run in paragraph.Runs) runs.Add(WriteRunNode(run));
                p["runs"] = runs;
                paragraphs.Add(p);
            }
            root["paragraphs"] = paragraphs;
            if (Math.Abs(document.LineSpacing - 1) > 0.001) root["leading"] = document.LineSpacing; // v28
            if (document.Footnotes.Count > 0)
            {
                var notes = new List<object>();
                foreach (var note in document.Footnotes)
                {
                    var n = new Dictionary<string, object>();
                    n["id"] = note.Id;
                    n["text"] = note.Text; // la projection plate, toujours (lue par les Marabook d'avant)
                    if (note.HasFormatting) // v31 : les runs dès qu'il y a un format
                    {
                        var noteRuns = new List<object>();
                        foreach (var run in note.Runs) noteRuns.Add(WriteRunNode(run));
                        n["runs"] = noteRuns;
                    }
                    notes.Add(n);
                }
                root["footnotes"] = notes;
            }
            if (document.Annotations.Count > 0)
            {
                var annotations = new List<object>();
                foreach (var annotation in document.Annotations)
                {
                    var a = new Dictionary<string, object>();
                    a["id"] = annotation.Id;
                    a["text"] = annotation.Text;
                    if (annotation.Created.Length > 0) a["created"] = annotation.Created;
                    if (annotation.Resolved) a["resolved"] = true;
                    if (!string.IsNullOrEmpty(annotation.Author)) a["author"] = annotation.Author; // v47
                    if (!string.IsNullOrEmpty(annotation.Kind)) a["kind"] = annotation.Kind;
                    if (!string.IsNullOrEmpty(annotation.Source)) a["source"] = annotation.Source;
                    annotations.Add(a);
                }
                root["annotations"] = annotations;
            }
            return root;
        }

        // ------------------------------------------------------- reading

        public static Project Load(string path)
        {
            return Load(path, null);
        }

        /// <summary>Loads a .plot. The manifest is the only fatal entry: any
        /// other unreadable entry (text, image, media, styles) degrades to a
        /// warning so a 119/120-chapters project still opens. Warnings are
        /// collected into <paramref name="warnings"/> when provided.</summary>
        public static Project Load(string path, List<string> warnings)
        {
            PlotTiles.Install(); // les tuiles des cartes seront lues à la demande (lot 12)
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var manifestEntry = archive.GetEntry("manifest.json");
                if (manifestEntry == null)
                    throw new InvalidDataException(
                        "Le fichier ne contient pas de manifest.json : ce n'est pas un projet Marabook valide.");

                // L'index du fichier lu (1.1.0, 30/10) : l'empreinte de chaque
                // entrée, pour que le premier enregistrement de la session
                // soit déjà différentiel.
                var index = new ArchiveIndex { Path = path, Stamp = Stamp(path) };
                var manifest = Json.AsObject(Json.Parse(ReadEntry(manifestEntry, index)));
                if (manifest == null)
                    throw new InvalidDataException("Le manifeste du projet est illisible.");
                // Le LISEZMOI (21/11) n'est pas relu pour ce qu'il dit, seulement pour son empreinte :
                // identique d'un enregistrement à l'autre, il sera recopié au lieu d'être recompressé.
                var readmeEntry = archive.GetEntry(PlotReadme.EntryName);
                if (readmeEntry != null) ReadEntry(readmeEntry, index);

                var project = new Project();

                // A2 — le champ version, écrit depuis la v1, est enfin LU.
                // Absent ou illisible = v1 (fichiers de la phase 0). Supérieur
                // à FormatVersion = fichier d'un Marabook plus récent : ouvert
                // en lecture seule (la sauvegarde perdrait les champs inconnus).
                project.LoadedFormatVersion = (int)Json.AsDouble(Json.Field(manifest, "version"), 1);
                if (project.LoadedFormatVersion > FormatVersion)
                    project.ReadOnlyNewerFormat = true;
                project.Name = Json.AsString(Json.Field(manifest, "name")) ?? "Sans titre";
                project.Author = Json.AsString(Json.Field(manifest, "author")) ?? "";
                project.SaveId = Json.AsString(Json.Field(manifest, "saveId")) ?? "";
                project.GlobalStylesStamp = Json.AsString(Json.Field(manifest, "globalStylesStamp")) ?? "";
                // Le séparateur de scène d'avant la v28 (texte, police, taille
                // du manifeste) devient le style « separator » s'il manque.
                var legacySeparatorText = Json.AsString(Json.Field(manifest, "separatorText"));
                var legacySeparatorFont = Json.AsString(Json.Field(manifest, "separatorFont"));
                var legacySeparatorSize = Json.AsDouble(Json.Field(manifest, "separatorSizePt"), 0);
                var customColors = Json.AsList(Json.Field(manifest, "customColors"));
                if (customColors != null)
                    foreach (var entry in customColors)
                        if (entry is string) project.CustomColors.Add((string)entry);
                var hyphenExceptions = Json.AsList(Json.Field(manifest, "hyphenExceptions"));
                if (hyphenExceptions != null)
                    foreach (var entry in hyphenExceptions)
                        if (entry is string) project.HyphenExceptions.Add((string)entry);
                var proofIgnored = Json.AsList(Json.Field(manifest, "proofIgnored"));
                if (proofIgnored != null)
                    foreach (var entry in proofIgnored)
                        if (entry is string) project.ProofIgnored.Add((string)entry);
                // v48 — les polices incorporées : une face dont le fichier manque ou ne se lit pas est oubliée.
                project.EmbedFonts = Json.Field(manifest, "embedFonts") is bool && (bool)Json.Field(manifest, "embedFonts");
                var fontList = Json.AsList(Json.Field(manifest, "fonts"));
                if (project.EmbedFonts && fontList != null)
                    foreach (var entry in fontList)
                    {
                        var node = Json.AsObject(entry);
                        if (node == null) continue;
                        var family = Json.Field(node, "family") as string;
                        var file = Json.Field(node, "file") as string;
                        if (string.IsNullOrEmpty(family) || !IsFontEntryName(file)) continue;
                        if (!project.FontFiles.ContainsKey(file))
                        {
                            var fontEntry = archive.GetEntry(FontsFolder + file);
                            if (fontEntry == null) { Warn(warnings, "La police incorporée « " + family + " » n'a plus son fichier dans le projet : celle du poste servira."); continue; }
                            try { project.FontFiles[file] = ReadBytes(fontEntry, index); }
                            catch (Exception error) { Warn(warnings, "La police incorporée « " + family + " » est illisible (" + error.Message + ") : celle du poste servira."); continue; }
                        }
                        project.FontFaces.Add(new ProjectFontFace
                        {
                            Family = family.Trim(),
                            Weight = (int)Json.AsDouble(Json.Field(node, "weight"), 400),
                            Italic = Json.Field(node, "italic") is bool && (bool)Json.Field(node, "italic"),
                            Variable = Json.Field(node, "variable") is bool && (bool)Json.Field(node, "variable"),
                            File = file
                        });
                    }
                project.Lexicon = LexiconEntry.FromJsonList(Json.AsList(Json.Field(manifest, "lexicon")));
                project.TimeSystems = TimelineJson.ReadSystems(Json.Field(manifest, "timeSystems")); // v46
                project.Worlds = TimelineJson.ReadWorlds(Json.Field(manifest, "worlds"));
                project.Epoch = TimelineJson.ReadEpoch(Json.Field(manifest, "epoch"));
                var learnedWords = Json.AsList(Json.Field(manifest, "learnedWords"));
                if (learnedWords != null) // v9-v12 : mots nus → entrées « autre »
                {
                    var words = new List<string>();
                    foreach (var entry in learnedWords)
                        if (entry is string) words.Add((string)entry);
                    LexiconEntry.MergeWords(project.Lexicon, words);
                }
                var recents = Json.AsList(Json.Field(manifest, "recents")); // v18
                if (recents != null)
                    foreach (var entry in recents)
                    {
                        var r = Json.AsObject(entry);
                        if (r == null) continue;
                        var id = Json.AsString(Json.Field(r, "id"));
                        if (string.IsNullOrEmpty(id)) continue;
                        project.Recents.Add(new RecentEntry
                        {
                            ItemId = id,
                            Date = Json.AsString(Json.Field(r, "date")) ?? ""
                        });
                    }
                project.SidePinId = Json.AsString(Json.Field(manifest, "sidePin")); // v21
                project.ActiveScopeId = Json.AsString(Json.Field(manifest, "activeProject")); // v39
                var tabs = Json.AsList(Json.Field(manifest, "tabs")); // v42
                if (tabs != null)
                    foreach (var entry in tabs)
                        if (entry is string && ((string)entry).Length > 0) project.OpenTabs.Add((string)entry);
                project.ActiveTab = Math.Max(0, Json.AsInt(Json.Field(manifest, "activeTab"), 0));
                var layout = Json.AsList(Json.Field(manifest, "graphLayout")); // v43
                if (layout != null)
                    foreach (var entry in layout)
                    {
                        var g = Json.AsObject(entry);
                        if (g == null) continue;
                        var id = Json.AsString(Json.Field(g, "id"));
                        if (string.IsNullOrEmpty(id)) continue;
                        project.GraphLayout[id] = new GraphPosition
                        {
                            X = Json.AsDouble(Json.Field(g, "x"), 0),
                            Y = Json.AsDouble(Json.Field(g, "y"), 0),
                            Pinned = Json.AsBool(Json.Field(g, "pin"), false)
                        };
                    }
                var encyclopedia = Json.AsObject(Json.Field(manifest, "encyclopedia")); // v45
                if (encyclopedia != null)
                {
                    var d = new EncyclopediaOptions();
                    var e = new EncyclopediaOptions
                    {
                        Format = Json.AsString(Json.Field(encyclopedia, "format")) ?? d.Format,
                        Title = Json.AsString(Json.Field(encyclopedia, "title")) ?? "",
                        Subtitle = Json.AsString(Json.Field(encyclopedia, "subtitle")) ?? "",
                        Author = Json.AsString(Json.Field(encyclopedia, "author")) ?? "",
                        BodyFont = Json.AsString(Json.Field(encyclopedia, "bodyFont")) ?? "",
                        HeadingFont = Json.AsString(Json.Field(encyclopedia, "headingFont")) ?? "",
                        BaseSize = Json.AsDouble(Json.Field(encyclopedia, "baseSize"), d.BaseSize),
                        Accent = EncyclopediaOptions.SafeColor(Json.AsString(Json.Field(encyclopedia, "accent")), d.Accent),
                        Dark = Json.AsBool(Json.Field(encyclopedia, "dark"), false),
                        PortraitSide = Json.AsString(Json.Field(encyclopedia, "portraitSide")) ?? d.PortraitSide,
                        ShowInfobox = Json.AsBool(Json.Field(encyclopedia, "showInfobox"), true),
                        ShowRelations = Json.AsBool(Json.Field(encyclopedia, "showRelations"), true),
                        ShowPresence = Json.AsBool(Json.Field(encyclopedia, "showPresence"), true),
                        ShowRadar = Json.AsBool(Json.Field(encyclopedia, "showRadar"), true),
                        ShowTags = Json.AsBool(Json.Field(encyclopedia, "showTags"), true),
                        ShowDates = Json.AsBool(Json.Field(encyclopedia, "showDates"), true),
                        IncludeLexicon = Json.AsBool(Json.Field(encyclopedia, "includeLexicon"), true),
                        LexiconUndefined = Json.AsBool(Json.Field(encyclopedia, "lexiconUndefined"), !Json.AsBool(Json.Field(encyclopedia, "lexiconOnlyDefined"), false)),
                        LexiconExcludeNames = Json.AsBool(Json.Field(encyclopedia, "lexiconExcludeNames"), false),
                        LexiconAllProjects = Json.AsBool(Json.Field(encyclopedia, "lexiconAllProjects"), false),
                        IncludeEmptySheets = Json.AsBool(Json.Field(encyclopedia, "includeEmptySheets"), true),
                        ExceptTag = Json.AsString(Json.Field(encyclopedia, "exceptTag")) ?? "",
                        IncludeMaps = Json.AsBool(Json.Field(encyclopedia, "includeMaps"), true),
                        CoverImageId = Json.AsString(Json.Field(encyclopedia, "coverImageId")),
                        OpenAfter = Json.AsBool(Json.Field(encyclopedia, "openAfter"), true)
                    };
                    var sheetIds = Json.AsList(Json.Field(encyclopedia, "sheetIds")); // 1/11
                    if (sheetIds != null)
                        foreach (var entry in sheetIds)
                        {
                            var id = Json.AsString(entry);
                            if (!string.IsNullOrEmpty(id) && !e.SheetIds.Contains(id)) e.SheetIds.Add(id);
                        }
                    if (e.BaseSize < 10 || e.BaseSize > 32) e.BaseSize = d.BaseSize;
                    project.Encyclopedia = e;
                }
                // Lecture tolérante (2.2.0) : un profil abîmé ou d'une version plus récente garde ce qui se lit ;
                // ce qui n'est pas un objet vaut « pas de profil » — le projet suit alors l'application.
                project.ProofProfile = Marabook.Correction.ProofProfile.FromJson(Json.Field(manifest, "proofProfile"));
                // Lecture tolérante : une ligne sans écrit ou sans passage est laissée, un état inconnu vaut « à faire ».
                var notebook = Json.AsList(Json.Field(manifest, "notebook"));
                if (notebook != null)
                    foreach (var line in notebook)
                    {
                        var passage = Json.AsString(Json.Field(line, "passage"));
                        var itemId = Json.AsString(Json.Field(line, "item"));
                        if (string.IsNullOrEmpty(passage) || itemId == null) continue;
                        var entry = new NotebookEntry
                        {
                            ItemId = itemId, Passage = passage,
                            ItemTitle = Json.AsString(Json.Field(line, "title")) ?? "",
                            Before = Json.AsString(Json.Field(line, "before")) ?? "",
                            After = Json.AsString(Json.Field(line, "after")) ?? "",
                            Rank = Math.Max(0, Json.AsInt(Json.Field(line, "rank"), 0)),
                            Twins = Math.Max(1, Json.AsInt(Json.Field(line, "twins"), 1)),
                            Proposal = Json.AsString(Json.Field(line, "proposal")) ?? "",
                            Note = Json.AsString(Json.Field(line, "note")) ?? "",
                            Author = Json.AsString(Json.Field(line, "author")) ?? "",
                            Origin = Json.AsString(Json.Field(line, "origin")) ?? "",
                            Rule = Json.AsString(Json.Field(line, "rule")) ?? "",
                            NoteId = Json.AsString(Json.Field(line, "noteId")) ?? "",
                            Manual = Json.Field(line, "manual") is bool && (bool)Json.Field(line, "manual"),
                            Created = Json.AsString(Json.Field(line, "created")) ?? ""
                        };
                        var id = Json.AsString(Json.Field(line, "id"));
                        if (!string.IsNullOrEmpty(id)) entry.Id = id;
                        var state = Json.AsString(Json.Field(line, "state"));
                        entry.State = Array.IndexOf(NotebookEntry.States, state) >= 0 ? state : NotebookEntry.Todo;
                        project.Notebook.Add(entry);
                    }
                var proofSeen = Json.Field(manifest, "proofSeen") as Dictionary<string, object>;
                if (proofSeen != null)
                    foreach (var pair in proofSeen)
                    {
                        var seen = new ProofSeen();
                        foreach (var hash in (Json.AsString(Json.Field(pair.Value, "p")) ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) seen.Paragraphs.Add(hash);
                        foreach (var hash in (Json.AsString(Json.Field(pair.Value, "a")) ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) seen.Alerts.Add(hash);
                        project.ProofSeen[pair.Key] = seen;
                    }
                var coherenceKept = Json.AsList(Json.Field(manifest, "coherenceKept"));
                if (coherenceKept != null)
                    foreach (var entry in coherenceKept)
                        if (entry is string && !project.CoherenceKept.Contains((string)entry)) project.CoherenceKept.Add((string)entry);
                var glossary = Json.AsList(Json.Field(manifest, "glossary"));
                if (glossary != null)
                    foreach (var entry in glossary)
                    {
                        var right = Json.AsString(Json.Field(entry, "ecrire"));
                        var wrong = Json.AsString(Json.Field(entry, "pas"));
                        if (!string.IsNullOrEmpty(right) && !string.IsNullOrEmpty(wrong)) project.Glossary.Add(new GlossaryEntry { Right = right, Wrong = wrong });
                    }
                var ignoredRules = Json.AsList(Json.Field(manifest, "ignoredRules"));
                if (ignoredRules != null)
                    foreach (var entry in ignoredRules)
                        if (entry is string) project.IgnoredRules.Add((string)entry);
                // Le schéma des relations (1.1.0) d'abord, puis l'ancienne liste des
                // natures libres (déjà dans le schéma : sans doublon).
                var relationSchema = Json.AsList(Json.Field(manifest, "relationSchema"));
                if (relationSchema != null && relationSchema.Count > 0)
                {
                    var schema = new RelationSchema();
                    foreach (var entry in relationSchema)
                    {
                        var k = Json.AsObject(entry);
                        if (k == null) continue;
                        var name = Json.AsString(Json.Field(k, "name"));
                        if (string.IsNullOrEmpty(name)) continue;
                        var gender = Json.AsString(Json.Field(k, "gender")) ?? "n";
                        schema.Kinds.Add(new RelationKindInfo
                        {
                            Name = name,
                            Family = Json.AsString(Json.Field(k, "family")) ?? "",
                            Gender = gender.Length > 0 ? gender[0] : 'n',
                            Generation = (int)Json.AsDouble(Json.Field(k, "generation"), 0),
                            Lane = LaneOf(Json.AsString(Json.Field(k, "lane"))),
                            Slot = (int)Json.AsDouble(Json.Field(k, "slot"), 0),
                            Reciprocal = Json.AsString(Json.Field(k, "reciprocal"))
                        });
                    }
                    if (schema.Kinds.Count > 0)
                    {
                        schema.RestoreStatic(); // les relations familiales sont statiques (1.1.1)
                        project.RelationSchema = schema;
                    }
                }
                var relationKinds = Json.AsList(Json.Field(manifest, "relationKinds"));
                if (relationKinds != null)
                    foreach (var entry in relationKinds)
                    {
                        var kind = entry as string;
                        if (string.IsNullOrEmpty(kind)) continue;
                        if (project.RelationSchema.Find(kind) == null) project.AddRelationKind(kind);
                        else if (!project.RelationKinds.Contains(kind)) project.RelationKinds.Add(kind); // déjà dans le schéma : l'ancienne liste telle quelle
                    }
                project.CreatedAt = Json.AsString(Json.Field(manifest, "createdAt")) ?? "";
                project.ModifiedAt = Json.AsString(Json.Field(manifest, "modifiedAt")) ?? "";

                var journal = Json.AsObject(Json.Field(manifest, "journal"));
                if (journal != null)
                {
                    project.Journal.DailyGoal = (int)Json.AsDouble(Json.Field(journal, "goal"), 0);
                    project.Journal.LastCelebrated = Json.AsString(Json.Field(journal, "praised"));
                    var days = Json.AsList(Json.Field(journal, "days"));
                    if (days != null)
                        foreach (var rawDay in days)
                        {
                            var dayObj = Json.AsObject(rawDay);
                            if (dayObj == null) continue;
                            var date = Json.AsString(Json.Field(dayObj, "d"));
                            var words = (int)Json.AsDouble(Json.Field(dayObj, "w"), 0);
                            if (date != null && words > 0)
                                project.Journal.Days.Add(new JournalDay { Date = date, Words = words });
                        }
                    var sprints = Json.AsList(Json.Field(journal, "sprints")); // v23
                    if (sprints != null)
                        foreach (var rawSprint in sprints)
                        {
                            var s = Json.AsObject(rawSprint);
                            if (s == null) continue;
                            project.Journal.Sprints.Add(new SprintRecord
                            {
                                Date = Json.AsString(Json.Field(s, "d")) ?? "",
                                Minutes = Json.AsInt(Json.Field(s, "m"), 0),
                                Elapsed = Json.AsInt(Json.Field(s, "e"), 0),
                                Words = Json.AsInt(Json.Field(s, "w"), 0),
                                Goal = Json.AsInt(Json.Field(s, "g"), 0)
                            });
                        }
                }

                var stylesEntry = archive.GetEntry("styles.json");
                if (stylesEntry != null)
                    try { project.Styles = ReadStyles(ReadEntry(stylesEntry, index)); }
                    catch (Exception error)
                    {
                        project.Styles = StyleSheet.CreateDefault();
                        Warn(warnings, "Feuille de styles illisible ("
                            + error.Message + ") : styles par défaut appliqués.");
                    }
                project.Styles.EnsureSeparator(legacySeparatorText, legacySeparatorFont, legacySeparatorSize); // v28
                project.Styles.EnsureFootnoteStyle(); // v31

                var templatesEntry = archive.GetEntry("sheets/templates.json");
                if (templatesEntry != null)
                    try { ReadTemplates(ReadEntry(templatesEntry, index), project); }
                    catch (Exception error)
                    {
                        Warn(warnings, "Modèles de fiches illisibles ("
                            + error.Message + ") : les modèles par défaut "
                            + "seront recréés.");
                    }

                var page = Json.AsObject(Json.Field(manifest, "page"));
                if (page != null) project.Page = ReadPageSetup(page);

                // Les aperçus basse qualité (05/12) : rattachés à leur image une fois toutes lues.
                var previews = new Dictionary<string, byte[]>();
                foreach (var entry in archive.Entries)
                {
                    if (!entry.FullName.StartsWith(PreviewsFolder, StringComparison.Ordinal) || entry.Length <= 0 || entry.Length > 256 * 1024) continue;
                    var file = entry.FullName.Substring(PreviewsFolder.Length);
                    var dot = file.IndexOf('.');
                    if (dot <= 0) continue;
                    try { previews[file.Substring(0, dot)] = ReadBytes(entry, index); }
                    catch (Exception) { } // un aperçu illisible se refabrique : rien à signaler
                }
                foreach (var entry in archive.Entries)
                {
                    if (!entry.FullName.StartsWith("images/", StringComparison.Ordinal)) continue;
                    var file = entry.FullName.Substring("images/".Length);
                    var dot = file.IndexOf('.');
                    var id = dot < 0 ? file : file.Substring(0, dot);
                    if (id.Length == 0) continue;
                    try
                    {
                        var image = new ProjectImage { Extension = dot < 0 ? "" : file.Substring(dot) };
                        // A10 b (06/12) : ses octets restent dans le fichier — lus quand on les demandera.
                        if (index != null && index.Path != null && entry.Length > 0)
                        {
                            image.Data.PutStored(index.Path, entry.FullName, entry.Crc32, entry.Length);
                            index.Entries[entry.FullName] = new EntryDigest { Crc = entry.Crc32, Size = entry.Length }; // connue par son CRC, comme une tuile
                        }
                        else image.Bytes = ReadBytes(entry, index);
                        project.Images[id] = image;
                        byte[] preview;
                        if (previews.TryGetValue(id, out preview)) project.Images[id].Preview = preview;
                    }
                    catch (Exception error)
                    {
                        Warn(warnings, "Image « " + entry.FullName
                            + " » illisible (" + error.Message + ") : ignorée.");
                    }
                }
                // Les originaux d'imprimeur (A8, 06/12) : rattachés à leur image ; un original sans image est laissé.
                foreach (var entry in archive.Entries)
                {
                    if (!entry.FullName.StartsWith(OriginalsFolder, StringComparison.Ordinal) || entry.Length <= 0) continue;
                    var file = entry.FullName.Substring(OriginalsFolder.Length);
                    var dot = file.IndexOf('.');
                    ProjectImage owner;
                    if (dot <= 0 || !project.Images.TryGetValue(file.Substring(0, dot), out owner)) continue;
                    try
                    {
                        if (index != null && index.Path != null)
                        {
                            owner.PrintData.PutStored(index.Path, entry.FullName, entry.Crc32, entry.Length);
                            index.Entries[entry.FullName] = new EntryDigest { Crc = entry.Crc32, Size = entry.Length };
                        }
                        else owner.Original = ReadBytes(entry, index);
                        owner.OriginalExtension = file.Substring(dot);
                    }
                    catch (Exception error)
                    {
                        Warn(warnings, "L'original d'imprimeur « " + entry.FullName + " » est illisible (" + error.Message + ") : l'image reste, en RVB.");
                    }
                }
                // Les images liées à leur fichier (lot E, 07/12) : un lien sans image est oublié.
                var imageLinks = Json.AsList(Json.Field(manifest, "imageLinks"));
                if (imageLinks != null)
                    foreach (var entry in imageLinks)
                    {
                        var node = Json.AsObject(entry);
                        if (node == null) continue;
                        ProjectImage linked;
                        var linkPath = Json.AsString(Json.Field(node, "path"));
                        var linkId = Json.AsString(Json.Field(node, "id"));
                        if (string.IsNullOrEmpty(linkPath) || linkId == null || !project.Images.TryGetValue(linkId, out linked)) continue;
                        long linkTime;
                        long.TryParse(Json.AsString(Json.Field(node, "time")) ?? "", System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out linkTime);
                        linked.LinkPath = linkPath;
                        linked.LinkTime = linkTime;
                        linked.LinkSize = (long)Json.AsDouble(Json.Field(node, "size"), 0);
                    }

                var roots = Json.AsList(Json.Field(manifest, "binder"));
                if (roots != null)
                    foreach (var root in roots)
                    {
                        var item = ReadNode(root, archive, warnings, index);
                        if (item != null) project.Roots.Add(item);
                    }

                // A valid project always has its four categories, whatever the file says.
                EnsureCategory(project, "Écrits", Project.KeyWritings);
                EnsureCategory(project, "Accueil", Project.KeyHome, Project.KeyWritings); // b41, en premier
                EnsureCategory(project, "Recherche", Project.KeyResearch);
                EnsureCategory(project, "Fiches", Project.KeySheets);
                EnsureCategory(project, "Plans", Project.KeyPlans, Project.KeyDictionary); // b35, après Fiches
                EnsureCategory(project, Project.TimelinesRootTitle, Project.KeyTimelines, Project.KeyMindMaps); // 1.2.0, après Plans
                // « Frises » est devenue « Astrolabe » le 14/11 (Rémi) : la racine d'un projet d'avant suit.
                // …puis « Chronologie » le 16/11 : les frises sortent de l'Astrolabe, qui a sa racine.
                if (project.Category(Project.KeyTimelines).Title == "Frises" || project.Category(Project.KeyTimelines).Title == "Astrolabe")
                    project.Category(Project.KeyTimelines).Title = Project.TimelinesRootTitle;
                EnsureCategory(project, Project.AstrolabeRootTitle, Project.KeyAstrolabe, Project.KeyDictionary); // 16/11
                EnsureCategory(project, Project.MapsRootTitle, Project.KeyMaps, Project.KeyDictionary);           // 16/11
                EnsureCategory(project, "Cartes mentales", Project.KeyMindMaps, Project.KeyDictionary); // 22/09, après Plans
                if (project.Category(Project.KeyMindMaps) != null && project.Roots.IndexOf(project.Category(Project.KeyTimelines)) > project.Roots.IndexOf(project.Category(Project.KeyMindMaps)))
                {
                    // Un vieux projet sans Cartes mentales au moment de l'insertion : les Frises restent devant elles.
                    var timelinesRoot = project.Category(Project.KeyTimelines);
                    project.Roots.Remove(timelinesRoot);
                    project.Roots.Insert(project.Roots.IndexOf(project.Category(Project.KeyMindMaps)), timelinesRoot);
                }
                EnsureCategory(project, "Dictionnaire", Project.KeyDictionary); // b33, avant la Corbeille
                EnsureCategory(project, "Corbeille", Project.KeyTrash);

                // A5 — deux items de même id : GetEntry n'aurait relu qu'un
                // texte pour les deux. Le second reçoit un id neuf (ordre et
                // contenu conservés — les octets sont déjà en mémoire) et la
                // sauvegarde suivante ré-écrira deux entrées distinctes.
                var seenIds = new HashSet<string>();
                foreach (var item in project.AllItems())
                    if (!seenIds.Add(item.Id))
                    {
                        var old = item.Id;
                        item.Id = Guid.NewGuid().ToString("N");
                        Warn(warnings, "Deux éléments partageaient l'identifiant « "
                            + old + " » : « " + item.Title
                            + " » a reçu un identifiant neuf.");
                    }

                project.RelinkParents();
                // v18 : les récents dont l'item n'existe plus sont purgés ICI,
                // au chargement — jamais à la sauvegarde (doctrine b38).
                Recents.Purge(project);
                ReadSnapshots(archive, project, warnings, index); // v17 ; rien dans un .plot d'avant
                // v47 — les relectures ; un projet d'avant reçoit les deux fiches d'office.
                var reviewsEntry = archive.GetEntry(ReviewsEntry);
                if (reviewsEntry != null)
                    try { ReviewJson.ReadProject(project, Json.Parse(ReadEntry(reviewsEntry, index))); }
                    catch (Exception error) { Warn(warnings, "Les relectures du projet sont illisibles : " + error.Message); }
                if (project.LoadedFormatVersion < 47 && project.ReviewSheets.Count == 0)
                    project.ReviewSheets.AddRange(ReviewSheet.Defaults());
                index.SaveId = project.SaveId;
                project.DiskIndex = index;
                // Batch 31 : un projet d'avant les catégories de fiches est
                // migré ici (défauts + adoption des modèles par nom), et les
                // fiches orphelines rejoignent la catégorie de leur modèle.
                project.EnsureSheetCategories();
                // Batch 42 : sections de fiche — « Physique » → « Apparence »,
                // « Infos » → la section par défaut, sections dérivées,
                // Relations au seul Personnage — une fois, gardé par la
                // version lue.
                // 23/09 (v30, absorbe la v16 du batch 36) : le modèle
                // Personnage d'un .plot d'avant reçoit ses champs par défaut
                // (Infos / Apparence / Personnalité) — une fois.
                if (project.LoadedFormatVersion < 19) SheetDefaults.UpgradeSections(project);
                // 1.0.4 (v35) : la section Narration du Personnage (la même
                // migration, idempotente) et les trois catégories ajoutées.
                if (project.LoadedFormatVersion < 35)
                    project.AddCategoriesOfV35();
                // 1.1.0 (v41) : « Date de décès » sous le lieu de naissance —
                // la même migration, idempotente, rejouée une fois.
                if (project.LoadedFormatVersion < 41)
                    project.UpgradeCharacterTemplate();
                return project;
            }
        }

        private static void Warn(List<string> warnings, string message)
        {
            if (warnings != null) warnings.Add(message);
        }

        private static string ReadEntry(ZipArchiveEntry entry)
        {
            return ReadEntry(entry, null);
        }

        /// <summary>Le texte d'une entrée (UTF-8, BOM toléré), son empreinte
        /// notée dans l'index quand il y en a un.</summary>
        private static string ReadEntry(ZipArchiveEntry entry, ArchiveIndex index)
        {
            var bytes = ReadBytes(entry, index);
            var skip = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            return Encoding.UTF8.GetString(bytes, skip, bytes.Length - skip);
        }

        /// <summary>Les octets d'une entrée, tels quels — et leur empreinte
        /// dans l'index (1.1.0, 30/10).</summary>
        private static byte[] ReadBytes(ZipArchiveEntry entry, ArchiveIndex index)
        {
            byte[] bytes;
            using (var stream = entry.Open())
            using (var buffer = new MemoryStream(entry.Length > 0 && entry.Length < int.MaxValue ? (int)entry.Length : 0))
            {
                stream.CopyTo(buffer);
                bytes = buffer.ToArray();
            }
            if (index != null) index.Note(entry.FullName, bytes);
            return bytes;
        }

        public static StyleSheet ReadStyles(string json)
        {
            return ReadStylesNode(Json.Parse(json));
        }

        /// <summary>La feuille depuis son nœud JSON ({"styles": […]}) — le
        /// même pour styles.json et pour les styles globaux de settings.json.</summary>
        public static StyleSheet ReadStylesNode(object root)
        {
            var sheet = new StyleSheet();
            var list = Json.AsList(Json.Field(root, "styles"));
            if (list != null)
                foreach (var entry in list)
                {
                    var s = Json.AsObject(entry);
                    if (s == null) continue;
                    var style = new ParagraphStyle();
                    var id = Json.AsString(Json.Field(s, "id"));
                    if (!string.IsNullOrEmpty(id)) style.Id = id;
                    style.Name = Json.AsString(Json.Field(s, "name")) ?? "Style";
                    style.Scope = Json.AsString(Json.Field(s, "scope")) ?? ParagraphStyle.ScopeGlobal; // v28
                    style.OwnerId = Json.AsString(Json.Field(s, "owner"));
                    style.Content = Json.AsString(Json.Field(s, "content"));
                    style.Shortcut = Json.AsString(Json.Field(s, "shortcut")); // v38
                    style.FontFamily = Json.AsString(Json.Field(s, "font")) ?? "Georgia";
                    style.FontSize = Json.AsDouble(Json.Field(s, "size"), 15);
                    style.Bold = Json.AsBool(Json.Field(s, "bold"), false);
                    style.Italic = Json.AsBool(Json.Field(s, "italic"), false);
                    style.Weight = Json.AsString(Json.Field(s, "weight")); // la variante de police (01/10), null = selon Gras
                    style.Color = Json.AsString(Json.Field(s, "color"));
                    style.Align = Json.AsString(Json.Field(s, "align")) ?? "left";
                    style.SpaceBefore = Json.AsDouble(Json.Field(s, "spaceBefore"), 0);
                    style.SpaceAfter = Json.AsDouble(Json.Field(s, "spaceAfter"), 0);
                    style.FirstLineIndent = Json.AsDouble(Json.Field(s, "firstIndent"), 0);
                    style.LeftIndent = Json.AsDouble(Json.Field(s, "leftIndent"), 0);
                    style.RightIndent = Json.AsDouble(Json.Field(s, "rightIndent"), 0);
                    style.LastLineIndent = Json.AsDouble(Json.Field(s, "lastIndent"), 0);
                    // v4 files carry no lineHeight: 0 = "auto" (WPF default),
                    // preserving their look; new sheets get the 14.4 pt default.
                    style.LineHeight = Json.AsDouble(Json.Field(s, "lineHeight"), 0);
                    style.Ligatures = Json.AsBool(Json.Field(s, "ligatures"), true);
                    style.Kerning = Json.AsBool(Json.Field(s, "kerning"), true);
                    style.HyphenationEnabled = Json.AsBool(Json.Field(s, "hyphen"), true);
                    style.HyphenMinWordLength = (int)Json.AsDouble(Json.Field(s, "hyphenWord"), 5);
                    style.HyphenMinBefore = (int)Json.AsDouble(Json.Field(s, "hyphenBefore"), 2);
                    style.HyphenMinAfter = (int)Json.AsDouble(Json.Field(s, "hyphenAfter"), 2);
                    style.HyphenConsecutiveLimit = (int)Json.AsDouble(Json.Field(s, "hyphenLimit"), 3);
                    style.JustifyWordMin = Json.AsDouble(Json.Field(s, "jWordMin"), 80);
                    style.JustifyWordOpt = Json.AsDouble(Json.Field(s, "jWordOpt"), 100);
                    style.JustifyWordMax = Json.AsDouble(Json.Field(s, "jWordMax"), 115);
                    style.JustifyLetterMin = Json.AsDouble(Json.Field(s, "jLetterMin"), 0);
                    style.JustifyLetterOpt = Json.AsDouble(Json.Field(s, "jLetterOpt"), 0);
                    style.JustifyLetterMax = Json.AsDouble(Json.Field(s, "jLetterMax"), 0);
                    style.JustifyGlyphMin = Json.AsDouble(Json.Field(s, "jGlyphMin"), 100);
                    style.JustifyGlyphOpt = Json.AsDouble(Json.Field(s, "jGlyphOpt"), 100);
                    style.JustifyGlyphMax = Json.AsDouble(Json.Field(s, "jGlyphMax"), 100);
                    style.AutoLeadingPercent = Json.AsDouble(Json.Field(s, "autoLeading"), 120);
                    style.KeepWithPrevious = Json.AsBool(Json.Field(s, "keepPrev"), true);
                    style.KeepNextLines = (int)Json.AsDouble(Json.Field(s, "keepNext"), 0);
                    style.KeepLinesTogether = Json.AsBool(Json.Field(s, "keepLines"), false);
                    style.TabLeader = Json.AsString(Json.Field(s, "tabLeader")); // v49 ; omis = aucune
                    sheet.Styles.Add(style);
                }
            if (sheet.Styles.Count == 0) return StyleSheet.CreateDefault();
            if (sheet.Find("body") == null) // pathological file: still guarantee a body
                sheet.Styles.Insert(0, StyleSheet.CreateDefault().Body);
            return sheet;
        }

        private static PageSetup ReadPageSetup(Dictionary<string, object> p)
        {
            var page = new PageSetup();
            page.PageWidthMm = Json.AsDouble(Json.Field(p, "widthMm"), 210);
            page.PageHeightMm = Json.AsDouble(Json.Field(p, "heightMm"), 297);
            page.MarginTopMm = Json.AsDouble(Json.Field(p, "marginTopMm"), 25);
            page.MarginBottomMm = Json.AsDouble(Json.Field(p, "marginBottomMm"), 25);
            page.MarginLeftMm = Json.AsDouble(Json.Field(p, "marginLeftMm"), 25);
            page.MarginRightMm = Json.AsDouble(Json.Field(p, "marginRightMm"), 25);
            page.Columns = (int)Json.AsDouble(Json.Field(p, "columns"), 1);
            if (page.Columns < 1) page.Columns = 1;
            if (page.Columns > PageSetup.MaxColumns) page.Columns = PageSetup.MaxColumns;
            page.ColumnGapMm = Json.AsDouble(Json.Field(p, "columnGapMm"), PageSetup.DefaultColumnGapMm);
            if (page.ColumnGapMm < 0) page.ColumnGapMm = 0;
            if (page.ColumnGapMm > 50) page.ColumnGapMm = 50;
            page.BaselineGrid = Json.AsBool(Json.Field(p, "baselineGrid"), false);
            page.BaselineStepPt = Json.AsDouble(Json.Field(p, "baselineStepPt"), 0);
            if (page.BaselineStepPt < 0 || page.BaselineStepPt > 200) page.BaselineStepPt = 0;
            page.ShowBaselineGrid = Json.AsBool(Json.Field(p, "showBaselineGrid"), false);
            page.ShowMarginGuides = Json.AsBool(Json.Field(p, "showMargins"), true);
            page.ShowBleed = Json.AsBool(Json.Field(p, "showBleed"), false);
            page.LineNumbers = Json.AsBool(Json.Field(p, "lineNumbers"), false);
            page.Hyphenation = Json.AsBool(Json.Field(p, "hyphenation"), true); // sans effet depuis la v36 (césure par style)
            page.FooterPageNumbers = Json.AsBool(Json.Field(p, "footerNumbers"), true);
            page.FooterFont = Json.AsString(Json.Field(p, "footerFont")) ?? "Times New Roman";
            page.FooterSizePt = Json.AsDouble(Json.Field(p, "footerSizePt"), 10);
            return page;
        }

        private static void ReadTemplates(string json, Project project)
        {
            var templates = new List<SheetTemplate>();
            var root = Json.Parse(json);
            var list = Json.AsList(Json.Field(root, "templates"));
            if (list != null)
                foreach (var entry in list)
                {
                    var t = Json.AsObject(entry);
                    if (t == null) continue;
                    var template = new SheetTemplate();
                    var id = Json.AsString(Json.Field(t, "id"));
                    if (!string.IsNullOrEmpty(id)) template.Id = id;
                    template.Name = Json.AsString(Json.Field(t, "name")) ?? "Modèle";
                    ReadFields(Json.Field(t, "fields"), template.Fields);
                    var radar = Json.AsObject(Json.Field(t, "radar")); // v22
                    if (radar != null)
                    {
                        template.Radar = Json.AsBool(Json.Field(radar, "on"), false);
                        template.RadarMax = Math.Max(SheetTemplate.RadarMaxFloor, Math.Min(SheetTemplate.RadarMaxCeiling, Json.AsInt(Json.Field(radar, "max"), 5)));
                        template.RadarName = Json.AsString(Json.Field(radar, "name")) ?? SheetTemplate.DefaultRadarName;
                        var axes = Json.AsList(Json.Field(radar, "axes"));
                        if (axes != null)
                            foreach (var axisNode in axes)
                            {
                                var a = Json.AsObject(axisNode);
                                if (a == null) continue;
                                var axis = new RadarAxis();
                                var axisId = Json.AsString(Json.Field(a, "id"));
                                if (!string.IsNullOrEmpty(axisId)) axis.Id = axisId;
                                axis.Name = Json.AsString(Json.Field(a, "name")) ?? "Axe";
                                template.RadarAxes.Add(axis);
                            }
                    }
                    var sections = Json.AsList(Json.Field(t, "sections")); // v19
                    if (sections != null)
                        foreach (var section in sections)
                            if (section is string && ((string)section).Length > 0 && !template.HasSection((string)section))
                                template.Sections.Add((string)section);
                    template.Relations = Json.AsBool(Json.Field(t, "relations"), false); // v19
                    var tracking = Json.AsObject(Json.Field(t, "tracking")); // v25
                    if (tracking != null)
                    {
                        template.Tracking = Json.AsBool(Json.Field(tracking, "on"), false);
                        var scope = Json.AsList(Json.Field(tracking, "scope"));
                        if (scope != null)
                            foreach (var scopeId in scope)
                                if (scopeId is string && ((string)scopeId).Length > 0 && !template.TrackingScope.Contains((string)scopeId))
                                    template.TrackingScope.Add((string)scopeId);
                    }
                    template.Evolution = Json.AsBool(Json.Field(t, "evolution"), false); // v25
                    templates.Add(template);
                }
            // an empty list is legitimate (user deleted them all)
            project.Templates = templates;
            // v11 — les catégories ; absentes d'un vieux .plot, la migration
            // EnsureSheetCategories (fin du chargement) les comblera.
            var categories = new List<SheetCategory>();
            var categoryList = Json.AsList(Json.Field(root, "categories"));
            if (categoryList != null)
                foreach (var entry in categoryList)
                {
                    var c = Json.AsObject(entry);
                    if (c == null) continue;
                    var category = new SheetCategory();
                    var id = Json.AsString(Json.Field(c, "id"));
                    if (!string.IsNullOrEmpty(id)) category.Id = id;
                    category.Name = Json.AsString(Json.Field(c, "name")) ?? "Catégorie";
                    category.TemplateId = Json.AsString(Json.Field(c, "template"));
                    category.ParentId = Json.AsString(Json.Field(c, "parent")); // v37 — EnsureSheetCategories tranche les orphelines
                    ReadFields(Json.Field(c, "fields"), category.ExtraFields); // v37
                    category.Color = Json.AsString(Json.Field(c, "color")); // v39
                    category.Icon = Json.AsString(Json.Field(c, "icon")); // v41
                    categories.Add(category);
                }
            project.SheetCategories = categories;
        }

        private static BinderItem ReadNode(object node, ZipArchive archive, List<string> warnings, ArchiveIndex index)
        {
            var obj = Json.AsObject(node);
            if (obj == null) return null;

            var item = new BinderItem();
            var id = Json.AsString(Json.Field(obj, "id"));
            if (!string.IsNullOrEmpty(id)) item.Id = id;
            item.Title = Json.AsString(Json.Field(obj, "title")) ?? "";
            item.Synopsis = Json.AsString(Json.Field(obj, "synopsis")) ?? "";
            item.Notes = Json.AsString(Json.Field(obj, "notes")) ?? "";
            item.Icon = Json.AsString(Json.Field(obj, "icon"));
            item.Status = Json.AsString(Json.Field(obj, "status"));
            item.Author = Json.AsString(Json.Field(obj, "author")) ?? "";
            item.CardColor = Json.AsString(Json.Field(obj, "cardColor"));
            item.Pinned = Json.AsBool(Json.Field(obj, "pinned"), false); // v18
            item.ImageId = Json.AsString(Json.Field(obj, "image"));
            item.CategoryKey = Json.AsString(Json.Field(obj, "category"));

            var kind = Json.AsString(Json.Field(obj, "kind"));
            item.Kind = kind == "category" ? ItemKind.Category
                      : kind == "folder" ? ItemKind.Folder
                      : kind == "sheet" ? ItemKind.Sheet
                      : kind == "media" ? ItemKind.Media
                      : kind == "book" ? ItemKind.Book
                      : kind == "plan" ? ItemKind.Plan
                      : kind == "mindmap" ? ItemKind.MindMap
                      : kind == "timeline" ? ItemKind.Timeline
                      : kind == "worldmap" ? ItemKind.Map
                      : kind == "pagetpl" ? ItemKind.PageTemplate : ItemKind.Text;

            var ownPage = Json.AsObject(Json.Field(obj, "page"));
            if (ownPage != null) item.Page = ReadPageSetup(ownPage);
            item.Header = GabaritFile.ReadHeaderFooter(Json.Field(obj, "header"));
            item.Footer = GabaritFile.ReadHeaderFooter(Json.Field(obj, "footer"));
            item.PageTemplateId = Json.AsString(Json.Field(obj, "pageTemplate"));
            item.IsToc = Json.AsBool(Json.Field(obj, "toc"), false);
            item.Toc = ReadTocSettings(Json.AsObject(Json.Field(obj, "tocSettings"))); // v49 ; omis = tout au défaut
            item.ExtraSection = Json.AsString(Json.Field(obj, "extraSection")); // v26
            item.ExtraKind = Json.AsString(Json.Field(obj, "extraKind"));       // v26
            // LE CHAPITRAGE (02/12) : l'objet "chaptering", ou — fichier d'avant — le drapeau
            // "extra" (et une table des matières sans objet), CONVERTI en réglages qui font
            // exactement ce que faisait la page extra : comptée dans la pagination, sans folio,
            // hors chapitres, hors table des matières, hors récit ; liminaire si elle n'avait
            // pas de section. Le gabarit qu'elle portait sans effet (une page extra l'ignorait)
            // lui est retiré : il s'appliquerait désormais, et elle changerait d'allure.
            var chaptering = Json.AsObject(Json.Field(obj, "chaptering"));
            if (chaptering != null)
            {
                item.OffPagination = Json.AsBool(Json.Field(chaptering, "offPagination"), false);
                item.NoFolio = Json.AsBool(Json.Field(chaptering, "noFolio"), false);
                item.NotChapter = Json.AsBool(Json.Field(chaptering, "notChapter"), false);
                item.OffToc = Json.AsBool(Json.Field(chaptering, "offToc"), false);
                item.OffStory = Json.AsBool(Json.Field(chaptering, "offStory"), false);
                item.OffCharts = Json.AsBool(Json.Field(chaptering, "offCharts"), false);
            }
            else if (Json.AsBool(Json.Field(obj, "extra"), false) || item.IsToc)
            {
                Chaptering.Legacy(item.ExtraSection).ApplyTo(item);
                item.PageTemplateId = null;
            }
            item.IsOutOfBook = Json.AsBool(Json.Field(obj, "outOfBook"), false); // v34
            if (item.Kind == ItemKind.PageTemplate)
            {
                item.TemplateColor = Json.AsString(Json.Field(obj, "chip"));
                item.HeaderRecto = GabaritFile.ReadHeaderFooter(Json.Field(obj, "headerRecto"));
                item.FooterRecto = GabaritFile.ReadHeaderFooter(Json.Field(obj, "footerRecto"));
                item.HeaderVerso = GabaritFile.ReadHeaderFooter(Json.Field(obj, "headerVerso"));
                item.FooterVerso = GabaritFile.ReadHeaderFooter(Json.Field(obj, "footerVerso"));
                item.HeaderGapMm = Json.AsDouble(Json.Field(obj, "headerGapMm"), 0);
                item.FooterGapMm = Json.AsDouble(Json.Field(obj, "footerGapMm"), 0);
                item.HeaderHideFirst = Json.AsBool(Json.Field(obj, "headerHideFirst"), false);
                item.FooterHideFirst = Json.AsBool(Json.Field(obj, "footerHideFirst"), false);
                item.HeaderHideEmpty = Json.AsBool(Json.Field(obj, "headerHideEmpty"), false);
                item.FooterHideEmpty = Json.AsBool(Json.Field(obj, "footerHideEmpty"), false);
            }

            if (item.Kind == ItemKind.Timeline) item.Timeline = TimelineJson.ReadTimeline(Json.Field(obj, "timeline")); // v46
            if (item.Kind == ItemKind.Plan)
            {
                item.Plan = new PlanInfo();
                var plan = Json.AsObject(Json.Field(obj, "plan"));
                if (plan != null)
                {
                    item.Plan.LinkedItemId = Json.AsString(Json.Field(plan, "link"));
                    item.Plan.ColumnWord = Json.AsString(Json.Field(plan, "columnWord")) ?? PlanInfo.DefaultColumnWord;
                    var columns = Json.AsList(Json.Field(plan, "columns"));
                    if (columns != null)
                        foreach (var columnNode in columns)
                        {
                            var c = Json.AsObject(columnNode);
                            if (c == null) continue;
                            var column = new PlanColumn();
                            var columnId = Json.AsString(Json.Field(c, "id"));
                            if (!string.IsNullOrEmpty(columnId)) column.Id = columnId;
                            column.Title = Json.AsString(Json.Field(c, "title")) ?? "";
                            column.LinkedTextId = Json.AsString(Json.Field(c, "text"));
                            var entries = Json.AsList(Json.Field(c, "entries"));
                            if (entries != null)
                                foreach (var entryNode in entries)
                                {
                                    var e = Json.AsObject(entryNode);
                                    if (e == null) continue;
                                    var entry = new PlanEntry();
                                    var entryId = Json.AsString(Json.Field(e, "id"));
                                    if (!string.IsNullOrEmpty(entryId)) entry.Id = entryId;
                                    entry.Kind = Json.AsString(Json.Field(e, "kind")) == PlanEntry.KindNote
                                        ? PlanEntry.KindNote : PlanEntry.KindElement;
                                    entry.Text = Json.AsString(Json.Field(e, "text")) ?? "";
                                    entry.Color = Json.AsString(Json.Field(e, "color"));
                                    entry.Intensity = PlanIntensity.Clamp(Json.AsInt(Json.Field(e, "intensity"), 1));
                                    column.Entries.Add(entry);
                                }
                            item.Plan.Columns.Add(column);
                        }
                }
            }
            if (item.Kind == ItemKind.Book)
            {
                item.Book = new BookInfo();
                var book = Json.AsObject(Json.Field(obj, "book"));
                if (book != null)
                {
                    item.Book.Title = Json.AsString(Json.Field(book, "title")) ?? ""; // 01/10
                    item.Book.Series = Json.AsBool(Json.Field(book, "series"), false);
                    item.Book.SeriesNumber = Json.AsString(Json.Field(book, "seriesNumber")) ?? "";
                    item.Book.Subtitle = Json.AsString(Json.Field(book, "subtitle")) ?? "";
                    item.Book.AuthorOverride = Json.AsString(Json.Field(book, "author")) ?? "";
                    item.Book.Publisher = Json.AsString(Json.Field(book, "publisher")) ?? "";
                    item.Book.Collection = Json.AsString(Json.Field(book, "collection")) ?? "";
                    item.Book.Isbn = Json.AsString(Json.Field(book, "isbn")) ?? "";
                    item.Book.Year = Json.AsString(Json.Field(book, "year")) ?? "";
                    item.Book.Genre = Json.AsString(Json.Field(book, "genre")) ?? "";
                    item.Book.Audience = Json.AsString(Json.Field(book, "audience")) ?? "";
                    var themes = Json.AsList(Json.Field(book, "themes"));
                    if (themes != null)
                        foreach (var theme in themes)
                        {
                            var text = Json.AsString(theme);
                            if (!string.IsNullOrEmpty(text)) item.Book.Themes.Add(text);
                        }
                    item.Book.Pitch = Json.AsString(Json.Field(book, "pitch")) ?? "";
                    item.Book.BackCover = Json.AsString(Json.Field(book, "backCover")) ?? "";
                    item.Book.BleedMm = Json.AsDouble(Json.Field(book, "bleedMm"), 3);
                    item.Book.ChapterGoal = Math.Max(0, Json.AsInt(Json.Field(book, "chapterGoal"), 0));
                    item.Book.FlowWarnings = Json.AsBool(Json.Field(book, "flowWarnings"), true); // v40
                    var chartExcluded = Json.AsList(Json.Field(book, "chartExcluded")); // 2.0.0
                    if (chartExcluded != null)
                        foreach (var excludedId in chartExcluded)
                        {
                            var excludedText = Json.AsString(excludedId);
                            if (!string.IsNullOrEmpty(excludedText) && !item.Book.ChartExcluded.Contains(excludedText)) item.Book.ChartExcluded.Add(excludedText);
                        }
                    var proofExcluded = Json.AsList(Json.Field(book, "proofExcluded")); // 2.2.0
                    if (proofExcluded != null)
                        foreach (var excludedId in proofExcluded)
                        {
                            var excludedText = Json.AsString(excludedId);
                            if (!string.IsNullOrEmpty(excludedText) && !item.Book.ProofExcluded.Contains(excludedText)) item.Book.ProofExcluded.Add(excludedText);
                        }
                    var printDismissed = Json.AsList(Json.Field(book, "printDismissed")); // 2.2.0
                    if (printDismissed != null)
                        foreach (var dismissedKey in printDismissed)
                        {
                            var dismissedText = Json.AsString(dismissedKey);
                            if (!string.IsNullOrEmpty(dismissedText) && !item.Book.PrintDismissed.Contains(dismissedText)) item.Book.PrintDismissed.Add(dismissedText);
                        }
                    item.Book.Deadline = Json.AsString(Json.Field(book, "deadline")) ?? ""; // v23
                    item.Book.SizeGoal = Math.Max(0, Json.AsInt(Json.Field(book, "sizeGoal"), 0));
                    item.Book.SizeUnit = Json.AsString(Json.Field(book, "sizeUnit")) ?? "words";
                    var template = Json.AsObject(Json.Field(book, "template"));
                    if (template != null) item.Book.Template = ReadPageSetup(template);
                }
            }

            if (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet)
                item.Document = ReadDocument(item, archive, warnings, index);

            item.Goal = Math.Max(0, Json.AsInt(Json.Field(obj, "goal"), 0)); // v41
            item.GoalUnit = Json.AsString(Json.Field(obj, "goalUnit")) ?? TextGoal.Words;
            item.Limit = Math.Max(0, Json.AsInt(Json.Field(obj, "limit"), 0));
            item.LimitUnit = Json.AsString(Json.Field(obj, "limitUnit")) ?? TextGoal.Words;
            var tags = Json.AsList(Json.Field(obj, "tags")); // v41
            if (tags != null)
                foreach (var tagNode in tags)
                    SheetTags.Add(item, tagNode as string);
            ReadScenes(item, Json.AsList(Json.Field(obj, "scenes")));
            var proofIgnored = Json.AsList(Json.Field(obj, "proofIgnored")); // v44
            if (proofIgnored != null)
                foreach (var entry in proofIgnored)
                    if (entry is string && ((string)entry).Length > 0 && !item.ProofIgnored.Contains((string)entry))
                        item.ProofIgnored.Add((string)entry);
            var viewNode = Json.AsList(Json.Field(obj, "view")); // 02/12
            if (viewNode != null && viewNode.Count == 5)
            {
                item.View = new int[5];
                for (var v = 0; v < 5; v++) item.View[v] = v < 4 ? Math.Max(0, Json.AsInt(viewNode[v], 0)) : Json.AsInt(viewNode[v], 0); // le décalage peut être négatif
            }
            var proofHere = Json.AsList(Json.Field(obj, "proofHere")); // 01/12 — les « ignorés ici »
            if (proofHere != null)
                foreach (var entry in proofHere)
                {
                    var anchor = Json.AsString(Json.Field(entry, "anchor"));
                    if (string.IsNullOrEmpty(anchor)) continue;
                    item.ProofHere.Add(new ProofSpot
                    {
                        Rule = Json.AsString(Json.Field(entry, "rule")) ?? "",
                        Word = Json.AsString(Json.Field(entry, "word")) ?? "",
                        Start = Json.AsInt(Json.Field(entry, "start"), 0),
                        Anchor = anchor,
                        Excerpt = Json.AsString(Json.Field(entry, "excerpt")) ?? "",
                        Message = Json.AsString(Json.Field(entry, "message")) ?? ""
                    });
                }
            if (item.Kind == ItemKind.Sheet)
            {
                item.TemplateId = Json.AsString(Json.Field(obj, "template"));
                item.CategoryId = Json.AsString(Json.Field(obj, "sheetCategory"));
                var fields = Json.AsObject(Json.Field(obj, "fields"));
                if (fields != null)
                    foreach (var kv in fields)
                        if (kv.Value is string) item.FieldValues[kv.Key] = (string)kv.Value;
                var modules = Json.AsObject(Json.Field(obj, "modules")); // v27
                if (modules != null)
                    foreach (var module in modules)
                    {
                        var values = new Dictionary<string, string>();
                        var moduleNode = Json.AsObject(module.Value);
                        if (moduleNode != null)
                            foreach (var kv in moduleNode)
                                if (kv.Value is string) values[kv.Key] = (string)kv.Value;
                        item.ModuleValues[module.Key] = values;
                    }
                var info = Json.AsList(Json.Field(obj, "info"));
                if (info != null)
                    foreach (var infoEntry in info)
                    {
                        var e = Json.AsObject(infoEntry);
                        if (e == null) continue;
                        var entry = new InfoEntry();
                        var entryId = Json.AsString(Json.Field(e, "id"));
                        if (!string.IsNullOrEmpty(entryId)) entry.Id = entryId;
                        entry.Title = Json.AsString(Json.Field(e, "title")) ?? "";
                        entry.Value = Json.AsString(Json.Field(e, "value")) ?? "";
                        entry.Group = Json.AsString(Json.Field(e, "group")) ?? "";
                        entry.Kind = Json.AsString(Json.Field(e, "kind")) ?? "text"; // v22 — brut, Normalize à l'usage
                        var entryOptions = Json.AsList(Json.Field(e, "options"));
                        if (entryOptions != null)
                            foreach (var option in entryOptions)
                                if (option is string && ((string)option).Length > 0) entry.Options.Add((string)option);
                        item.FreeInfo.Add(entry);
                    }
                var relations = Json.AsList(Json.Field(obj, "relations"));
                if (relations != null)
                    foreach (var relationNode in relations)
                    {
                        var r = Json.AsObject(relationNode);
                        if (r == null) continue;
                        var relation = new SheetRelation();
                        var relationId = Json.AsString(Json.Field(r, "id"));
                        if (!string.IsNullOrEmpty(relationId)) relation.Id = relationId;
                        relation.Kind = Json.AsString(Json.Field(r, "kind")) ?? "";
                        relation.TargetId = Json.AsString(Json.Field(r, "target"));
                        relation.Name = Json.AsString(Json.Field(r, "name")) ?? "";
                        item.Relations.Add(relation);
                    }
                var dissonances = Json.AsList(Json.Field(obj, "dissonances")); // v46
                if (dissonances != null)
                    foreach (var dissonanceNode in dissonances)
                    {
                        var d = Json.AsObject(dissonanceNode);
                        if (d == null) continue;
                        var entry = new Dissonance();
                        var entryId = Json.AsString(Json.Field(d, "id"));
                        if (!string.IsNullOrEmpty(entryId)) entry.Id = entryId;
                        entry.Kind = Json.AsString(Json.Field(d, "kind")) == Dissonance.Reference ? Dissonance.Reference : Dissonance.Exclusion;
                        entry.SystemId = Json.AsString(Json.Field(d, "system"));
                        entry.From = Json.AsString(Json.Field(d, "from")) ?? "";
                        entry.To = Json.AsString(Json.Field(d, "to")) ?? "";
                        entry.Age = (long)Json.AsDouble(Json.Field(d, "age"), 0);
                        item.Dissonances.Add(entry);
                    }
                var radarValues = Json.AsObject(Json.Field(obj, "radar")); // v22
                if (radarValues != null)
                    foreach (var kv in radarValues)
                        item.RadarValues[kv.Key] = Json.AsDouble(kv.Value, 0); // par pas de 0,5 (14/09)
                var evolution = Json.AsList(Json.Field(obj, "evolution")); // v21
                if (evolution != null)
                    foreach (var stepNode in evolution)
                    {
                        var s = Json.AsObject(stepNode);
                        if (s == null) continue;
                        var step = new EvolutionEntry();
                        var stepId = Json.AsString(Json.Field(s, "id"));
                        if (!string.IsNullOrEmpty(stepId)) step.Id = stepId;
                        step.TextId = Json.AsString(Json.Field(s, "text"));
                        step.Title = Json.AsString(Json.Field(s, "title")) ?? ""; // v25
                        step.Note = Json.AsString(Json.Field(s, "note")) ?? "";
                        item.Evolution.Add(step);
                    }
            }

            if (item.Kind == ItemKind.Map) // v46 (16/11) : la carte et ses tuiles
            {
                item.Map = MapJson.Read(Json.Field(obj, "map"));
                var prefix = MapJson.TilePrefix(item.Id);
                var missing = 0;
                if (item.Map.HasImage)
                    for (var z = 0; z < item.Map.Levels; z++)
                        for (var y = 0; y < Maps.Rows(item.Map, z); y++)
                            for (var x = 0; x < Maps.Columns(item.Map, z); x++)
                            {
                                var key = Maps.TileKey(z, x, y);
                                var tile = archive.GetEntry(prefix + key + item.Map.Extension);
                                if (tile == null) { missing++; continue; }
                                // Lot 12 : rien n'est lu ici — la tuile garde son adresse, et l'écran la demandera.
                                try
                                {
                                    if (index != null && index.Path != null) item.Map.Tiles.PutStored(key, index.Path, tile.FullName, tile.Crc32, tile.Length);
                                    else item.Map.Tiles[key] = ReadBytes(tile, index);
                                }
                                catch (Exception) { missing++; }
                            }
                if (missing > 0)
                {
                    // Comme un média : la carte survit, trouée — et on le dit (un secours « textes seuls » n'a aucune tuile).
                    item.LoadDamaged = true;
                    Warn(warnings, "Carte « " + item.Title + " » : " + missing + (missing > 1 ? " tuiles manquent" : " tuile manque")
                        + " : n'enregistrez pas par-dessus sans l'avoir réimportée.");
                }
            }
            if (item.Kind == ItemKind.MindMap) // v29 : le .tea tel quel
            {
                var map = archive.GetEntry("maps/" + item.Id + ".tea");
                if (map != null)
                    try
                    {
                        item.MapBytes = ReadBytes(map, index);
                    }
                    catch (Exception error)
                    {
                        // Comme un média : l'item survit, mais on le dit — sans
                        // MapBytes, la sauvegarde suivante perdrait la carte en
                        // silence (revue 22/09).
                        item.LoadDamaged = true;
                        Warn(warnings, "Carte mentale « " + item.Title + " » illisible ("
                            + error.Message + ") : n'enregistrez pas par-dessus sans l'avoir réimportée.");
                    }
            }
            if (item.Kind == ItemKind.Media)
            {
                item.MediaExtension = Json.AsString(Json.Field(obj, "mediaExt"));
                var media = archive.GetEntry("research/" + item.Id + (item.MediaExtension ?? ""));
                if (media != null)
                    try
                    {
                        item.MediaBytes = ReadBytes(media, index);
                    }
                    catch (Exception error)
                    {
                        item.LoadDamaged = true;
                        Warn(warnings, "Média « " + item.Title + " » illisible ("
                            + error.Message + ") : carte conservée, contenu absent.");
                    }
            }

            var children = Json.AsList(Json.Field(obj, "children"));
            if (children != null)
                foreach (var child in children)
                {
                    var childItem = ReadNode(child, archive, warnings, index);
                    if (childItem != null) item.Children.Add(childItem);
                }
            return item;
        }

        /// <summary>Reads one item's text entry. An unreadable entry (truncated
        /// JSON, corrupt deflate…) must never fail the whole project: the item
        /// opens as an empty document, title preserved, flagged LoadDamaged.</summary>
        private static TextDocument ReadDocument(BinderItem item, ZipArchive archive,
            List<string> warnings, ArchiveIndex index)
        {
            try
            {
                var jsonEntry = archive.GetEntry("texts/" + item.Id + ".json");
                if (jsonEntry != null)
                    return ParseDocument(ReadEntry(jsonEntry, index));

                // v1 fallback: plain text entry.
                var txtEntry = archive.GetEntry("texts/" + item.Id + ".txt");
                if (txtEntry != null)
                    return TextDocument.FromPlainText(ReadEntry(txtEntry, index));
            }
            catch (Exception error)
            {
                item.LoadDamaged = true;
                Warn(warnings, "Texte de « " + item.Title + " » illisible ("
                    + error.Message + ") : document ouvert vide. "
                    + "N'enregistrez pas si vous espérez récupérer ce texte "
                    + "d'une copie de secours.");
            }
            return new TextDocument { Paragraphs = { new TextParagraph() } };
        }

        private static TextDocument ParseDocument(string json)
        {
            return ParseDocumentNode(Json.Parse(json));
        }

        /// <summary>Le document depuis son nœud JSON déjà analysé (le texte
        /// d'un item, ou le document d'un paquet de presse-papiers).</summary>
        private static TextDocument ParseDocumentNode(object root)
        {
            var document = new TextDocument();
            document.LineSpacing = Json.AsDouble(Json.Field(root, "leading"), 1); // v28
            if (document.LineSpacing <= 0) document.LineSpacing = 1;
            var paragraphs = Json.AsList(Json.Field(root, "paragraphs"));
            if (paragraphs != null)
                foreach (var entry in paragraphs)
                {
                    var p = Json.AsObject(entry);
                    if (p == null) continue;
                    var paragraph = new TextParagraph();
                    paragraph.StyleId = Json.AsString(Json.Field(p, "style")) ?? "body";
                    paragraph.AlignOverride = Json.AsString(Json.Field(p, "align"));
                    paragraph.ListKind = Json.AsString(Json.Field(p, "list"));
                    paragraph.ListLevel = paragraph.ListKind == null ? 0
                        : Math.Max(0, Math.Min(TextParagraph.MaxListLevel, (int)Json.AsDouble(Json.Field(p, "listLevel"), 0))); // v40
                    var indent = Json.Field(p, "indent");
                    paragraph.Indent = indent == null ? (double?)null : Math.Max(0, Json.AsDouble(indent, 0));
                    var firstIndent = Json.Field(p, "firstIndent"); // v25
                    paragraph.FirstIndent = firstIndent == null ? (double?)null : Math.Max(0, Json.AsDouble(firstIndent, 0));
                    paragraph.PageBreakBefore = Json.AsBool(Json.Field(p, "pb"), false);
                    paragraph.AllowWidows = Json.AsBool(Json.Field(p, "wo"), false);
                    var runs = Json.AsList(Json.Field(p, "runs"));
                    if (runs != null)
                        foreach (var runEntry in runs)
                        {
                            var r = Json.AsObject(runEntry);
                            if (r == null) continue;
                            var run = ReadRunNode(r);
                            paragraph.Runs.Add(run);
                        }
                    document.Paragraphs.Add(paragraph);
                }
            if (document.Paragraphs.Count == 0)
                document.Paragraphs.Add(new TextParagraph());

            var notes = Json.AsList(Json.Field(root, "footnotes"));
            if (notes != null)
                foreach (var entry in notes)
                {
                    var n = Json.AsObject(entry);
                    if (n == null) continue;
                    var note = new Footnote();
                    var noteId = Json.AsString(Json.Field(n, "id"));
                    if (!string.IsNullOrEmpty(noteId)) note.Id = noteId;
                    note.Text = Json.AsString(Json.Field(n, "text")) ?? "";
                    var noteRuns = Json.AsList(Json.Field(n, "runs")); // v31 : le corps mis en forme
                    if (noteRuns != null && noteRuns.Count > 0)
                    {
                        var formatted = new List<TextRun>();
                        foreach (var runEntry in noteRuns)
                        {
                            var r = Json.AsObject(runEntry);
                            if (r != null) formatted.Add(ReadRunNode(r));
                        }
                        if (formatted.Count > 0) note.SetRuns(formatted);
                    }
                    document.Footnotes.Add(note);
                }

            var annotations = Json.AsList(Json.Field(root, "annotations"));
            if (annotations != null)
                foreach (var entry in annotations)
                {
                    var a = Json.AsObject(entry);
                    if (a == null) continue;
                    var annotation = new Annotation();
                    var annotationId = Json.AsString(Json.Field(a, "id"));
                    if (!string.IsNullOrEmpty(annotationId)) annotation.Id = annotationId;
                    annotation.Text = Json.AsString(Json.Field(a, "text")) ?? "";
                    annotation.Created = Json.AsString(Json.Field(a, "created")) ?? "";
                    annotation.Resolved = Json.AsBool(Json.Field(a, "resolved"), false);
                    annotation.Author = Json.AsString(Json.Field(a, "author")) ?? ""; // v47
                    annotation.Kind = Json.AsString(Json.Field(a, "kind")) ?? "";
                    annotation.Source = Json.AsString(Json.Field(a, "source")) ?? "";
                    document.Annotations.Add(annotation);
                }
            return document;
        }

        /// <summary>Un run → son nœud JSON (les clés du pivot, v2 ; "np" v8).
        /// Partagé par les paragraphes et, depuis la v31, les notes.</summary>
        private static Dictionary<string, object> WriteRunNode(TextRun run)
        {
            var r = new Dictionary<string, object>();
            if (run.IsLineBreak) { r["br"] = true; return r; }
            if (run.FootnoteId != null) { r["fn"] = run.FootnoteId; return r; }
            if (run.ImageId != null)
            {
                r["img"] = run.ImageId;
                WriteImageLayout(r, run.Image); // v33
                if (run.AnnotationId != null) r["ann"] = run.AnnotationId; // une image annotée (0.50.0)
                return r;
            }
            if (run.IsRule) { r["hr"] = true; return r; }
            r["t"] = run.Text;
            if (run.Bold.HasValue) r["b"] = run.Bold.Value;
            if (run.Italic.HasValue) r["i"] = run.Italic.Value;
            if (run.Underline.HasValue) r["u"] = run.Underline.Value;
            if (run.Strike.HasValue) r["st"] = run.Strike.Value;
            if (run.SmallCaps.HasValue) r["sc"] = run.SmallCaps.Value; // petites majuscules (v32)
            if (run.Weight != null) r["w"] = run.Weight;
            if (run.Tracking.HasValue) r["trk"] = run.Tracking.Value;
            if (run.FontFamily != null) r["font"] = run.FontFamily;
            if (run.FontSize.HasValue) r["size"] = run.FontSize.Value;
            if (run.Color != null) r["color"] = run.Color;
            if (run.Highlight != null) r["hl"] = run.Highlight;
            if (run.AnnotationId != null) r["ann"] = run.AnnotationId;
            if (run.NoProof) r["np"] = true; // « ne pas corriger » (v8)
            return r;
        }

        private static TextRun ReadRunNode(Dictionary<string, object> r)
        {
            var run = new TextRun();
            if (Json.AsBool(Json.Field(r, "br"), false))
            {
                run.IsLineBreak = true;
            }
            else if (Json.Field(r, "fn") != null)
            {
                run.FootnoteId = Json.AsString(Json.Field(r, "fn"));
            }
            else if (Json.Field(r, "img") != null)
            {
                run.ImageId = Json.AsString(Json.Field(r, "img"));
                run.Image = ReadImageLayout(r); // v33 (null pour un run d'avant)
                run.AnnotationId = Json.AsString(Json.Field(r, "ann"));
            }
            else if (Json.AsBool(Json.Field(r, "hr"), false))
            {
                run.IsRule = true;
            }
            else
            {
                run.Text = Json.AsString(Json.Field(r, "t")) ?? "";
                run.Bold = OptBool(r, "b");
                run.Italic = OptBool(r, "i");
                run.Underline = OptBool(r, "u");
                run.Strike = OptBool(r, "st");
                run.SmallCaps = OptBool(r, "sc"); // v32
                run.Weight = Json.AsString(Json.Field(r, "w"));
                var tracking = Json.Field(r, "trk");
                if (tracking is double) run.Tracking = (double)tracking;
                run.FontFamily = Json.AsString(Json.Field(r, "font"));
                var size = Json.Field(r, "size");
                if (size is double) run.FontSize = (double)size;
                run.Color = Json.AsString(Json.Field(r, "color"));
                run.Highlight = Json.AsString(Json.Field(r, "hl"));
                run.AnnotationId = Json.AsString(Json.Field(r, "ann"));
                run.NoProof = Json.AsBool(Json.Field(r, "np"), false);
            }
            return run;
        }

        /// <summary>Le placement d'une image sur son nœud de run (v33) : rien
        /// n'est écrit pour les défauts.</summary>
        private static void WriteImageLayout(Dictionary<string, object> r, ImageLayout layout)
        {
            if (layout == null) return;
            if (!string.IsNullOrEmpty(layout.Name)) r["iname"] = layout.Name;
            if (layout.Width > 0) r["iw"] = Math.Round(layout.Width, 2);
            if (layout.Height > 0) r["ih"] = Math.Round(layout.Height, 2);
            if (layout.X.HasValue) r["ix"] = Math.Round(layout.X.Value, 2);
            if (layout.Y.HasValue) r["iy"] = Math.Round(layout.Y.Value, 2);
            if (layout.Wrap == ImageLayout.WrapAround || layout.Wrap == ImageLayout.WrapBehind || layout.Wrap == ImageLayout.WrapFront || layout.Wrap == ImageLayout.WrapContour) r["iwrap"] = layout.Wrap;
            // B3 bis et lot C (05/12) : numérotation, hors-texte, ancrages.
            if (layout.Numbered) r["inum"] = true;
            if (layout.Plate == ImageLayout.PlateArea || layout.Plate == ImageLayout.PlatePage || layout.Plate == ImageLayout.PlateSpread) r["iplate"] = layout.Plate;
            if (layout.PinV == ImageLayout.PinTop || layout.PinV == ImageLayout.PinBottom || layout.PinV == ImageLayout.PinLine) r["ipv"] = layout.PinV;
            if (layout.PinH == ImageLayout.PinOuter || layout.PinH == ImageLayout.PinInner || layout.PinH == ImageLayout.PinMargin) r["iph"] = layout.PinH;
            if (layout.ColumnSpan > 1) r["ispan"] = (double)layout.ColumnSpan; // lot D : cadre sur N colonnes
            if (layout.Free) r["ifree"] = true;
            // Lot B des images (05/12) : texte alternatif, légende, crédit ; puis le cadre
            // (mode avancé). Rien n'est écrit pour les défauts — un .plot sans cadre ne change pas.
            if (!string.IsNullOrEmpty(layout.Text)) r["itext"] = layout.Text; // lot D : bloc de texte
            if (layout.BlockKind == ImageLayout.BlockBox || layout.BlockKind == ImageLayout.BlockLead) r["ikind"] = layout.BlockKind;
            if (layout.BlockHeight > 0) r["ibh"] = layout.BlockHeight; // 06/12 : la hauteur du bloc, tirée à la main
            if (!string.IsNullOrEmpty(layout.Alt)) r["ialt"] = layout.Alt;
            if (!string.IsNullOrEmpty(layout.Caption)) r["icap"] = layout.Caption;
            if (!string.IsNullOrEmpty(layout.Credit)) r["icred"] = layout.Credit;
            if (layout.Framed) r["iframe"] = true;
            if (layout.Fit == ImageLayout.FitWhole) r["ifit"] = layout.Fit;
            if (Math.Abs(layout.Zoom - 1) > 0.0005) r["izoom"] = Math.Round(layout.Zoom, 4);
            if (Math.Abs(layout.PanX - 0.5) > 0.00005) r["ipx"] = Math.Round(layout.PanX, 5);
            if (Math.Abs(layout.PanY - 0.5) > 0.00005) r["ipy"] = Math.Round(layout.PanY, 5);
            if (Math.Abs(layout.Rotation) > 0.005) r["irot"] = Math.Round(layout.Rotation, 2);
            if (layout.FlipH) r["ifh"] = true;
            if (layout.FlipV) r["ifv"] = true;
            if (layout.Locked) r["ilock"] = true;
            if (layout.GapLeft.HasValue) r["igl"] = Math.Round(layout.GapLeft.Value, 2);
            if (layout.GapTop.HasValue) r["igt"] = Math.Round(layout.GapTop.Value, 2);
            if (layout.GapRight.HasValue) r["igr"] = Math.Round(layout.GapRight.Value, 2);
            if (layout.GapBottom.HasValue) r["igb"] = Math.Round(layout.GapBottom.Value, 2);
            if (layout.BorderWidth > 0) r["ibw"] = Math.Round(layout.BorderWidth, 2);
            if (!string.IsNullOrEmpty(layout.BorderColor)) r["ibc"] = layout.BorderColor;
            if (layout.Corner > 0) r["icorner"] = Math.Round(layout.Corner, 2);
            if (layout.Shadow > 0) r["ishadow"] = Math.Round(layout.Shadow, 3);
            if (layout.Opacity < 0.9995) r["iop"] = Math.Round(layout.Opacity, 3);
            // Lot E (07/12) : les retouches non destructives.
            if (Math.Abs(layout.Brightness) > 0.05) r["ilum"] = Math.Round(ImageRetouch.Clamp(layout.Brightness), 1);
            if (Math.Abs(layout.Contrast) > 0.05) r["ictr"] = Math.Round(ImageRetouch.Clamp(layout.Contrast), 1);
            if (layout.Gray) r["igray"] = true;
        }

        private static readonly string[] FrameKeys =
        {
            "ialt", "icap", "icred", "iframe", "ifit", "izoom", "ipx", "ipy", "irot", "ifh", "ifv", "ilock",
            "igl", "igt", "igr", "igb", "ibw", "ibc", "icorner", "ishadow", "iop",
            "inum", "iplate", "ipv", "iph", "ispan", "itext", "ikind", "ilum", "ictr", "igray"
        };

        private static ImageLayout ReadImageLayout(Dictionary<string, object> r)
        {
            var name = Json.AsString(Json.Field(r, "iname"));
            var width = Json.Field(r, "iw");
            var height = Json.Field(r, "ih");
            var x = Json.Field(r, "ix");
            var y = Json.Field(r, "iy");
            var wrap = Json.AsString(Json.Field(r, "iwrap"));
            var free = Json.AsBool(Json.Field(r, "ifree"), false);
            var framed = false;
            foreach (var key in FrameKeys) if (r.ContainsKey(key)) { framed = true; break; }
            if (name == null && width == null && height == null && x == null && y == null && wrap == null && !free && !framed)
                return null;
            var layout = new ImageLayout { Name = name, Free = free };
            if (width is double) layout.Width = (double)width;
            if (height is double) layout.Height = (double)height;
            if (x is double) layout.X = (double)x;
            if (y is double) layout.Y = (double)y;
            if (wrap == ImageLayout.WrapAround || wrap == ImageLayout.WrapBehind || wrap == ImageLayout.WrapFront || wrap == ImageLayout.WrapContour) layout.Wrap = wrap;
            if (!framed) return layout;
            layout.Numbered = Json.AsBool(Json.Field(r, "inum"), false);
            var plate = Json.AsString(Json.Field(r, "iplate"));
            if (plate == ImageLayout.PlateArea || plate == ImageLayout.PlatePage || plate == ImageLayout.PlateSpread) layout.Plate = plate;
            var pinV = Json.AsString(Json.Field(r, "ipv"));
            if (pinV == ImageLayout.PinTop || pinV == ImageLayout.PinBottom || pinV == ImageLayout.PinLine) layout.PinV = pinV;
            layout.ColumnSpan = (int)Json.AsDouble(Json.Field(r, "ispan"), 0);
            if (layout.ColumnSpan < 0 || layout.ColumnSpan > PageSetup.MaxColumns) layout.ColumnSpan = 0;
            var pinH = Json.AsString(Json.Field(r, "iph"));
            if (pinH == ImageLayout.PinOuter || pinH == ImageLayout.PinInner || pinH == ImageLayout.PinMargin) layout.PinH = pinH;
            layout.Text = Json.AsString(Json.Field(r, "itext"));
            var blockKind = Json.AsString(Json.Field(r, "ikind"));
            if (blockKind == ImageLayout.BlockBox || blockKind == ImageLayout.BlockLead) layout.BlockKind = blockKind;
            layout.BlockHeight = Math.Max(0, Json.AsDouble(Json.Field(r, "ibh"), 0));
            layout.Alt = Json.AsString(Json.Field(r, "ialt"));
            layout.Caption = Json.AsString(Json.Field(r, "icap"));
            layout.Credit = Json.AsString(Json.Field(r, "icred"));
            layout.Framed = Json.AsBool(Json.Field(r, "iframe"), false);
            if (Json.AsString(Json.Field(r, "ifit")) == ImageLayout.FitWhole) layout.Fit = ImageLayout.FitWhole;
            layout.Zoom = Math.Max(1, Math.Min(ImageFrame.MaxZoom, Json.AsDouble(Json.Field(r, "izoom"), 1)));
            layout.PanX = Math.Max(0, Math.Min(1, Json.AsDouble(Json.Field(r, "ipx"), 0.5)));
            layout.PanY = Math.Max(0, Math.Min(1, Json.AsDouble(Json.Field(r, "ipy"), 0.5)));
            layout.Rotation = ImageFrame.Normalize(Json.AsDouble(Json.Field(r, "irot"), 0));
            layout.FlipH = Json.AsBool(Json.Field(r, "ifh"), false);
            layout.FlipV = Json.AsBool(Json.Field(r, "ifv"), false);
            layout.Locked = Json.AsBool(Json.Field(r, "ilock"), false);
            if (Json.Field(r, "igl") is double) layout.GapLeft = Math.Max(0, (double)Json.Field(r, "igl"));
            if (Json.Field(r, "igt") is double) layout.GapTop = Math.Max(0, (double)Json.Field(r, "igt"));
            if (Json.Field(r, "igr") is double) layout.GapRight = Math.Max(0, (double)Json.Field(r, "igr"));
            if (Json.Field(r, "igb") is double) layout.GapBottom = Math.Max(0, (double)Json.Field(r, "igb"));
            layout.BorderWidth = Math.Max(0, Json.AsDouble(Json.Field(r, "ibw"), 0));
            layout.BorderColor = Json.AsString(Json.Field(r, "ibc"));
            layout.Corner = Math.Max(0, Json.AsDouble(Json.Field(r, "icorner"), 0));
            layout.Shadow = Math.Max(0, Math.Min(1, Json.AsDouble(Json.Field(r, "ishadow"), 0)));
            layout.Opacity = Math.Max(0, Math.Min(1, Json.AsDouble(Json.Field(r, "iop"), 1)));
            layout.Brightness = ImageRetouch.Clamp(Json.AsDouble(Json.Field(r, "ilum"), 0));
            layout.Contrast = ImageRetouch.Clamp(Json.AsDouble(Json.Field(r, "ictr"), 0));
            layout.Gray = Json.AsBool(Json.Field(r, "igray"), false);
            return layout;
        }

        private static bool? OptBool(Dictionary<string, object> obj, string name)
        {
            object v;
            if (obj.TryGetValue(name, out v) && v is bool) return (bool)v;
            return null;
        }

        private static void EnsureCategory(Project project, string title, string key)
        {
            EnsureCategory(project, title, key, null);
        }

        /// <summary>beforeKey : la racine devant laquelle s'insérer (si elle
        /// existe), sinon avant la Corbeille.</summary>
        private static void EnsureCategory(Project project, string title, string key, string beforeKey)
        {
            if (project.Category(key) != null) return;
            var category = new BinderItem();
            category.Kind = ItemKind.Category;
            category.Title = title;
            category.CategoryKey = key;
            category.Id = key;
            var before = beforeKey == null ? null : project.Category(beforeKey);
            if (before == null) before = project.Trash;
            // Keep the canonical order: insert trash last, others before it.
            if (key == Project.KeyTrash || before == null)
                project.Roots.Add(category);
            else
                project.Roots.Insert(project.Roots.IndexOf(before), category);
        }
    }
}
