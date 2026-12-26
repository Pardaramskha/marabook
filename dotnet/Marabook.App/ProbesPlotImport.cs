using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.App
{
    /// <summary>SONDE DE L'IMPORT DEPUIS UN .PLOT (04/12/2026, Rémi) : l'entrée de Fichier › Importer ; la
    /// fenêtre sur un vrai fichier — « Tout », « Rien », un élément au détail, ce qu'il contient replié,
    /// le cadre, la note des polices incorporées, les conflits ; puis l'import par la coquille, la Pile
    /// qui suit, et Ctrl+Z qui rend tout d'un coup. MARABOOK_PROBE_ONLY=import-plot la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbePlotImport(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- importer depuis un .plot : choix, conflits dits avant, une seule action (2.0.0)");
            PlotImportDialog dialog = null;
            var dir = Path.Combine(Path.GetTempPath(), "marabook-sonde-import-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                shell.HideVeilForProbe();
                var entry = shell.GetLogicalDescendants().OfType<MenuItem>().FirstOrDefault(delegate(MenuItem item) { return (item.Header as string) == "Importer depuis un .plot…"; });
                var parent = entry == null ? null : entry.Parent as MenuItem;
                Check(entry != null && parent != null && (parent.Header as string) == "Importer", "Fichier › Importer › « Importer depuis un .plot… »");

                // Le projet à importer : un autre exemplaire du projet d'exemple, avec un style à lui,
                // une fiche du même titre qu'ici, et une police incorporée.
                var other = MainWindow.SampleProject();
                var boxed = new ParagraphStyle { Name = "Encadré de la sonde", FontFamily = "Georgia" };
                other.Styles.Styles.Add(boxed);
                var text = other.Category(Project.KeyWritings).Children.SelectMany(delegate(BinderItem item) { return new[] { item }.Concat(item.Children); }).FirstOrDefault(delegate(BinderItem item) { return item.Kind == ItemKind.Text; });
                if (text != null) text.Document.Paragraphs[0].StyleId = boxed.Id;
                other.EmbedFonts = true;
                ProjectFonts.Add(other, "Police de la sonde", 400, false, false, new byte[] { 0, 1, 0, 0, 4, 5, 6, 7, 8, 9 }, ".ttf");
                var path = Path.Combine(dir, "Projet test.plot");
                PlotFile.Save(other, path);
                var source = PlotFile.Load(path);
                var import = new PlotImport(source, project);
                var expected = import.Sections().Sum(delegate(BinderItem root) { return import.Rows(root).Count; });

                dialog = PlotImportDialog.BuildForProbe(shell, import, "Projet test");
                dialog.Show(shell);
                for (var i = 0; i < 2; i++) await Settle();
                Func<string, List<Control>> tagged = delegate(string tag) { return dialog.GetVisualDescendants().OfType<Control>().Where(delegate(Control control) { return tag.Equals(control.Tag); }).ToList(); };
                var go = tagged("import-go").FirstOrDefault() as Button;
                var count = tagged("import-count").FirstOrDefault() as TextBlock;
                Check(tagged("import-section").Count == import.Sections().Count && tagged("import-section").Count > 0, "une section par racine de la Pile qui a quelque chose à donner (" + tagged("import-section").Count + ")");
                Check(go != null && !go.IsEnabled && count != null && count.Text == "Aucun élément de la Pile", "rien de coché d'entrée : « Importer » attend");
                Check(tagged("import-note").Concat(tagged("import-warning")).Any(delegate(Control control) { return control.GetVisualDescendants().OfType<TextBlock>().Concat(new[] { control as TextBlock }).Any(delegate(TextBlock block) { return block != null && (block.Text ?? "").Contains("incorpore 1 police"); }); }),
                    "la note des polices incorporées du projet importé est là d'entrée");
                var fonts = tagged("import-frame-" + PlotImport.FrameFonts).FirstOrDefault() as CheckBox;
                Check(fonts != null && fonts.IsEnabled && fonts.IsChecked != true, "le cadre offre ses « Polices incorporées »");

                // « Tout ».
                var all = tagged("import-all").FirstOrDefault() as Button;
                if (all != null) all.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(import.TakenCount == expected && go != null && go.IsEnabled && tagged("import-section").All(delegate(Control control) { return ((CheckBox)control).IsChecked == true; }),
                    "« Tout » : chaque section cochée, " + expected + " éléments (" + (count == null ? "-" : count.Text) + ")");
                Check(fonts != null && fonts.IsChecked == true && import.CheckedFrames.Contains(PlotImport.FrameStyles), "…et tout le cadre qui apporte quelque chose");
                var warnings = tagged("import-warning").SelectMany(delegate(Control control) { return control.GetVisualDescendants().OfType<TextBlock>(); }).Select(delegate(TextBlock block) { return block.Text ?? ""; }).ToList();
                Check(warnings.Any(delegate(string line) { return line.Contains("déjà pris"); }), "les titres déjà pris dans ce projet sont dits avant d'importer (" + warnings.Count + " alerte(s))");
                Shot(dialog, "import-plot-tout.png");

                // « Rien », puis un seul élément, déplié.
                var none = tagged("import-none").FirstOrDefault() as Button;
                if (none != null) none.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(import.TakenCount == 0 && go != null && !go.IsEnabled && tagged("import-item").All(delegate(Control control) { return ((CheckBox)control).IsChecked != true; }), "« Rien » : tout se décoche");
                var shown = tagged("import-item").Count;
                var fold = tagged("import-fold").FirstOrDefault() as Button;
                if (fold != null) fold.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for (var i = 0; i < 2; i++) await Settle();
                Check(fold == null || tagged("import-item").Count > shown, "un élément se déplie : ce qu'il contient se coche à part (" + shown + " → " + tagged("import-item").Count + ")");
                var first = fold != null && fold.Parent is Panel ? ((Panel)fold.Parent).Children.OfType<CheckBox>().FirstOrDefault() : tagged("import-item").FirstOrDefault() as CheckBox;
                if (first != null) first.IsChecked = true;
                await Settle();
                var inherited = tagged("import-item").OfType<CheckBox>().Count(delegate(CheckBox box) { return box.IsChecked == true && !box.IsEnabled; });
                Check(import.Checked.Count == 1 && import.TakenCount >= 1 && go != null && go.IsEnabled && (fold == null || inherited > 0), "un élément coché au détail : ce qu'il contient suit, grisé (" + import.TakenCount + " élément(s), " + inherited + " case(s) héritée(s))");
                Shot(dialog, "import-plot-detail.png");
                dialog.Close();
                dialog = null;
                await Settle();

                // L'import par la coquille, puis Ctrl+Z.
                var before = project.AllItems().Count();
                var styles = project.Styles.Styles.Count;
                var outcome = await shell.ImportFromPlot(path, delegate(PlotImport chosen) { chosen.SelectAll(); });
                for (var i = 0; i < 2; i++) await Settle();
                Check(outcome != null && !outcome.Empty && project.AllItems().Count() == before + expected && outcome.ItemCount == expected, "importé par la coquille : " + (outcome == null ? "-" : outcome.Summary));
                Check(project.Styles.Styles.Any(delegate(ParagraphStyle style) { return style.Name == "Encadré de la sonde"; }) && project.EmbedFonts && ProjectFonts.Has(project, "Police de la sonde") && ProjectFontStore.Active,
                    "…le style a suivi, la police incorporée aussi, l'incorporation s'est activée");
                Check(shell.DirtyForProbe && outcome != null && outcome.Items.All(delegate(BinderItem item) { return project.FindById(item.Id) == item; }), "…le projet se sait modifié, chaque élément se retrouve");
                Check(shell.UndoForProbe(), "Ctrl+Z a quelque chose à défaire");
                for (var i = 0; i < 2; i++) await Settle();
                Check(project.AllItems().Count() == before && project.Styles.Styles.Count == styles && !project.EmbedFonts && project.FontFaces.Count == 0 && !ProjectFontStore.Active,
                    "…et rend tout d'un coup : les éléments, le style, les polices, l'incorporation");
                Check(await shell.ImportFromPlot(path + ".absent", delegate(PlotImport chosen) { chosen.SelectAll(); }) == null, "un fichier illisible n'importe rien");
            }
            catch (Exception error)
            {
                Check(false, "la sonde de l'import depuis un .plot est allée au bout (" + error.GetType().Name + " : " + error.Message + ")");
            }
            finally
            {
                if (dialog != null) dialog.Close();
                project.EmbedFonts = false;
                ProjectFonts.Clear(project);
                ProjectFontStore.Use(project);
                try { Directory.Delete(dir, true); } catch (IOException) { }
                await Settle();
            }
        }
    }
}
