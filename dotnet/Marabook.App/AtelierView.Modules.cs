using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Layout;
using Avalonia.Threading;

namespace Marabook.App
{
    /// <summary>L'ATELIER, HÔTE DES OUTILS DE MODULES (24/12/2026, la Toolbox) :
    /// les boîtes et les outils qu'un module apporte (IToolProvider) se mêlent à
    /// ceux de Marabook — mêmes tuiles, même fil d'Ariane, même « Précédent »,
    /// mêmes garde-fous (travail pas enregistré, fichiers rendus en quittant).
    /// L'outil d'un module reçoit toute la place sous le fil d'Ariane. Un module
    /// qui plante à la création de son outil n'emporte rien : l'Atelier le dit
    /// et reste utilisable.</summary>
    public partial class AtelierView
    {
        private static List<Screen> _all;

        /// <summary>Tous les écrans : ceux de Marabook, puis les boîtes et les
        /// outils des modules chargés (une clé déjà prise est écartée).</summary>
        internal static List<Screen> AllScreens()
        {
            if (_all != null) return _all;
            var list = new List<Screen>(Screens);
            var reserved = new List<string>();
            foreach (var screen in Screens) reserved.Add(screen.Key);
            foreach (var offer in ToolModules.Offers(reserved))
            {
                if (offer.Box != null)
                    list.Add(new Screen
                    {
                        Key = offer.Box.Key, Title = offer.Box.Title ?? offer.Box.Key, Subtitle = offer.Box.Subtitle, Icon = offer.Box.Icon ?? IconAtelier,
                        Text = offer.Box.Text ?? offer.Box.Subtitle ?? "", Provider = offer.Provider, ModuleId = offer.ModuleId
                    });
                else
                    list.Add(new Screen
                    {
                        Key = offer.Tool.Key, Box = offer.Tool.Box, Title = offer.Tool.Title ?? offer.Tool.Key, Icon = offer.Tool.Icon ?? IconAtelier,
                        Text = offer.Tool.Text ?? "", Note = offer.Tool.Note, Provider = offer.Provider, ModuleId = offer.ModuleId, Info = offer.Tool
                    });
            }
            _all = list;
            return list;
        }

        private ITool _moduleTool;
        private string _moduleKey;
        private Panel _moduleBody;
        private ToolHost _host;

        /// <summary>Appelé par le constructeur : la place des outils de modules, et l'écoute du registre.</summary>
        private void InstallModuleHost(Panel body)
        {
            _moduleBody = new Panel { IsVisible = false, Tag = "atelier-module-tool" };
            body.Children.Add(_moduleBody);
            _host = new ToolHost(this);
            InstallDrop();
            ToolModules.Changed += OnToolModulesChanged;
        }

        /// <summary>Un module est arrivé ou parti, un moteur a changé : l'accueil
        /// et les boîtes se redessinent ; l'outil d'un module retiré se ferme.</summary>
        private void OnToolModulesChanged()
        {
            Ui.Post(DispatcherPriority.Background, delegate
            {
                _all = null;
                if (ScreenOf(_tool) == null && _tool != ToolHome) { Show(ToolHome); return; }
                var screen = ScreenOf(_tool);
                if (_tool == ToolHome || (screen != null && screen.Box == null)) Show(_tool);
            });
        }

        // ================================================================ la boîte d'un module

        private void BuildModuleBox(Screen box)
        {
            if (!string.IsNullOrEmpty(box.Text)) _page.Children.Add(Paragraph(box.Text));
            var tiles = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Tag = "atelier-tools" };
            foreach (var screen in AllScreens())
                if (screen.Box == box.Key) tiles.Children.Add(Tile(screen));
            _page.Children.Add(tiles);
            var extras = box.Provider as IToolBoxExtras;
            if (extras == null) return;
            try
            {
                var footer = extras.BoxFooter(box.Key, _host);
                if (footer != null) _page.Children.Add(footer);
            }
            catch (Exception error) { ToolHost.Report("la boîte « " + box.Title + " » n'a pas pu montrer son pied de page", error); }
        }

        // ================================================================ l'outil d'un module

        /// <summary>Fabrique l'outil et le pose. Faux si le module a échoué : la page le dit.</summary>
        private bool BuildModuleTool(Screen screen)
        {
            CloseModuleTool();
            try
            {
                var tool = screen.Provider.Create(screen.Key, _host);
                if (tool == null || tool.View == null) throw new InvalidOperationException("le module n'a rendu aucun écran");
                _moduleTool = tool;
                _moduleKey = screen.Key;
                _moduleBody.Children.Add(tool.View);
                return true;
            }
            catch (Exception error)
            {
                _moduleTool = null;
                _moduleKey = null;
                _moduleBody.Children.Clear();
                ToolHost.Report("l'outil « " + screen.Title + " » n'a pas pu s'ouvrir", error);
                var note = Paragraph("« " + screen.Title + " » n'a pas pu s'ouvrir. Le reste de l'Atelier marche toujours : revenez d'un cran, ou réessayez après avoir mis le module à jour (Préférences › DLC).");
                note.Tag = "atelier-module-failure";
                _page.Children.Add(note);
                _page.Children.Add(new TextBlock { Text = error.GetType().Name + " : " + error.Message, Foreground = Chrome.FaintText, FontSize = 11.5, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left });
                return false;
            }
        }

        /// <summary>L'outil d'un module rend ses fichiers (il reste à l'écran, vidé).</summary>
        private void ReleaseModuleTool()
        {
            if (_moduleTool == null) return;
            try { _moduleTool.Release(); }
            catch (Exception error) { ToolHost.Report("l'outil « " + _moduleKey + " » n'a pas rendu ses fichiers", error); }
        }

        /// <summary>On quitte l'outil d'un module : il rend ses fichiers, son écran part.</summary>
        private void CloseModuleTool()
        {
            ReleaseModuleTool();
            _moduleTool = null;
            _moduleKey = null;
            if (_moduleBody != null) _moduleBody.Children.Clear();
        }

        private string ModulePendingWork()
        {
            if (_moduleTool == null) return null;
            try { return _moduleTool.PendingWork; }
            catch (Exception error) { ToolHost.Report("l'outil « " + _moduleKey + " » n'a pas dit s'il tenait du travail", error); return null; }
        }

        /// <summary>Donne des fichiers à l'outil ouvert (dépôt, palette, « Continuer avec… »).</summary>
        internal void GiveFiles(IReadOnlyList<string> files)
        {
            if (_moduleTool == null || files == null || files.Count == 0) return;
            try { _moduleTool.Open(files); }
            catch (Exception error)
            {
                ToolHost.Report("l'outil « " + _moduleKey + " » n'a pas pu ouvrir les fichiers donnés", error);
                var _ = MessageDialog.Show(Ui.OwnerOf(this), "Ces fichiers n'ont pas pu être ouverts par l'outil.\n\n" + error.Message, "Atelier", MessageButtons.OK, MessageIcon.Warning);
            }
        }

        // ================================================================ le glisser-déposer (25/12/2026)

        // LE DÉPÔT DE FICHIERS SUR L'ATELIER (phase 3 de la Toolbox). Il se tient ICI, dans l'hôte, une fois
        // pour tous les outils de tous les modules : un outil dit seulement ce qu'il accepte (ToolInfo.Accepts).
        //   — sur un outil ouvert : les fichiers qu'il accepte lui sont donnés ;
        //   — ailleurs (l'accueil, une boîte), ou si l'outil ouvert n'en veut pas : l'Atelier propose les outils
        //     qui acceptent ces fichiers, dans un menu, et ouvre celui qu'on choisit avec eux.
        private void InstallDrop()
        {
            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, delegate(object sender, DragEventArgs e)
            {
                e.DragEffects = FilesOf(e.Data).Count == 0 ? DragDropEffects.None : DragDropEffects.Copy;
                e.Handled = true;
            });
            AddHandler(DragDrop.DropEvent, delegate(object sender, DragEventArgs e)
            {
                var files = FilesOf(e.Data);
                if (files.Count == 0) return;
                e.Handled = true;
                DropFiles(files, e.Source as Control);
            });
        }

        private static List<string> FilesOf(IDataObject data)
        {
            var result = new List<string>();
            try
            {
                var items = data == null ? null : data.GetFiles();
                if (items == null) return result;
                foreach (var item in items)
                {
                    var path = item.TryGetLocalPath();
                    if (path != null && File.Exists(path)) result.Add(path);
                }
            }
            catch (Exception error) { ToolHost.Report("lecture des fichiers déposés sur l'Atelier", error); }
            return result;
        }

        private static List<string> Accepted(ToolInfo info, IReadOnlyList<string> files)
        {
            var kept = new List<string>();
            if (info == null || info.Accepts == null) return kept;
            foreach (var file in files)
            {
                var extension = (Path.GetExtension(file) ?? "").ToLowerInvariant();
                foreach (var accepted in info.Accepts)
                    if (string.Equals(accepted, extension, StringComparison.OrdinalIgnoreCase)) { kept.Add(file); break; }
            }
            return kept;
        }

        /// <summary>Sonde : les outils proposés au dernier dépôt (leurs clés), ou « donné:clé » quand l'outil ouvert a pris les fichiers.</summary>
        internal string LastDrop = "";

        /// <summary>Des fichiers viennent d'être déposés sur l'Atelier.</summary>
        internal void DropFiles(IReadOnlyList<string> files, Control near)
        {
            LastDrop = "";
            if (files == null || files.Count == 0) return;
            var open = _moduleTool == null ? null : ScreenOf(_tool);
            if (open != null && open.Info != null)
            {
                var mine = Accepted(open.Info, files);
                if (mine.Count > 0)
                {
                    LastDrop = "donné:" + open.Key;
                    // L'outil qui prend plusieurs fichiers les reçoit TOUS, ceux qu'il ne lit pas compris : c'est lui
                    // qui les écarte et qui le dit (« 1 fichier n'est pas d'un format que cet outil lit »). Les
                    // écarter ici les ferait disparaître sans un mot.
                    GiveFiles(open.Info.Many ? files : new[] { mine[0] });
                    return;
                }
            }
            var offers = new List<Screen>();
            foreach (var screen in AllScreens())
                if (screen.Info != null && Accepted(screen.Info, files).Count > 0) offers.Add(screen);
            if (offers.Count == 0)
            {
                var extension = Path.GetExtension(files[0]);
                var _ = MessageDialog.Show(Ui.OwnerOf(this), "Aucun outil de l'Atelier ne prend ce genre de fichier" + (string.IsNullOrEmpty(extension) ? "" : " (" + extension.ToLowerInvariant() + ")") + ".", "Atelier", MessageButtons.OK, MessageIcon.Information);
                return;
            }
            var keys = new List<string>();
            var menu = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.Pointer };
            foreach (var offer in offers)
            {
                var screen = offer;
                keys.Add(screen.Key);
                var given = Accepted(screen.Info, files);
                var header = screen.Title;
                var box = screen.Box == null ? null : ScreenOf(screen.Box);
                if (box != null) header += "  —  " + box.Title;
                var item = new MenuItem { Header = header, Tag = "atelier-drop:" + screen.Key, Icon = Icons.Make(screen.Icon, 14, Chrome.Ink) };
                if (!string.IsNullOrEmpty(screen.Text)) ToolTip.SetTip(item, screen.Text);
                item.Click += delegate
                {
                    Ui.Post(DispatcherPriority.Background, delegate
                    {
                        var __ = _host.OpenTool(screen.Key, screen.Info.Many ? (IReadOnlyList<string>)given : new[] { given[0] });
                    });
                };
                menu.Items.Add(item);
            }
            LastDrop = string.Join(" ", keys);
            Ui.ShowMenu(menu, this);
        }

        /// <summary>L'outil ouvert, s'il sait annuler ses gestes et que l'Atelier est à l'écran ; sinon null.</summary>
        internal IToolUndo UndoOwner { get { return IsVisible ? _moduleTool as IToolUndo : null; } }

        // — Sonde.
        internal ITool ModuleToolForProbe { get { return _moduleTool; } }
        internal IToolHost HostForProbe { get { return _host; } }

        // ================================================================ ce que l'Atelier prête

        /// <summary>L'hôte tendu aux outils : ce qui est interne à Marabook, par une porte publique.</summary>
        internal sealed class ToolHost : IToolHost
        {
            private readonly AtelierView _view;
            private Func<string, IReadOnlyList<string>> _answers;

            public ToolHost(AtelierView view) { _view = view; }

            public Window Window { get { return Ui.OwnerOf(_view); } }

            public string DataFolder { get { return Marabook.Model.Platform.Current.DataFolder; } }

            public void Ground(Control view) { if (view != null) Skin.Ground(view); }

            public void Step(Action back, Action forward) { ScreenSteps.Record(_view, back, forward); }

            private static bool Isolated { get { return App.Launch != null && App.Launch.Isolated; } }

            public void AnswerPickers(Func<string, IReadOnlyList<string>> answers) { _answers = Isolated ? answers : null; }

            private bool Answered(string title, out IReadOnlyList<string> paths)
            {
                paths = null;
                if (_answers == null || !Isolated) return false;
                paths = _answers(title);
                return true;
            }

            // LE DERNIER DOSSIER (25/12/2026, phase 3 de la Toolbox) : les sélecteurs des outils rouvrent là où
            // le dernier a servi — retenu d'un lancement à l'autre, dans le dossier de données.
            private static string _lastFolder;
            private static bool _lastFolderRead;

            private static string LastFolderFile { get { return Path.Combine(Marabook.Model.Platform.Current.DataFolder, "atelier-dernier-dossier.txt"); } }

            internal static string LastFolder
            {
                get
                {
                    if (!_lastFolderRead && !Isolated)
                    {
                        _lastFolderRead = true;
                        try { if (File.Exists(LastFolderFile)) _lastFolder = File.ReadAllText(LastFolderFile).Trim(); }
                        catch (Exception error) { Report("lecture du dernier dossier des outils", error); }
                    }
                    return _lastFolder;
                }
            }

            /// <summary>Retient le dossier de ce fichier (ou ce dossier lui-même) pour le prochain sélecteur.</summary>
            private static void Remember(string path, bool isFolder)
            {
                if (string.IsNullOrEmpty(path)) return;
                var folder = isFolder ? path : Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(folder) || folder == _lastFolder) return;
                _lastFolder = folder;
                if (Isolated) return; // un lancement isolé n'écrit jamais chez l'utilisateur
                try { File.WriteAllText(LastFolderFile, folder); }
                catch (Exception error) { Report("écriture du dernier dossier des outils", error); }
            }

            private async Task<T> Picking<T>(Func<Task<T>> pick)
            {
                Ui.StartFolder = LastFolder;
                try { return await pick(); }
                finally { Ui.StartFolder = null; }
            }

            public async Task<string> PickOpen(string title, string filter)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer == null || answer.Count == 0 ? null : answer[0];
                var path = await Picking(delegate { return Ui.PickOpenFile(_view, title, filter); });
                Remember(path, false);
                return path;
            }

            public async Task<IReadOnlyList<string>> PickOpenMany(string title, string filter)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer ?? new string[0];
                var paths = await Picking(delegate { return Ui.PickOpenFiles(_view, title, filter); }) ?? new string[0];
                if (paths.Length > 0) Remember(paths[0], false);
                return paths;
            }

            public async Task<string> PickSave(string title, string filter, string suggestedName)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer == null || answer.Count == 0 ? null : answer[0];
                var path = await Picking(delegate { return Ui.PickSaveFile(_view, title, filter, suggestedName); });
                Remember(path, false);
                return path;
            }

            public async Task<string> PickFolder(string title)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer == null || answer.Count == 0 ? null : answer[0];
                var folder = await Picking(delegate { return Ui.PickFolder(_view, title); });
                Remember(folder, true);
                return folder;
            }

            public Task<MessageResult> Message(string text, string caption, MessageButtons buttons, MessageIcon icon)
            {
                return MessageDialog.Show(Ui.OwnerOf(_view), text, caption, buttons, icon);
            }

            public void Log(string what, Exception error) { Report(what, error); }

            /// <summary>LE JOURNAL (24/12) : Marabook n'en tient pas d'autre que le
            /// dossier des rapports (Préférences › Rapports de plantage). Ce qui
            /// tourne mal dans un outil y laisse donc un rapport, marqué de ce
            /// qu'on faisait. Un lancement isolé (sonde, capture) n'écrit jamais
            /// chez l'utilisateur : il le dit sur la sortie d'erreur.</summary>
            internal static void Report(string what, Exception error)
            {
                try
                {
                    if (Isolated) { Console.Error.WriteLine("  [atelier] " + what + (error == null ? "" : " — " + error.GetType().Name + " : " + error.Message)); return; }
                    Marabook.CrashReport.Write(error ?? new Exception(what), MainWindow.AppVersion, new List<string> { "Atelier : " + what, "Marabook n'a pas planté : l'outil a signalé cette erreur et l'Atelier a continué." });
                }
                catch { /* le journal lui-même ne doit rien faire tomber */ }
            }

            /// <summary>Essais : ce que l'hôte a tendu au système en dernier (« ouvrir:chemin », « montrer:chemin »).
            /// Un lancement isolé ne lance RIEN chez l'utilisateur — ni son lecteur de PDF, ni son Finder — : il le note.</summary>
            internal static string LastShell = "";

            public void OpenWithSystem(string path)
            {
                LastShell = "ouvrir:" + path;
                if (Isolated) return;
                try { AppPlatform.OpenWithShell(path); }
                catch (Exception error) { Report("ouverture de " + path, error); }
            }

            public void RevealInFolder(string path)
            {
                LastShell = "montrer:" + path;
                if (Isolated) return;
                try { AppPlatform.RevealInFolder(path); }
                catch (Exception error) { Report("affichage du dossier de " + path, error); }
            }

            public async Task<bool> OpenTool(string toolKey, IReadOnlyList<string> files)
            {
                var screen = ScreenOf(toolKey);
                if (screen == null || screen.Box == null) return false;
                if (!await _view.ChooseAsync(toolKey)) return false;
                _view.GiveFiles(files);
                return true;
            }

            public IReadOnlyList<ToolInfo> ToolsFor(string path)
            {
                var list = new List<ToolInfo>();
                var extension = (Path.GetExtension(path ?? "") ?? "").ToLowerInvariant();
                if (extension.Length == 0) return list;
                foreach (var screen in AllScreens())
                {
                    if (screen.Info == null || screen.Info.Accepts == null) continue;
                    foreach (var accepted in screen.Info.Accepts)
                        if (string.Equals(accepted, extension, StringComparison.OrdinalIgnoreCase)) { list.Add(screen.Info); break; }
                }
                return list;
            }

            public void DependenciesChanged() { ToolModules.RaiseChanged(); }
        }
    }
}
