using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;

namespace Marabook.App
{
    // LE CONTRAT DES OUTILS (24/12/2026, la Toolbox — contrat n° 2).
    //
    // Un module à code peut apporter des BOÎTES À OUTILS et des OUTILS à
    // l'Atelier. Rien n'est ajouté à IMarabookModule : un module compilé
    // contre le contrat n° 1 (Mental-O 1.0.1) se charge toujours. Le type
    // d'entrée d'un module porte, EN PLUS, les interfaces qu'il veut :
    //  - IToolProvider       : ses boîtes, ses outils, la fabrique d'un outil ;
    //  - IToolBoxExtras      : un pied de page sous les tuiles d'une boîte ;
    //  - IDependencyProvider : ses moteurs téléchargés, pour Préférences › Dépendances.
    // Marabook les cherche par « as » à l'enregistrement du module.
    //
    // L'Atelier reste l'hôte : il dessine l'accueil, les tuiles, le fil
    // d'Ariane et « Précédent », demande avant de quitter un outil qui tient
    // du travail pas enregistré, et fait rendre les fichiers en partant.

    /// <summary>Une boîte à outils : sa clé, son titre, son sous-titre (toujours
    /// montré à côté du titre : on comprend sans connaître la blague), son icône
    /// (un nom du jeu d'icônes de Marabook) et ce qu'elle fait, en une phrase.</summary>
    public sealed class ToolBoxInfo
    {
        public string Key, Title, Subtitle, Icon, Text;
    }

    /// <summary>Un outil : sa clé, la clé de sa boîte, son titre, ce qu'il fait
    /// en une phrase, son icône ; les extensions qu'il accepte (« .pdf »…) et
    /// celles qu'il produit ; Many = il prend plusieurs fichiers à la fois.
    /// Note = une ligne discrète sous la tuile (« Demande PDFium »), ou null.</summary>
    public sealed class ToolInfo
    {
        public string Key, Box, Title, Text, Icon, Note;
        public string[] Accepts;
        public string[] Produces;
        public bool Many;
    }

    /// <summary>FACULTATIF, porté par le module (25/12/2026) : L'AIDE DE SES OUTILS. Des sujets écrits comme ceux
    /// de Aide.md, qui s'ajoutent au Centre d'aide tant que le module est chargé. Un sujet cite, dans
    /// « (pages : …) », « atelier:clé » — la clé d'une boîte ou d'un outil : F1 l'ouvre quand cet écran de
    /// l'Atelier est montré (sans sujet pour lui, F1 ouvre l'aide de l'Atelier). Une image s'écrit
    /// « (image nom.jpg) », sans mise en scène : c'est le module qui la fournit.</summary>
    public interface IModuleHelp
    {
        string HelpTopics { get; }
        /// <summary>Les octets d'une image que ses sujets citent ; null = il ne l'a pas.</summary>
        byte[] HelpImage(string file);
    }

    /// <summary>FACULTATIF, porté par l'outil (25/12/2026) : il sait annuler et rétablir ses propres gestes.
    /// Les raccourcis « Annuler » et « Rétablir » sont des raccourcis de FENÊTRE : ils partent avant que
    /// l'outil ne voie la touche. Tant que l'Atelier est à l'écran et que l'outil ouvert a un geste à annuler
    /// (ou à rétablir), Marabook les lui donne — au lieu de défaire, sans le montrer, un geste du projet.</summary>
    public interface IToolUndo
    {
        bool CanUndo { get; }
        bool CanRedo { get; }
        void Undo();
        void Redo();
    }

    /// <summary>Un outil ouvert. L'Atelier lui donne toute la place sous le fil
    /// d'Ariane : l'outil fait défiler lui-même ce qui dépasse.</summary>
    public interface ITool
    {
        Control View { get; }
        /// <summary>Des fichiers lui sont donnés (dépôt, « Continuer avec… », palette). Liste vide = rien.
        /// Un dépôt de plusieurs fichiers arrive ENTIER à l'outil qui en prend plusieurs (25/12) : ceux qui
        /// ne sont pas d'un format qu'il lit s'y trouvent aussi — à lui de les écarter, et de le dire.</summary>
        void Open(IReadOnlyList<string> files);
        /// <summary>Le nom de l'outil tel qu'on le cite (« Chop-Chop », « l'Unlocker »)
        /// s'il tient du travail PAS ENCORE ENREGISTRÉ ; null = rien à perdre.</summary>
        string PendingWork { get; }
        /// <summary>Rend les fichiers ouverts et vide l'écran. Appelé en quittant
        /// l'outil ou la page, et avant de retirer un moteur.</summary>
        void Release();
    }

    /// <summary>Porté par le type d'entrée d'un module qui apporte des outils.</summary>
    public interface IToolProvider
    {
        IReadOnlyList<ToolBoxInfo> Boxes { get; }
        IReadOnlyList<ToolInfo> Tools { get; }
        /// <summary>Fabrique l'outil de cette clé. Une exception ici n'emporte pas
        /// Marabook : l'Atelier la dit et reste utilisable.</summary>
        ITool Create(string toolKey, IToolHost host);
    }

    /// <summary>Facultatif : ce qu'un module pose SOUS les tuiles d'une de ses
    /// boîtes (ses composants téléchargeables, par exemple). Null = rien.</summary>
    public interface IToolBoxExtras
    {
        Control BoxFooter(string boxKey, IToolHost host);
    }

    /// <summary>Ce que l'Atelier prête à un outil : ce qui, dans Marabook, est
    /// interne — l'historique « Précédent », le fond des skins, les sélecteurs
    /// de fichiers, les messages, le dossier de données, le journal.</summary>
    public interface IToolHost
    {
        /// <summary>La fenêtre de Marabook, pour y attacher un dialogue.</summary>
        Window Window { get; }
        /// <summary>Le dossier des données de Marabook : un moteur téléchargé
        /// s'installe dessous (« dependances/… »). Il suit les lancements isolés.</summary>
        string DataFolder { get; }
        /// <summary>Le fond de la fenêtre, ou transparent sur le fond d'un skin.</summary>
        void Ground(Control view);
        /// <summary>Un pas de plus dans l'historique : « Précédent » de la page et
        /// de la souris le défait avant de quitter l'outil, « Suivant » le refait.</summary>
        void Step(Action back, Action forward);

        /// <summary>Filtres à la manière de « PDF|*.pdf|Images|*.png;*.jpg ». Null = renoncé.</summary>
        Task<string> PickOpen(string title, string filter);
        Task<IReadOnlyList<string>> PickOpenMany(string title, string filter);
        Task<string> PickSave(string title, string filter, string suggestedName);
        Task<string> PickFolder(string title);
        /// <summary>POUR LES ESSAIS SEULEMENT : les sélecteurs de fichiers du
        /// système ne se pilotent pas dans une sonde — « answers » répond à leur
        /// place (il reçoit le titre du sélecteur, rend les chemins ou null).
        /// Sans effet hors d'un lancement isolé (sonde, capture) : un module ne
        /// peut pas répondre à la place de l'utilisateur.</summary>
        void AnswerPickers(Func<string, IReadOnlyList<string>> answers);

        Task<MessageResult> Message(string text, string caption, MessageButtons buttons, MessageIcon icon);
        /// <summary>Écrit dans le journal de Marabook ce qui a mal tourné : jamais
        /// de « catch » muet.</summary>
        void Log(string what, Exception error);

        /// <summary>Ouvre un fichier avec l'application du système, ou le montre dans son dossier.</summary>
        void OpenWithSystem(string path);
        void RevealInFolder(string path);

        /// <summary>Ouvre un autre outil de l'Atelier et lui donne ces fichiers
        /// (« Continuer avec… »). Faux si l'outil n'existe pas ou si l'on reste.</summary>
        Task<bool> OpenTool(string toolKey, IReadOnlyList<string> files);
        /// <summary>Les outils, de tous les modules, qui acceptent ce fichier.</summary>
        IReadOnlyList<ToolInfo> ToolsFor(string path);
        /// <summary>Un moteur vient d'être installé ou retiré : les tuiles, les
        /// pieds de boîte et Préférences › Dépendances se redessinent.</summary>
        void DependenciesChanged();
    }

    /// <summary>Un moteur qu'un module a TÉLÉCHARGÉ, tel que Préférences ›
    /// Dépendances le montre (le pendant public de Dependency).</summary>
    public sealed class ModuleDependency
    {
        public string Key, Name, Version;
        /// <summary>À quoi il sert, en une phrase.</summary>
        public string Role;
        /// <summary>D'où il vient, sous quelle licence.</summary>
        public string Source;
        public string Folder;
        /// <summary>CE QUI S'ÉTEINT si on le désinstalle — dit avant de confirmer.</summary>
        public string Loses;
        /// <summary>Ce qui reste disponible sans lui (peut être vide).</summary>
        public string Keeps = "";
        /// <summary>Désinstalle. null si c'est fait, sinon ce qui l'a empêché.</summary>
        public Func<string> Remove;
    }

    /// <summary>Porté par le type d'entrée d'un module qui télécharge des moteurs.</summary>
    public interface IDependencyProvider
    {
        /// <summary>Ce qui est installé EN CE MOMENT.</summary>
        IReadOnlyList<ModuleDependency> Dependencies { get; }
    }

    /// <summary>LES ESSAIS D'UN MODULE (24/12) : porté par le type d'entrée d'un
    /// module qui sait s'essayer lui-même. « Marabook --probe » avec
    /// MARABOOK_PROBE_ONLY=module:&lt;id&gt; (et MARABOOK_DLC_ROOT vers un dossier
    /// où le module est installé) lui passe la main : l'essai tourne DANS
    /// Marabook, sur ses vrais écrans — avec « --visible », dans une vraie
    /// fenêtre. Jamais appelé hors d'une sonde.</summary>
    public interface IModuleTrial
    {
        Task RunTrial(ITrialContext context);
    }

    /// <summary>Ce que la sonde de Marabook prête à l'essai d'un module.</summary>
    public interface ITrialContext
    {
        Window Window { get; }
        /// <summary>L'hôte des outils de l'Atelier (pour le crochet des sélecteurs de fichiers).</summary>
        IToolHost Tools { get; }
        /// <summary>Un constat : compté, écrit « OK » ou « ÉCHEC » ; le code de retour du processus est le nombre d'échecs.</summary>
        void Check(bool condition, string label);
        void Info(string text);
        /// <summary>Laisse l'interface se poser (mise en page, tâches de fond courtes).</summary>
        Task Settle();
        /// <summary>L'image d'un contrôle, si la sonde garde ses images (MARABOOK_PROBE_SHOTS).</summary>
        void Shot(Control visual, string name);
        /// <summary>Ouvre la page de l'Atelier puis cet écran (boîte ou outil ; « » = l'accueil), comme un clic sur sa tuile. Faux si l'on reste.</summary>
        Task<bool> OpenAtelier(string screenKey);
        /// <summary>La clé de l'écran montré par l'Atelier (« » = son accueil).</summary>
        string AtelierScreen { get; }
        /// <summary>Revient à la page de l'Atelier, telle qu'on l'a laissée.</summary>
        Task ReturnToAtelier();
        /// <summary>L'outil de module ouvert dans l'Atelier, ou null.</summary>
        ITool CurrentTool { get; }
        /// <summary>La page de l'Atelier (pour y chercher des tuiles, le fil d'Ariane…).</summary>
        Control AtelierPage { get; }
        /// <summary>Presse le bouton portant ce libellé dans le dialogue de message ouvert, quand il paraît, pendant que « pending » attend. Vrai si la tâche a fini.</summary>
        Task<bool> Answer(Task pending, string button);
        /// <summary>Attend qu'un dialogue de message paraisse et y presse le bouton portant ce libellé (null = le ferme). Faux si aucun n'est venu.</summary>
        Task<bool> PressInDialog(string button);
        /// <summary>Ouvre les Préférences sur l'onglet de ce nom ; la fenêtre rendue est à refermer par l'essai.</summary>
        Task<Window> OpenPreferences(string tab);
        /// <summary>Vrai si l'essai se joue dans une vraie fenêtre (--visible), faux sans écran.</summary>
        bool Visible { get; }
        /// <summary>La fenêtre d'aide ouverte : « sujet | étape montrée », ou null s'il n'y en a pas (25/12).</summary>
        string HelpShown { get; }
        /// <summary>Ferme la fenêtre d'aide ouverte.</summary>
        Task CloseHelp();
        /// <summary>Les skins de Marabook, par leur identifiant : de quoi regarder un écran sous chacun (25/12).</summary>
        IReadOnlyList<string> Skins { get; }
        /// <summary>Habille Marabook de ce skin, en clair ou en sombre. L'essai se joue sur des réglages
        /// temporaires ; il remet l'habillage de départ en repartant (null = le skin d'origine).</summary>
        Task SetLook(string skin, bool dark);
        /// <summary>UN VRAI CLIC gauche au centre de ce contrôle : il passe par l'entrée de sa fenêtre
        /// (test d'atteinte, focus, capture), pas par le gestionnaire du bouton. Faux si le contrôle
        /// n'est pas atteignable — caché, désactivé, recouvert, hors de la fenêtre.</summary>
        Task<bool> Click(Control target);
        /// <summary>25/12/2026 — DÉPOSE ces fichiers sur l'Atelier, comme un glisser depuis le gestionnaire de
        /// fichiers : l'événement de dépôt part vers « target » (null : la page de l'Atelier), et remonte.</summary>
        Task Drop(IReadOnlyList<string> files, Control target = null);
        /// <summary>Ce que le dernier dépôt a donné : « donné:clé » (l'outil ouvert a pris les fichiers), ou les
        /// clés des outils proposés, séparées par des espaces.</summary>
        string LastDrop { get; }
        /// <summary>Choisit une entrée du menu ouvert (celui du dépôt, « Continuer avec… ») par son Tag. Vrai si elle y était.</summary>
        Task<bool> PickInMenu(string tag);
        /// <summary>Ce que l'hôte a tendu au système en dernier : « ouvrir:chemin » ou « montrer:chemin ». Pendant
        /// un essai, rien n'est réellement lancé chez l'utilisateur.</summary>
        string LastShell { get; }
        /// <summary>Tape ce texte au clavier : il va au contrôle qui a le focus dans cette fenêtre (null = la fenêtre principale).</summary>
        Task Type(string text, Window window = null);
        /// <summary>Presse et relâche une touche dans cette fenêtre (null = la fenêtre principale).</summary>
        Task Press(Avalonia.Input.Key key, Avalonia.Input.KeyModifiers modifiers = Avalonia.Input.KeyModifiers.None, Window window = null);
        /// <summary>Le contrôle qui a le focus du clavier dans cette fenêtre (null = la fenêtre principale), ou null.</summary>
        Control Focused(Window window = null);
        /// <summary>La fenêtre ouverte de ce type (un dialogue du module, par exemple), ou null.</summary>
        T OpenWindow<T>() where T : Window;
        /// <summary>Ouvre la recherche rapide (Ctrl+,) par son raccourci, y tape ce texte, et choisit la première
        /// réponse qui n'est pas un élément du projet. Rend le titre choisi, ou null.</summary>
        Task<string> OpenFromPalette(string typed);
        /// <summary>Les destinations de la palette Ctrl+, : (titre, chemin, ouvrir).</summary>
        IReadOnlyList<Tuple<string, string, Action>> PaletteDestinations();
        /// <summary>Quitte la page de l'Atelier pour un élément du projet (essai des fichiers rendus).</summary>
        Task LeaveAtelier();
        /// <summary>« Précédent » de la coquille.</summary>
        Task GoBack();
    }

    /// <summary>LE REGISTRE DES OUTILS DE MODULES : ce que les modules chargés
    /// apportent à l'Atelier. Un module mal élevé (liste nulle, exception) est
    /// ignoré, jamais propagé.</summary>
    public static class ToolModules
    {
        private sealed class Entry { public string Id; public IToolProvider Provider; }
        private static readonly List<Entry> _providers = new List<Entry>();

        /// <summary>Un module a été chargé ou retiré, ou un moteur a changé :
        /// l'Atelier, la palette et les Préférences se redessinent.</summary>
        public static event Action Changed;

        internal static void Add(string id, IToolProvider provider)
        {
            if (provider == null) return;
            Remove(id, false);
            _providers.Add(new Entry { Id = id, Provider = provider });
            RaiseChanged();
        }

        internal static void Remove(string id) { Remove(id, true); }

        private static void Remove(string id, bool raise)
        {
            var removed = _providers.RemoveAll(delegate(Entry entry) { return entry.Id == id; });
            if (raise && removed > 0) RaiseChanged();
        }

        internal static void RaiseChanged()
        {
            var handler = Changed;
            if (handler != null) handler();
        }

        /// <summary>Une boîte ou un outil d'un module, avec celui qui l'apporte.</summary>
        internal sealed class Offer
        {
            public string ModuleId;
            public IToolProvider Provider;
            public ToolBoxInfo Box;
            public ToolInfo Tool;
        }

        /// <summary>Les boîtes puis les outils de tous les modules, dans l'ordre
        /// de chargement. Une clé déjà prise (par Marabook ou par un module
        /// chargé avant) est écartée : la première garde sa place.</summary>
        internal static List<Offer> Offers(ICollection<string> reserved)
        {
            var seen = new HashSet<string>(reserved ?? new string[0]);
            var boxes = new List<Offer>();
            var tools = new List<Offer>();
            foreach (var entry in _providers)
            {
                try
                {
                    var mine = new HashSet<string>();
                    var entryBoxes = entry.Provider.Boxes;
                    if (entryBoxes != null)
                        foreach (var box in entryBoxes)
                        {
                            if (box == null || string.IsNullOrEmpty(box.Key) || !seen.Add(box.Key)) continue;
                            mine.Add(box.Key);
                            boxes.Add(new Offer { ModuleId = entry.Id, Provider = entry.Provider, Box = box });
                        }
                    var entryTools = entry.Provider.Tools;
                    if (entryTools != null)
                        foreach (var tool in entryTools)
                        {
                            // Un outil va dans une boîte du MÊME module.
                            if (tool == null || string.IsNullOrEmpty(tool.Key) || !mine.Contains(tool.Box ?? "") || !seen.Add(tool.Key)) continue;
                            tools.Add(new Offer { ModuleId = entry.Id, Provider = entry.Provider, Tool = tool });
                        }
                }
                catch (Exception error) { AtelierView.ToolHost.Report("module " + entry.Id + " : ses outils ne se lisent pas", error); }
            }
            boxes.AddRange(tools);
            return boxes;
        }
    }
}
