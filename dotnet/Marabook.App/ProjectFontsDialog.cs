using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>« Polices du projet » (2.0.0, 04/12/2026, Rémi) : la liste, à lire seulement, de toutes les
    /// polices que le projet emploie — styles, passages, notes, folios, en-têtes et pieds de page —, avec
    /// pour chacune ses faces et ce que ses fichiers pèsent : de quoi voir ce que l'incorporation ajoute
    /// (ou ajouterait) au fichier du projet. Ouverte par le bouton « Aa » de Préférences › Projet.</summary>
    public sealed class ProjectFontsDialog : Window
    {
        private ProjectFontsDialog(Window owner, Project project, List<ProjectFontStore.Row> rows)
        {
            TimelineUi.Dress(this, owner, "Polices du projet");
            Width = 560;
            Height = 560;
            MinWidth = 420;
            MinHeight = 300;
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var embedding = project != null && project.EmbedFonts;
            long total = 0;
            var files = 0;
            var absent = 0;
            foreach (var row in rows)
            {
                total += row.Bytes;
                files += row.Files;
                if (row.Files == 0) absent++;
            }
            var page = new StackPanel { Margin = new Thickness(20, 16, 20, 18) };
            page.Children.Add(new TextBlock
            {
                Text = rows.Count == 0 ? "Ce projet n'emploie aucune police"
                    : TimeSystem.Count(rows.Count, "police employée", "polices employées") + "  ·  " + Maps.SizeLabel(total),
                Foreground = Chrome.Ink, FontSize = 16, FontWeight = FontWeight.SemiBold, Tag = "fonts-total"
            });
            page.Children.Add(new TextBlock
            {
                Text = rows.Count == 0 ? "Les styles et les textes n'en demandent pas encore."
                    : embedding ? TimeSystem.Count(files, "fichier de police", "fichiers de police") + " dans le projet : il se compose avec eux sur tous les postes."
                    : "L'incorporation est coupée : voici ce qu'elle ajouterait au fichier du projet (" + TimeSystem.Count(files, "fichier de police", "fichiers de police") + ", avant compression).",
                Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), Tag = "fonts-summary"
            });
            if (absent > 0)
            {
                var notice = AstrolabeUi.Notice(absent > 1
                    ? absent + " polices ne sont ni dans le projet ni sur ce poste : elles ne peuvent pas être incorporées d'ici. Ouvrez le projet sur un poste qui les a, l'incorporation les prendra à l'enregistrement."
                    : "Une police n'est ni dans le projet ni sur ce poste : elle ne peut pas être incorporée d'ici. Ouvrez le projet sur un poste qui l'a, l'incorporation la prendra à l'enregistrement.");
                notice.Margin = new Thickness(0, 10, 0, 0);
                notice.Tag = "fonts-absent";
                page.Children.Add(notice);
            }
            foreach (var row in rows)
            {
                var card = new StackPanel();
                var top = new DockPanel();
                var size = new TextBlock
                {
                    Text = row.Files == 0 ? "—" : Maps.SizeLabel(row.Bytes),
                    Foreground = Chrome.Ink, FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(size, Dock.Right);
                top.Children.Add(size);
                var state = row.Embedded ? "Incorporée" : row.Files > 0 ? (embedding ? "À incorporer au prochain enregistrement" : "Sur ce poste") : "Absente de ce poste";
                var name = new StackPanel { Orientation = Orientation.Horizontal };
                name.Children.Add(new TextBlock { Text = row.Family, Foreground = Chrome.Ink, FontSize = 13.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                name.Children.Add(new Border
                {
                    Child = new TextBlock { Text = state, FontSize = 10.5, Foreground = row.Embedded ? Chrome.Ok : row.Files > 0 ? Chrome.SoftText : Chrome.Warn },
                    BorderBrush = row.Embedded ? Chrome.Ok : row.Files > 0 ? Chrome.Border : Chrome.Warn,
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(9, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center, Tag = "fonts-state"
                });
                top.Children.Add(name);
                card.Children.Add(top);
                card.Children.Add(new TextBlock
                {
                    Text = row.Files == 0 ? "Aucun fichier à lire ici." : string.Join("  ·  ", row.Faces.ToArray()),
                    Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
                });
                var users = FontAudit.UsersOf(project, row.Family);
                if (users.Count > 0)
                    card.Children.Add(new TextBlock
                    {
                        Text = users.Count <= 3 ? string.Join(", ", users.ToArray()) : users[0] + ", " + users[1] + " et " + (users.Count - 2).ToString("N0", fr) + " autres",
                        Foreground = Chrome.FaintText, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0)
                    });
                page.Children.Add(new Border
                {
                    Child = card, Background = Chrome.CardBg, BorderBrush = Chrome.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 10, 14, 11), Margin = new Thickness(0, 8, 0, 0), Tag = "fonts-row"
                });
            }
            page.Children.Add(TimelineUi.Hint("Les poids sont ceux des fichiers de police ; dans le projet, ils sont compressés (souvent de moitié). Une police incorporée n'est jamais relue sur le poste : c'est la version du projet qui sert, partout."));
            var close = new Button { Content = "Fermer", IsDefault = true, IsCancel = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            close.Click += delegate { Close(); };
            page.Children.Add(close);
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page };
        }

        public static void Show(Window owner, Project project)
        {
            if (project == null) return;
            Dialogs.ShowModal(new ProjectFontsDialog(owner, project, ProjectFontStore.Inventory(project)), owner);
        }

        internal static ProjectFontsDialog BuildForProbe(Window owner, Project project)
        {
            return new ProjectFontsDialog(owner, project, ProjectFontStore.Inventory(project));
        }
    }
}
