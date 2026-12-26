using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>SONDE DES POLICES INCORPORÉES (04/12/2026, Rémi) : une police du projet passe AVANT celle du
    /// poste du même nom (la preuve : un fichier d'EB Garamond rangé sous le nom d'une police installée —
    /// les chasses deviennent celles du fichier) ; la bascule lit les polices employées sur le poste, sans
    /// rien changer à la composition ; l'aller-retour par le .plot ; une police incorporée ne « manque »
    /// plus ; la bascule et le bouton « Aa » de Préférences › Projet ; la fenêtre « Polices du projet ».
    /// MARABOOK_PROBE_ONLY=polices la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeFonts(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- les polices incorporées : la police du projet avant celle du poste (2.0.0)");
            PreferencesDialog prefs = null;
            ProjectFontsDialog list = null;
            string firstFamily = project.Styles.Styles[0].FontFamily, firstWeight = project.Styles.Styles[0].Weight;
            var dir = Path.Combine(Path.GetTempPath(), "marabook-sonde-polices-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                shell.HideVeilForProbe();
                var engine = new AvaloniaFontEngine();
                const string sample = "Marabook, voix du vieux fjord.";
                Check(ProjectFontStore.CanLoadFromMemory, "cette plate-forme sait charger une police depuis la mémoire (sans l'installer)");
                Check(!project.EmbedFonts && !ProjectFontStore.Active && project.FontFaces.Count == 0, "le projet d'exemple n'incorpore rien : la bascule est coupée d'office");

                // ================================================== la priorité
                byte[] garamond;
                using (var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Marabook/Assets/Fonts/EBGaramond-Regular.ttf")))
                using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); garamond = buffer.ToArray(); }
                string host = null;
                foreach (var candidate in new[] { "Times New Roman", "Arial", "Georgia", "Helvetica", "Courier New", "DejaVu Sans", "Liberation Serif", "Verdana" })
                    if (FontCatalog.Find(candidate) != null) { host = candidate; break; }
                if (host == null) Console.WriteLine("  (aucune des polices d'essai n'est installée ici : la priorité se joue sur un nom libre)");
                var name = host ?? "Police Absente (sonde)";
                var before = engine.AdvanceWidth(name, 100, 400, false, sample);
                var systemFile = engine.Resolve(name, 400, false).File ?? "";
                project.EmbedFonts = true;
                ProjectFonts.Add(project, name, 400, false, false, garamond, ".ttf");
                ProjectFontStore.Use(project);
                var served = engine.Resolve(name, 400, false);
                var after = engine.AdvanceWidth(name, 100, 400, false, sample);
                // La chasse attendue : celle du fichier lui-même, lue sous un autre nom (jamais installé).
                var reference = new Project { EmbedFonts = true };
                ProjectFonts.Add(reference, "Référence (sonde)", 400, false, false, garamond, ".ttf");
                Check(ProjectFontStore.Active && served.HasGlyphs && (served.File ?? "").StartsWith("projet:", StringComparison.Ordinal) && !systemFile.StartsWith("projet:", StringComparison.Ordinal),
                    "« " + name + " » rangée dans le projet : le moteur sert le fichier du projet, plus celui du poste");
                int index;
                string fallback;
                var file = engine.FontFile(served, out index, out fallback);
                Check(file != null && file.Length == garamond.Length && ReferenceEquals(file, project.FontFiles[project.FontFaces[0].File]) && index == 0, "…et c'est ce fichier-là que le PDF embarquera");
                Check(host == null || Math.Abs(after - before) > 1, "…les chasses ne sont plus celles de la police du poste (" + before.ToString("0.0") + " → " + after.ToString("0.0") + " pour la phrase d'essai)");
                var bold = engine.Resolve(name, 700, false);
                var slanted = engine.Resolve(name, 400, true);
                Check(bold.SimulatedBold && (bold.File ?? "").StartsWith("projet:", StringComparison.Ordinal) && slanted.SimulatedItalic && (slanted.File ?? "").StartsWith("projet:", StringComparison.Ordinal),
                    "…le gras et l'italique qu'elle n'a pas sont simulés à partir d'elle, pas repris au poste");
                ProjectFontStore.Use(reference);
                var expected = engine.AdvanceWidth("Référence (sonde)", 100, 400, false, sample);
                Check(Math.Abs(expected - after) < 0.001, "…ce sont exactement les chasses du fichier incorporé (" + expected.ToString("0.000") + ")");
                ProjectFonts.Clear(project);
                project.EmbedFonts = false;
                ProjectFontStore.Use(project);
                Check(!ProjectFontStore.Active && Math.Abs(engine.AdvanceWidth(name, 100, 400, false, sample) - before) < 0.001, "retirée du projet : la police du poste revient, à l'identique");

                // ================================================== la bascule
                var used = ProjectFonts.Families(project);
                var installed = used.Where(delegate(string family) { return FontCatalog.Find(family) != null; }).ToList();
                var widths = new Dictionary<string, double>();
                foreach (var family in installed) widths[family] = engine.AdvanceWidth(family, 100, 400, false, sample) + engine.AdvanceWidth(family, 100, 700, true, sample);
                var report = shell.SetEmbedFonts(true);
                await Settle();
                Check(project.EmbedFonts && shell.DirtyForProbe, "la bascule posée : le projet le retient et se sait modifié");
                if (installed.Count == 0) Console.WriteLine("  (aucune police du projet d'exemple n'est installée ici : la lecture sur le poste n'est pas jouée)");
                else
                {
                    Check(report.Added.Count == installed.Count && project.FontFaces.Count >= installed.Count && ProjectFontStore.Active,
                        "…les " + installed.Count + " police(s) employées et installées sont lues sur le poste (" + string.Join(", ", report.Added.ToArray()) + " : " + project.FontFaces.Count + " face(s), " + Maps.SizeLabel(ProjectFonts.TotalBytes(project)) + ")");
                    var faithful = true;
                    foreach (var family in installed)
                    {
                        if (!(engine.Resolve(family, 400, false).File ?? "").StartsWith("projet:", StringComparison.Ordinal)) faithful = false;
                        if (Math.Abs(engine.AdvanceWidth(family, 100, 400, false, sample) + engine.AdvanceWidth(family, 100, 700, true, sample) - widths[family]) > 0.001) faithful = false;
                    }
                    Check(faithful, "…le moteur les sert depuis le projet, et la composition n'a pas bougé d'un point (maigre et gras italique)");
                    Check(project.FontFiles.Values.All(delegate(byte[] bytes) { return SfntTools.LooksLikeFont(bytes) && !SfntTools.IsCollection(bytes); }), "…chaque fichier rangé est une police autonome (jamais une collection)");
                    var facesBefore = project.FontFaces.Count;
                    var again = ProjectFontStore.Sync(project);
                    Check(!again.Changed && again.Added.Count == 0 && project.FontFaces.Count == facesBefore, "une police déjà incorporée n'est jamais relue sur le poste");
                }
                Check(report.Absent.Count == used.Count - installed.Count, "…celles que le poste n'a pas sont dites, pas inventées (" + report.Absent.Count + ")");

                // Une famille que le poste n'a pas, mais que le projet emporte : elle ne « manque » plus.
                project.Styles.Styles[0].FontFamily = "Police Absente (sonde)";
                project.Styles.Styles[0].Weight = null;
                shell.RefreshFontAlert();
                Check(shell.MissingFontsForProbe.Contains("Police Absente (sonde)"), "une police employée, absente du poste et du projet, manque");
                ProjectFonts.Add(project, "Police Absente (sonde)", 400, false, false, garamond, ".ttf");
                ProjectFontStore.Use(project);
                shell.RefreshFontAlert();
                Check(!shell.MissingFontsForProbe.Contains("Police Absente (sonde)") && engine.Resolve("Police Absente (sonde)", 400, false).HasGlyphs, "…incorporée, elle ne manque plus : le projet se compose avec elle");

                // ================================================== le .plot
                var path = Path.Combine(dir, "polices.plot");
                PlotFile.Save(project, path);
                var loaded = PlotFile.Load(path);
                var same = loaded.EmbedFonts && loaded.FontFaces.Count == project.FontFaces.Count && loaded.FontFiles.Count == project.FontFiles.Count;
                if (same)
                    foreach (var pair in project.FontFiles)
                    {
                        byte[] back;
                        if (!loaded.FontFiles.TryGetValue(pair.Key, out back) || back.Length != pair.Value.Length) { same = false; break; }
                    }
                Check(same, "enregistré puis relu : la bascule, " + project.FontFaces.Count + " face(s) et leurs fichiers reviennent");
                var watch = System.Diagnostics.Stopwatch.StartNew();
                ProjectFontStore.Use(loaded);
                var reopened = engine.Resolve("Police Absente (sonde)", 400, false);
                watch.Stop();
                Check((reopened.File ?? "").StartsWith("projet:", StringComparison.Ordinal) && Math.Abs(engine.AdvanceWidth("Police Absente (sonde)", 100, 400, false, sample) - expected) < 0.001,
                    "…et le projet relu se compose avec ses polices, sur un poste qui ne les a pas (prêtes en " + watch.ElapsedMilliseconds + " ms)");
                ProjectFontStore.Use(project);

                // ================================================== les Préférences
                prefs = new PreferencesDialog(shell, project);
                prefs.Show(shell);
                await Settle();
                prefs.Tabs.SelectedIndex = 0;
                await Settle();
                Func<string, Control> tagged = delegate(string tag) { return prefs.GetVisualDescendants().OfType<Control>().FirstOrDefault(delegate(Control control) { return tag.Equals(control.Tag); }); };
                var embed = tagged("project-embed-fonts") as CheckBox;
                var button = tagged("project-fonts-list") as Button;
                var status = tagged("project-embed-fonts-status") as TextBlock;
                Check(embed != null && embed.IsChecked == true && embed.IsEffectivelyVisible && (embed.Content as string) == "Incorporer les polices du projet", "Préférences › Projet : la bascule « Incorporer les polices du projet », à l'image du projet");
                Check(button != null && button.IsEffectivelyVisible && embed != null && button.Bounds.Width > 10
                    && Math.Abs(button.TranslatePoint(new Avalonia.Point(0, button.Bounds.Height / 2), prefs).Value.Y - embed.TranslatePoint(new Avalonia.Point(0, embed.Bounds.Height / 2), prefs).Value.Y) < 8,
                    "…et, à côté d'elle, le bouton « Aa » des polices du projet");
                Check(status != null && (status.Text ?? "").Contains("incorporée"), "…l'état dit ce qui est incorporé (" + (status == null ? "-" : status.Text) + ")");
                Shot(prefs, "polices-preferences.png");

                list = ProjectFontsDialog.BuildForProbe(prefs, project);
                list.Show(prefs);
                for (var i = 0; i < 2; i++) await Settle();
                var rows = list.GetVisualDescendants().OfType<Border>().Count(delegate(Border border) { return "fonts-row".Equals(border.Tag); });
                var total = list.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock block) { return "fonts-total".Equals(block.Tag); });
                Check(rows == ProjectFonts.Families(project).Count && rows > 0, "« Polices du projet » : une ligne par police employée (" + rows + ")");
                Check(total != null && total.Text.Contains("polices employées") && total.Text.Contains(Maps.SizeLabel(ProjectFonts.TotalBytes(project))), "…et le poids de l'ensemble (" + (total == null ? "-" : total.Text) + ")");
                Check(list.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock block) { return block.Text == "Incorporée"; }), "…une police du projet y est dite « Incorporée »");
                Shot(list, "polices-liste.png");
                list.Close();
                list = null;
                await Settle();

                if (embed != null) embed.IsChecked = false;
                await Settle();
                Check(!project.EmbedFonts && project.FontFaces.Count == 0 && project.FontFiles.Count == 0 && !ProjectFontStore.Active, "la bascule coupée : plus rien d'incorporé, le poste reprend la main");
                Check(status != null && (status.Text ?? "").StartsWith("Coupée", StringComparison.Ordinal), "…et l'état le dit");
                list = ProjectFontsDialog.BuildForProbe(prefs, project);
                list.Show(prefs);
                for (var i = 0; i < 2; i++) await Settle();
                Check(list.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock block) { return "fonts-summary".Equals(block.Tag) && (block.Text ?? "").Contains("ce qu'elle ajouterait"); })
                    && list.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock block) { return block.Text == "Absente de ce poste"; }),
                    "bascule coupée, la liste dit ce que l'incorporation AJOUTERAIT, et qu'une police absente du poste ne peut pas l'être d'ici");
                list.Close();
                list = null;
            }
            catch (Exception error)
            {
                Check(false, "la sonde des polices incorporées est allée au bout (" + error.GetType().Name + " : " + error.Message + ")");
            }
            finally
            {
                if (list != null) list.Close();
                if (prefs != null) prefs.Close();
                project.Styles.Styles[0].FontFamily = firstFamily;
                project.Styles.Styles[0].Weight = firstWeight;
                project.EmbedFonts = false;
                ProjectFonts.Clear(project);
                ProjectFontStore.Use(project);
                shell.ApplyFontSubstitutions();
                shell.RefreshFontAlert();
                try { Directory.Delete(dir, true); } catch (IOException) { }
                await Settle();
            }
        }
    }
}
