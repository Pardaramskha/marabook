using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>LE CONTRAT DES OUTILS (24/12/2026, la Toolbox — contrat n° 2).
    /// Sonde ciblée : MARABOOK_PROBE_ONLY=modules. Un petit module d'essai,
    /// enregistré comme le serait une DLL, ajoute une boîte et deux outils :
    /// ils s'affichent, s'ouvrent, tiennent du travail, rendent leurs fichiers ;
    /// l'outil qui plante n'emporte rien ; la palette les trouve ; le moteur
    /// déclaré figure dans les dépendances ; l'empreinte d'un paquet se lit et
    /// se compare. Avec MARABOOK_MENTALO_MDLC (le paquet PUBLIÉ de Mental-O
    /// 1.0.1, compilé contre le contrat n° 1), le témoin : il s'installe, se
    /// charge et travaille sans être recompilé.</summary>
    public static partial class Probes
    {
        /// <summary>Le module d'essai : le contrat n° 1 (IMarabookModule), plus les
        /// interfaces à part du contrat n° 2.</summary>
        private sealed class TrialModule : IMarabookModule, IToolProvider, IToolBoxExtras, IDependencyProvider, IModuleHelp
        {
            // L'aide du module (25/12) : un sujet pour sa boîte et son outil ; l'outil cassé n'en a pas.
            public string HelpTopics { get { return "# Boîte d'essai\n(clé : essai-aide)\n(pages : atelier:essai-boite, atelier:essai-outil)\n(résumé : L'aide qu'un module apporte.)\n\n* La boîte\n  * (image essai-aide.png)\n  * Une boîte venue d'un module.\n\n* Outil d'essai\n  * Il compte les fichiers.\n"; } }
            public byte[] HelpImage(string file) { return file == "essai-aide.png" ? new byte[] { 0x89, 0x50, 0x4E, 0x47 } : null; }

            public string Id { get { return "essai"; } }
            public IModuleHost Host;
            public void Initialize(IModuleHost host) { Host = host; }
            public IMindMapProvider MindMaps { get { return null; } }
            public string PreferencesTitle { get { return null; } }
            public Control PreferencesTab() { return null; }

            public IReadOnlyList<ToolBoxInfo> Boxes
            {
                get
                {
                    return new[]
                    {
                        new ToolBoxInfo { Key = "essai-boite", Title = "Boîte d'essai", Subtitle = "Les outils de la sonde", Icon = "blueprint-bold", Text = "Une boîte apportée par un module." },
                        new ToolBoxInfo { Key = AtelierView.BoxWgyc, Title = "Usurpatrice", Subtitle = "Clé déjà prise" } // écartée
                    };
                }
            }

            public IReadOnlyList<ToolInfo> Tools
            {
                get
                {
                    return new[]
                    {
                        new ToolInfo { Key = "essai-outil", Box = "essai-boite", Title = "Outil d'essai", Text = "Compte les fichiers qu'on lui donne.", Icon = "files-bold", Note = "Demande un moteur d'essai", Accepts = new[] { ".pdf", ".txt" }, Produces = new[] { ".txt" }, Many = true },
                        new ToolInfo { Key = "essai-casse", Box = "essai-boite", Title = "Outil cassé", Text = "Plante à l'ouverture.", Icon = "files-bold", Accepts = new[] { ".txt" } },
                        new ToolInfo { Key = "essai-orphelin", Box = "pas-la-mienne", Title = "Orphelin", Text = "Sans boîte." } // écarté
                    };
                }
            }

            public TrialTool Last;
            public int Created;

            public ITool Create(string toolKey, IToolHost host)
            {
                if (toolKey == "essai-casse") throw new InvalidOperationException("panne voulue par la sonde");
                Created++;
                Last = new TrialTool(host);
                return Last;
            }

            public Control BoxFooter(string boxKey, IToolHost host)
            {
                return new TextBlock { Text = "Pied de la boîte " + boxKey, Tag = "essai-pied" };
            }

            public bool EngineInstalled = true;
            public int Removed;

            public IReadOnlyList<ModuleDependency> Dependencies
            {
                get
                {
                    if (!EngineInstalled) return new ModuleDependency[0];
                    return new[]
                    {
                        new ModuleDependency
                        {
                            Key = "moteur-essai", Name = "Moteur d'essai", Version = "1.0", Role = "Ne fait rien.", Source = "la sonde", Folder = Path.GetTempPath(),
                            Loses = "l'outil d'essai", Remove = delegate { Removed++; EngineInstalled = false; return null; }
                        }
                    };
                }
            }
        }

        private sealed class TrialTool : ITool
        {
            public readonly IToolHost Host;
            private readonly TextBlock _label = new TextBlock { Tag = "essai-vue" };
            public List<string> Files = new List<string>();
            public int Released;
            public bool Dirty;

            public TrialTool(IToolHost host) { Host = host; _label.Text = "aucun fichier"; }
            public Control View { get { return _label; } }
            public void Open(IReadOnlyList<string> files) { Files.AddRange(files); _label.Text = Files.Count + " fichier(s)"; Dirty = true; }
            public string PendingWork { get { return Dirty ? "l'outil d'essai" : null; } }
            public void Release() { Released++; Files.Clear(); Dirty = false; _label.Text = "aucun fichier"; }
        }

        /// <summary>MARABOOK_PROBE_ONLY=module:&lt;id&gt; : l'essai que le module porte lui-même (IModuleTrial).</summary>
        internal static async Task ProbeModuleTrial(MainWindow shell, string id)
        {
            Console.WriteLine("— L'essai du module « " + id + " », joué dans Marabook" + (Program.Silent ? " (sans écran)" : " (fenêtre visible)"));
            shell.HideVeilForProbe();
            // MARABOOK_MODULE_MDLC : le paquet à essayer, installé ici par le chemin
            // ordinaire (Modules.Install, celui des Préférences) — l'essai porte
            // donc sur le .mdlc fabriqué, pas sur un dossier posé à la main.
            var mdlc = Environment.GetEnvironmentVariable("MARABOOK_MODULE_MDLC");
            if (!string.IsNullOrEmpty(mdlc) && File.Exists(mdlc))
            {
                Modules.LastLoadError = "";
                ModuleInfo installed = null;
                try { installed = Modules.Install(mdlc); }
                catch (Exception error) { Console.WriteLine("  installation : " + error.GetType().Name + " : " + error.Message); }
                for (var i = 0; i < 4; i++) await Settle();
                Check(installed != null && installed.Id == id && Modules.IsInstalled(id), "le paquet " + Path.GetFileName(mdlc) + " s'installe (" + (installed == null ? "-" : installed.Name + " " + installed.Version) + ")");
            }
            var module = CodeModuleHost.Instance.Find(id);
            Check(module != null, "le module « " + id + " » est installé et chargé" + (module == null ? " — " + Modules.LastLoadError + " (dossier : " + Modules.Root + ")" : ""));
            var trial = module as IModuleTrial;
            if (module != null) Check(trial != null, "il porte ses essais (IModuleTrial)");
            if (trial == null) return;
            try { await trial.RunTrial(new TrialContext(shell)); }
            catch (Exception error) { Failures++; Console.WriteLine("  ÉCHEC  l'essai du module s'est arrêté : " + error); }
        }

        private sealed class TrialContext : ITrialContext
        {
            private readonly MainWindow _shell;
            public TrialContext(MainWindow shell) { _shell = shell; }
            public Window Window { get { return _shell; } }
            public IToolHost Tools { get { return _shell.AtelierForProbe.HostForProbe; } }
            public void Check(bool condition, string label) { Probes.Check(condition, label); }
            public void Info(string text) { Console.WriteLine("  " + text); }
            public Task Settle() { return Probes.Rest(); } // le contrat des modules : le repos de 120 ms d'avant le lot S
            public void Shot(Control visual, string name) { Probes.Shot(visual, name); }
            public ITool CurrentTool { get { return _shell.AtelierForProbe.ModuleToolForProbe; } }
            public string AtelierScreen { get { return _shell.AtelierForProbe.Tool; } }
            public async Task ReturnToAtelier()
            {
                _shell.ShowAtelier();
                for (var i = 0; i < 3; i++) await Probes.Settle();
            }
            public Control AtelierPage { get { return _shell.AtelierForProbe; } }
            public Task<bool> Answer(Task pending, string button) { return Probes.Answer(pending, button); }

            public bool Visible { get { return !Program.Silent; } }

            public async Task<bool> Click(Control target)
            {
                if (target == null) return false;
                target.BringIntoView();
                await Probes.Settle();
                var done = ProbeInput.Click(target);
                await Probes.Settle();
                return done;
            }

            public async Task Drop(IReadOnlyList<string> files, Control target = null)
            {
                var atelier = _shell.AtelierForProbe;
                var data = new Avalonia.Input.DataObject();
                var items = new List<Avalonia.Platform.Storage.IStorageItem>();
                foreach (var file in files)
                {
                    var item = await _shell.StorageProvider.TryGetFileFromPathAsync(new Uri(file));
                    if (item != null) items.Add(item);
                }
                data.Set(Avalonia.Input.DataFormats.Files, items);
                var on = target ?? atelier;
#pragma warning disable CS0618 // le constructeur public de DragEventArgs : le seul moyen de lever un vrai événement de dépôt
                var args = new Avalonia.Input.DragEventArgs(Avalonia.Input.DragDrop.DropEvent, data, on, new Avalonia.Point(20, 20), Avalonia.Input.KeyModifiers.None) { Source = on };
#pragma warning restore CS0618
                on.RaiseEvent(args);
                for (var i = 0; i < 3; i++) await Probes.Settle();
            }

            public string LastDrop { get { return _shell.AtelierForProbe.LastDrop; } }

            public string HelpShown
            {
                get { var help = _shell.HelpWindowForProbe; return help == null ? null : help.HeadingForProbe + " | " + help.StepTitleForProbe; }
            }

            public IReadOnlyList<string> Skins { get { return Marabook.Model.Skins.Ids; } }

            public async Task SetLook(string skin, bool dark)
            {
                var id = Marabook.Model.Skins.Normalize(skin);
                Marabook.Settings.AppSettings.Skin = id == Marabook.Model.Skins.Modern ? null : id;
                Marabook.Settings.AppSettings.DarkTheme = dark;
                _shell.ApplyAppearanceFromOutside();
                await Probes.Settle();
            }

            public async Task CloseHelp()
            {
                var help = _shell.HelpWindowForProbe;
                if (help != null) help.Close();
                await Probes.Settle();
            }

            public string LastShell { get { return AtelierView.ToolHost.LastShell; } }

            public async Task<bool> PickInMenu(string tag)
            {
                var menu = Ui.OpenMenuForProbe;
                if (menu == null) return false;
                foreach (var entry in menu.Items)
                {
                    var item = entry as MenuItem;
                    if (item == null || (item.Tag as string) != tag) continue;
                    item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                    menu.Close();
                    for (var i = 0; i < 4; i++) await Probes.Settle();
                    return true;
                }
                return false;
            }

            public async Task Type(string text, Window window = null)
            {
                ProbeInput.Type(window ?? _shell, text);
                await Probes.Settle();
            }

            public async Task Press(Avalonia.Input.Key key, Avalonia.Input.KeyModifiers modifiers = Avalonia.Input.KeyModifiers.None, Window window = null)
            {
                var raw = Avalonia.Input.RawInputModifiers.None;
                if ((modifiers & Avalonia.Input.KeyModifiers.Control) != 0) raw |= Avalonia.Input.RawInputModifiers.Control;
                if ((modifiers & Avalonia.Input.KeyModifiers.Shift) != 0) raw |= Avalonia.Input.RawInputModifiers.Shift;
                if ((modifiers & Avalonia.Input.KeyModifiers.Alt) != 0) raw |= Avalonia.Input.RawInputModifiers.Alt;
                if ((modifiers & Avalonia.Input.KeyModifiers.Meta) != 0) raw |= Avalonia.Input.RawInputModifiers.Meta;
                ProbeInput.Press(window ?? _shell, key, raw);
                await Probes.Settle();
            }

            public Control Focused(Window window = null)
            {
                var top = window ?? (Window)_shell;
                return top.FocusManager == null ? null : top.FocusManager.GetFocusedElement() as Control;
            }

            public T OpenWindow<T>() where T : Window { return Probes.OpenWindow<T>(); }

            public async Task<string> OpenFromPalette(string typed)
            {
                // Le raccourci de la recherche rapide, tel qu'il est réglé (Ctrl+, d'origine ; ⌘, sur Mac).
                Avalonia.Input.KeyGesture gesture = null;
                try { gesture = Avalonia.Input.KeyGesture.Parse(Marabook.Settings.AppSettings.Gesture("quick-open") ?? ""); }
                catch (Exception) { }
                if (gesture == null) return null;
                var modifiers = Avalonia.Input.RawInputModifiers.None;
                if ((gesture.KeyModifiers & Avalonia.Input.KeyModifiers.Control) != 0) modifiers |= OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;
                if ((gesture.KeyModifiers & Avalonia.Input.KeyModifiers.Meta) != 0) modifiers |= Avalonia.Input.RawInputModifiers.Meta;
                if ((gesture.KeyModifiers & Avalonia.Input.KeyModifiers.Shift) != 0) modifiers |= Avalonia.Input.RawInputModifiers.Shift;
                if ((gesture.KeyModifiers & Avalonia.Input.KeyModifiers.Alt) != 0) modifiers |= Avalonia.Input.RawInputModifiers.Alt;
                ProbeInput.Press(_shell, gesture.Key, modifiers);
                for (var i = 0; i < 2; i++) await Probes.Settle();
                var palette = _shell.QuickOpenAsIsForProbe;
                if (palette == null || !palette.IsOpen) return null;
                ProbeInput.Type(_shell, typed);
                for (var i = 0; i < 2; i++) await Probes.Settle();
                var ids = palette.ResultIdsForProbe;
                var row = ids.FindIndex(delegate(string id) { return id != null && _shell.Project.FindById(id) == null; });
                if (row < 0) { ProbeInput.Press(_shell, Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None); await Probes.Settle(); return null; }
                var title = palette.TitleForProbe(row);
                for (var i = 0; i < row; i++) ProbeInput.Press(_shell, Avalonia.Input.Key.Down, Avalonia.Input.RawInputModifiers.None);
                ProbeInput.Press(_shell, Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None);
                for (var i = 0; i < 3; i++) await Probes.Settle();
                return title;
            }

            public async Task<bool> PressInDialog(string button)
            {
                for (var i = 0; i < 40; i++)
                {
                    await Probes.Settle();
                    var box = OpenWindow<MessageDialog>();
                    if (box == null) continue;
                    if (button == null) box.Close(); else Probes.Press(box, button);
                    await Probes.Settle();
                    return true;
                }
                return false;
            }

            public async Task<Window> OpenPreferences(string tab)
            {
                var prefs = new PreferencesDialog(_shell, _shell.Project);
                prefs.Show(_shell);
                await Probes.Settle();
                foreach (var entry in prefs.Tabs.Items) { var t = entry as TabItem; if (t != null && tab.Equals(t.Header)) prefs.Tabs.SelectedItem = t; }
                for (var i = 0; i < 3; i++) await Probes.Settle();
                return prefs;
            }

            public async Task<bool> OpenAtelier(string screenKey)
            {
                var atelier = _shell.AtelierForProbe;
                if (!atelier.IsVisible) { _shell.ShowAtelier(); for (var i = 0; i < 3; i++) await Probes.Settle(); }
                var done = await atelier.ChooseAsync(screenKey ?? AtelierView.ToolHome);
                await Probes.Settle();
                return done && atelier.Tool == (screenKey ?? AtelierView.ToolHome);
            }

            public IReadOnlyList<Tuple<string, string, Action>> PaletteDestinations()
            {
                var list = new List<Tuple<string, string, Action>>();
                foreach (var d in _shell.QuickDestinations()) list.Add(Tuple.Create(d.Title, d.Path, d.Open));
                return list;
            }

            public async Task LeaveAtelier()
            {
                _shell.Binder.SelectItem(_shell.Project.Category(Project.KeyWritings).Id);
                for (var i = 0; i < 4; i++) await Probes.Settle();
            }

            public async Task GoBack()
            {
                _shell.NavigateBackForProbe();
                for (var i = 0; i < 4; i++) await Probes.Settle();
            }
        }

        private static bool HasTag(Visual root, string tag)
        {
            return root.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return tag.Equals(c.Tag) && c.IsEffectivelyVisible; });
        }

        internal static async Task ProbeModuleTools(MainWindow shell)
        {
            Console.WriteLine("— Le contrat des outils : un module apporte une boîte et des outils (24/12)");
            shell.HideVeilForProbe();
            shell.ShowAtelier();
            await Settle();
            await Settle();
            var atelier = shell.AtelierForProbe;
            await atelier.ChooseAsync(AtelierView.ToolHome);
            await Settle();
            var before = AtelierView.AllScreens().Count;
            var beforeDeps = Dependencies.Installed().Count;

            // ---------------------------------------------- le contrat n° 1 n'a pas bougé
            var members = typeof(IMarabookModule).GetMembers().Select(delegate(System.Reflection.MemberInfo m) { return m.Name; }).OrderBy(delegate(string n) { return n; }).ToArray();
            Check(string.Join(" ", members) == "get_Id get_MindMaps get_PreferencesTitle Id Initialize MindMaps PreferencesTab PreferencesTitle",
                "IMarabookModule garde exactement ses membres du contrat n° 1 (" + members.Length + ") : rien n'y est ajouté");
            Check(Modules.ContractVersion == 2, "Marabook offre le contrat n° 2");

            // ---------------------------------------------- un module arrive
            var trial = new TrialModule();
            CodeModuleHost.Instance.Register(trial.Id, trial);
            try
            {
                for (var i = 0; i < 4; i++) await Settle();
                Check(trial.Host != null && CodeModuleHost.Instance.IsLoaded("essai"), "le module d'essai est enregistré comme un module à code, son hôte lui est tendu");
                var all = AtelierView.AllScreens();
                Check(all.Count == before + 3, "il apporte une boîte et deux outils ; la boîte à la clé déjà prise et l'outil sans boîte sont écartés (" + (all.Count - before) + " écrans de plus)");
                Check(AtelierView.ScreenOf(AtelierView.BoxWgyc).Title == "WGYC", "…la boîte de Marabook garde sa clé et son titre");
                Check(HasTag(atelier, "atelier-box:essai-boite") && HasTag(atelier, "atelier-box:" + AtelierView.BoxWgyc), "l'accueil de l'Atelier montre la boîte du module à côté de celles de Marabook, sans qu'on rouvre la page");
                var subtitle = atelier.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return "atelier-box-subtitle".Equals(t.Tag); });
                Check(subtitle != null && subtitle.Text == "Les outils de la sonde", "…son sous-titre est écrit à côté du titre");
                Shot(shell, "modules-accueil.png");

                // ---------------------------------------------- la boîte
                Check(await atelier.ChooseAsync("essai-boite") && atelier.Tool == "essai-boite", "on entre dans la boîte du module");
                await Settle();
                Check(HasTag(atelier, "atelier-tool:essai-outil") && HasTag(atelier, "atelier-tool:essai-casse") && HasTag(atelier, "essai-pied") && HasTag(atelier, "atelier-tool-note"),
                    "elle montre ses outils en tuiles, la note sous la tuile, et le pied de page que le module y pose");
                var crumb = atelier.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return "atelier-crumb".Equals(t.Tag); });
                Check(crumb != null && crumb.Text == "Boîte d'essai — Les outils de la sonde", "le fil d'Ariane dit le titre et le sous-titre");
                Shot(shell, "modules-boite.png");

                // ---------------------------------------------- l'outil
                Check(await atelier.ChooseAsync("essai-outil") && atelier.Tool == "essai-outil" && trial.Created == 1, "on ouvre l'outil : le module le fabrique, une fois");
                // L'aide du module (IModuleHelp, 25/12) : son sujet rejoint le Centre d'aide, F1 l'ouvre à l'étape de l'outil.
                var helpTopic = MainWindow.HelpBookNow().ForPage("atelier:essai-outil");
                var helpImage = MainWindow.HelpImagePath("essai-aide.png");
                Check(helpTopic != null && helpTopic.Title == "Boîte d'essai" && shell.HelpPage() == "atelier:essai-outil" && helpImage != null && File.Exists(helpImage) && MainWindow.HelpImagePath("pas-la.png") == null,
                    "l'aide d'un module : son sujet s'ajoute à l'aide, la page de F1 est celle de l'outil ouvert, son image se trouve");
                shell.OpenPageHelp();
                await Probes.Settle();
                var helpWindow = shell.HelpWindowForProbe;
                Check(helpWindow != null && helpWindow.HeadingForProbe == "Boîte d'essai" && helpWindow.StepTitleForProbe == "Outil d'essai", "F1 sur l'outil ouvre le sujet de sa boîte, à l'étape qui porte son nom");
                if (helpWindow != null) helpWindow.Close();
                await Probes.Settle();
                await Settle();
                var tool = trial.Last;
                Check(HasTag(atelier, "essai-vue") && ReferenceEquals(atelier.ModuleToolForProbe, tool), "son écran est posé dans l'Atelier, sous le fil d'Ariane");
                Check(atelier.PendingWork() == null, "rien à perdre tant qu'on n'a rien fait");
                atelier.Refresh();
                await Settle();
                Check(trial.Created == 1 && ReferenceEquals(atelier.ModuleToolForProbe, tool), "rafraîchir la page ne refabrique pas l'outil");
                Shot(shell, "modules-outil.png");

                // L'hôte : ce que l'Atelier prête.
                var host = tool.Host;
                Check(host.Window == shell && Directory.Exists(host.DataFolder), "l'hôte donne la fenêtre et le dossier de données");
                host.AnswerPickers(delegate(string title) { return new[] { "/tmp/" + title + ".pdf" }; });
                Check(await host.PickOpen("ouvrir", "PDF|*.pdf") == "/tmp/ouvrir.pdf" && await host.PickSave("écrire", "PDF|*.pdf", "x.pdf") == "/tmp/écrire.pdf"
                    && (await host.PickOpenMany("plusieurs", "PDF|*.pdf")).Count == 1 && await host.PickFolder("dossier") == "/tmp/dossier.pdf",
                    "les sélecteurs de fichiers passent par l'hôte ; dans une sonde, le crochet d'essai répond à leur place");
                host.AnswerPickers(delegate(string title) { return null; });
                Check(await host.PickOpen("renoncer", "PDF|*.pdf") == null && (await host.PickOpenMany("renoncer", "PDF|*.pdf")).Count == 0, "…et un renoncement se rend comme tel");
                host.AnswerPickers(null);
                var accepting = host.ToolsFor("/tmp/Un Fichier.PDF").Select(delegate(ToolInfo t) { return t.Key; }).ToArray();
                Check(string.Join(" ", accepting) == "essai-outil" && host.ToolsFor("/tmp/a.txt").Count == 2 && host.ToolsFor("/tmp/a.xyz").Count == 0, "l'hôte dit quels outils acceptent un fichier, d'après son extension");
                var probeView = new Border();
                host.Ground(probeView);
                host.Log("essai du journal", new InvalidOperationException("rien de grave"));

                // ---------------------------------------------- du travail à perdre
                atelier.GiveFiles(new[] { "/tmp/un.pdf", "/tmp/deux.pdf" });
                Check(tool.Files.Count == 2 && atelier.PendingWork() == "l'outil d'essai", "des fichiers donnés à l'outil : il les reçoit, et tient maintenant du travail");
                var leaving = atelier.ChooseAsync("essai-boite");
                Check(await Answer(leaving, "Non") && !leaving.Result && atelier.Tool == "essai-outil" && tool.Released == 0 && tool.Files.Count == 2, "quitter l'outil prévient ; « Non » : on reste, rien n'est rendu");
                leaving = atelier.ChooseAsync("essai-boite");
                Check(await Answer(leaving, "Oui") && leaving.Result && atelier.Tool == "essai-boite" && tool.Released >= 1 && atelier.ModuleToolForProbe == null, "…« Oui » : on quitte, l'outil rend ses fichiers et son écran part");
                await Settle();
                shell.NavigateBackForProbe();
                for (var i = 0; i < 4; i++) await Settle();
                Check(atelier.Tool == "essai-outil" && trial.Created == 2, "« Précédent » ramène dans l'outil, comme pour un outil de Marabook");
                tool = trial.Last;

                // Quitter l'Atelier par la Pile, sans travail : les fichiers sont rendus.
                shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id);
                for (var i = 0; i < 6; i++) await Settle();
                Check(!atelier.IsVisible && tool.Released >= 1, "quitter la page de l'Atelier fait rendre ses fichiers à l'outil");
                shell.ShowAtelier();
                for (var i = 0; i < 4; i++) await Settle();
                Check(atelier.Tool == "essai-outil" && ReferenceEquals(atelier.ModuleToolForProbe, tool), "…et l'on retrouve l'outil en revenant");
                // …avec du travail : on est prévenu.
                atelier.GiveFiles(new[] { "/tmp/trois.pdf" });
                var releasedBefore = tool.Released;
                shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id);
                MessageDialog asked = null;
                for (var i = 0; i < 30 && asked == null; i++) { await Settle(); asked = OpenWindow<MessageDialog>(); }
                Check(asked != null && tool.Released == releasedBefore && tool.Files.Count == 1, "quitter l'Atelier avec du travail dans l'outil d'un module : un avertissement, et tout est encore là");
                if (asked != null) Press(asked, "Non");
                for (var i = 0; i < 20 && tool.Released == releasedBefore; i++) await Settle();
                Check(tool.Released > releasedBefore && tool.Files.Count == 0, "…« Non » : l'outil rend ses fichiers");
                shell.ShowAtelier();
                for (var i = 0; i < 4; i++) await Settle();

                // ---------------------------------------------- « Continuer avec… »
                await atelier.ChooseAsync("essai-boite");
                Check(await host.OpenTool("essai-outil", new[] { "/tmp/suite.pdf" }) && atelier.Tool == "essai-outil" && trial.Last.Files.Count == 1, "l'hôte ouvre un outil et lui donne des fichiers");
                Check(!await host.OpenTool("inconnu", new string[0]), "…un outil inconnu : faux, sans exception");
                trial.Last.Release();

                // ---------------------------------------------- l'outil qui plante
                Check(await atelier.ChooseAsync("essai-casse") && atelier.Tool == "essai-casse", "ouvrir l'outil qui plante ne fait pas tomber Marabook");
                await Settle();
                Check(HasTag(atelier, "atelier-module-failure") && atelier.ModuleToolForProbe == null && HasTag(atelier, "atelier-back"), "la page dit qu'il n'a pas pu s'ouvrir, et « Précédent » est là");
                Shot(shell, "modules-outil-casse.png");
                Check(await atelier.ChooseAsync("essai-boite") && await atelier.ChooseAsync(AtelierView.ToolConjugator) && atelier.Tool == AtelierView.ToolConjugator, "…et l'Atelier reste utilisable : on ouvre un autre outil");

                // ---------------------------------------------- la palette
                var destinations = shell.QuickDestinations();
                var found = destinations.FirstOrDefault(delegate(QuickDestination d) { return d.Title == "Outil d'essai"; });
                Check(found != null && found.Path == "Atelier › Boîte d'essai" && destinations.Any(delegate(QuickDestination d) { return d.Title == "Boîte d'essai" && d.Path == "Atelier"; }),
                    "la palette Ctrl+, propose la boîte et l'outil du module, sous « Atelier › Boîte d'essai »");
                if (found != null)
                {
                    shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id);
                    for (var i = 0; i < 4; i++) await Settle();
                    found.Open();
                    for (var i = 0; i < 4; i++) await Settle();
                    Check(atelier.IsVisible && atelier.Tool == "essai-outil", "…et l'ouvre depuis n'importe où");
                }

                // ---------------------------------------------- les dépendances
                var deps = Dependencies.Installed();
                var engine = deps.FirstOrDefault(delegate(Dependency d) { return d.Key == "moteur-essai"; });
                Check(deps.Count == beforeDeps + 1 && engine != null && engine.Name == "Moteur d'essai" && engine.Loses == "l'outil d'essai", "le moteur que le module déclare figure dans Préférences › Dépendances");
                Check(engine != null && engine.Remove() == null && trial.Removed == 1 && Dependencies.Installed().Count == beforeDeps, "…et s'y retire par le geste du module");
                trial.EngineInstalled = true;
                var prefs = new PreferencesDialog(shell, shell.Project);
                prefs.Show(shell);
                await Settle();
                foreach (var entry in prefs.Tabs.Items) { var t = entry as TabItem; if (t != null && "Dépendances".Equals(t.Header)) prefs.Tabs.SelectedItem = t; }
                for (var i = 0; i < 3; i++) await Settle();
                Check(prefs.GetVisualDescendants().OfType<Border>().Any(delegate(Border b) { return "dependency:moteur-essai".Equals(b.Tag); }), "l'onglet Dépendances des Préférences le montre");
                Shot(prefs, "modules-dependances.png");
                prefs.Close();
                await Settle();
            }
            finally
            {
                // ---------------------------------------------- le module s'en va
                await atelier.ChooseAsync("essai-boite");
                await atelier.ChooseAsync("essai-outil");
                var last = trial.Last;
                var released = last == null ? 0 : last.Released;
                CodeModuleHost.Instance.Unregister(trial.Id);
                for (var i = 0; i < 6; i++) await Settle();
                Check(AtelierView.AllScreens().Count == before && atelier.Tool == AtelierView.ToolHome && !HasTag(atelier, "atelier-box:essai-boite") && atelier.ModuleToolForProbe == null,
                    "le module retiré : ses écrans partent, l'outil ouvert se ferme, l'Atelier revient à son accueil");
                Check(last != null && last.Released > released, "…et l'outil a rendu ses fichiers");
                Check(!shell.QuickDestinations().Any(delegate(QuickDestination d) { return d.Title == "Outil d'essai"; }) && Dependencies.Installed().Count == beforeDeps, "la palette et les dépendances l'oublient");
            }

            ProbePackageDigest();
            await ProbeMentalOWitness(shell);
        }

        /// <summary>L'empreinte d'un paquet, telle que l'API des releases de GitHub la publie.</summary>
        private static void ProbePackageDigest()
        {
            Console.WriteLine("— L'empreinte du paquet d'un module (24/12)");
            const string release = "{\"tag_name\":\"v1.2.3\",\"html_url\":\"https://exemple/r\",\"assets\":["
                + "{\"url\":\"https://api.github.com/repos/x/y/releases/assets/11\",\"name\":\"autre.zip\",\"uploader\":{\"url\":\"https://api.github.com/users/u\"},\"digest\":\"sha256:1111\",\"browser_download_url\":\"https://exemple/d/autre.zip\"},"
                + "{\"url\":\"https://api.github.com/repos/x/y/releases/assets/12\",\"name\":\"essai.mdlc\",\"uploader\":{\"url\":\"https://api.github.com/users/u\"},\"digest\":\"sha256:2222\",\"browser_download_url\":\"https://exemple/d/essai.mdlc\"},"
                + "{\"url\":\"https://api.github.com/repos/x/y/releases/assets/13\",\"name\":\"vieux.mdlc\",\"uploader\":{\"url\":\"https://api.github.com/users/u\"},\"browser_download_url\":\"https://exemple/d/vieux.mdlc\"}]}";
            var info = Updater.Parse(release, "essai.mdlc");
            Check(info.Version == "1.2.3" && info.Digest == "sha256:2222" && info.AssetApiUrl.EndsWith("/12"), "l'empreinte lue est celle du paquet demandé, pas celle de son voisin");
            Check(Updater.Parse(release, "vieux.mdlc").Digest == "", "un paquet sans empreinte : champ vide (on préviendra, on demandera)");
            var file = Path.Combine(Path.GetTempPath(), "marabook-sonde-empreinte-" + Guid.NewGuid().ToString("N") + ".bin");
            File.WriteAllText(file, "abc");
            try
            {
                const string abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
                Check(ModuleStore.DigestProblem(file, "sha256:" + abc) == null && ModuleStore.DigestProblem(file, "SHA256:" + abc.ToUpperInvariant()) == null, "le fichier reçu correspond à l'empreinte publiée : accepté");
                var problem = ModuleStore.DigestProblem(file, "sha256:" + abc.Replace('b', 'c'));
                Check(problem != null && problem.Contains("Rien n'a été installé"), "l'empreinte diffère : refusé, et le message le dit");
                Check(ModuleStore.DigestProblem(file, "") == null, "pas d'empreinte (paquet local) : rien ne bloque");
                Check(ModuleStore.UnverifiedWarning.Contains("empreinte") && ModuleStore.AskUnverified != null, "sans empreinte publiée, l'installation en ligne prévient et demande");
            }
            finally { try { File.Delete(file); } catch (IOException) { } }
        }

        /// <summary>LE TÉMOIN : le paquet publié de Mental-O 1.0.1, compilé contre
        /// le contrat n° 1, doit se charger et travailler sans être recompilé.</summary>
        private static async Task ProbeMentalOWitness(MainWindow shell)
        {
            var mdlc = Environment.GetEnvironmentVariable("MARABOOK_MENTALO_MDLC");
            if (string.IsNullOrEmpty(mdlc) || !File.Exists(mdlc))
            {
                Console.WriteLine("  paquet Mental-O absent (MARABOOK_MENTALO_MDLC) : le témoin de compatibilité n'est pas joué.");
                return;
            }
            Console.WriteLine("— Le témoin : Mental-O publié, sans recompilation (24/12)");
            var manifest = Modules.Read(mdlc);
            Check(manifest.Id == "mental-o" && manifest.Contract == 1 && manifest.HasCode, "le paquet publié de Mental-O " + manifest.Version + " ne dit pas de contrat : il vaut 1");
            Modules.LastLoadError = "";
            ModuleInfo installed = null;
            try { installed = Modules.Install(mdlc); }
            catch (Exception error) { Console.WriteLine("  installation : " + error.GetType().Name + " : " + error.Message); }
            for (var i = 0; i < 4; i++) await Settle();
            Check(installed != null && Modules.IsInstalled("mental-o") && Modules.LastLoadError == "", "il s'installe" + (Modules.LastLoadError.Length > 0 ? " — " + Modules.LastLoadError : ""));
            Check(CodeModuleHost.Instance.IsLoaded("mental-o") && MindMapModules.Provider != null, "sa bibliothèque se charge contre ce Marabook, et il fournit les cartes mentales");
            var provider = MindMapModules.Provider;
            if (provider != null)
            {
                try
                {
                    var sample = provider.SampleMap("Carte du témoin");
                    var editor = provider.CreateEditor();
                    editor.Load("temoin", "Carte du témoin", sample);
                    var saved = editor.Save(sample);
                    var thumb = provider.Thumbnail(sample, 200, 120);
                    Check(sample != null && sample.Length > 0 && editor.View != null && saved != null && saved.Length > 0 && thumb != null, "il fabrique une carte, l'ouvre dans son éditeur, l'enregistre et en fait une vignette");
                    var module = CodeModuleHost.Instance.Find("mental-o");
                    Check(module != null && !(module is IToolProvider) && module.PreferencesTab() != null, "il n'apporte pas d'outils (contrat n° 1), et son onglet de Préférences se fabrique");
                    Check(AtelierView.AllScreens().All(delegate(AtelierView.Screen s) { return s.ModuleId != "mental-o"; }), "l'Atelier n'a rien reçu de lui");
                }
                catch (Exception error) { Check(false, "Mental-O travaille sans exception — " + error.GetType().Name + " : " + error.Message); }
            }
            Modules.Uninstall("mental-o");
            for (var i = 0; i < 4; i++) await Settle();
            Check(!Modules.IsInstalled("mental-o") && MindMapModules.Provider == null, "désinstallé : plus de fournisseur de cartes");
        }
    }
}
