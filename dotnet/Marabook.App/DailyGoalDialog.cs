using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Marabook.App
{
    /// <summary>L'OBJECTIF JOURNALIER (2.0.0, 04/12/2026, Rémi) : sa fenêtre à lui — le nombre de mots à
    /// écrire par jour, « Enregistrer » ou « Annuler ». Il se réglait dans le Journal ; « Régler
    /// l'objectif », à l'Accueil, l'ouvre.</summary>
    public sealed class DailyGoalDialog : Window
    {
        private readonly SpinnerField _field;
        private bool _accepted;

        /// <summary>Sonde : la réponse à rendre sans ouvrir la fenêtre (objectif courant → nouvel objectif, null = annulé).</summary>
        internal static Func<int, int?> AnswerForProbe;

        private DailyGoalDialog(Window owner, int current)
        {
            TimelineUi.Dress(this, owner, "Objectif journalier");
            SizeToContent = SizeToContent.WidthAndHeight;
            CanResize = false;
            var panel = new StackPanel { Margin = new Thickness(20, 16, 20, 16), Width = 360 };
            panel.Children.Add(new TextBlock { Text = "Mots à écrire par jour", Foreground = Chrome.Ink, FontSize = 15, FontWeight = FontWeight.SemiBold });
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            _field = new SpinnerField(current, 0, 20000, 50, "Objectif de mots par jour — 0 pour désactiver") { Tag = "daily-goal" };
            row.Children.Add(_field);
            row.Children.Add(new TextBlock { Text = "mots par jour (0 = désactivé)", Foreground = Chrome.SoftText, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            panel.Children.Add(row);
            panel.Children.Add(new TextBlock
            {
                Text = "L'anneau de l'Accueil et le Journal suivent cet objectif. Seuls les mots réellement tapés comptent : les imports et les déplacements n'alimentent jamais le journal.",
                Foreground = Chrome.SoftText, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
            });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = Buttons.Text("Enregistrer", null, Buttons.Bar, Buttons.Look.Primary);
            ok.MinWidth = 100;
            ok.IsDefault = true;
            ok.Click += delegate { _accepted = true; Close(); };
            var cancel = Buttons.Text("Annuler", null, Buttons.Bar, Buttons.Look.Outline);
            cancel.MinWidth = 80;
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.IsCancel = true;
            cancel.Click += delegate { Close(); };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Dialogs.Arrange(buttons, ok);
            panel.Children.Add(buttons);
            Content = panel;
        }

        /// <summary>Le nouvel objectif, ou null si la fenêtre est annulée.</summary>
        public static async Task<int?> Ask(Window owner, int current)
        {
            if (AnswerForProbe != null) return AnswerForProbe(current);
            var dialog = new DailyGoalDialog(owner, current);
            await Dialogs.ShowModal(dialog, owner);
            if (!dialog._accepted) return null;
            return (int)Math.Round(dialog._field.Value);
        }

        internal static DailyGoalDialog BuildForProbe(Window owner, int current) { return new DailyGoalDialog(owner, current); }
    }
}
