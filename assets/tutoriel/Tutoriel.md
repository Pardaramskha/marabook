LE TUTORIEL GÉNÉRAL DE MARABOOK — une fenêtre par puce de premier rang.
Balise de chaque étape : T = passe dans le tutoriel général ; 1 = Écrivain, 2 = Éditeur, 3 = Cinglé.
« (image fichier : mise en scène) » : l'image montrée en tête de l'étape (assets/tutoriel/images). La mise en scène ne sert qu'à refabriquer l'image avec « Marabook --images-aide <dossier> » ; plusieurs images dans une étape s'enchaînent comme une animation. Un .gif posé à la main dans le dossier marche aussi.

# Le tutoriel général
(clé : tutoriel)
(résumé : Le tour d'horizon de Marabook, court, au niveau de votre choix.)

* (T123) Bienvenue dans Marabook
  * (image t-bienvenue.jpg : nav:home)
  * Vous qui entrez en ces terres, bienvenue dans l'un des logiciels les plus tentaculaires que vous ayez jamais vus. N'ayez crainte ! Je vais vous guider au long de votre périple, et le saint bouton `F1` ou le **Centre d'aide** vous donneront accès à tous les tutos dont vous aurez besoin !

* (T123) Comment ça fonctionne
  * (image t-pile.jpg : nav:writings ; highlight:pile)
  * (image t-rail.jpg : nav:chapter ; rail:open ; highlight:rail ; highlight:rail-panel)
  * (image t-ruban.jpg : nav:chapter ; highlight:ribbon)
  * (image t-onglets.jpg : nav:writings ; highlight:tabs)
  * Marabook est un logiciel d'écriture, de création d'univers, de correction, de gestion des comités de lecture, d'édition et de PAO. Oui, ça fait beaucoup ! Selon le mode de difficulté choisi, vous aurez accès à plus ou moins de fonctionnalités, et vous pouvez en changer à tout moment depuis les Préférences `F12`.
  * Le cœur de Marabook, c'est la navigation. À gauche, vous avez la **pile** `Ctrl+1`, qui comprend toutes les sections et tous les outils de l'app. À droite, vous avez le **rail** `Ctrl+2`, qui comprend les options et les données propres à l'outil que vous utilisez. Vous pouvez masquer ou déplier ces zones à tout moment avec leurs raccourcis. En haut, selon les cas, vous aurez aussi un **ruban**, à la manière des éditeurs de texte classiques, avec ses options en accès rapide. Il tient toujours sur une ligne : si la fenêtre est étroite, les onglets en trop se rangent derrière le bouton « … » et les outils en trop derrière le bouton « ⋮ ».
  * Marabook a aussi des **onglets** ! Ouvrez-en avec `Ctrl+T` pour mieux gérer vos espaces !
  * Réglez plein de petites choses de l'app depuis les Préférences `F12`. N'ayez pas peur de regarder les options pour rendre votre expérience plus cool !

* (T123) Les écrits
  * (image t-ecrits.jpg : nav:writings ; highlight:center)
  * Ça, c'est un **tableau**, et il contient des **tuiles**. Tous vos éléments se présentent ainsi : on les réordonne en les glissant, et un clic droit en change la couleur, l'icône, le statut, et bien d'autres choses. N'hésitez jamais à faire de petits clics droits, vous ne savez pas ce que vous pourrez trouver !
  * Dans vos écrits, il peut y avoir trois choses : des **textes**, des **dossiers** et des **Livres**. Un Livre, c'est un dossier dont le contenu finira dans un joli fichier prêt pour votre imprimeur. Marabook vous encourage à découper vos textes longs en chapitres : il est fait pour ça.

* (T123) L'éditeur de texte
  * (image t-editeur.jpg : nav:chapter ; ribbon-tab:Texte ; highlight:ribbon)
  * (image t-correction.jpg : nav:chapter ; seed:correction ; rail:correction ; highlight:rail-panel)
  * **Là où la magie se fait !** Les onglets du **ruban** rangent tout ce qu'il vous faut : le texte et ses styles, les images, les insertions (notes de bas de page, liens vers vos fiches avec `Ctrl+K`), le formatage typographique, la révision et la correction.
  * Le **correcteur** souligne l'orthographe, la grammaire et la typographie pendant que vous écrivez ; ses relevés restent à portée de main dans le rail. Le rail garde aussi les **versions** de votre écrit `Ctrl+Maj+H`, pour revenir en arrière ou comparer.

* (T23) Le Livre, côté édition
  * (image t-livre.jpg : nav:book ; book-tab:Gabarits & Format ; highlight:center)
  * Un Livre vient avec ses propres onglets : **Édition** pour tout ce qui relève de l'éditorial, **Gabarits & Format** pour la taille des pages, les marges et les en-têtes, **Styles** pour les styles de tout l'ouvrage, **Publication** pour vérifier que rien ne manque avant d'imprimer.
  * Ajoutez des **liminaires**, des **pages de fin** ou des **annexes** : elles se rangent à leur place d'usage, et la numérotation des pages se fait toute seule à l'échelle du livre.

* (T123) Exporter
  * (image t-export.jpg : nav:chapter ; ribbon-tab:Prépresse ; highlight:ribbon)
  * Le **gestionnaire d'export** `Ctrl+E` sort vos écrits, vos fiches et vos plans en PDF, Word, EPUB, ODT ou Markdown, avec des préréglages pour les cas courants. Pressé ? `Ctrl+Maj+E` exporte l'écrit ouvert en Word, sans rien demander.
  * L'onglet **Prépresse** du ruban montre à quoi ressembleront vos pages avant de les envoyer où que ce soit. C'est aussi là que se règlent l'**en-tête** et le **pied de page** d'un écrit qui n'est pas dans un Livre.

* (T13) Les fiches
  * (image t-fiches.jpg : nav:sheets ; highlight:center)
  * (image t-fiche.jpg : nav:sheet ; sheet-tab:Général)
  * Créez votre **encyclopédie** : personnages, lieux, objets, et toutes les catégories que vous inventerez. Chaque fiche a ses champs, un texte libre en Markdown, ses **relations** avec les autres fiches, et même son arbre généalogique.
  * Depuis un écrit, `Ctrl+K` pose un lien vers une fiche. Marabook retient où chacune apparaît.

* (T13) Les plans
  * (image t-plan.jpg : nav:plan ; highlight:plan-columns)
  * Un **plan** range votre histoire en colonnes — un chapitre par colonne, dans l'idée — et en **briques** : un moment, une action, une note. Tout se glisse, d'une place à l'autre et d'une colonne à l'autre. Le **graph d'intensité** montre où ça s'emballe et où ça ronronne, avant même d'avoir écrit une ligne.

* (T123) La recherche et le dictionnaire
  * (image t-recherche.jpg : nav:research ; highlight:center)
  * (image t-dictionnaire.jpg : nav:dictionary ; highlight:center)
  * La **Recherche** est un tableau blanc avec un bouton Importer : emmenez-y vos documents, vos images, vos références. Les fichiers importés sont copiés dans le projet — attention à ne pas voir trop grand !
  * Le **Dictionnaire** retient vos mots inventés, leurs variantes et leurs définitions. Le correcteur les connaît aussitôt, et le rail les garde sous la main.

* (T13) Créer un monde
  * (image t-astrolabe.jpg : nav:astrolabe ; highlight:center)
  * (image t-frise.jpg : nav:timeline)
  * (image t-carte.jpg : nav:map)
  * L'**Astrolabe** fabrique vos calendriers et vos mondes : des mois à vous, des ères, des lunes, des saisons. Par-dessus, les **Frises** posent vos événements dans le temps, et les **Cartes** transforment une image en carte vivante, avec ses zones, ses repères et ses distances.
  * Rien de tout ça n'est obligatoire. Mais si vous aimez savoir quel jour de la semaine tombe la bataille finale, vous êtes chez vous.

* (T1) Un univers à déverrouiller
  * (image t-univers-verrou.jpg : univers:verrou ; nav:astrolabe ; highlight:center)
  * Au niveau Écrivain·e, l'**Univers** commence fermé : sa ligne porte un cadenas dans la pile, et un clic dessus vous dit où vous en êtes. Créez **cinq fiches de personnages** et il s'ouvre aussitôt, pour de bon — supprimer une fiche ou changer de projet ne le referme pas.
  * Trop pressé·e ? Les niveaux Éditeur·ice et Cinglé·e l'ouvrent d'office, depuis les Préférences `F12`.

* (T13) Le Gros Graph et le Profiler
  * (image t-graphe.jpg : nav:graph)
  * (image t-profiler.jpg : nav:profiler)
  * Le **Gros Graph** dessine tout ce qui se relie dans votre projet : relations, liens, présences. C'est le bordel… et c'est normal : c'est de la data !
  * Le **Profiler** dit quelle fiche apparaît dans quel écrit. Une belle manière de vous souvenir de qui apparaît quand — ou de qui vous avez oublié en route.

* (T123) Les relectures
  * (image t-relectures.jpg : nav:reviews)
  * Envoyez un livre ou quelques écrits à vos **bêta-lecteurs** dans un fichier .beta : ils l'annotent dans Marabook sans pouvoir toucher au texte, vous rapatriez leurs retours et vous les reportez sur votre texte d'aujourd'hui. Les **fiches de relecture** font de même pour un comité de lecture, notes et avis compris.

* (T23) L'Atelier
  * (image t-atelier.jpg : nav:atelier)
  * L'**Atelier**, dans la section Outils — repliée au premier lancement : un clic sur son nom la déplie, et Marabook s'en souvient —, range des boîtes à outils : le conjugueur et vos liens utiles, et celles qu'apportent les DLC. Le DLC **Toolbox** y ajoute des outils pour vos PDF, vos textes et vos images : scinder ou compresser un PDF, convertir un texte, alléger des photos… Ils travaillent sur des fichiers de votre disque, pas sur votre projet.

* (T123) Le journal perso
  * (image t-journal.jpg : nav:journal)
  * Le **journal perso**, en bas de la pile, c'est votre tableau de bord : objectifs de mots, statistiques, sprints d'écriture pour vous mettre un petit chrono sous l'œil. Vous y débloquerez aussi des **succès** — ça ne change rien à votre expérience, mais on a toustes besoin d'un petit sucre de temps en temps !

* (T123) Quelques dernières notes…
  * Merci d'avoir lu ce tuto ! Sur chaque page, `F1` ouvre une aide plus détaillée, et le **Centre d'aide** de la section Outils les rassemble toutes, avec une FAQ. Avant de filer, retenez ces quelques raccourcis. Bonne écriture, petit nerd ! <3
  * (raccourcis)
  * F1 : Ouvrir l'aide de la page
  * Ctrl/Cmd+, : Ouvrir la barre de recherche fichier
  * Ctrl/Cmd+K : Insérer un lien vers une fiche
  * Ctrl/Cmd+! : Insérer un lien vers la temporalité
  * Ctrl/Cmd+1 : Ouvrir/Fermer la pile
  * Ctrl/Cmd+2 : Ouvrir/Fermer le rail
  * Ctrl/Cmd+Maj+F : Ouvrir la recherche avancée
  * Ctrl/Cmd+T : Ouvrir un nouvel onglet
  * Ctrl/Cmd+Maj+L : Mode sombre <3
  * F12 : Ouvrir les Préférences
