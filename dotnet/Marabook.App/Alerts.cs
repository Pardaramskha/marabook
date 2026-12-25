using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Marabook.App
{
    /// <summary>La gravité d'une alerte.</summary>
    public enum AlertLevel
    {
        /// <summary>À vérifier : le triangle, couleur d'avertissement.</summary>
        Check,
        /// <summary>Bloquant, erreur : le triangle, couleur de danger.</summary>
        Blocking,
        /// <summary>Information : le « i », couleur d'accent.</summary>
        Info
    }

    /// <summary>UNE SEULE ICÔNE D'ALERTE (26/12/2026, Rémi). Se mélangeaient un triangle plein, un triangle
    /// en trait, un « ⚠ » tapé dans le texte, un rond orange et un orange écrit en dur à côté de
    /// <see cref="Chrome.Warn"/>. La règle : à vérifier = triangle + Chrome.Warn ; bloquant = triangle +
    /// Chrome.Danger ; information = « i » + Chrome.Accent. UN SEUL triangle par élément, après son titre :
    /// s'il y a plusieurs raisons, son infobulle les liste toutes.</summary>
    public static class Alerts
    {
        public const string Tag = "alert";

        public static string IconOf(AlertLevel level) { return level == AlertLevel.Info ? "info-bold" : "warning-fill"; }

        public static SolidColorBrush BrushOf(AlertLevel level)
        {
            return level == AlertLevel.Blocking ? Chrome.Danger : level == AlertLevel.Info ? Chrome.Accent : Chrome.Warn;
        }

        /// <summary>L'icône seule : la taille, la gravité, la ou les raisons (l'infobulle).</summary>
        public static Control Make(double size, AlertLevel level, params string[] reasons)
        {
            var icon = Icons.Make(IconOf(level), size, BrushOf(level)) as Control;
            if (icon == null) icon = new Border { Width = size, Height = size };
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Tag = Tag;
            var tip = Reasons(reasons);
            if (tip != null)
            {
                ToolTip.SetTip(icon, tip);
                Avalonia.Automation.AutomationProperties.SetName(icon, tip);
            }
            return icon;
        }

        /// <summary>Une raison : telle quelle. Plusieurs : une par ligne, à puce.</summary>
        public static string Reasons(IList<string> reasons)
        {
            var kept = new List<string>();
            if (reasons != null) foreach (var reason in reasons) if (!string.IsNullOrWhiteSpace(reason)) kept.Add(reason.Trim());
            if (kept.Count == 0) return null;
            if (kept.Count == 1) return kept[0];
            return "• " + string.Join("\n• ", kept.ToArray());
        }

        /// <summary>Une ligne qui prévient : l'icône, puis le texte dans la couleur de l'encre.</summary>
        public static Control Line(AlertLevel level, string text, double fontSize = 12)
        {
            var row = new DockPanel();
            var icon = Make(fontSize + 1, level);
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 2, 7, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock { Text = text, Foreground = Chrome.Ink, FontSize = fontSize, TextWrapping = TextWrapping.Wrap });
            return row;
        }
    }
}
