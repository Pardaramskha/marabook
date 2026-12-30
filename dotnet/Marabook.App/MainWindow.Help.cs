using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>L'AIDE (2.0.0, 21/12/2026, Rémi) — le pilote. Le tutoriel n'est plus une visite guidée :
    /// c'est une suite de fenêtres d'aide illustrées (HelpWindow), écrites en Markdown dans
    /// assets/tutoriel (Tutoriel.md, Aide.md, FAQ.md ; images dans assets/tutoriel/images).
    ///
    ///  — le TUTORIEL GÉNÉRAL demande d'abord un niveau (Écrivain, Éditeur, Cinglé — jamais
    ///    « Moi-même ») et montre les étapes balisées T de ce niveau ; « Tour du proprio » tombe
    ///    quand on va au bout (pas quand on ferme) ;
    ///  — F1 ouvre l'aide de la page où l'on se trouve (HelpPage → HelpBook.ForPage) ;
    ///  — le CENTRE D'AIDE, page de la section Outils, les liste toutes, avec la FAQ ;
    ///  — la FABRIQUE D'IMAGES (Marabook --images-aide &lt;dossier&gt;) rejoue les mises en scène
    ///    écrites à côté de chaque image, sur le projet d'exemple, et photographie la fenêtre :
    ///    c'est l'ancien pilote de la visite guidée, qui ne sert plus qu'à cela.</summary>
    public partial class MainWindow
    {
        public const string HelpItemId = "help-center";
        public const string HelpKey = "help";
        private readonly BinderItem _helpItem = new BinderItem
        {
            Id = HelpItemId,
            Kind = ItemKind.Category,
            CategoryKey = HelpKey,
            Title = "Centre d'aide",
            Icon = "svg:" + HelpCenterView.Icon // PROVISOIRE (TO-DO générale)
        };
        private HelpCenterView _helpView;
        private HelpWindow _helpWindow;
        private bool _helpIsTutorial;
        private bool _staging; // la fabrique d'images tourne : rien ne se débloque, les fenêtres s'ouvrent sans bloquer
        private bool _stageZoom, _stageSeeded;
        private TemplatesDialog _tutorialTemplates; // l'éditeur de modèles ouvert par la fabrique, à refermer
        private readonly List<Window> _tutorialWindows = new List<Window>();

        private static bool IsHelpItem(BinderItem item) { return item != null && item.IsCategory && item.CategoryKey == HelpKey; }

        private Control BuildHelpView()
        {
            _helpView = new HelpCenterView { IsVisible = false };
            _helpView.TutorialRequested = delegate { StartTutorial(); };
            _helpView.TopicRequested = delegate(HelpTopic topic, bool everything) { OpenHelpTopic(topic, everything ? 0 : HelpLevels.Of(AppSettings.Profile)); };
            _binder.HelpItem = _helpItem;
            return _helpView;
        }

        private void ShowHelpCore()
        {
            _editor.Clear();
            _sheetView.Clear();
            _helpView.Load(HelpBookNow());
            _helpView.IsVisible = true;
        }

        /// <summary>Ouvre le Centre d'aide, par la Pile comme toute page.</summary>
        internal void ShowHelpCenter() { if (_project != null) _binder.SelectItem(HelpItemId, true); }

        /// <summary>L'aide telle qu'écrite sur le disque (relue à chaque fois : c'est trois petits fichiers).</summary>
        internal static HelpBook HelpBookNow()
        {
            Func<string, string> read = delegate(string name)
            {
                var path = TutorialAsset(name);
                try { return path == null ? "" : File.ReadAllText(path, Encoding.UTF8); }
                catch (Exception) { return ""; }
            };
            return HelpParser.Book(read("Tutoriel.md"), read("Aide.md") + ModuleHelpTopics(), read("FAQ.md"));
        }

        /// <summary>L'aide qu'apportent les DLC chargés (IModuleHelp, 25/12) : leurs sujets, à la suite de ceux de Aide.md.</summary>
        private static string ModuleHelpTopics()
        {
            var text = new StringBuilder();
            foreach (var module in CodeModuleHost.Instance.Loaded)
            {
                var help = module as IModuleHelp;
                if (help == null) continue;
                try { var topics = help.HelpTopics; if (!string.IsNullOrWhiteSpace(topics)) text.Append("\n\n").Append(topics); }
                catch (Exception error) { AtelierView.ToolHost.Report("l'aide d'un module n'a pas pu être lue", error); }
            }
            return text.ToString();
        }

        /// <summary>Le fichier d'une image d'aide : celle de Marabook, sinon celle qu'un DLC fournit — ses octets
        /// sont posés une fois dans le dossier temporaire, la fenêtre d'aide lisant des fichiers.</summary>
        internal static string HelpImagePath(string file)
        {
            var own = TutorialAsset(Path.Combine("images", file));
            if (own != null) return own;
            foreach (var module in CodeModuleHost.Instance.Loaded)
            {
                var help = module as IModuleHelp;
                if (help == null) continue;
                try
                {
                    var bytes = help.HelpImage(file);
                    if (bytes == null || bytes.Length == 0) continue;
                    var folder = Path.Combine(Path.GetTempPath(), "marabook-aide-modules");
                    Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, bytes.Length + "-" + Path.GetFileName(file));
                    if (!File.Exists(path)) File.WriteAllBytes(path, bytes);
                    return path;
                }
                catch (Exception error) { AtelierView.ToolHost.Report("l'image d'aide d'un module n'a pas pu être lue", error); }
            }
            return null;
        }

        /// <summary>La page où l'on se trouve, pour F1 : la clé que les sujets de Aide.md citent dans « (pages : …) ».</summary>
        internal string HelpPage()
        {
            var item = _current;
            if (_project == null || item == null) return "accueil";
            if (IsHelpItem(item)) return "centre-aide";
            if (IsAtelierItem(item)) return AtelierHelpPage();
            if (IsReviewsItem(item)) return "relectures";
            if (IsCorrectionItem(item)) return "fenetre-correcteur";
            if (IsProfilerItem(item)) return "profiler";
            if (IsGraphItem(item)) return "graphe";
            if (item.IsCategory) return HelpPageOfRoot(item.CategoryKey);
            switch (item.Kind)
            {
                case ItemKind.Text: return "editeur";
                case ItemKind.Sheet: return "fiche";
                case ItemKind.Book: return "livre";
                case ItemKind.PageTemplate: return "livre";
                case ItemKind.Media: return "recherche";
                case ItemKind.Plan: return "plan";
                case ItemKind.Timeline: return "frise";
                case ItemKind.Map: return "carte";
                case ItemKind.MindMap: return "carte-mentale";
            }
            var root = item.RootCategory();
            return root == null ? "accueil" : HelpPageOfRoot(root.CategoryKey);
        }

        private static string HelpPageOfRoot(string key)
        {
            switch (key ?? "")
            {
                case Project.KeyHome: return "accueil";
                case Project.KeyWritings: return "ecrits";
                case Project.KeyResearch: return "recherche";
                case Project.KeySheets: return "fiches";
                case Project.KeyDictionary: return "dictionnaire";
                case Project.KeyPlans: return "plans";
                case Project.KeyTimelines: return "frises";
                case Project.KeyAstrolabe: return "astrolabe";
                case Project.KeyMaps: return "cartes";
                case Project.KeyMindMaps: return "carte-mentale";
                case Project.KeyTrash: return "corbeille";
            }
            return "accueil";
        }

        /// <summary>L'Atelier : « atelier:clé » quand une boîte ou un outil est montré ET qu'un sujet le cite (l'aide
        /// qu'un DLC apporte pour ses outils) ; sinon « atelier ».</summary>
        private string AtelierHelpPage()
        {
            var key = _atelierView == null || !_atelierView.IsVisible ? null : _atelierView.Tool;
            if (string.IsNullOrEmpty(key)) return "atelier";
            var page = "atelier:" + key;
            return HelpBookNow().ForPage(page) != null ? page : "atelier";
        }

        /// <summary>F1 : l'aide de la page courante ; sans aide pour cette page, le Centre d'aide.</summary>
        internal void OpenPageHelp()
        {
            if (_helpWindow != null && !_helpIsTutorial) { _helpWindow.Close(); return; } // F1 referme l'aide qu'il a ouverte
            var page = HelpPage();
            var topic = HelpBookNow().ForPage(page);
            if (topic == null) { ShowHelpCenter(); return; }
            // Un outil de l'Atelier (25/12) : le sujet de sa boîte s'ouvre à l'étape qui porte son nom.
            string step = null;
            if (page.StartsWith("atelier:", StringComparison.Ordinal))
            {
                var screen = AtelierView.ScreenOf(page.Substring("atelier:".Length));
                if (screen != null) step = screen.Title;
            }
            OpenHelpTopic(topic, HelpLevels.Of(AppSettings.Profile), step);
        }

        /// <summary>Ouvre la fenêtre d'aide d'un sujet, à ce niveau (0 = toutes ses étapes). On est
        /// sur la page : si le niveau n'y montre rien, tout se montre plutôt qu'une fenêtre vide.</summary>
        internal void OpenHelpTopic(HelpTopic topic, int level, string startAtStep = null)
        {
            if (topic == null) return;
            var steps = level == 0 ? topic.Steps : topic.StepsFor(level);
            if (steps.Count == 0) steps = topic.Steps;
            if (steps.Count == 0) return;
            var window = NewHelpWindow(false);
            var start = 0;
            if (startAtStep != null)
                for (var i = 0; i < steps.Count; i++) if (string.Equals(steps[i].Title, startAtStep, StringComparison.OrdinalIgnoreCase)) { start = i; break; }
            window.ShowSteps(topic.Title, steps, start);
            window.Show(HelpOwner());
        }

        private Window HelpOwner() { return _welcome != null ? (Window)_welcome : this; }

        private HelpWindow NewHelpWindow(bool tutorial)
        {
            if (_helpWindow != null) { var old = _helpWindow; _helpWindow = null; try { old.Close(); } catch (Exception) { } }
            var window = new HelpWindow();
            _helpWindow = window;
            _helpIsTutorial = tutorial;
            window.Finished += delegate(bool completed)
            {
                if (!ReferenceEquals(_helpWindow, window)) return;
                _helpWindow = null;
                if (tutorial && completed) UnlockAchievement(Achievements.Tutorial);
            };
            return window;
        }

        /// <summary>Le tutoriel général n'est plus un projet qu'on ouvre : c'est une aide comme les autres.</summary>
        public bool TutorialActive { get { return _staging; } }

        /// <summary>Le dossier de la copie du projet d'exemple des versions d'avant (jamais dans les récents).</summary>
        private static string TutorialFolder { get { return Path.Combine(Path.GetTempPath(), "Marabook", "tutoriel"); } }

        /// <summary>Ce chemin est-il le projet du tutoriel d'avant (ou dans son dossier) ?</summary>
        internal static bool IsTutorialPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try { return Path.GetFullPath(path).StartsWith(TutorialFolder, StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        /// <summary>Le fichier d'une ressource de l'aide : à côté de l'exécutable
        /// (publication), sinon à la racine du dépôt (Debug, sondes).</summary>
        internal static string TutorialAsset(string name)
        {
            var candidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "assets", "tutoriel", name),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "tutoriel", name)
            };
            foreach (var candidate in candidates) if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            return null;
        }

        /// <summary>Lance le tutoriel général : d'abord le choix du niveau, puis les étapes de ce niveau.</summary>
        public bool StartTutorial()
        {
            var book = HelpBookNow();
            if (book.Tutorial(HelpLevels.Everything).Count == 0)
            {
                MessageDialog.Show(HelpOwner(), "Le tutoriel n'est pas installé (assets/tutoriel absent).", AppName, MessageButtons.OK, MessageIcon.Warning);
                return false;
            }
            var window = NewHelpWindow(true);
            var profile = AppSettings.Profile;
            var mine = profile == Profiles.Writer ? 1 : profile == Profiles.Publisher ? 2 : profile == Profiles.Everything ? 3 : 0;
            window.AskLevel(mine, delegate(int level)
            {
                window.ShowSteps("Le tutoriel général — niveau " + HelpLevels.Name(level), book.Tutorial(level));
            });
            window.Show(HelpOwner());
            return true;
        }

        /// <summary>La vue qui occupe le centre en ce moment (tableau, page,
        /// fiche, journal…) — « highlight tableau / page / contenu / fenêtre ».</summary>
        private Control TutorialCenterView()
        {
            var views = new Control[] { _editor, _sheetView, _bookView, _corkboard, _sheetLibrary, _dictionaryView, _planView, _timelineView, _timelineHub, _astrolabeHub, _mapView, _mapsHub, _mediaView, _homeView, _graphView, _universeLock, _universeHidden };
            foreach (var view in views) if (view != null && view.IsVisible) return view;
            return null;
        }

        /// <summary>Le panneau ouvert dans la colonne de droite (inspecteur,
        /// correction, recherche, versions) : la colonne 4 de la grille de la
        /// coquille, celle qui est visible.</summary>
        private Control TutorialRailPanel()
        {
            var grid = _rail == null ? null : _rail.Parent as Grid;
            if (grid == null) return null;
            foreach (var child in grid.Children)
            {
                var control = child as Control;
                if (control != null && Grid.GetColumn(control) == 4 && control.IsVisible && control.Bounds.Width > 1) return control;
            }
            return null;
        }

        private void TutorialOpen(Window window)
        {
            if (window == null) return;
            var content = window.Content as Control;
            if (content != null) content.IsHitTestVisible = false; // à regarder, pas à toucher (29/10, Rémi)
            _tutorialWindows.Add(window);
            window.Closed += delegate { _tutorialWindows.Remove(window); };
        }

        private void TutorialCloseWindows()
        {
            foreach (var window in _tutorialWindows.ToArray()) { try { window.Close(); } catch { } }
            _tutorialWindows.Clear();
            _tutorialTemplates = null;
        }
        /// <summary>Avant chaque étape : les modes enclenchés par une étape
        /// d'avant retombent (mode wiki, vue miroir, généalogie, graphique du
        /// plan, éditeur de modèles) — la consigne de l'étape les remet si elle le veut.</summary>
        private void TutorialResetModes()
        {
            TutorialCloseWindows();
            if (_sheetView != null && _sheetView.IsVisible)
            {
                _sheetView.SetGenealogyForTutorial(false);
                _sheetView.SetWikiForTutorial(false);
                _sheetView.SetMirrorForTutorial(false);
            }
            if (_planView != null) _planView.SetChartForTutorial(false);
            if (_journalView != null) _journalView.SelectTabForTutorial(0);
            // Les mises en scène du 26/12 : l'Univers verrouillé le temps d'une photo, la fenêtre étroite du ruban.
            if (Marabook.Settings.UniverseLock.Staged.HasValue)
            {
                Marabook.Settings.UniverseLock.Staged = null;
                _binder.Rebuild();
                RefreshUniverseLock();
            }
            if (_stageWidth > 0) { Width = _stageWidth; _stageWidth = 0; }
        }

        private double _stageWidth; // la largeur de la fenêtre avant « ruban:etroit »

        private BinderItem TutorialItem(ItemKind kind, string titlePrefix)
        {
            BinderItem first = null;
            foreach (var item in _project.AllItems())
            {
                if (item.Kind != kind || item.RootCategory().CategoryKey == Project.KeyTrash) continue;
                if (first == null) first = item;
                if (titlePrefix != null && (item.Title ?? "").StartsWith(titlePrefix, StringComparison.CurrentCultureIgnoreCase)) return item;
            }
            return first;
        }

        private void TutorialSelect(BinderItem item)
        {
            if (item != null) _binder.SelectItem(item.Id, true);
        }

        private BinderItem TutorialBook() { return TutorialItem(ItemKind.Book, null); }

        private BinderItem TutorialChapterText()
        {
            var book = TutorialBook();
            if (book != null)
            {
                var texts = new List<BinderItem>();
                BookFlow.Texts(book, texts);
                if (texts.Count > 0) return texts[0];
            }
            return TutorialItem(ItemKind.Text, "Chapitre");
        }

        private BinderItem TutorialCharacterSheet()
        {
            var azi = TutorialItem(ItemKind.Sheet, "Azi");
            if (azi != null && (azi.Title ?? "").StartsWith("Azi", StringComparison.CurrentCultureIgnoreCase)) return azi;
            var character = _project.CharacterTemplate();
            foreach (var item in _project.AllItems())
                if (item.Kind == ItemKind.Sheet && character != null && item.TemplateId == character.Id && item.RootCategory().CategoryKey != Project.KeyTrash) return item;
            return TutorialItem(ItemKind.Sheet, null);
        }

        /// <summary>Une action nommée (TutorialCues) → le geste à l'écran.
        /// Les cibles à mettre en valeur s'ajoutent à la liste.</summary>
        private void TutorialApply(string action, List<Func<Control>> targets)
        {
            var colon = action.IndexOf(':');
            var verb = colon < 0 ? action : action.Substring(0, colon);
            var arg = colon < 0 ? "" : action.Substring(colon + 1);
            switch (verb)
            {
                case "nav":
                    switch (arg)
                    {
                        case "writings": TutorialSelect(_project.Category(Project.KeyWritings)); break;
                        case "book": TutorialSelect(TutorialBook()); break;
                        case "chapter": TutorialSelect(TutorialChapterText()); break;
                        case "research": TutorialSelect(_project.Category(Project.KeyResearch)); break;
                        case "media": TutorialSelect(TutorialItem(ItemKind.Media, "Le pigeon")); break;
                        case "sheets": TutorialSelect(_project.Category(Project.KeySheets)); break;
                        case "sheet": TutorialSelect(TutorialCharacterSheet()); break;
                        case "dictionary": TutorialSelect(_project.Category(Project.KeyDictionary)); break;
                        case "plans": TutorialSelect(_project.Category(Project.KeyPlans)); break;
                        case "plan": TutorialSelect(TutorialItem(ItemKind.Plan, null)); break;
                        case "journal": ShowJournal(); break;
                        case "home": TutorialSelect(_project.Category(Project.KeyHome)); break;
                        case "graph": ShowGraph(); break; // la page du Gros Graph (1/11)
                        case "profiler": _binder.SelectItem(ProfilerItemId, true); break;
                        case "timelines": TutorialSelect(_project.Category(Project.KeyTimelines)); break;
                        case "timeline": TutorialSelect(TutorialItem(ItemKind.Timeline, null)); break;
                        case "astrolabe": TutorialSelect(_project.Category(Project.KeyAstrolabe)); break;
                        case "maps": TutorialSelect(_project.Category(Project.KeyMaps)); break;
                        case "map": TutorialSelect(TutorialItem(ItemKind.Map, null)); break;
                        case "atelier": ShowAtelier(); break;
                        case "reviews": ShowReviews(); break;
                        case "help": ShowHelpCenter(); break;
                        case "trash": TutorialSelect(_project.Category(Project.KeyTrash)); break;
                        case "text": TutorialSelect(TutorialItem(ItemKind.Text, null)); break;
                    }
                    break;
                case "pile":
                    if (arg == "open" && !AppSettings.BinderVisible) ToggleBinder();
                    break;
                case "univers": // « univers:verrou » : la ligne au cadenas dans la Pile et l'écran verrouillé (26/12)
                    if (arg == "verrou") { Marabook.Settings.UniverseLock.Staged = Marabook.Settings.UniverseLock.State.Locked; _binder.Rebuild(); }
                    break;
                case "ruban": // « ruban:etroit » : la fenêtre resserrée, pour montrer « … » et « ⋮ » (26/12)
                    if (arg == "etroit" && _stageWidth <= 0) { _stageWidth = Width; Width = 1000; }
                    break;
                case "graph": // la facette et l'amplitude du Gros Graph (1/11)
                    if (arg == "presences") { _binder.SelectItem(ProfilerItemId, true); break; } // le tableau des présences est une page à part : le Profiler (26/11)
                    if (_graphView == null || !_graphView.IsVisible || !ReferenceEquals(_current, _graphItem)) _binder.SelectItem(GraphItemId, true);
                    else if (arg == "scope:all") _graphView.ScopeForProbe(0); // « Tout le récit »
                    break;
                case "seed":
                    // Des fautes de chaque sorte dans le premier chapitre, pour que le panneau des relevés ait de quoi montrer.
                    if (arg == "correction" && !_stageSeeded)
                    {
                        _stageSeeded = true;
                        var seeded = TutorialChapterText();
                        if (seeded != null && seeded.Document != null)
                        {
                            foreach (var text in new[] { "Le vent portait l'odeur des pins, et le vent portait aussi la pluie vers le village .",
                                "Un tezte avec une fôte, où Keira Varenh marchait vraiment lentement vers la citadelle ; y'a du vent, dit-il.",
                                "Le vent, encore le vent, et une gouverneuse qui attendait vraiment au bord du quai." })
                            {
                                var paragraph = new TextParagraph();
                                paragraph.Runs.Add(new TextRun { Text = text });
                                seeded.Document.Paragraphs.Add(paragraph);
                            }
                            TutorialSelect(seeded);
                            _editor.Reload();
                        }
                    }
                    break;
                case "zoom": _stageZoom = true; break; // l'image se recadre sur ce qui est mis en valeur
                case "prefs":
                    {
                        _preferencesTab = arg.Length > 0 ? arg : null;
                        OpenPreferences();
                    }
                    break;
                case "timeline-mode":
                    {
                        int mode;
                        if (_timelineView != null && _timelineView.IsVisible && int.TryParse(arg, out mode)) _timelineView.SetModeForProbe(mode);
                    }
                    break;
                case "book-tab":
                    if (!_bookView.IsVisible) TutorialSelect(TutorialBook());
                    _bookView.SelectTabForTutorial(arg);
                    break;
                case "ribbon-tab":
                    if (!_editor.IsVisible) TutorialSelect(TutorialChapterText());
                    _editor.SelectRibbonTabForProbe(arg);
                    break;
                case "sheet-tab":
                    if (!_sheetView.IsVisible) TutorialSelect(TutorialCharacterSheet());
                    _sheetView.SelectTabForTutorial(arg);
                    break;
                case "sheet":
                    if (!_sheetView.IsVisible) TutorialSelect(TutorialCharacterSheet());
                    if (arg == "mirror") { _sheetView.SelectTabForTutorial("Texte libre"); _sheetView.SetMirrorForTutorial(true); }
                    else if (arg == "wiki") _sheetView.SetWikiForTutorial(true);
                    else if (arg == "genealogy") _sheetView.SetGenealogyForTutorial(true);
                    break;
                case "rail":
                    if (arg == "open") { if (AppSettings.RightPanel == RightPanel.None) SetRightPanel(RightPanel.Inspector); break; }
                    if (!_editor.IsVisible) TutorialSelect(TutorialChapterText());
                    SetRightPanel(arg == "correction" ? RightPanel.Correction : arg == "versions" ? RightPanel.Versions : RightPanel.Inspector);
                    break;
                case "templates":
                    if (_tutorialTemplates == null)
                    {
                        _tutorialTemplates = TemplatesDialog.OpenForTutorial(this, _project.Templates, _project);
                        _tutorialTemplates.SelectTemplateForTutorial("Personnage");
                        TutorialOpen(_tutorialTemplates);
                    }
                    break;
                case "dictionary":
                    if (!_dictionaryView.IsVisible) TutorialSelect(_project.Category(Project.KeyDictionary));
                    if (arg == "new") TutorialOpen(LexiconEntryDialog.OpenForTutorial(this, true));
                    else if (arg == "unknown")
                    {
                        var engine = Correction.SpellDictionary.Default;
                        if (engine != null) TutorialOpen(UnknownWordsDialog.OpenForTutorial(this, _project, engine));
                    }
                    break;
                case "fenetre":
                    // Une fenêtre de paramétrage, montrée telle qu'elle s'ouvre (23/12, Rémi : les aides des fenêtres).
                    {
                        Window opened = null;
                        if (arg == "systeme")
                        {
                            TimeSystem system = null;
                            foreach (var candidate in _project.TimeSystems) if (system == null || candidate.Segments.Count > system.Segments.Count) system = candidate;
                            if (system != null) opened = TimeSystemDialog.OpenForTutorial(this, _project, system);
                        }
                        else if (arg == "monde")
                        {
                            if (_project.Worlds.Count > 0) opened = WorldDialog.OpenForTutorial(this, _project, _project.Worlds[0]);
                        }
                        else if (arg == "evenement")
                        {
                            var timeline = TutorialItem(ItemKind.Timeline, null);
                            var system = timeline == null || timeline.Timeline == null ? null : Timelines.SystemOf(_project, timeline);
                            if (system != null && timeline.Timeline.Events.Count > 0)
                            {
                                var entry = timeline.Timeline.Events[Math.Min(2, timeline.Timeline.Events.Count - 1)];
                                opened = TimelineEventDialog.OpenForTutorial(this, _project, system, timeline.Timeline, entry.Clone());
                            }
                        }
                        else if (arg == "chapitrage")
                        {
                            var texts = new List<BinderItem>();
                            var book = TutorialBook();
                            if (book != null) BookFlow.Texts(book, texts);
                            if (texts.Count > 0) opened = ChapteringDialog.OpenForTutorial(this, texts);
                        }
                        else if (arg == "dissonances")
                        {
                            var timeline = TutorialItem(ItemKind.Timeline, null);
                            var host = TutorialCharacterSheet();
                            if (host != null) opened = DissonanceDialog.OpenForTutorial(this, _project, host, timeline == null ? null : Timelines.SystemOf(_project, timeline));
                        }
                        else if (arg == "agregat")
                        {
                            var host = TutorialCharacterSheet();
                            if (host != null) opened = AggregateDialog.OpenForTutorial(this, _project, host, new Aggregate { Title = "Les dames du pays", Field = SheetDefaults.FieldGender, Text = "Femme" });
                        }
                        TutorialOpen(opened);
                    }
                    break;
                case "fenetre-onglet":
                    // L'onglet de ce nom, dans la fenêtre que la mise en scène vient d'ouvrir.
                    foreach (var window in _tutorialWindows)
                        foreach (var visual in window.GetVisualDescendants())
                        {
                            var tabs = visual as TabControl;
                            if (tabs == null) continue;
                            foreach (var tab in tabs.Items)
                            {
                                var item = tab as TabItem;
                                if (item != null && (item.Header as string) == arg) { tabs.SelectedItem = item; break; }
                            }
                        }
                    break;
                case "templates-tab":
                    if (_tutorialTemplates == null) TutorialApply("templates:open", targets);
                    if (_tutorialTemplates != null) _tutorialTemplates.SelectTabForTutorial(arg);
                    break;
                case "plan":
                    if (!_planView.IsVisible) TutorialSelect(TutorialItem(ItemKind.Plan, null));
                    if (arg == "chart") _planView.SetChartForTutorial(true);
                    else if (arg == "entry" || arg.StartsWith("entry:"))
                    {
                        // La fiche d'une brique EXISTANTE (29/10, Rémi) : montrée, pas
                        // éditée — nommée dans la consigne (« Azi se réveille »), sinon la première.
                        var title = arg.StartsWith("entry:") ? arg.Substring(6) : null;
                        var entry = _planView.FirstElementForTutorial(title);
                        if (entry != null) TutorialOpen(PlanEntryDialog.OpenForTutorial(this, entry));
                    }
                    break;
                case "journal":
                    if (!_journalView.IsVisible) ShowJournal();
                    if (arg == "achievements") _journalView.SelectTabForTutorial(1);
                    break;
                case "highlight":
                    if (arg.StartsWith("tag:", StringComparison.Ordinal))
                    {
                        var tag = arg.Substring(4);
                        targets.Add(delegate { return TutorialTagged(tag); });
                        break;
                    }
                    switch (arg)
                    {
                        case "pile": targets.Add(delegate { return _binder; }); break;
                        case "rail": targets.Add(delegate { return _rail; }); break;
                        case "tabs": targets.Add(delegate { return _tabStrip; }); break;
                        case "ribbon": targets.Add(delegate { return _editor.RibbonBarForTutorial; }); break;
                        case "book-actions":
                            if (!_bookView.IsVisible) TutorialSelect(TutorialBook());
                            _bookView.SelectTabForTutorial("Textes");
                            targets.Add(delegate { return _bookView.TextsActionsForTutorial; });
                            break;
                        case "relations":
                            if (!_sheetView.IsVisible) TutorialSelect(TutorialCharacterSheet());
                            _sheetView.SelectTabForTutorial("Général");
                            targets.Add(delegate { return _sheetView.RelationsPaperForTutorial; });
                            break;
                        case "relations-editor":
                            if (!_sheetView.IsVisible) TutorialSelect(TutorialCharacterSheet());
                            _sheetView.SelectTabForTutorial("Général");
                            targets.Add(delegate { return _sheetView.RelationsEditorButtonForTutorial; });
                            break;
                        case "templates-button": targets.Add(delegate { return _sheetLibrary.TemplatesButtonForTutorial; }); break;
                        case "dictionary-new": targets.Add(delegate { return _dictionaryView.NewEntryButtonForTutorial; }); break;
                        case "dictionary-unknown": targets.Add(delegate { return _dictionaryView.UnknownButtonForTutorial; }); break;
                        case "plan-chart": targets.Add(delegate { return _planView.ChartToggleForTutorial; }); break;
                        case "plan-chart-view": targets.Add(delegate { return _planView.ChartForTutorial; }); break;
                        case "plan-columns": targets.Add(delegate { return _planView.ColumnsForTutorial; }); break;
                        case "center": targets.Add(TutorialCenterView); break;
                        case "rail-panel": targets.Add(TutorialRailPanel); break;
                        case "library-actions": targets.Add(delegate { return _sheetLibrary.ActionsRowForTutorial; }); break;
                        case "sheet-modes": targets.Add(delegate { return _sheetView.ModesPanelForTutorial; }); break;
                        case "sheet-wiki": targets.Add(delegate { return _sheetView.WikiToggleForTutorial; }); break;
                        case "sheet-editor": targets.Add(delegate { return _sheetView.EditorPaperForTutorial; }); break;
                        case "genealogy": targets.Add(delegate { return _sheetView.GenealogyViewForTutorial; }); break;
                        case "journal-button": targets.Add(delegate { return _binder.JournalRowForTutorial; }); break;
                    }
                    break;
            }
        }

        /// <summary>Le premier contrôle visible de la fenêtre qui porte cette étiquette (Tag).</summary>
        private Control TutorialTagged(string tag)
        {
            var root = Content as Control;
            if (root == null) return null;
            foreach (var visual in root.GetVisualDescendants())
            {
                var control = visual as Control;
                if (control != null && control.IsEffectivelyVisible && control.Bounds.Width > 1 && (control.Tag as string) == tag) return control;
            }
            return null;
        }

        // ------------------------------------------------------------ la fabrique d'images

        /// <summary>« Marabook --images-aide &lt;dossier&gt; » : chaque image citée dans l'aide avec une mise
        /// en scène est posée à l'écran (projet d'exemple) puis photographiée — ce qui est mis en valeur
        /// est cerné, le reste voilé. MARABOOK_AIDE_ONLY=nom filtre (un morceau du nom de fichier).</summary>
        internal async Task GenerateHelpImages(string folder)
        {
            Directory.CreateDirectory(folder);
            var only = Environment.GetEnvironmentVariable("MARABOOK_AIDE_ONLY");
            var made = 0;
            var failed = 0;
            _staging = true;
            try
            {
                HelpStageProject();
                await Task.Delay(900);
                foreach (var image in HelpBookNow().Images())
                {
                    if (image.Staging.Length == 0) continue; // une image fournie à la main
                    if (!string.IsNullOrEmpty(only) && image.File.IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try
                    {
                        TutorialResetModes();
                        var preferences = OpenPreferencesWindow();
                        if (preferences != null) { preferences.Close(); await Task.Delay(150); }
                        if (_journalDialog != null) { _journalDialog.Close(); await Task.Delay(150); }
                        // Chaque image part du même écran : la Pile dépliée, le rail replié, la frise en frise.
                        if (!AppSettings.BinderVisible) ToggleBinder();
                        if (AppSettings.RightPanel != RightPanel.None) SetRightPanel(RightPanel.None);
                        if (_timelineView != null && _timelineView.IsVisible) _timelineView.SetModeForProbe(0);
                        _stageZoom = false;
                        var targets = new List<Func<Control>>();
                        foreach (var action in HelpParser.Actions(image.Staging))
                        {
                            TutorialApply(action, targets);
                            await Task.Delay(action.StartsWith("seed:", StringComparison.Ordinal) ? 2600 : action.StartsWith("nav:", StringComparison.Ordinal) ? 350 : action.StartsWith("rail:", StringComparison.Ordinal) ? 500 : 120);
                        }
                        if (_graphView != null && _graphView.IsVisible) await _graphView.LoadingForProbe;
                        await Task.Delay(500);
                        await Dispatcher.UIThread.InvokeAsync(delegate { }, DispatcherPriority.Render);
                        StageShot(Path.Combine(folder, image.File), targets);
                        made++;
                    }
                    catch (Exception error)
                    {
                        failed++;
                        Console.WriteLine("image d'aide ÉCHEC " + image.File + " : " + error.Message);
                    }
                }
                TutorialResetModes();
            }
            finally { _staging = false; }
            Console.WriteLine("IMAGES D'AIDE : " + made + " faites, " + failed + " en échec → " + folder);
            if (failed > 0) Environment.ExitCode = 1;
        }

        /// <summary>Le projet des images : le PROJET-TEST de Rémi (assets/tutoriel), copié au chaud, et garni
        /// en mémoire de ce qu'il n'a pas — chapitres, parentèle, calendrier, frises, monde, carte, relecture.
        /// Le contenu importe peu (21/12, Rémi) : il est loufoque exprès. Sans le fichier, le projet de démonstration reste.</summary>
        private void HelpStageProject()
        {
            var plot = TutorialAsset("PROJET-TEST.plot");
            if (plot == null) { Console.WriteLine("PROJET-TEST.plot absent : images faites sur le projet de démonstration"); return; }
            var folder = TutorialFolder;
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "Tutoriel.plot");
            foreach (var stale in new[] { path, path + ".bak", path + ".tmp", path + ".lock" })
                if (File.Exists(stale)) { try { File.Delete(stale); } catch (IOException) { } }
            File.Copy(plot, path, true);
            var project = PlotFile.Load(path, new List<string>());
            project.Name = "Le pays des corneilles";
            try { HelpStageSeed(project); }
            catch (Exception error) { Console.WriteLine("projet des images : garniture incomplète — " + error.Message); }
            LoadProject(project, path);
        }

        /// <summary>Sonde : la frise, le monde et la carte du décor de l'aide, dans ce projet.</summary>
        internal static void SeedHelpStageForProbe(Project project) { HelpStageSeed(project); }

        private static void HelpStageSeed(Project project)
        {
            Func<string, ItemKind, BinderItem> find = delegate(string start, ItemKind kind)
            {
                foreach (var item in project.AllItems())
                    if (item.Kind == kind && (item.Title ?? "").StartsWith(start, StringComparison.CurrentCultureIgnoreCase) && item.RootCategory().CategoryKey != Project.KeyTrash) return item;
                return null;
            };
            // — Deux chapitres de plus dans le livre.
            var book = find("", ItemKind.Book);
            var chapters = new List<BinderItem>();
            if (book != null)
            {
                BookFlow.Texts(book, chapters);
                foreach (var pair in new[]
                {
                    new[] { "Chapitre 2 — La révolte des épouvantails", "Les épouvantails en avaient assez. Trois siècles à tenir les bras en croix, sans une pause, sans un chapeau neuf.\n\nAzi les trouva réunis au milieu du champ, en assemblée générale, à voter une motion contre le vent." },
                    new[] { "Chapitre 3 — Un parlement de pies", "On ne dérange pas un parlement de pies. On attend son tour, on apporte quelque chose de brillant, et surtout on ne parle jamais de la cuillère.\n\nAzi parla de la cuillère." }
                })
                {
                    var text = new BinderItem { Title = pair[0], Kind = ItemKind.Text, Parent = book, Document = TextDocument.FromPlainText(pair[1].Replace("\\n", "\n")) };
                    var at = 0;
                    for (var i = 0; i < book.Children.Count; i++) if (book.Children[i].Kind == ItemKind.Text) at = i + 1;
                    book.Children.Insert(at, text);
                    chapters.Add(text);
                }
            }
            // — La parentèle d'Azi, pour l'arbre généalogique.
            var template = project.CharacterTemplate();
            var sheets = project.Category(Project.KeySheets);
            var azi = find("Azi", ItemKind.Sheet);
            if (template != null && sheets != null && azi != null)
            {
                var active = RelationKinds.Active;
                RelationKinds.Active = null;
                try
                {
                    Func<string, string, BinderItem> make = delegate(string title, string gender)
                    {
                        var item = new BinderItem { Kind = ItemKind.Sheet, Title = title, TemplateId = template.Id, CategoryId = azi.CategoryId, Parent = azi.Parent ?? sheets };
                        foreach (var field in template.Fields)
                            if (field.Name == SheetDefaults.FieldGender) item.FieldValues[field.Id] = gender;
                        (azi.Parent ?? sheets).Children.Add(item);
                        return item;
                    };
                    Action<BinderItem, string, BinderItem> link = delegate(BinderItem from, string kind, BinderItem to)
                    {
                        if (from == null || to == null) return;
                        var relation = new SheetRelation { Kind = kind, TargetId = to.Id };
                        from.Relations.Add(relation);
                        RelationSync.Mirror(project, from, relation, null);
                    };
                    var sire = make("Sire Bec-de-Travers", "Homme");
                    var dame = make("Dame Grolle", "Femme");
                    var meme = make("Mémé Croâ", "Femme");
                    var pepe = make("Pépé Plumeau", "Homme");
                    var brindille = make("Cousine Brindille", "Femme");
                    var tante = make("Tante Jacasse", "Femme");
                    var judith = make("Judith la Mouette", "Femme");
                    link(azi, "Père", sire); link(azi, "Mère", dame); link(sire, "Femme", dame);
                    link(dame, "Mère", meme); link(dame, "Père", pepe); link(pepe, "Femme", meme);
                    link(azi, "Frère", find("Giriec", ItemKind.Sheet));
                    link(azi, "Tante", tante); link(tante, "Fille", brindille);
                    link(dame, "Ex", judith);
                    azi.Relations.Add(new SheetRelation { Kind = "Rivale", TargetId = (find("Angra", ItemKind.Sheet) ?? judith).Id });
                }
                finally { RelationKinds.Active = active; }
            }
            // — Le calendrier, ses frises : l'exemple de l'application, rebaptisé.
            var timeline = TimelineSamples.Seed(project);
            foreach (var system in project.TimeSystems)
                if (system.Name == TimelineSamples.SystemName)
                {
                    system.Name = "Calendrier des Corneilles";
                    var eras = new[] { "Ère de l'Œuf", "Ère du Grand Nid", "Ère des Cuillères" };
                    for (var i = 0; i < system.Segments.Count && i < eras.Length; i++) system.Segments[i].Name = eras[i];
                }
            if (timeline != null)
            {
                timeline.Title = "Chronique du pays des corneilles";
                var titles = new[]
                {
                    "La première corneille tombe du nid|Elle prétendra toujours avoir sauté.",
                    "Fondation de Croâ-sur-Mer|Qui n'est pas sur la mer, mais le nom était joli.",
                    "Guerre de la Cuillère|Vingt-neuf ans pour une cuillère. Personne ne sait plus laquelle.",
                    "Invention du chapeau|D'abord porté à l'envers, par principe.",
                    "Serment des Épouvantails|Ils jurent de ne plus jamais bouger. Ils tiennent parole.",
                    "Les Quarante Siestes|Quarante années de sieste collective ; les récoltes s'en souviennent.",
                    "Le grand livre des miettes|Premier recensement écrit de tout ce qui se mange par terre.",
                    "La Grande Mue|Douze ans sans une plume correcte ; on ne sort plus.",
                    "Couronnement de la pie voleuse|La couronne disparaît le soir même.",
                    "Azi apprend à compter jusqu'à sept|Les corneilles s'arrêtent à six, par superstition.",
                    "Azi au pays des corneilles|Le temps du roman.",
                    "Le parlement des pies|Le chapitre trois."
                };
                var events = timeline.Timeline.Events;
                for (var i = 0; i < events.Count && i < titles.Length; i++)
                {
                    var cut = titles[i].Split('|');
                    events[i].Title = cut[0];
                    events[i].Description = cut[1];
                }
                if (events.Count > 9 && azi != null) { events[9].LinkKind = TimelineLinks.KindFor(azi); events[9].LinkId = azi.Id; }
                if (events.Count > 10 && book != null) { events[10].LinkKind = TimelineLinks.KindFor(book); events[10].LinkId = book.Id; }
                if (project.Epoch != null) project.Epoch.TimelineId = timeline.Id;
            }
            // — Un monde à deux lunes.
            var world = World.Earth();
            world.Name = "Corvidia";
            foreach (var system in project.TimeSystems)
                if (system.Id == "sample-tides") { world.ReferenceSystemId = system.Id; system.WorldId = world.Id; } // le calendrier vit dans ce monde (sa fenêtre le montre en puce)
            project.Worlds.Add(world);
            // — Une carte dessinée sur place, ses zones et ses repères.
            var maps = project.Category(Project.KeyMaps);
            if (maps != null)
            {
                var map = MapImport.Slice(HelpStageMap(2000, 1200), "corvidia.jpg");
                Func<string, string, double[], MapZone> zone = delegate(string name, string color, double[] xy)
                {
                    var made = new MapZone { Name = name, Color = color };
                    for (var i = 0; i + 1 < xy.Length; i += 2) made.Points.Add(new Pos(xy[i], xy[i + 1]));
                    return made;
                };
                map.Zones.Add(zone("Royaume des Corneilles", "#5B67D8", new double[] { 330, 300, 700, 230, 900, 420, 820, 700, 480, 760, 300, 560 }));
                map.Zones.Add(zone("Marais des Épouvantails", "#3FA66B", new double[] { 1180, 520, 1500, 470, 1650, 700, 1420, 900, 1150, 800 }));
                map.Markers.Add(new MapMarker { Name = "Croâ-sur-Mer", X = 610, Y = 470, Color = "#C0504D", LinkId = azi == null ? null : azi.Id });
                map.Markers.Add(new MapMarker { Name = "Le Grand Nid", X = 520, Y = 640, Color = "#C0504D" });
                map.Markers.Add(new MapMarker { Name = "Parlement des pies", X = 1400, Y = 660, Color = "#E08A2B" });
                map.Markers.Add(new MapMarker { Name = "Île de la Cuillère", X = 1010, Y = 250, Color = "#E08A2B" });
                maps.Children.Add(new BinderItem { Kind = ItemKind.Map, Title = "Corvidia et ses environs", Map = map, Parent = maps });
            }
            // — Un envoi en relecture et le retour d'une lectrice.
            if (chapters.Count > 0)
            {
                var sending = ReviewFlow.Send(project, chapters, "Premier jet pour le comité des pies", null,
                    "Soyez francs. Mais pas trop.", DateTime.Now.AddDays(21).ToString("yyyy-MM-dd"), false, new[] { "Mémé Croâ", "Tante Jacasse" }, book);
                var back = new ReviewReturn { SendingId = sending.Id, Reader = "Mémé Croâ", ReturnedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), ImportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Rendered = true };
                foreach (var chapter in chapters) back.ReadItems.Add(chapter.Id);
                back.Notes.Add(new ReviewNote { ItemId = chapters[0].Id, Paragraph = 0, Start = 0, EndParagraph = 0, End = 12, Quote = "", Text = "On s'ennuie un peu avant la cuillère.", Created = back.ReturnedAt });
                back.Notes.Add(new ReviewNote { ItemId = chapters[chapters.Count - 1].Id, Paragraph = 0, Start = 0, EndParagraph = 0, End = 10, Quote = "", Text = "Là, j'ai ri. Garde ça.", Created = back.ReturnedAt });
                project.ReviewReturns.Add(back);
            }
            // — De quoi remplir la corbeille.
            var trash = project.Category(Project.KeyTrash);
            if (trash != null)
                trash.Children.Add(new BinderItem { Title = "Chapitre 0 — Le prologue de trop", Kind = ItemKind.Text, Parent = trash, Document = TextDocument.FromPlainText("Il était une fois, non.") });
            project.RelinkParents();
        }

        /// <summary>Une carte de fantaisie, peinte ici : la mer, trois terres, un peu de relief.</summary>
        private static byte[] HelpStageMap(int width, int height)
        {
            using (var bitmap = new SkiaSharp.SKBitmap(width, height))
            using (var canvas = new SkiaSharp.SKCanvas(bitmap))
            {
                canvas.Clear(new SkiaSharp.SKColor(0x9C, 0xC4, 0xD8));
                var random = new Random(7);
                using (var paint = new SkiaSharp.SKPaint { IsAntialias = true })
                {
                    // Les hauts-fonds, puis les terres : des pâtés de cercles autour de trois centres.
                    var lands = new[] { new[] { 600f, 500f, 330f }, new[] { 1400f, 680f, 280f }, new[] { 1010f, 250f, 110f } };
                    foreach (var pass in new[] { 0, 1, 2 })
                        foreach (var land in lands)
                        {
                            var again = new Random((int)land[0]);
                            for (var i = 0; i < 46; i++)
                            {
                                var angle = again.NextDouble() * Math.PI * 2;
                                var far = again.NextDouble() * land[2] * 0.75;
                                var x = land[0] + (float)(Math.Cos(angle) * far * 1.25);
                                var y = land[1] + (float)(Math.Sin(angle) * far * 0.8);
                                var r = land[2] * (0.22f + (float)again.NextDouble() * 0.3f);
                                paint.Color = pass == 0 ? new SkiaSharp.SKColor(0xB4, 0xD6, 0xE2) : pass == 1 ? new SkiaSharp.SKColor(0xD9, 0xCF, 0xA6) : new SkiaSharp.SKColor(0xA9, 0xC2, 0x8B);
                                canvas.DrawCircle(x, y, pass == 0 ? r + 34 : pass == 1 ? r + 9 : r, paint);
                            }
                        }
                    // Des collines et des bois.
                    for (var i = 0; i < 160; i++)
                    {
                        var land = lands[random.Next(lands.Length)];
                        var angle = random.NextDouble() * Math.PI * 2;
                        var far = random.NextDouble() * land[2] * 0.55;
                        var x = land[0] + (float)(Math.Cos(angle) * far * 1.2);
                        var y = land[1] + (float)(Math.Sin(angle) * far * 0.75);
                        paint.Color = i % 3 == 0 ? new SkiaSharp.SKColor(0x8E, 0x8A, 0x70) : new SkiaSharp.SKColor(0x6F, 0x98, 0x62);
                        canvas.DrawCircle(x, y, 5 + random.Next(9), paint);
                    }
                }
                using (var image = SkiaSharp.SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90))
                    return data.ToArray();
            }
        }

        private void StageShot(string path, List<Func<Control>> targets)
        {
            // Ce qu'on photographie : la fenêtre que la mise en scène a ouverte, sinon la coquille.
            Control content = Content as Control;
            Window staged = null;
            foreach (var window in _tutorialWindows) if (window != null && window.IsVisible) staged = window;
            if (staged == null) staged = OpenPreferencesWindow();
            if (staged != null) content = staged; // la fenêtre entière : son panneau donne un fond au texte
            var size = new PixelSize(Math.Max(1, (int)content.Bounds.Width), Math.Max(1, (int)content.Bounds.Height));
            byte[] png;
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Vector(96, 96)))
            using (var stream = new MemoryStream())
            {
                // Le fond d'abord : sur du transparent, le texte d'une fenêtre de dialogue s'empâte.
                using (var context = bitmap.CreateDrawingContext())
                    context.FillRectangle(staged != null ? Chrome.RaisedBg : Chrome.WindowBg, new Rect(0, 0, content.Bounds.Width, content.Bounds.Height));
                bitmap.Render(content);
                bitmap.Save(stream);
                png = stream.ToArray();
            }
            var holes = new List<SkiaSharp.SKRect>();
            foreach (var target in targets)
            {
                Control control = null;
                try { control = target(); } catch (Exception) { }
                if (control == null || !control.IsEffectivelyVisible) continue;
                var origin = control.TranslatePoint(new Point(0, 0), content);
                if (origin == null) continue;
                var rect = SkiaSharp.SKRect.Create((float)origin.Value.X, (float)origin.Value.Y, (float)control.Bounds.Width, (float)control.Bounds.Height);
                rect.Intersect(SkiaSharp.SKRect.Create(0, 0, size.Width, size.Height));
                if (rect.Width > 4 && rect.Height > 4) holes.Add(rect);
            }
            using (var shot = SkiaSharp.SKBitmap.Decode(png))
            {
                var whole = SkiaSharp.SKRect.Create(0, 0, shot.Width, shot.Height);
                var coversAll = holes.Count == 0;
                foreach (var hole in holes) if (hole.Width * hole.Height > 0.9f * whole.Width * whole.Height) coversAll = true;
                if (!coversAll)
                    using (var canvas = new SkiaSharp.SKCanvas(shot))
                    {
                        // Le voile, troué de ce qui est mis en valeur ; puis un liseré d'accent autour de chaque trou.
                        using (var veil = new SkiaSharp.SKPath { FillType = SkiaSharp.SKPathFillType.EvenOdd })
                        using (var paint = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(12, 14, 22, 120), IsAntialias = true })
                        {
                            veil.AddRect(whole);
                            foreach (var hole in holes) veil.AddRoundRect(hole, 8, 8);
                            canvas.DrawPath(veil, paint);
                        }
                        var accent = Chrome.Accent.Color;
                        using (var stroke = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(accent.R, accent.G, accent.B), IsAntialias = true, Style = SkiaSharp.SKPaintStyle.Stroke, StrokeWidth = 3 })
                            foreach (var hole in holes)
                            {
                                var inner = hole;
                                inner.Inflate(-1.5f, -1.5f);
                                canvas.DrawRoundRect(inner, 8, 8, stroke);
                            }
                    }
                // « zoom » : l'image se recadre sur ce qui est mis en valeur, avec de l'air autour.
                var crop = whole;
                if (_stageZoom && holes.Count > 0)
                {
                    crop = holes[0];
                    foreach (var hole in holes) crop.Union(hole);
                    crop.Inflate(48, 48);
                    var wantW = Math.Max(crop.Width, 780f);
                    var wantH = Math.Max(crop.Height, wantW * 0.5f);
                    wantW = Math.Max(wantW, Math.Min(whole.Width, wantH * 1.2f));
                    crop = SkiaSharp.SKRect.Create(crop.MidX - wantW / 2, crop.MidY - wantH / 2, wantW, wantH);
                    if (crop.Left < 0) crop.Offset(-crop.Left, 0);
                    if (crop.Top < 0) crop.Offset(0, -crop.Top);
                    if (crop.Right > whole.Right) crop.Offset(whole.Right - crop.Right, 0);
                    if (crop.Bottom > whole.Bottom) crop.Offset(0, whole.Bottom - crop.Bottom);
                    crop.Intersect(whole);
                }
                // Une fenêtre de dialogue plus haute que large : on n'en garde que le haut.
                else if (staged != null && crop.Height > crop.Width * 0.72f) crop = SkiaSharp.SKRect.Create(0, 0, crop.Width, crop.Width * 0.72f);
                var scale = Math.Min(1f, 1240f / crop.Width);
                var info = new SkiaSharp.SKImageInfo(Math.Max(1, (int)(crop.Width * scale)), Math.Max(1, (int)(crop.Height * scale)));
                using (var output = new SkiaSharp.SKBitmap(info))
                {
                    var ground = Chrome.WindowBg.Color;
                    using (var canvas = new SkiaSharp.SKCanvas(output))
                    using (var paint = new SkiaSharp.SKPaint { FilterQuality = SkiaSharp.SKFilterQuality.High, IsAntialias = true })
                    {
                        canvas.Clear(new SkiaSharp.SKColor(ground.R, ground.G, ground.B)); // un .jpg n'a pas de transparence : le fond de la fenêtre dessous
                        canvas.DrawBitmap(shot, crop, SkiaSharp.SKRect.Create(0, 0, info.Width, info.Height), paint);
                    }
                    using (var image = SkiaSharp.SKImage.FromBitmap(output))
                    using (var data = image.Encode(path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? SkiaSharp.SKEncodedImageFormat.Png : SkiaSharp.SKEncodedImageFormat.Jpeg, 88))
                        File.WriteAllBytes(path, data.ToArray());
                    Console.WriteLine("image d'aide : " + Path.GetFileName(path) + " (" + info.Width + "×" + info.Height + ")");
                }
            }
        }

        // — Sonde.
        internal HelpWindow HelpWindowForProbe { get { return _helpWindow; } }
        internal HelpCenterView HelpCenterForProbe { get { return _helpView; } }
        internal bool WelcomeShownForProbe { get { return _welcome != null; } }
        internal void CloseWelcomeForProbe() { if (_welcome != null) _welcome.Release(); }
    }
}
