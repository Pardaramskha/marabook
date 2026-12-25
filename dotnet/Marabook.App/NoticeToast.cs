using System;
using Avalonia;
using Avalonia.Controls;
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
    /// <summary>Un toast À BOUTONS (18/09) : la carte glisse depuis la droite
    /// comme celle des succès, mais reste jusqu'à ce qu'on réponde — le
    /// rapport d'un arrêt brutal et sa sauvegarde de secours. Posé dans un
    /// panneau hôte (bas droite d'une fenêtre) ; répondre le retire.</summary>
    public static class NoticeToast
    {
        /// <summary>Un avis qui alerte (26/12) : l'icône et la couleur de sa gravité, celles de <see cref="Alerts"/>.</summary>
        public static Border Build(AlertLevel level, string title, string body,
            string primaryLabel, Action primary, string secondaryLabel, Action secondary)
        {
            return Build(Alerts.IconOf(level), title, body, primaryLabel, primary, secondaryLabel, secondary, Alerts.BrushOf(level));
        }

        public static Border Build(string icon, string title, string body,
            string primaryLabel, Action primary, string secondaryLabel, Action secondary, IBrush tone = null)
        {
            var row = new DockPanel();
            var glyph = Icons.Make(icon, 28, tone ?? Chrome.Accent) as Control;
            if (glyph != null && tone != null) glyph.Tag = Alerts.Tag;
            if (glyph != null)
            {
                glyph.VerticalAlignment = VerticalAlignment.Top;
                glyph.Margin = new Thickness(0, 2, 12, 0);
                DockPanel.SetDock(glyph, Dock.Left);
                row.Children.Add(glyph);
            }
            var text = new StackPanel { MaxWidth = 340 };
            text.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Chrome.Ink,
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            text.Children.Add(new TextBlock
            {
                Text = body,
                Foreground = Chrome.SoftText,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Border toast = null;
            // Un toast sans action (« Onglets maximum atteint ») gardait un bouton VIDE, seul moyen de le
            // refermer : il dit maintenant « Fermer » (24/12, revue 2.0.0 — un bouton sans nom ni libellé).
            var yes = Buttons.Text(string.IsNullOrEmpty(primaryLabel) ? "Fermer" : primaryLabel, null, Buttons.Bar, Buttons.Look.Primary);
            yes.Click += delegate { Remove(toast); if (primary != null) primary(); };
            buttons.Children.Add(yes);
            if (!string.IsNullOrEmpty(secondaryLabel))
            {
                var no = Buttons.Text(secondaryLabel, null, Buttons.Bar, Buttons.Look.Calm);
                no.Margin = new Thickness(8, 0, 0, 0);
                no.Click += delegate { Remove(toast); if (secondary != null) secondary(); };
                buttons.Children.Add(no);
            }
            Dialogs.Arrange(buttons, yes); // principal à droite, secondaire en contour à gauche (30/09)
            text.Children.Add(buttons);
            row.Children.Add(text);
            toast = new Border
            {
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 16, 12),
                Margin = new Thickness(0, 8, 0, 0),
                Opacity = 0,
                Child = row,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    Opacity = 0.3,
                    BlurRadius = 14,
                    OffsetY = 2
                },
                RenderTransform = new TranslateTransform(60, 0)
            };
            // Série « Museum » (24/11) : le titre en garalde et un filet en orbite autour du toast.
            if (Skin.Museum)
            {
                Skin.Title(text.Children[0] as TextBlock);
                // L'ombre en BoxShadow, pas en effet : sous un filet qui tourne, un effet était refloué à chaque image.
                toast.Effect = null;
                toast.BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 2, Blur = 14, Color = Color.FromArgb(0x4D, 0, 0, 0) });
                var layers = new Panel();
                toast.Child = null;
                layers.Children.Add(row);
                layers.Children.Add(Skin.OrbitInside(toast));
                toast.Child = layers;
            }
            return toast;
        }

        /// <summary>Pose le toast dans son hôte et le fait glisser.</summary>
        public static void Show(Panel host, Border toast)
        {
            if (host == null || toast == null) return;
            Sounds.Notification(); // une snackbar : le son de notification (31/10)
            host.Children.Add(toast);
            Ui.SlideIn(toast, 60, 0, 320);
        }

        private static void Remove(Border toast)
        {
            var host = toast == null ? null : toast.Parent as Panel;
            if (host != null) host.Children.Remove(toast);
        }
    }
}
