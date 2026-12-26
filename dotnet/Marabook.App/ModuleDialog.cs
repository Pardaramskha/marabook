using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;

namespace Marabook.App
{
    /// <summary>La fiche d'un module (DLC, 22/09) : son nom, son titre, ce
    /// qu'il apporte, son état — et le geste : « Installer » (téléchargé
    /// depuis GitHub, installé, prêt sans redémarrage), ou « Désinstaller ».
    /// Ouverte depuis l'accueil et depuis Préférences › DLC.</summary>
    public class ModuleDialog : Window
    {
        private readonly ModuleState _state;
        private readonly TextBlock _status;
        private readonly Button _install, _remove;

        private ModuleDialog(Window owner, ModuleState state)
        {
            _state = state;
            Title = state.Source.Name;
            if (owner != null && owner.IsVisible)
            {
                Owner = owner;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SizeToContent = SizeToContent.WidthAndHeight;
            CanResize = false;
            ShowInTaskbar = false;
            Background = Chrome.RaisedBg;

            var panel = new StackPanel { Margin = new Thickness(22, 18, 22, 16), Width = 460 };
            // L'image de tête du module (1/11, Rémi : Mental-O), embarquée dans assets/dlc.
            var header = HeaderImage(state.Source.Image);
            if (header != null)
                panel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(8),
                    ClipToBounds = true,
                    Margin = new Thickness(0, 0, 0, 14),
                    Child = new Image { Source = header, Stretch = Stretch.Uniform, Width = 460 }
                });
            panel.Children.Add(new TextBlock
            {
                Text = state.Source.Name,
                FontSize = 22,
                FontWeight = FontWeight.SemiBold,
                Foreground = Chrome.Ink
            });
            if (state.Source.Title.Length > 0)
                panel.Children.Add(new TextBlock
                {
                    Text = state.Source.Title,
                    FontSize = 13,
                    Foreground = Chrome.SoftText,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            // La présentation du module (1/11, Rémi), **gras** compris.
            if (!string.IsNullOrEmpty(state.Source.Pitch))
            {
                var pitch = new TextBlock { FontSize = 13.5, Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), LineHeight = 20 };
                pitch.Inlines = HelpWindow.Inlines(state.Source.Pitch);
                panel.Children.Add(pitch);
            }
            panel.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 12, 0, 12) });
            panel.Children.Add(new TextBlock { Text = "Ce module apporte", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Chrome.Accent });
            foreach (var feature in state.Source.Features)
            {
                var line = new TextBlock { FontSize = 12.5, Foreground = Chrome.Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
                line.Inlines.Add(new Run("•  ") { Foreground = Chrome.Accent });
                line.Inlines.Add(new Run(feature));
                panel.Children.Add(line);
            }
            panel.Children.Add(new TextBlock
            {
                Text = "Un module ne modifie rien tant qu'il n'est pas installé ; désinstallé, les fiches gardent leurs valeurs (invisibles) et les succès obtenus restent acquis. Aucun redémarrage n'est nécessaire.",
                FontSize = 11,
                Foreground = Chrome.SoftText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0)
            });
            _status = new TextBlock { FontSize = 12, Foreground = Chrome.SoftText, Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };
            panel.Children.Add(_status);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            _install = Buttons.Text("Installer",
                Modules.DownloadsEnabled ? "Télécharge le paquet publié sur GitHub et l'installe" : "Téléchargeable dans une prochaine version",
                Buttons.Bar, Buttons.Look.Primary);
            _install.Click += delegate { Install(); };
            buttons.Children.Add(_install);
            _remove = Buttons.Text("Désinstaller", "Retire le module ; les valeurs saisies restent dans le projet", Buttons.Bar, Buttons.Look.Outline);
            _remove.Margin = new Thickness(8, 0, 0, 0);
            _remove.Click += async delegate
            {
                var answer = MessageDialog.Show(this,
                    "Désinstaller " + state.Source.Name + " ?\n\nLes fiches gardent leurs valeurs, invisibles jusqu'à une réinstallation.",
                    "Modules", MessageButtons.YesNo, MessageIcon.Question);
                if (await answer != MessageResult.Yes) return;
                ModuleStore.Uninstall(_state);
                Sync();
            };
            buttons.Children.Add(_remove);
            var close = new Button { Content = "Fermer", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
            close.Click += delegate { Close(); };
            buttons.Children.Add(close);
            // [Désinstaller][Fermer][Installer] : action principale à droite (30/09).
            Dialogs.Arrange(buttons, _install);
            panel.Children.Add(buttons);
            Content = panel;
            ModuleStore.Changed += Sync;
            Closed += delegate { ModuleStore.Changed -= Sync; };
            Sync();
        }

        /// <summary>L'image de tête embarquée (dlc/&lt;fichier&gt;), ou null.</summary>
        private static Avalonia.Media.Imaging.Bitmap HeaderImage(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            try
            {
                using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("dlc/" + file))
                    return stream == null ? null : new Avalonia.Media.Imaging.Bitmap(stream);
            }
            catch (Exception) { return null; }
        }

        public static void Show(Window owner, ModuleState state)
        {
            if (state == null) return;
            var dialog = new ModuleDialog(owner, state);
            var _ = Dialogs.ShowModal(dialog, owner);
        }

        private void Sync()
        {
            _status.Text = "État : " + _state.Label;
            _install.IsEnabled = Modules.DownloadsEnabled && _state.IsAvailable && !_state.Busy && (!_state.IsInstalled || _state.HasUpdate);
            _install.Content = _state.HasUpdate ? "Mettre à jour" : "Installer";
            _remove.IsEnabled = _state.IsInstalled && !_state.Busy;
        }

        private async void Install()
        {
            var answer = MessageDialog.Show(this,
                "Installer " + _state.Source.Name + " " + (_state.Latest == null ? "" : _state.Latest.Version) + " ?\n\n"
                + "Le paquet est téléchargé depuis GitHub et installé pour cet ordinateur.",
                "Modules", MessageButtons.YesNo, MessageIcon.Question);
            if (await answer != MessageResult.Yes) return;
            ModuleStore.Install(_state, Dispatcher.UIThread, delegate(string failure)
            {
                if (failure != null) _status.Text = "Installation impossible : " + failure;
                else _status.Text = "État : " + _state.Label + " — " + Marabook.Model.Modules.ReadyNote(_state.Source.Id);
                Sync();
            });
        }
    }
}
