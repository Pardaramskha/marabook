using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>La sonde de l'ATELIER (2.0.0, lot 29, 21/11/2026) : la page dans
    /// la section Outils de la Pile.
    /// 24/12 (la Toolbox) : PDFaah, Chop-Chop, l'Unlocker et les contrôles sont
    /// partis dans le DLC « Toolbox », et ce que cette sonde en vérifiait l'a
    /// suivi (marabook-dlc-toolbox, Essais/Reprises.cs — joué DANS Marabook par
    /// MARABOOK_PROBE_ONLY=module:toolbox). Reste ici ce que Marabook doit tenir
    /// SANS le DLC : l'Atelier s'ouvre, propose la Toolbox par une tuile, et
    /// rien de ce qui citait un outil PDF ne casse (une clé d'outil d'hier, la
    /// palette, les Dépendances). MARABOOK_PROBE_ONLY=atelier.</summary>
    public static partial class Probes
    {
        private static async Task ProbeAtelier(MainWindow shell)
        {
            Console.WriteLine("-- lot 29 : l'Atelier, sans le DLC Toolbox (2.0.0, 21/11 — 24/12)");
            var atelier = shell.AtelierForProbe;
            try
            {
                // ------------------------------------------------ la page, dans la Pile
                if (BinderView.CollapsedSections.Contains("Outils")) shell.Binder.ToggleSectionForProbe("Outils"); // lot 30 : la section est repliée au lancement
                var rows = shell.Binder.TopRowsForProbe();
                Check(rows.IndexOf("Atelier") == rows.IndexOf("Outils") + 1, "la section Outils de la Pile a son premier élément : l'Atelier");
                shell.ShowAtelier();
                await Settle();
                await Settle();
                Check(atelier.IsVisible && shell.CurrentForProbe != null && shell.CurrentForProbe.Id == MainWindow.AtelierItemId, "un clic l'ouvre au centre, comme toute page");
                atelier.ShowForProbe(AtelierView.ToolHome);
                await Settle();

                // ------------------------------------------------ sans la Toolbox : la tuile qui la propose
                var loaded = CodeModuleHost.Instance.IsLoaded(AtelierView.ToolboxModule);
                Check(!loaded, "le DLC Toolbox n'est pas chargé dans ce lancement isolé");
                var boxes = new List<string>();
                foreach (var border in atelier.GetVisualDescendants().OfType<Border>()) { var tag = border.Tag as string; if (tag != null && tag.StartsWith("atelier-box:")) boxes.Add(tag.Substring(12)); }
                Check(boxes.Contains(AtelierView.BoxWgyc) && !boxes.Contains("pdfaah"), "l'accueil montre WGYC ; PDFaah n'y est plus, ses outils sont dans le DLC (" + string.Join(" ", boxes.ToArray()) + ")");
                var tile = atelier.GetVisualDescendants().OfType<Border>().FirstOrDefault(delegate(Border b) { return "atelier-toolbox".Equals(b.Tag); });
                var install = atelier.GetVisualDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "atelier-toolbox-install".Equals(b.Tag); });
                var pitch = atelier.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock t) { return "atelier-toolbox-text".Equals(t.Tag); });
                Check(tile != null && tile.IsEffectivelyVisible && install != null && pitch != null && (pitch.Text ?? "").Contains("PDFaah"), "…et une tuile propose le DLC : « Installer la Toolbox », en disant ce qu'il apporte");
                Check(install != null && Avalonia.Automation.AutomationProperties.GetName(install) == "Installer la Toolbox", "…son bouton a un nom pour les lecteurs d'écran (" + (install == null ? "-" : Avalonia.Automation.AutomationProperties.GetName(install)) + ")");
                Shot(shell, "atelier-1-accueil.png");
                var source = Modules.Catalogue.FirstOrDefault(delegate(ModuleSource m) { return m.Id == AtelierView.ToolboxModule; });
                Check(source != null && source.Repository == "Pardaramskha/marabook-dlc-toolbox" && source.Asset == "toolbox.mdlc", "le catalogue des modules connaît la Toolbox (" + (source == null ? "-" : source.Repository + ", " + source.Asset) + ")");
                if (install != null) install.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ModuleDialog page = null;
                for (var i = 0; i < 20 && page == null; i++) { await Settle(); page = OpenWindow<ModuleDialog>(); }
                Check(page != null && page.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock t) { return (t.Text ?? "").Contains("Toolbox"); }), "le bouton ouvre la page du module, où il s'installe comme tout DLC");
                if (page != null) { Shot(page, "atelier-2-page-toolbox.png"); page.Close(); }
                await Settle();

                // ------------------------------------------------ rien ne casse de ce qui citait un outil PDF
                foreach (var key in new[] { "pdfaah", "chop", "split", "merge", "blank", "rotate", "watermark", "sign", "compress", "convert", "lock", "unlocker", "print", "pdfx" })
                    if (AtelierView.ScreenByKey(key) != null) Check(false, "l'écran « " + key + " » ne devrait plus être dans Marabook");
                Check(AtelierView.ScreenByKey("chop") == null && AtelierView.ScreenByKey("pdfaah") == null, "sans le DLC, Marabook ne connaît plus aucun écran d'outil PDF");
                // Une clé d'hier (un onglet, un pas d'historique, un raccourci de la palette gardé) : on reste où l'on est.
                atelier.OpenTool("chop");
                await Settle();
                Check(atelier.Tool == AtelierView.ToolHome && atelier.IsVisible, "ouvrir un outil qui n'est plus là ne fait rien : l'Atelier reste sur son accueil");
                Check(!await atelier.ChooseAsync("chop") && atelier.Tool == AtelierView.ToolHome, "…et le demander comme par un clic est refusé, sans page vide");
                atelier.ShowForProbe(AtelierView.ToolHome);
                await Settle();
                var titles = new List<string>();
                foreach (var destination in shell.QuickDestinations()) titles.Add(destination.Title);
                Check(titles.Contains("Atelier") && titles.Contains("WGYC") && titles.Contains("Conjugueur") && !titles.Contains("Chop-Chop") && !titles.Contains("PDFaah"), "la palette Ctrl+, propose l'Atelier, WGYC et le Conjugueur — plus les outils PDF, qui reviendront avec le DLC");
                Check(!Dependencies.Installed().Any(delegate(Dependency d) { return d.Key == "pdfium"; }), "Préférences › Dépendances : PDFium n'est plus une dépendance de Marabook (le DLC la déclare)");
                Check(atelier.PendingWork() == null, "sans outil de module ouvert, l'Atelier ne tient aucun fichier");
            }
            finally
            {
                atelier.CloseFilesForProbe();
                atelier.ShowForProbe(AtelierView.ToolHome);
                shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id);
                await Settle();
                await Settle();
            }
        }
    }
}
