using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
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

            public async Task<string> PickOpen(string title, string filter)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer == null || answer.Count == 0 ? null : answer[0];
                return await Ui.PickOpenFile(_view, title, filter);
            }

            public async Task<IReadOnlyList<string>> PickOpenMany(string title, string filter)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer ?? new string[0];
                return await Ui.PickOpenFiles(_view, title, filter) ?? new string[0];
            }

            public async Task<string> PickSave(string title, string filter, string suggestedName)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer == null || answer.Count == 0 ? null : answer[0];
                return await Ui.PickSaveFile(_view, title, filter, suggestedName);
            }

            public async Task<string> PickFolder(string title)
            {
                IReadOnlyList<string> answer;
                if (Answered(title, out answer)) return answer == null || answer.Count == 0 ? null : answer[0];
                return await Ui.PickFolder(_view, title);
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

            public void OpenWithSystem(string path)
            {
                try { AppPlatform.OpenWithShell(path); }
                catch (Exception error) { Report("ouverture de " + path, error); }
            }

            public void RevealInFolder(string path)
            {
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
