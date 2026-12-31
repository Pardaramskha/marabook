LES FENÊTRES D'AIDE DE MARABOOK — une par page, celle que F1 ouvre. Même écriture que Tutoriel.md.
« (pages : …) » dit depuis quelles pages F1 ouvre le sujet : accueil, ecrits, livre, editeur, recherche, fiches, fiche, dictionnaire, plans, plan, frises, frise, astrolabe, cartes, carte, graphe, profiler, atelier, relectures, corbeille, centre-aide, carte-mentale.
Une FENÊTRE DE PARAMÉTRAGE a aussi sa clé, « fenetre-… » (la liste est dans DialogHelp.cs) : le « ? » de sa barre de titre et F1 ouvrent le sujet qui la cite, par-dessus elle.
Mise en scène d'une telle fenêtre : « fenetre:systeme », « fenetre:monde », « fenetre:evenement », « fenetre:chapitrage », « fenetre:dissonances », « fenetre:agregat », « templates:open » ; puis « fenetre-onglet:Nom » ou « templates-tab:Nom ».
L'AIDE D'UN DLC : un module peut apporter ses sujets (IModuleHelp) ; ils citent « atelier:clé », la clé d'une boîte ou d'un outil de l'Atelier, et F1 les ouvre quand cet écran est montré.
Balise de chaque étape : 1 = Écrivain, 2 = Éditeur, 3 = Cinglé ; sans balise, pour tout le monde.

# L'accueil du projet
(clé : accueil)
(pages : accueil)
(résumé : Reprendre où vous en étiez, vos épinglés, votre avancée du jour.)

* (123) Votre point de départ
  * (image a-accueil.jpg : nav:home ; highlight:center)
  * L'accueil s'ouvre avec le projet. Il vous propose de **reprendre** les derniers éléments ouverts, rappelle ce que vous avez **épinglé** et montre où vous en êtes de votre objectif du jour.
  * Le nom du projet se change d'un clic sur le crayon, à côté du titre.

* (123) Se déplacer dans Marabook
  * (image a-pile.jpg : nav:home ; highlight:pile)
  * La **pile**, à gauche, range tout le projet par sections. Un clic ouvre un élément, `Ctrl+,` en retrouve un par son nom, et `Ctrl+Maj+F` cherche un mot dans tout le projet.
  * Chaque élément peut s'ouvrir dans un **onglet** `Ctrl+T`. `Ctrl+1` et `Ctrl+2` rangent la pile et le rail quand vous voulez toute la place.
  * Un clic sur le nom d'une **section** de la pile la replie ou la déplie, et Marabook s'en souvient d'un lancement à l'autre. La section Outils est repliée la toute première fois.
  * Sur une page ouverte depuis une autre — une fiche, une frise, un plan, une carte, un outil de l'Atelier —, le bouton de **retour** est toujours en haut à gauche : une flèche et le nom de l'endroit où il vous ramène.

* (1) L'Univers verrouillé
  * (image a-univers-verrou.jpg : univers:verrou ; nav:astrolabe ; highlight:pile ; highlight:center)
  * Au niveau Écrivain·e, la section **Univers** tient en une ligne, avec un cadenas, tant que vous n'avez pas créé **cinq fiches de personnages**. Un clic sur cette ligne montre le compte ; à la cinquième fiche, l'Astrolabe, la Chronologie et les Cartes apparaissent, et le restent.
  * Un projet qui contient déjà un monde, une frise ou une carte montre son Univers, quel que soit le compte.

# Les écrits
(clé : ecrits)
(pages : ecrits)
(résumé : Le tableau des écrits : textes, dossiers et Livres, tuiles et clic droit.)

* (123) Le tableau des écrits
  * (image e-tableau.jpg : nav:writings ; highlight:center)
  * Chaque élément est une **tuile**. Glissez-les pour les réordonner ; un double-clic ouvre l'élément.
  * Le **clic droit** donne tout le reste : renommer, changer la couleur, l'icône, le statut d'avancement, dupliquer, exporter, envoyer en relecture, mettre à la corbeille.

* (123) Textes, dossiers et Livres
  * (image e-livre.jpg : nav:book ; book-tab:Textes ; highlight:center)
  * Un **texte** s'écrit. Un **dossier** range. Un **Livre** range aussi, mais il porte en plus une mise en page, des styles et tout ce qu'il faut pour sortir un ouvrage entier.
  * `Ctrl+Alt+T` crée un écrit, `Ctrl+Maj+T` un dossier. Un écrit créé dans un Livre en prend d'office le format.

# Le Livre
(clé : livre)
(pages : livre, fenetre-livre-nouveau, fenetre-livre-options, fenetre-entete, fenetre-styles)
(résumé : Les onglets d'un Livre : textes, édition, gabarits, styles, publication.)

* (123) L'onglet Textes
  * (image l-textes.jpg : nav:book ; book-tab:Textes ; highlight:center)
  * Tous les textes du Livre, dans l'ordre où ils seront imprimés. Glissez les tuiles pour changer l'ordre : la numérotation des pages suit toute seule.

* (23) Liminaires, pages de fin, annexes
  * (image l-pages.jpg : nav:book ; highlight:book-actions ; zoom)
  * Ces boutons ajoutent les pages qu'un éditeur attend avant, après et autour du récit. Chacune se pose à sa place d'usage, et un glisser-déposer la déplace.
  * La fenêtre **Chapitrage & Pagination** règle, texte par texte, s'il compte comme un chapitre, s'il est numéroté et sur quelle page il commence.

* (123) L'onglet Édition
  * (image l-edition.jpg : nav:book ; book-tab:Édition ; highlight:center)
  * Titre, sous-titre, auteur·ice, couverture — et, selon votre niveau, les détails de publication (collection, ISBN), de destination (genre, public) et commerciaux (quatrième de couverture, accroche).

* (23) L'onglet Gabarits & Format
  * (image l-gabarits.jpg : nav:book ; book-tab:Gabarits & Format ; highlight:center)
  * Le **format** fixe la taille des pages, les marges et le fond perdu de tout le Livre. Les **gabarits** décrivent les en-têtes et les pieds de page, recto et verso ; on les applique aux textes d'un clic droit — typiquement pour les sections avec ou sans numéro de page.
  * Un **triangle d'alerte**, après le titre d'un texte ou du Livre, signale ce qui mérite un coup d'œil : un texte qui ne suit pas la mise en page du Livre, un chapitre ou un Livre qui finit sur une page impaire. Il n'y en a jamais qu'un par élément ; son infobulle donne toutes les raisons.

* (123) L'onglet Styles
  * (image l-styles.jpg : nav:book ; book-tab:Styles ; highlight:center)
  * Les styles de paragraphe et de caractère de tout le Livre, et l'allure des **séparateurs de scène**. Changer un style ici le change dans chaque texte du Livre.

* (123) L'onglet Publication
  * (image l-publication.jpg : nav:book ; book-tab:Publication ; highlight:center)
  * Le dernier contrôle avant d'imprimer : les métriques du Livre, ce qui manque, ce qui cloche. Rien ne part tant que vous ne l'avez pas décidé — c'est une liste de vérifications, pas un juge.

# Chapitrage et pagination
(clé : chapitrage)
(pages : fenetre-chapitrage)
(résumé : Ce qu'un écrit fait dans son Livre : numéros de page, chapitres, table des matières, décomptes.)

* (123) À quoi sert cette fenêtre
  * (image fen-chapitrage.jpg : nav:book ; fenetre:chapitrage)
  * Tous les écrits d'un Livre ne sont pas des chapitres : une page de titre, une dédicace, un interlude. Cette fenêtre dit, écrit par écrit, ce que chacun **fait dans le Livre**. Elle s'ouvre par le clic droit d'un écrit, « Chapitrage & Pagination… ».
  * À gauche, les écrits du Livre dans l'ordre des pages. Un clic en choisit un ; `Ctrl` ou `Maj` en choisit plusieurs, pour les régler d'un coup.

* (123) Partir d'un modèle
  * Quatre modèles posent tout d'un clic : **Chapitre** (tout compte, tout s'affiche), **Intertexte** (un texte du récit qui n'est pas un chapitre), **Page de partie** (comptée sans numéro imprimé, listée dans la table des matières) et **Page hors récit** (page de titre, dédicace, remerciements).

* (123) Les six cases
  * Chaque case est au positif : **cochée, l'écrit y participe**. Compter ses pages dans la pagination, afficher le numéro de page, compter comme un chapitre, paraître dans la table des matières — puis, pour Marabook seulement, compter ses mots et le tracer dans les graphiques.
  * Sur plusieurs écrits, une case qui diffère de l'un à l'autre reste **telle quelle** tant que vous n'y touchez pas.

* (123) Place dans le livre, et « Ce que ça fait »
  * La **place** — liminaire, corps du texte, page de fin, annexe — dit ce qu'est l'écrit à l'export EPUB et dans la check-list de publication. Elle ne le déplace pas dans la pile.
  * Au pied, **Ce que ça fait** traduit vos coches en phrases. Rien n'est posé avant « Appliquer », et le tout s'annule d'un seul `Ctrl+Z`.

# L'éditeur de texte
(clé : editeur)
(pages : editeur, fenetre-correcteur, fenetre-typographie)
(résumé : Le ruban onglet par onglet, la correction, les versions.)

* (123) Texte et styles
  * (image ed-texte.jpg : nav:chapter ; ribbon-tab:Texte ; highlight:ribbon)
  * L'onglet **Texte** réunit le classique : gras, italique, alignement, listes, couleur, et surtout les **styles de paragraphe**. Préférez toujours un style à une mise en forme à la main : vous changerez tout le livre d'un coup le jour venu.

* (123) Insérer
  * (image ed-insertion.jpg : nav:chapter ; ribbon-tab:Insertion ; highlight:ribbon)
  * Notes de bas de page `Ctrl+Maj+N`, sauts de page `Ctrl+Entrée`, séparateurs de scène, et les **liens** : `Ctrl+K` vers une fiche, `Ctrl+!` vers une date de votre temporalité.
  * L'onglet **Image** pose vos images dans le texte, en ligne ou dans un cadre que vous placez où vous voulez.

* (123) Formater
  * (image ed-formatage.jpg : nav:chapter ; ribbon-tab:Formatage ; highlight:ribbon)
  * Les **repasses typographiques** : espaces insécables, guillemets, tirets de dialogue, points de suspension… Marabook vous montre l'avant et l'après côte à côte, et vous gardez ce que vous voulez.

* (123) Mettre en page
  * (image ed-miseenpage.jpg : nav:chapter ; ribbon-tab:Mise en page ; highlight:ribbon)
  * Marges, taille de la page, colonnes, numéros de ligne et folio. Dans un Livre, la plupart de ces réglages sont grisés : c'est le Livre qui décide, depuis son onglet Gabarits & Format.
  * À partir du niveau Éditeur·ice s'ajoutent les **repères d'impression** — fonds perdus, grille de lignes — et les marqueurs de **veuves et d'orphelines**, de petits « ¶ » dans la marge.

* (123) Réviser et corriger
  * (image ed-correction.jpg : nav:chapter ; seed:correction ; ribbon-tab:Correction ; rail:correction ; highlight:ribbon ; highlight:rail-panel)
  * L'onglet **Révision** pose des notes dans la marge. L'onglet **Correction** règle le correcteur — orthographe, grammaire, typographie — et lance le **bilan de style**, qui compte vos répétitions et vos tics.
  * Un clic droit sur un mot souligné propose des corrections. Le panneau des relevés, dans le rail, les liste tous. Pour le livre entier, voyez la page **Correction**.

* (123) Versions
  * (image ed-versions.jpg : nav:chapter ; rail:versions ; highlight:rail-panel)
  * `Ctrl+Maj+H` ouvre les **versions** de l'écrit : enregistrez-en une avant une grosse réécriture, comparez deux états, revenez en arrière sans rien perdre.

* (123) Prépresse
  * (image ed-prepresse.jpg : nav:chapter ; ribbon-tab:Prépresse ; highlight:ribbon)
  * L'aperçu des pages `Ctrl+Alt+P`, l'impression `Ctrl+P` et l'export de l'écrit ouvert. Pour un Livre entier, passez plutôt par le gestionnaire d'export `Ctrl+E`.
  * L'**en-tête** et le **pied de page** de l'écrit se règlent ici aussi, au bout de l'onglet. Pour un écrit de Livre, ces deux boutons sont grisés : ils se règlent au niveau du Livre, dans Gabarits & Format.

* (123) Quand le ruban manque de place
  * (image ed-ruban-etroit.jpg : nav:chapter ; ribbon-tab:Texte ; ruban:etroit ; highlight:ribbon)
  * Le ruban tient toujours sur une ligne. Dans une fenêtre étroite, les onglets qui ne tiennent plus se rangent derrière le bouton **« … »**, au bout de la rangée : choisissez-en un dans son menu, il s'ouvre et reprend sa place. Pages, Brouillon et Calme passent d'abord en icônes.
  * Les outils qui ne tiennent plus passent, section par section, derrière le bouton **« ⋮ »** : son volet les montre tels quels, avec leurs listes et leurs bascules. Rien n'a disparu : c'est seulement rangé.

# La recherche
(clé : recherche)
(pages : recherche)
(résumé : Vos documents, images et références, rangés dans le projet.)

* (123) Le tableau de recherche
  * (image r-tableau.jpg : nav:research ; highlight:center)
  * Importez tout ce que vous voulez garder sous la main : PDF, images, pages web, notes. Les fichiers sont **copiés** dans le projet : il voyage avec eux, mais il grossit d'autant.

* (123) Ouvrir un document
  * (image r-media.jpg : nav:media ; highlight:center)
  * Un clic ouvre le document dans Marabook quand il sait le lire ; sinon, il s'ouvre dans le logiciel prévu pour lui. Épinglez-le sur le côté pour l'avoir sous les yeux en écrivant.

# La bibliothèque de fiches
(clé : fiches)
(pages : fiches, fenetre-fiche-nouvelle)
(résumé : Catégories, modèles, filtres : l'encyclopédie de votre univers.)

* (13) La bibliothèque
  * (image f-bibliotheque.jpg : nav:sheets ; highlight:center)
  * Toutes vos fiches, par catégorie. Les icônes du haut filtrent ; la vue en **liste** les aligne quand elles deviennent nombreuses. `Ctrl+Maj+K` crée une fiche.

* (13) Catégories et modèles
  * (image f-actions.jpg : nav:sheets ; highlight:library-actions ; zoom)
  * Une **catégorie** vient avec son **modèle** : les sections et les champs que ses fiches auront d'office. Créez les vôtres — créature, sortilège, vaisseau — et des sous-catégories au besoin.
  * L'**éditeur de modèles** change les sections, les champs et le graph statistique d'un modèle. Les fiches existantes suivent.

# Les modèles de fiches
(clé : modeles-fiches)
(pages : fenetre-modeles)
(résumé : L'éditeur de modèles : sections, champs, sections extras et graph statistique d'une catégorie.)

* (13) Un modèle par catégorie
  * (image fen-modeles-sections.jpg : nav:sheets ; templates:open ; templates-tab:Sections)
  * Chaque **catégorie** de la bibliothèque a son **modèle de base** : les sections et les champs que ses fiches reçoivent d'office. À gauche, les modèles du projet ; à droite, celui que vous réglez. Sous son nom, la fenêtre rappelle de quelle catégorie il est le modèle.
  * Les boutons de la liste créent un modèle, le dupliquent ou le suppriment. Rien n'est écrit avant **Valider** ; **Annuler** laisse tout comme avant.

* (13) Les sections
  * (image fen-modeles-sections.jpg : nav:sheets ; templates:open ; templates-tab:Sections)
  * Une **section** est un grand bloc de l'onglet Général d'une fiche. **Infos** est toujours là ; « Ajouter une section » en crée d'autres — Apparence, Histoire, Pouvoirs…
  * Retirer une section ne perd rien : ses champs rejoignent Infos.

* (13) Les champs
  * (image fen-modeles-champs.jpg : nav:sheets ; templates:open ; templates-tab:Champs)
  * Un **champ** a un nom, une **nature** et une section. La nature dit comment il se saisit : texte court ou long, nombre, date, note sur 5, liste, choix (les valeurs proposées se séparent par des virgules), oui / non, couleur, coordonnées, ou **fiche liée** — une autre fiche du projet, à choisir dans une liste.
  * Les flèches montent et descendent un champ. **Renommer** un champ garde ce que les fiches y ont écrit ; le **supprimer** laisse leur valeur dormante, jamais effacée.

* (13) Les sections extras
  * (image fen-modeles-extras.jpg : nav:sheets ; templates:open ; templates-tab:Sections extras)
  * Trois sections se branchent par une case. **Relations** : les liens entre fiches, et la généalogie. **Suivi** : la fiche compte ses noms dans les écrits — tous, ou seulement ceux que vous cochez. **Évolution** : les étapes de la fiche, écrit par écrit ou en étapes libres.
  * Désactiver une section ne détruit rien : une fiche qui porte déjà des relations ou des étapes les garde.

* (13) Le graph statistique
  * (image fen-modeles-graph.jpg : nav:sheets ; templates:open ; templates-tab:Graph statistique)
  * Activé, il donne à chaque fiche un onglet de plus : une **toile** à un axe par ligne — Force, Ruse, Charisme… Choisissez son nom, son échelle (de 0 à 3, jusqu'à 10) et ses axes : il en faut trois au moins.

* (13) Les champs propres d'une sous-catégorie
  * Une **sous-catégorie** hérite du modèle de sa catégorie. Le clic droit sur elle, « Champs propres… », ouvre cette même fenêtre réduite à l'essentiel : les champs que ses fiches ont **en plus** de ceux du modèle hérité.

# Une fiche
(clé : fiche)
(pages : fiche)
(résumé : Champs, texte libre, mode wiki, relations et généalogie.)

* (13) L'onglet Général
  * (image fi-general.jpg : nav:sheet ; sheet-tab:Général ; highlight:center)
  * Chaque grand bloc est une **section** du modèle. Remplissez ce qui vous sert, laissez le reste. Vous pouvez ajouter un champ à cette fiche seulement, sans toucher au modèle.

* (13) Le texte libre
  * (image fi-texte.jpg : nav:sheet ; sheet-tab:Texte libre ; highlight:sheet-editor)
  * Le corps de la fiche s'écrit en **Markdown**, par grands titres, comme une page de wiki. La **vue miroir** montre le rendu à côté de ce que vous tapez.

* (13) Le mode wiki
  * (image fi-wiki.jpg : nav:sheet ; sheet:wiki)
  * `F4` montre la fiche mise en forme, comme une vraie page d'encyclopédie. Les liens entre fiches s'y suivent d'un clic.

* (13) Les relations
  * (image fi-relations.jpg : nav:sheet ; sheet-tab:Général ; highlight:relations ; zoom)
  * Reliez la fiche aux autres : parent, enfant, époux, rivale… La relation s'inscrit aussi sur l'autre fiche, accordée à son genre. Un nom qui ne correspond à aucune fiche est accepté tel quel.
  * Le **diagramme des relations** crée de nouveaux types de relation, réutilisables dans tout le projet.

* (13) La généalogie
  * (image fi-genealogie.jpg : nav:sheet ; sheet:genealogy)
  * `F2` dessine l'**arbre généalogique** du personnage. Chaque type de lien du même rang a sa couleur — époux, amants, ex, fratrie, cousins — et la légende rappelle ceux de l'arbre affiché.
  * L'arbre va chercher les relations des proches : la tuile d'une personne qui n'est pas dans la fiche elle-même porte une petite pastille. Un lien en tirets signale une filiation que Marabook ne veut pas deviner à votre place.

# Les dissonances d'un personnage
(clé : dissonances)
(pages : fenetre-dissonances)
(résumé : Sauts dans le temps et changements de chronologie : ce qui fausse l'âge d'un personnage, et comment le dire.)

* (13) Quand l'âge ne se compte plus tout seul
  * (image fen-dissonances.jpg : nav:sheet ; fenetre:dissonances)
  * D'ordinaire, l'âge d'un personnage se compte depuis sa **date de naissance**, à la date de l'Époque. Mais certains trichent avec le temps : un sommeil de cent ans, un séjour hors du monde, un voyage d'un univers à l'autre. Ces écarts sont ses **dissonances**.
  * La fenêtre s'ouvre par le bouton à côté du champ **Âge** de la fiche. Sans dissonance, rien ne change : l'âge se compte depuis la naissance.

* (13) La période d'exclusion
  * Un **départ** et une **arrivée** : entre les deux, le personnage est hors-temps, et ces années **ne comptent pas** dans son âge. Parti à vingt ans, revenu six ans plus tard, il a toujours vingt ans.
  * L'arrivée doit suivre le départ, et les deux dates s'écrivent dans la notation du système temporel choisi.

* (13) Le point de référence
  * Une **date** et un **âge** : à cette date, le personnage a l'âge indiqué. C'est ce qu'il faut à qui change de chronologie — sa naissance ne se lit pas dans le calendrier où il débarque, mais vous savez qu'il y arrive à trente et un ans.
  * Avant cette date, dans cette temporalité, le personnage est **absent** : il n'y a pas d'âge.

* (13) Chaque dissonance a son système temporel
  * Une dissonance se date dans un **système temporel** du projet ; celui de l'Époque active est proposé d'abord, puisque c'est là que les âges se regardent. Sans aucun système dans le projet, rien ne s'ajoute : créez d'abord une frise.
  * Une date illisible est refusée avec son motif. Rien n'est écrit sur la fiche avant **Valider**.

# Un agrégat
(clé : agregat)
(pages : fenetre-agregat)
(résumé : Une liste de fiches tenue à jour toute seule, dans le texte libre d'une fiche.)

* (13) Une liste qui se remplit seule
  * (image fen-agregat.jpg : nav:sheet ; fenetre:agregat)
  * Un **agrégat** liste les fiches qui **citent une référence** dans un de leurs champs : tous les personnages dont le « Lieu de résidence » est cette ville, tous ceux qui parlent cette langue. Il se pose dans le texte libre d'une fiche, par le bouton « § » de sa barre d'outils.
  * La liste se recalcule à chaque affichage de la fiche : un lien ajouté ou retiré ailleurs s'y retrouve.

* (13) Les critères
  * **Fiches** : celles à parcourir — une catégorie (ses sous-catégories comprises), ou toutes. **Champ** : celui à lire — un champ précis, ou n'importe lequel.
  * **Cite** : la référence à y trouver — la fiche où vous êtes, une autre fiche, ou un simple texte.
  * Compte comme une citation un champ « Fiche liée » qui désigne la fiche, ou un lien `[[…]]` vers elle. La case **« Compter aussi le nom écrit sans lien »** ajoute les champs où son nom est simplement écrit.

* (13) Retoucher la liste
  * Sous les critères, la liste telle qu'elle sortira. **Décochez** une fiche pour l'écarter — un homonyme, une « Mànis délétère » qui n'est pas Mànis : elle ne reviendra pas d'elle-même. « Ajouter une fiche » en pose une à la main, qui restera quoi qu'il arrive.
  * Une fois posé, l'agrégat est un **bloc** dans le texte : Modifier le rouvre, Supprimer l'enlève d'un coup. La vue miroir, le mode wiki et les exports montrent la liste en liens.

# Le dictionnaire
(clé : dictionnaire)
(pages : dictionnaire, fenetre-mot)
(résumé : Vos mots inventés, connus du correcteur.)

* (123) Vos mots
  * (image d-tableau.jpg : nav:dictionary ; highlight:center)
  * Chaque entrée a ses **variantes** (pluriel, féminin, formes conjuguées) et sa définition. Le correcteur les accepte aussitôt dans les écrits et dans les fiches, et le rail les garde consultables pendant que vous écrivez.

* (123) Les mots inconnus
  * (image d-inconnus.jpg : nav:dictionary ; highlight:dictionary-unknown ; zoom)
  * **Mots inconnus** ouvre la page Correction sur son onglet **Noms inconnus** : tout ce que le correcteur ne connaît pas dans vos écrits. Cochez ce qui est bien à vous, et tout rejoint le dictionnaire d'un coup.

# Les plans
(clé : plans)
(pages : plans, plan, fenetre-brique)
(résumé : Colonnes, briques, glisser-déposer et graph d'intensité.)

* (13) Colonnes et briques
  * (image p-colonnes.jpg : nav:plan ; highlight:plan-columns)
  * Une **colonne** par chapitre, dans l'idée. Dans chaque colonne, des **briques** : un moment, une action, avec un titre, une couleur et une intensité. Les **notes** se glissent entre les briques.
  * Une colonne peut être reliée à l'écrit qu'elle raconte, et le plan au livre ou au dossier qu'il décrit.

* (13) Tout se déplace
  * (image p-poignee.jpg : nav:plan ; highlight:tag:plan-column-grip ; zoom)
  * Saisissez une colonne par la **poignée** au-dessus de son titre pour la déplacer. Glissez une brique où vous voulez : dans sa colonne, ou dans une autre.
  * `Ctrl+molette` resserre ou écarte les colonnes.

* (3) Le graph d'intensité
  * (image p-intensite.jpg : nav:plan ; plan:chart ; highlight:plan-chart-view)
  * Une courbe, colonne après colonne : là où elle s'effondre, votre histoire risque le temps mort ; là où elle plafonne, le lecteur ne respire plus.

# Les frises
(clé : frises)
(pages : frises, frise)
(résumé : Événements, filtres, étendue, calendrier, liste et parallélisme.)

* (13) La Chronologie
  * (image fr-chronologie.jpg : nav:timelines ; highlight:center)
  * Une **frise** se pose sur un **système temporel** — un calendrier fabriqué dans l'Astrolabe, ou celui de notre monde. Créez-en autant que d'intrigues, de royaumes ou de personnages à suivre.

* (13) Lire et remplir la frise
  * (image fr-frise.jpg : nav:timeline ; highlight:center)
  * Un double-clic sur la frise pose un **événement** à cette date. Un événement se relie à des fiches, à un lieu, à des tags ; Marabook calcule l'âge des personnages ce jour-là.
  * Pour changer la date d'un événement, ouvrez-le : une date garde ce que vous avez écrit, au caractère près.

* (13) Trois façons de regarder
  * (image fr-frise.jpg : nav:timeline)
  * (image fr-calendrier.jpg : nav:timeline ; timeline-mode:1)
  * (image fr-liste.jpg : nav:timeline ; timeline-mode:2)
  * Les trois boutons du haut changent de vue : la **frise**, le **calendrier** de votre monde, la **liste** des événements dans l'ordre.

* (13) Filtres et étendue
  * (image fr-filtres.jpg : nav:timeline ; highlight:tag:timeline-types ; highlight:tag:timeline-sheet-filter ; highlight:tag:timeline-span ; zoom)
  * **Filtres** coche les types d'événement et les tags à montrer. **Fiche** ne garde que ce qui concerne un personnage ou un lieu. Sur une frise découpée en ères, **Étendue** choisit le segment à regarder — ou tout.
  * Le zoom et « Tout voir » sont en bas à droite de la fenêtre, comme le zoom des pages.

* (13) Étendue de la frise et parallélisme
  * (image fr-rail.jpg : nav:timeline ; rail:open ; highlight:rail-panel)
  * Dans l'onglet Général du rail : **Étendue…** fixe ce que la frise couvre (toute la durée du système, ou un fragment), et **Parallélisme** superpose une autre frise du même système, années alignées.

# Régler une frise
(clé : frise-reglages)
(pages : fenetre-frise, fenetre-etendue, fenetre-parallelisme, fenetre-types)
(résumé : Créer une frise, fixer son étendue, la superposer à une autre, gérer ses types d'événement.)

* (13) Une nouvelle frise
  * Une frise se crée en trois temps. D'abord son **système de notation du temps** : un système du projet, le calendrier de notre monde, ou « Nouveau système personnalisé… », qui ouvre sa fenêtre sur-le-champ. Ensuite son **nom**. Enfin son **étendue**.
  * Le système ne se choisit qu'ici : c'est lui qui dit comment toutes les dates de la frise s'écrivent.

* (13) L'étendue
  * Une frise couvre **toute la durée** de son système, ou seulement un **fragment** : un début et une fin, écrits dans la notation de la frise.
  * Les événements posés hors du fragment ne sont pas supprimés : ils attendent hors de la vue, et reparaissent si l'étendue s'élargit.

* (13) Le parallélisme
  * Deux frises l'une sous l'autre, sur le **même axe** : leurs années s'alignent, le zoom et le défilement vont ensemble, et le repère du survol paraît sur les deux.
  * La seconde frise se choisit parmi celles qui partagent le système temporel de la première — sans calendrier commun, les années ne pourraient pas s'aligner.

* (13) Les types d'événement
  * Un **type** a un nom et une couleur : il colore les briques de la frise et sert de filtre. Bataille, naissance, voyage, règne… à vous de voir.
  * Retirer un type ne retire aucun événement : ses événements restent, sans type.

# Un événement de frise
(clé : evenement)
(pages : fenetre-evenement, fenetre-lien-date, fenetre-epoque)
(résumé : La fenêtre d'un événement, les liens de date dans un texte et l'Époque de la bibliothèque.)

* (13) Titre, type et date
  * (image fen-evenement.jpg : nav:timeline ; fenetre:evenement)
  * Un événement a un **titre**, un **type** et une **date**, écrite dans la notation de la frise. Cochez « Sur la durée » pour lui donner un début et une fin : un règne, une guerre, un voyage.
  * Une date que Marabook ne sait pas lire est refusée avec le motif — la fenêtre ne se ferme pas sur une date fausse.

* (13) Relier l'événement
  * Tapez quelques lettres du nom d'une **fiche**, d'un écrit ou d'un livre : la liste se réduit, Entrée relie l'élément. Un événement peut en relier plusieurs ; chacun y mène d'un clic et retrouve ses dates.
  * Le **lieu** est un repère ou une zone d'une de vos cartes. Les **tags** sont des mots libres, validés par une virgule ou Entrée ; les Filtres de la frise savent n'en montrer qu'un.

* (13) Un événement né d'une fiche
  * Certains événements viennent d'une fiche — une naissance, un décès. La fenêtre le dit : changer la date ici la change aussi sur la fiche, et « Aller à la fiche » y mène.

* (13) Le lien de date
  * Dans un texte ou un champ de fiche, un **lien de date** est une date cliquable : il ouvre la frise à ce jour-là. Donnez la date dans la notation de la frise, puis le texte à afficher — « l'hiver de ses dix ans » peut très bien pointer vers une date précise.
  * Posé dans « Date de naissance » ou « Date de décès » d'une fiche, il sert aux âges de l'Époque.

* (13) L'Époque
  * L'**Époque** place toute la bibliothèque de fiches à une date : une frise, un jour. Chaque fiche dont la naissance ou le décès est un lien de date dit alors si le personnage est né, mort, et quel âge il a.

# L'Astrolabe
(clé : astrolabe)
(pages : astrolabe)
(résumé : Systèmes temporels et mondes : calendriers, ères, lunes, saisons.)

* (13) Les systèmes temporels
  * (image as-systemes.jpg : nav:astrolabe ; highlight:center)
  * Un **système temporel**, c'est un calendrier : ses mois, sa semaine, ses années, ses **segments** (les ères) et la façon dont une date s'écrit. « Insérer le calendrier de notre monde » ajoute le grégorien tel quel, pour partir du connu.
  * Le **calculateur de dates** ajoute une durée à une date ou compte le temps entre deux dates, dans votre calendrier.

* (13) Les mondes
  * (image as-systemes.jpg : nav:astrolabe)
  * Un **monde** a une taille, des saisons, des soleils et des lunes. Marabook en tire les phases des lunes, les éclipses et les saisons — et les cartes liées à ce monde savent s'afficher en globe.

# Un système temporel
(clé : systeme-temporel)
(pages : fenetre-systeme)
(résumé : Fabriquer un calendrier : segments, notation, mois, bissextiles, semaine et horloge.)

* (13) Trois onglets, un calendrier
  * (image fen-systeme-segments.jpg : nav:astrolabe ; fenetre:systeme)
  * Un **système temporel** dit comment le temps se compte et s'écrit dans votre monde. Un système neuf arrive prérempli des données du nôtre : gardez ce qui vous convient, changez le reste.
  * Si des frises ou un monde reposent déjà sur lui, la fenêtre vous en prévient : changer ses segments ou sa notation **relit toutes leurs dates**. Ce qui ne se lit plus attend dans « Problèmes », au rail de la frise.

* (13) Années et segments
  * (image fen-systeme-segments.jpg : nav:astrolabe ; fenetre:systeme)
  * Dites si la première année est l'an 0 ou l'an 1, puis, si vous le voulez, **découpez le temps en segments** : âges, ères, cycles. Chacun a un nom, une abréviation et une durée — vide pour le dernier, qui reste ouvert.
  * Les années peuvent **se cumuler** d'un segment à l'autre (l'an 1200 est dans le deuxième âge) ou **repartir de zéro** à chaque segment (l'an 12 du deuxième âge).

* (13) La notation
  * La **notation** dit comment une année et une date s'écrivent — et se relisent. Elle se compose de jetons : `{a}` l'année, `{s}` le numéro du segment, `{c}` son abréviation, `{n}` son nom, `{j}` le jour, `{m}` le numéro du mois, `{M}` son nom.
  * **Essayer une date** : écrivez une date comme vous l'écririez dans un texte, le système dit ce qu'il en comprend. C'est le meilleur moyen de vérifier une notation avant de valider.

* (13) Le calendrier
  * (image fen-systeme-calendrier.jpg : nav:astrolabe ; fenetre:systeme ; fenetre-onglet:Calendrier)
  * Les **mois** de l'année, dans l'ordre, chacun avec son nombre de jours. Le **Répartiteur** partage d'un coup les jours de l'année entre eux : uniformément, en bascule (30 / 31), par semaines entières, ou en gardant les proportions actuelles.
  * Les **années bissextiles** ajoutent des jours à un mois certaines années, pour que le calendrier ne glisse pas sous les saisons. Sous chaque règle, la fenêtre écrit les années qu'elle donne.

* (13) Semaine et horloge
  * (image fen-systeme-horloge.jpg : nav:astrolabe ; fenetre:systeme ; fenetre-onglet:Semaine et horloge)
  * Les **jours de la semaine** : autant que vous voulez, ou aucun — pas de semaine. Puis ce que dure un jour : heures, minutes, secondes.
  * Le **dessin du cadran** ne change rien au compte du temps : seulement l'allure de l'horloge.

# Un monde
(clé : monde)
(pages : fenetre-monde)
(résumé : Taille, saisons, soleils, satellites, planétarium, phénomènes et marqueurs d'un monde.)

* (13) Un monde et ses calendriers
  * (image fen-monde-taille.jpg : nav:astrolabe ; fenetre:monde)
  * Un **monde** est le ciel de vos calendriers. Un monde neuf arrive prérempli de la Terre, de son Soleil et de sa Lune. En tête, son nom et **les calendriers qui y vivent** : ce sont eux qui montreront ses saisons et ses lunes, dans leur vue Calendrier, au survol de la frise et dans le calculateur de dates.
  * Sans calendrier, un monde ne s'affiche nulle part : ajoutez-en un.

* (13) Taille du monde
  * (image fen-monde-taille.jpg : nav:astrolabe ; fenetre:monde)
  * Deux nombres suffisent : la **circonférence à l'équateur** et l'**inclinaison de l'axe**. Marabook en tire le rayon, l'horizon, la durée d'un tour du monde, les tropiques et les cercles polaires, la durée du jour selon la latitude.
  * Le calculateur donne la circonférence en « tant de fois la Terre », si les kilomètres ne vous disent rien.

* (13) Saisons
  * (image fen-monde-saisons.jpg : nav:astrolabe ; fenetre:monde ; fenetre-onglet:Saisons)
  * Choisissez d'abord le **calendrier de référence** : celui dans lequel cette fenêtre compte les jours et écrit les dates. Chaque saison commence un jour de l'année ; « Quatre saisons égales » les pose d'un coup.
  * Si l'**année réelle** du monde ne dure pas exactement celle du calendrier, les saisons glissent au fil des ans — comme les nôtres sans années bissextiles. « Supprimer le glissement » cale l'une sur l'autre.

* (3) Soleils et satellites
  * (image fen-monde-satellites.jpg : nav:astrolabe ; fenetre:monde ; fenetre-onglet:Satellites)
  * Il faut un **soleil centrique** : c'est lui qui fait le jour et les saisons. D'autres soleils peuvent s'y ajouter, au centre avec lui ou en orbite.
  * Un **satellite** a une période — d'une pleine lune à la suivante — et la date d'une pleine lune, qui cale toutes les autres. Marabook en déduit les phases, les éclipses, les lunes rousses et les lunes pleines ensemble.

* (3) Planétarium et phénomènes
  * (image fen-monde-planetarium.jpg : nav:astrolabe ; fenetre:monde ; fenetre-onglet:Planétarium)
  * Le **planétarium** montre le système vu de dessus, un jour donné ; « Faire tourner » laisse défiler une année en une vingtaine de secondes. Les distances n'y sont pas à l'échelle : seul l'ordre compte.
  * Les **phénomènes personnalisés** — une comète, une pluie d'étoiles — ont un nom, un temps de retour et la date d'un passage. Le calendrier les marque d'une étoile. Inutile d'y ajouter les éclipses : elles sont calculées d'office.

* (3) Marqueurs de navigation
  * L'équateur, les tropiques, les cercles polaires — ou les vôtres. Ils se tracent sur les cartes du monde entier, et se retrouvent dans le rail d'une carte, « Définir les marqueurs ».

# Les cartes
(clé : cartes)
(pages : cartes, carte)
(résumé : Zones, repères, échelle, mesures et vue en globe.)

* (13) Importer une carte
  * (image c-cartes.jpg : nav:maps ; highlight:center)
  * **Nouvelle carte** importe une image, aussi grande soit-elle : elle est découpée et optimisée pour rester fluide.

* (13) Les outils de la carte
  * (image c-carte.jpg : nav:map ; highlight:center)
  * **Zone** trace un territoire, un clic par sommet. **Repère** pose une ville ou un lieu, qu'on peut relier à une fiche. **Échelle** demande deux points et la distance qui les sépare ; **Mesurer** s'en sert ensuite pour toutes les autres.
  * **Image…** enregistre la carte en PNG, telle qu'affichée ou tout entière.

* (3) Le globe
  * (image c-carte.jpg : nav:map)
  * Si l'image est le planisphère de tout un monde, la carte peut s'afficher en **globe** : les distances suivent la courbure, et l'on peut y faire passer les jours et les saisons du monde lié.

# Régler une carte
(clé : carte-reglages)
(pages : fenetre-carte-import, fenetre-planisphere, fenetre-zone, fenetre-echelle, fenetre-marqueurs)
(résumé : Import, zones et repères, échelle, construction du planisphère, marqueurs.)

* (13) L'import
  * Pendant que l'image est découpée — un niveau par doublement du zoom, pour rester nette et fluide — la fenêtre propose deux réglages facultatifs : le **monde** de la carte, et « Carte du monde entier » si l'image est le planisphère de tout ce monde.
  * Rien ne presse : les deux se règlent aussi plus tard, dans l'onglet Général du rail de la carte.

* (13) Une zone, un repère
  * Un nom, une couleur, et la **fiche liée** : un pays, une ville, un lieu. Liée, la zone ouvre sa fiche d'un double-clic — la carte devient une entrée de l'encyclopédie.
  * Le réglage de **zoom** dit à partir de quand elle paraît : les grandes régions de loin, les pays ensuite, les villes de près.

* (13) L'échelle
  * Vous avez posé deux points : dites ce qui les sépare. Une **distance** en kilomètres, ou un **temps de trajet** à une allure donnée — à pied, à cheval, en voilier. Tout le reste de la carte s'en déduit.
  * Les allures sont des ordres de grandeur d'un long voyage, haltes comprises : une distance connue reste plus sûre.

* (3) La construction du planisphère
  * Comment une image plate s'étale sur le monde. **Étirée** : elle couvre tout, 360° de large, d'un pôle à l'autre — exact pour une image deux fois plus large que haute. **Proportions gardées** : rien n'est déformé, et vous dites où sont les pôles, en pourcentage de la hauteur de l'image.
  * La fenêtre écrit ce que l'image couvre avec vos réglages : les degrés de longitude, et où tombent les pôles.

* (3) Les marqueurs de navigation
  * Les parallèles remarquables du monde lié : équateur, tropiques, cercles polaires, ou les vôtres. Ce sont ceux du **monde** — les changer ici les change dans sa fenêtre, à l'Astrolabe, et sur toutes ses cartes.

# Les cartes mentales
(clé : cartes-mentales)
(pages : carte-mentale)
(résumé : La toile de Mental-O : des boîtes, des liens, des groupes.)

* (13) Une toile dans le projet
  * Les cartes mentales vivent dans la Pile, sous **Cartes mentales**, et s'enregistrent avec le projet. Elles viennent du module **Mental-O** : sans lui, une carte reste gardée telle quelle et montre sa tuile ; il s'installe depuis Préférences › DLC.
  * Chaque carte a sa tuile sur le tableau, avec son schéma.

* (13) Boîtes et liens
  * Un **double-clic** sur le fond crée une boîte ; un double-clic sur une boîte modifie son texte. Les **poignées bleues** au bord d'une boîte, tirées vers une autre, créent un lien.
  * Sélectionnez une boîte, un lien ou un groupe : ses réglages s'affichent dans l'onglet Général du rail.
  * Une boîte reçoit une image, un fichier, un lien web, une note, une étiquette — ou une **tuile** : n'importe quel élément du projet, montré comme sur son tableau.

* (13) Se déplacer
  * **Espace + glisser** (ou le clic molette) déplace la vue ; **Ctrl + molette** zoome. Ctrl + clic, ou un rectangle tracé sur le fond, sélectionne plusieurs boîtes.

* (3) Grouper, classer, présenter
  * **Grouper** réunit les boîtes sélectionnées dans un cadre : elles se déplacent d'un bloc, et le groupe se plie en une pastille-titre.
  * Les **étiquettes** classent les boîtes sans hiérarchie ; le filtre estompe ce qui ne correspond pas.
  * En mode présentation, chaque groupe est une diapositive.

* (3) Thèmes, import et export
  * Un **thème de carte** change d'un coup le fond, les boîtes et les liens.
  * Une carte s'importe depuis un fichier .tea de Mental-O ou un texte à puces, et s'exporte en image, PDF, dessin, texte, plan ou canevas.

# Le diagramme des relations
(clé : relations)
(pages : fenetre-relations)
(résumé : Les relations que les fiches proposent, et où elles se dessinent.)

* (13) Le schéma des relations
  * Chaque tuile est une **nature de relation** (Père, Sœur, Mentor…), rangée par génération et par voie : ligne directe, collatéraux, partenaires, autres relations. C'est ce schéma qui dit ce qu'une fiche propose, et où l'arbre le dessine.
  * **Glissez** une tuile pour changer sa génération ou sa voie. Un **double-clic** sur une case vide crée une relation.

* (13) Les réciproques
  * Tirez la poignée au bord d'une tuile sur une autre : la seconde devient sa réciproque (« Père » répond « Fils »).

* (13) Appliquer
  * **Appliquer et fermer** remplace le schéma du projet. Une nature renommée est renommée dans les fiches qui l'emploient, après votre accord ; les relations des fiches ne sont jamais touchées autrement.

# Le Gros Graph
(clé : graphe)
(pages : graphe)
(résumé : La carte de tout ce qui se relie dans le projet.)

* (13) Lire la carte
  * (image g-carte.jpg : nav:graph ; highlight:center)
  * Chaque **nœud** est une fiche, un écrit, un livre ou un plan ; chaque trait, un lien. Cliquez un nœud pour isoler son voisinage, tapez un nom pour le retrouver, glissez pour ranger.

* (13) Filtrer
  * (image g-rail.jpg : nav:graph ; rail:open ; highlight:rail-panel)
  * L'onglet Général du rail choisit ce qui se montre : relations, liens, présences, livres, plans. L'**amplitude** réduit la carte à un livre, un dossier ou un écrit.
  * La carte s'exporte en PNG (ce qui est affiché) ou en SVG (tout le graphe).

# Le Profiler
(clé : profiler)
(pages : profiler)
(résumé : Qui paraît dans quel écrit.)

* (13) Le tableau des présences
  * (image pr-tableau.jpg : nav:profiler ; highlight:center)
  * Une ligne par fiche, une colonne par écrit : la case dit combien de fois la fiche y paraît. Les titres des écrits restent en haut quand vous faites défiler.
  * Triez par première apparition ou par nombre d'occurrences, et réduisez à une catégorie de fiches ou à un livre.

# L'Atelier
(clé : atelier)
(pages : atelier, fenetre-conjugueur)
(résumé : Les boîtes à outils, hors projet : celles de Marabook et celles des DLC.)

* (23) Une boîte à outils
  * (image at-atelier.jpg : nav:atelier ; highlight:center)
  * L'Atelier range des outils par **boîtes**. Marabook apporte la sienne, avec le conjugueur et vos liens utiles ; les autres viennent de **DLC**.
  * Le DLC **Toolbox** apporte trois boîtes : **PDFaah** pour les PDF, **Lettres et le néant** pour les textes, **Imagie-noire** pour les images. Tant qu'il n'est pas installé, l'Atelier propose de l'installer ; il se retire depuis Préférences › DLC.
  * Une boîte ou un outil venu d'un DLC a sa propre aide : `F1` l'ouvre quand il est à l'écran.
  * Ces outils travaillent sur des **fichiers de votre disque**, jamais sur le projet, et ne modifient jamais l'original.
  * Certains outils demandent un composant à télécharger une fois : il est proposé au moment voulu, et il se retire depuis Préférences › Dépendances.

# La correction
(clé : correction)
(pages : correction)
(résumé : Les relevés du livre entier, les noms inconnus, la cohérence, le carnet et les réglages.)

* (123) Fautes et points à vérifier
  * Le correcteur range ce qu'il relève en deux niveaux : une **Faute** est sûre, un point **À vérifier** demande votre œil. Il ne s'appuie que sur des règles, des listes et le dictionnaire : rien ne sort de votre ordinateur.
  * La page **Correction** de la Pile analyse le livre ou le dossier actif en entier. Vous pouvez continuer d'écrire pendant qu'elle travaille.

* (123) Les relevés
  * L'onglet **Relevés** regroupe les alertes par mot ou par règle. Un clic sur un passage ouvre l'écrit à cet endroit, en vue scindée à côté de la liste ; si la fenêtre est trop étroite, il s'ouvre dans un nouvel onglet. Quand tous les passages d'un groupe reçoivent la même correction sûre, « Corriger les N » les traite d'un coup, et `Ctrl+Z` annule le tout.
  * **Ignorer** cesse de relever un passage, à cet endroit seulement. Le bouton **⋮** à côté va plus loin : ignorer dans cet écrit, dans tout le projet, ne plus relever la règle, ou ajouter le mot au dictionnaire. L'onglet **Écartés** les garde tous : vous y rétablissez ce que vous voulez.
  * Dans un Livre, l'onglet **Correction** ouvre la même page, bornée aux écrits de ce livre : inutile de passer par un texte.
  * Un brouillon ou un hors-livre gardé dans le Livre peut rester en dehors : clic droit sur l'écrit, **Exclure des relevés de correction**. Une coche le marque dans le menu ; le même geste le fait revenir.

* (123) Les noms inconnus
  * L'onglet **Noms inconnus** liste les mots que le dictionnaire ne connaît pas, avec leur nombre de passages. Cochez vos noms de personnages et de lieux, puis enseignez-les : ils rejoignent le dictionnaire du projet.

* (123) La cohérence du livre
  * L'onglet **Cohérence** rapproche les graphies qui se ressemblent d'un écrit à l'autre : une capitale, un trait d'union, un accent, deux noms voisins. **Unifier** remplace les passages cochés par la forme choisie ; **Garder les deux** range la paire parmi les Écartés.

* (23) Le carnet de corrections
  * L'onglet **Carnet** garde la trace de ce qui a été corrigé ou écarté, et accueille les relevés d'un relecteur. **Importer** montre ce qui sera ajouté avant d'écrire ; **Exporter** sort le carnet en tableau, entier ou par auteur.
  * Chaque ligne suit son passage dans le texte : elle passe à « Fait » quand la correction est posée, et à « Passage disparu » si le texte a changé au point de ne plus le retrouver.

* (123) Les réglages de correction
  * **Réglages de correction** choisit, famille par famille, ce qui est une Faute, ce qui est À vérifier et ce qui se tait : orthographe, grammaire, typographie, dialogues, locutions, style, cohérence. Le **profil de correction** se règle pour l'application ou pour le projet, et un modèle de projet l'emporte avec lui.
  * La **norme des dialogues** s'y choisit aussi : tirets ou guillemets, et la façon de les enchaîner.

* (23) Le contrôle avant impression
  * Dans un Livre, l'onglet **Maquette prépresse** porte le **contrôle avant impression**. « Contrôler le livre » le met en pages et relève un titre resté seul en bas de page, une page vide, un mot coupé entre deux pages, un numéro sur une page sans folio et les mentions légales à revoir.
  * Il relève aussi ce qui se voit à l'impression : une ligne aux espaces quatre fois trop larges, une fin de paragraphe réduite à un bout de mot, un ornement resté seul en bas de page, un numéro ou un titre courant sur une page blanche, une dernière page de moins de trois lignes, un nombre de pages qui n'est pas un multiple de quatre, une page de titre dans une autre police que le corps, une image codée en couleur, des espaces fines et insécables mêlées dans les guillemets. Tous sont « À vérifier » : à vous de dire si c'est voulu.
  * Les points se rangent par catégories, que l'on déplie d'un clic sur leur nom ; une longue liste arrive repliée, avec le compte de chacune.
  * « Y aller » ouvre l'écrit au bon endroit. « Écarter » retire un point de la liste pour ce livre. Le contrôle prévient : il n'empêche jamais d'exporter.

# Les relectures
(clé : relectures)
(pages : relectures, fenetre-envoi-relecture, fenetre-relecture)
(résumé : Envoyer un texte en bêta-lecture, rapatrier et reporter les retours.)

* (123) Envoyer
  * (image re-envois.jpg : nav:reviews ; highlight:center)
  * **Envoyer en relecture…** écrit un fichier .beta à partir du livre ou de l'écrit ouvert. Votre relecteur l'ouvre dans Marabook : il annote, il ne peut pas toucher au texte.

* (123) Rapatrier et reporter
  * (image re-envois.jpg : nav:reviews)
  * **Rapatrier des relectures…** ramène les fichiers rendus. **Lire les retours** montre le texte tel qu'il est parti, avec les remarques de tout le monde. **Reporter sur le texte courant…** pose ces remarques sur vos écrits d'aujourd'hui : chacune y retrouve son passage, et le tout s'annule d'un `Ctrl+Z`.

* (23) Les fiches de relecture
  * (image re-fiches.jpg : nav:reviews ; highlight:tag:reviews-tab-sheets ; zoom)
  * Pour un comité de lecture : composez une **fiche** de critères notés, de choix et de texte libre, que chaque relecteur remplit. Elle s'échange en fichier .loupe et s'imprime en PDF, vierge ou remplie.

# Le journal perso
(clé : journal)
(pages : journal, fenetre-journal, fenetre-sprint, fenetre-objectif)
(résumé : Objectifs, statistiques, sprints et succès.)

* (123) Votre tableau de bord
  * (image j-journal.jpg : nav:journal)
  * Fixez-vous un **objectif de mots**, regardez vos jours d'écriture, lancez un **sprint** pour écrire contre la montre. Le journal s'ouvre depuis le bas de la pile.

* (123) Les succès
  * (image j-succes.jpg : nav:journal ; journal:achievements)
  * Ils tombent tout seuls, au fil de ce que vous faites. Certains sont secrets. Aucun ne change quoi que ce soit — sauf votre amour-propre.

# L'export
(clé : export)
(pages : fenetre-export, fenetre-encyclopedie)
(résumé : Le gestionnaire d'export, ses préréglages et ses formats.)

* (123) Le gestionnaire d'export
  * `Ctrl+E` ouvre le **gestionnaire d'export**. Cochez ce qui part — écrits, fiches, plans —, choisissez un **préréglage** (manuscrit, livre imprimé, EPUB…) et un format : PDF, Word, EPUB, ODT ou Markdown.
  * L'onglet **Aperçu** montre le résultat avant d'enregistrer ; **Vérifications** liste ce qui pourrait gêner.

* (23) Pour l'imprimeur
  * Fond perdu, traits de coupe, cahier à plier, PDF/X-1a : les options d'impression vivent dans le gestionnaire d'export, et reprennent le format réglé dans l'onglet Gabarits & Format du Livre.

# Les Préférences
(clé : preferences)
(pages : fenetre-preferences)
(résumé : Niveau de difficulté, apparence, accessibilité, raccourcis.)

* (123) Régler Marabook
  * (image pf-preferences.jpg : prefs:Profil)
  * `F12` ouvre les Préférences. Vous y changez votre **niveau de difficulté** (ce que l'interface montre), le thème et les skins, les polices, la correction, les sauvegardes et chaque **raccourci clavier**.
  * L'onglet **Accessibilité** règle le contraste, le zoom de l'interface, le daltonisme et le lecteur d'écran. Tout y est éteint d'office.

# Le Centre d'aide
(clé : centre-aide)
(pages : centre-aide)
(résumé : Comment l'aide est rangée.)

* (123) Trouver de l'aide
  * (image ca-centre.jpg : nav:help ; highlight:center)
  * Chaque tuile ouvre la **fenêtre d'aide** d'une page — la même que `F1` ouvre quand vous êtes sur cette page. La recherche fouille les aides et la **FAQ** d'un coup.
  * Le Centre ne montre d'office que les aides de votre niveau ; cochez « Montrer les aides de tous les niveaux » pour tout voir. Le **tutoriel général** se relance d'ici, au niveau que vous voulez.

* (123) Dans une fenêtre de réglage
  * Les fenêtres de paramétrage — modèles de fiches, système temporel, monde, événement, chapitrage, carte… — ont leur propre aide. Le bouton d'aide de leur barre de titre, à côté de la croix, l'ouvre **par-dessus la fenêtre**, sans rien perdre de ce que vous y avez saisi ; `F1` fait de même.
  * Refermez l'aide par `Échap` ou `F1` : vous retrouvez la fenêtre telle que vous l'aviez laissée.

# La corbeille
(clé : corbeille)
(pages : corbeille)
(résumé : Ce que vous avez supprimé, tant que vous ne l'avez pas vidée.)

* (123) Rien n'est perdu
  * (image co-corbeille.jpg : nav:trash ; highlight:center)
  * Ce que vous supprimez arrive ici. Un clic droit restaure un élément ; vider la corbeille, en revanche, est définitif.
