using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>La sonde du LOT 30 (2.0.0, 22/11/2026) : le clic droit réorganisé
    /// (groupes, « Tuile… », « Icône… », « Exporter… »), la palette nommée, les
    /// Préférences (Personnalisation en blocs, Sauvegardes dans Projet,
    /// Accessibilité, Dépendances), la section Outils repliée au lancement,
    /// l'Atelier en tuiles et WGYC. 24/12 (la Toolbox) : PDFaah et les neuf
    /// outils PDF du lot sont partis dans le DLC « Toolbox » ; leurs
    /// vérifications l'ont suivi (marabook-dlc-toolbox, Essais/Reprises.cs,
    /// jouées par MARABOOK_PROBE_ONLY=module:toolbox).
    /// MARABOOK_PROBE_ONLY=lot30.</summary>
    public static partial class Probes
    {
        /// <summary>Relevé au tout début de la sonde, avant tout geste.</summary>
        internal static bool ToolsCollapsedAtStart;

        private static List<string> MenuLabels(ContextMenu menu)
        {
            var labels = new List<string>();
            if (menu == null) return labels;
            foreach (var entry in menu.Items)
            {
                if (entry is Separator) { labels.Add("—"); continue; }
                var item = entry as MenuItem;
                if (item != null) labels.Add(item.Header as string ?? "?");
            }
            return labels;
        }

        private static MenuItem MenuEntry(ContextMenu menu, string label)
        {
            if (menu == null) return null;
            foreach (var entry in menu.Items) { var item = entry as MenuItem; if (item != null && label.Equals(item.Header as string)) return item; }
            return null;
        }

        private static string Joined(List<string> labels) { return string.Join(" | ", labels.ToArray()); }

        private static async Task<bool> Answer(Task pending, string button)
        {
            for (var i = 0; i < 40 && !pending.IsCompleted; i++)
            {
                await Settle();
                var box = OpenWindow<MessageDialog>();
                if (box == null) continue;
                if (button == null) { box.Close(); continue; }
                Press(box, button);
            }
            return pending.IsCompleted;
        }

        /// <summary>Presse le bouton qui porte ce libellé (un texte, ou un bloc de texte).</summary>
        private static bool Press(Window window, string label)
        {
            if (window == null) return false;
            foreach (var candidate in window.GetVisualDescendants().OfType<Button>())
            {
                var block = candidate.Content as TextBlock;
                if (label.Equals(candidate.Content as string) || (block != null && label.Equals(block.Text))) { candidate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return true; }
            }
            return false;
        }

        private static async Task ProbeLot30(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- lot 30 : clic droit, palette, Préférences, Atelier en tuiles, outils PDF, WGYC (2.0.0, 22/11)");
            var added = new List<BinderItem>();
            var contrastBefore = AppSettings.HighContrast;
            var darkBefore = AppSettings.DarkTheme;
            var linksBefore = new List<string[]>(AppSettings.UsefulLinks);
            var customBefore = new List<PaletteColor>(ColorPalette.Custom);
            try
            {
                Check(ToolsCollapsedAtStart, "au lancement, avant tout geste, la section Outils de la Pile est repliée");

                // ================================================ le clic droit
                var writings = project.Category(Project.KeyWritings);
                var sheets = project.Category(Project.KeySheets);
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre du lot 30 (sonde)", Book = new BookInfo { Template = new PageSetup { PageWidthMm = 148, PageHeightMm = 210 } } };
                book.Parent = writings; writings.Children.Add(book); added.Add(book);
                var chapter = SceneText("Chapitre du lot 30", "Un paragraphe.");
                chapter.Page = new PageSetup(); // A4 : il ne suit pas le gabarit A5 du livre
                chapter.Parent = book; book.Children.Add(chapter);
                var loose = SceneText("Écrit libre du lot 30", "Un paragraphe.");
                loose.Parent = writings; writings.Children.Add(loose); added.Add(loose);
                var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = "Fiche du lot 30" };
                sheet.Parent = sheets; sheets.Children.Add(sheet); added.Add(sheet);
                shell.Binder.Rebuild();
                await Settle();

                var tab = shell.Binder.CanOpenTab != null && shell.Binder.CanOpenTab();
                Func<string, string> lead = delegate(string rest) { return (tab ? "Ouvrir dans un nouvel onglet | — | " : "") + rest; };

                var labels = MenuLabels(shell.Binder.BuildContextMenu(chapter));
                labels.Remove("Unifier");
                Check(Joined(labels) == lead("Nouvel écrit | Nouvelle partie | — | Exporter… | Envoyer en relecture… | — | Projet actif | Exclure des relevés de correction | Épingler à l'accueil | Épingler au rail | Vue scindée | — | Chapitrage & Pagination… | Appliquer le gabarit du livre | — | Renommer… | Tuile… | Icône… | — | Dupliquer | Envoyer à la corbeille"),
                    "un écrit de livre : les groupes dans l'ordre demandé, « Nouvelle partie » dans un livre, « Appliquer le gabarit du livre » parce qu'il s'en écarte (" + Joined(labels) + ")");
                labels = MenuLabels(shell.Binder.BuildContextMenu(loose));
                labels.Remove("Unifier");
                Check(Joined(labels) == lead("Nouvel écrit | Nouveau dossier | Nouveau livre | — | Exporter… | Envoyer en relecture… | — | Projet actif | Épingler à l'accueil | Épingler au rail | Vue scindée | — | Renommer… | Tuile… | Icône… | — | Dupliquer | Envoyer à la corbeille"),
                    "un écrit hors livre : « Nouveau dossier » et « Nouveau livre », ni partie ni gabarit à appliquer (" + Joined(labels) + ")");
                labels = MenuLabels(shell.Binder.BuildContextMenu(book));
                Check(labels.Contains("Options du livre…") && labels.IndexOf("Options du livre…") == labels.IndexOf("Renommer…") + 1 && labels.IndexOf("Tuile…") == labels.IndexOf("Options du livre…") + 1 && labels.Contains("Nouvelle partie") && !labels.Contains("Dupliquer") && labels[labels.Count - 1] == "Envoyer à la corbeille",
                    "un livre : « Options du livre… » entre « Renommer… » et « Tuile… » (" + Joined(labels) + ")");
                labels = MenuLabels(shell.Binder.BuildContextMenu(sheet));
                Check(Joined(labels) == lead("Nouvelle fiche | — | Exporter… | Exporter l'Encyclopédie… | — | Épingler à l'accueil | Épingler au rail | Vue scindée | — | Renommer… | Tuile… | Icône… | — | Dupliquer | Envoyer à la corbeille"),
                    "une fiche : la même nomenclature, « Exporter… » et « Exporter l'Encyclopédie… », pas de « Projet actif » (" + Joined(labels) + ")");
                var all = new List<string>();
                foreach (var item in new[] { chapter, loose, book, sheet }) all.AddRange(MenuLabels(shell.Binder.BuildContextMenu(item)));
                Check(!all.Contains("Couleur") && !all.Contains("Couleur de l'icône") && !all.Exists(delegate(string l) { return l.Contains("Image de la carte") || l.Contains("Changer l'icône"); }) && !all.Exists(delegate(string l) { return l.StartsWith("Ne plus"); }),
                    "plus de « Couleur », de « Couleur de l'icône » ni d'« Image de la carte » : tout est dans « Tuile… » et « Icône… »");
                var dangling = false;
                foreach (var item in new[] { chapter, loose, book, sheet, writings, sheets, project.Category(Project.KeyResearch), project.Category(Project.KeyTrash) })
                {
                    var l = MenuLabels(shell.Binder.BuildContextMenu(item));
                    if (l.Count == 0) continue;
                    if (l[0] == "—" || l[l.Count - 1] == "—") dangling = true;
                    for (var i = 1; i < l.Count; i++) if (l[i] == "—" && l[i - 1] == "—") dangling = true;
                }
                Check(!dangling, "aucun menu ne commence ni ne finit par un filet, ni n'en a deux de suite");
                labels = MenuLabels(shell.Binder.BuildContextMenu(sheets));
                Check(Joined(labels) == lead("Nouvelle fiche | Nouveau dossier | — | Exporter… | Exporter l'Encyclopédie…"), "la racine Fiches suit le même ordre (" + Joined(labels) + ")");

                // La sélection multiple suit le même ordre : exporter, les gestes, l'identité, la fin.
                var batch = string.Join(" | ", shell.BatchLabelsForProbe(new List<BinderItem> { loose, chapter }).ToArray());
                Check(batch == "Exporter… | Envoyer en relecture… | Couleur des tuiles | Couleur des icônes | Icône… | Dupliquer | Envoyer à la corbeille", "le clic droit d'une sélection multiple suit le même ordre (" + batch + ")");

                // Une bascule active : le libellé ne change pas, une coche le dit.
                shell.Binder.TogglePin(sheet);
                await Settle();
                var pinEntry = MenuEntry(shell.Binder.BuildContextMenu(sheet), "Épingler à l'accueil");
                Check(sheet.Pinned && pinEntry != null && "on".Equals(pinEntry.Tag) && pinEntry.Icon != null, "épinglée, la fiche garde « Épingler à l'accueil », cochée");
                shell.Binder.TogglePin(sheet);
                await Settle();
                pinEntry = MenuEntry(shell.Binder.BuildContextMenu(sheet), "Épingler à l'accueil");
                Check(!sheet.Pinned && pinEntry != null && "off".Equals(pinEntry.Tag) && pinEntry.Icon == null, "…et la coche tombe quand on la désépingle");

                // « Exporter… » : le gestionnaire d'export, l'élément coché.
                var exportEntry = MenuEntry(shell.Binder.BuildContextMenu(loose), "Exporter…");
                exportEntry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                for (var i = 0; i < 10 && OpenWindow<ExportManagerDialog>() == null; i++) await Settle();
                var manager = OpenWindow<ExportManagerDialog>();
                Check(manager != null && manager.PlanForProbe != null && manager.PlanForProbe.Texts.Count == 1 && manager.PlanForProbe.Texts[0] == loose, "« Exporter… » ouvre le gestionnaire d'export, cet écrit seul dans l'ampleur");
                if (manager != null) manager.Close();
                await Settle();

                // « Appliquer le gabarit du livre ».
                MenuEntry(shell.Binder.BuildContextMenu(chapter), "Appliquer le gabarit du livre").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Settle();
                Check(chapter.Page != null && chapter.Page.SameLayout(book.Book.Template) && !MenuLabels(shell.Binder.BuildContextMenu(chapter)).Contains("Appliquer le gabarit du livre"), "« Appliquer le gabarit du livre » met l'écrit au format du livre ; l'entrée disparaît ensuite");

                await ProbeRename(shell, loose, chapter, sheet);

                // ================================================ la palette, « Tuile… », « Icône… »
                Check(ColorPalette.Label("#5B67D8") == "Indigo" && ColorPalette.Label("#c0392b") == "Rouge" && ColorPalette.Label("#123456") == "#123456" && ColorPalette.Describe("#16A085") == "Sarcelle — #16A085", "la palette nomme les couleurs d'origine ; une couleur inconnue garde son code");
                var mine = ColorPalette.Add("#1b6e5a", "Vert sapin");
                var fill = new ContextMenu();
                ColorMenus.Fill(fill, shell, project, "#C0392B", delegate { });
                var fillLabels = MenuLabels(fill);
                Check(fillLabels.Contains("Indigo") && fillLabels.Contains("Brun") && fillLabels.Contains("Vert sapin") && !fillLabels.Exists(delegate(string l) { return l.StartsWith("#"); }) && fillLabels[0] == "Aucune couleur" && fillLabels[fillLabels.Count - 1] == "Nouvelle couleur…",
                    "un nuancier montre des NOMS, la couleur personnalisée sous le sien, jamais un code (" + fillLabels.Count + " entrées)");

                shell.Binder.EditTile(loose);
                for (var i = 0; i < 10 && OpenWindow<TileDialog>() == null; i++) await Settle();
                var tile = OpenWindow<TileDialog>();
                Check(tile != null && tile.ColorNameForProbe == "Aucune couleur", "« Tuile… » ouvre la fenêtre de la tuile : couleur et image ensemble");
                if (tile != null)
                {
                    await Settle();
                    await Settle();
                    Check(tile.Bounds.Height < 480 && tile.Bounds.Height > 250, "…elle prend la hauteur de son contenu (" + Math.Round(tile.Bounds.Height) + " px)");
                    Shot(tile, "lot30-tuile.png");
                    tile.PickForProbe("#C0392B");
                    await Settle();
                    Check(loose.CardColor == "#C0392B" && tile.ColorNameForProbe == "Rouge", "une pastille cliquée colore la tuile aussitôt ; la fenêtre dit « Rouge »");
                    tile.Close();
                    await Settle();
                }
                shell.Binder.EditTile(sheet);
                for (var i = 0; i < 10 && OpenWindow<TileDialog>() == null; i++) await Settle();
                tile = OpenWindow<TileDialog>();
                var imageBlock = tile == null ? null : tile.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(delegate(StackPanel p) { return "tile-image".Equals(p.Tag); });
                Check(tile != null && imageBlock != null && !imageBlock.IsVisible, "pour une fiche, la fenêtre n'offre que la couleur (l'image de tuile vaut pour un écrit ou un livre)");
                if (tile != null) tile.Close();
                await Settle();

                shell.Binder.ChangeIcon(loose);
                for (var i = 0; i < 10 && OpenWindow<IconPickerDialog>() == null; i++) await Settle();
                var picker = OpenWindow<IconPickerDialog>();
                Check(picker != null && picker.Title == "Icône", "« Icône… » ouvre le choix de l'icône, couleur comprise");
                if (picker != null)
                {
                    picker.ChooseForProbe("book-bold", "#27AE60");
                    await Settle();
                    Shot(picker, "lot30-icone.png");
                    picker.GetVisualDescendants().OfType<Button>().First(delegate(Button b) { return "icon-apply".Equals(b.Tag); }).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Settle();
                    await Settle();
                    Check(loose.Icon == "svg:book-bold:#27AE60", "l'icône ET sa couleur se choisissent ensemble, puis « Appliquer » (" + loose.Icon + ")");
                }
                shell.Binder.ChangeIcon(loose);
                for (var i = 0; i < 10 && OpenWindow<IconPickerDialog>() == null; i++) await Settle();
                picker = OpenWindow<IconPickerDialog>();
                if (picker != null)
                {
                    Check(picker.Result() == "svg:book-bold:#27AE60", "rouverte, la fenêtre part de l'icône et de la couleur en cours");
                    picker.ChooseForProbe(null, "#C0392B");
                    Check(picker.Result() == "svg:book-bold:#C0392B", "on peut ne changer que la couleur");
                    picker.ResetForProbe();
                    Check(picker.Result() == "", "« Icône par défaut » rend l'icône d'origine, sans couleur");
                    picker.ChooseForProbe(null, "#2980B9");
                    Check(picker.Result() == "svg:" + ItemIcons.DefaultSvg(loose) + ":#2980B9", "…et l'icône d'origine se teinte elle aussi");
                    picker.Close();
                    await Settle();
                }

                // ================================================ les Préférences
                var touched = 0;
                var prefs = new PreferencesDialog(shell, project);
                prefs.AppearanceChanged += shell.ApplyAppearanceForProbe;
                prefs.ProjectTouched += delegate { touched++; };
                prefs.Show(shell);
                await Settle();
                var titles = new List<string>();
                foreach (var entry in prefs.Tabs.Items) { var t = entry as TabItem; if (t != null && t.Header is string) titles.Add((string)t.Header); }
                Check(string.Join(", ", titles.ToArray()).StartsWith("Projet, Personnalisation, Profil, Édition, Correction, Styles globaux, Catalogue de polices, Auteur, Accessibilité, Raccourcis, Dépendances, DLC"),
                    "onglets : « Personnalisation » (ex-Général), « Accessibilité » entre Auteur et Raccourcis, « Dépendances » (" + string.Join(", ", titles.ToArray()) + ")");
                prefs.Tabs.SelectedIndex = 0;
                await Settle();
                Func<string, bool> hasTag = delegate(string tag) { return prefs.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return tag.Equals(c.Tag) && c.IsEffectivelyVisible; }); };
                Check(hasTag("backups-enabled") && hasTag("backup-interval"), "les Sauvegardes sont dans l'onglet « Projet »");
                prefs.Tabs.SelectedIndex = 1;
                await Settle();
                await Settle();
                var groups = new List<string>();
                foreach (var border in prefs.GetVisualDescendants().OfType<Border>()) { var tag = border.Tag as string; if (tag != null && tag.StartsWith("prefs-group:") && border.IsEffectivelyVisible) groups.Add(tag.Substring(12)); }
                Check(string.Join(" ", groups.ToArray()) == "skin motion tabs dark palette" && !hasTag("backups-enabled"), "Personnalisation : cinq blocs à bord arrondi — skin et couleurs, défilement/animations/sons, onglets, mode sombre, palette — et plus de Sauvegardes (" + string.Join(" ", groups.ToArray()) + ")");
                var groupBorder = prefs.GetVisualDescendants().OfType<Border>().First(delegate(Border b) { return "prefs-group:skin".Equals(b.Tag); });
                Check(groupBorder.CornerRadius.TopLeft >= 8 && groupBorder.BorderThickness.Left >= 1 && groupBorder.GetVisualDescendants().OfType<WrapPanel>().Any(delegate(WrapPanel w) { return "skins".Equals(w.Tag); }), "le bloc du skin a sa bordure arrondie et contient les skins");
                var chips = prefs.GetVisualDescendants().OfType<Border>().Count(delegate(Border b) { var tag = b.Tag as string; return tag != null && tag.StartsWith("palette-chip:"); });
                var expectedChips = 0;
                foreach (var g in ColorPalette.Groups) expectedChips += g.Colors.Length;
                Check(chips == expectedChips && chips >= 30, "la Palette montre toutes les couleurs d'origine, nommées (" + chips + ")");
                prefs.RebuildPaletteForProbe();
                await Settle();
                Check(prefs.PaletteRowsForProbe >= 1 && prefs.GetVisualDescendants().OfType<TextBox>().Any(delegate(TextBox b) { return "palette-name".Equals(b.Tag) && b.Text == "Vert sapin"; }), "…et les couleurs personnalisées, avec leur nom à modifier");
                Shot(prefs, "lot30-preferences-personnalisation.png");
                var scroller = prefs.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(delegate(ScrollViewer s) { return s.IsEffectivelyVisible && s.Extent.Height > s.Viewport.Height + 50; });
                if (scroller != null) { scroller.Offset = new Vector(0, scroller.Extent.Height); await Settle(); Shot(prefs, "lot30-preferences-palette.png"); }
                ColorPalette.Rename(mine, "Sapin");
                Check(ColorPalette.Label("#1B6E5A") == "Sapin", "renommer une couleur change son nom partout");
                Check(ColorPalette.Recolor(mine, "#1C7A63") && ColorPalette.Label("#1C7A63") == "Sapin" && ColorPalette.Label("#1B6E5A") == "#1B6E5A", "changer une couleur garde son nom, sur le nouveau code");
                project.CustomColors.Add("#1C7A63");
                prefs.RemovePaletteColor(mine);
                Check(ColorPalette.FindCustom("#1C7A63") == null && !project.CustomColors.Contains("#1C7A63") && touched == 1, "retirer une couleur la sort de la palette — et du projet qui la portait, qui se sait modifié");
                Check(!ColorPalette.Absorb(new[] { "#1C7A63" }) && ColorPalette.Absorb(new[] { "#ABCDEF" }) && ColorPalette.FindCustom("#ABCDEF") != null, "une couleur retirée ne revient pas d'elle-même ; une couleur de projet inconnue est reprise");
                ColorPalette.Remove(ColorPalette.FindCustom("#ABCDEF"));

                // L'accessibilité.
                prefs.Tabs.SelectedIndex = titles.IndexOf("Accessibilité");
                await Settle();
                AppSettings.DarkTheme = false;
                shell.ApplyAppearanceForProbe();
                var softBefore = Chrome.ContrastRatio(Chrome.SoftText.Color, Chrome.WindowBg.Color);
                var faintBefore = Chrome.ContrastRatio(Chrome.FaintText.Color, Chrome.RaisedBg.Color);
                prefs.SetContrastForProbe(true);
                await Settle();
                var soft = Chrome.ContrastRatio(Chrome.SoftText.Color, Chrome.WindowBg.Color);
                var faint = Chrome.ContrastRatio(Chrome.FaintText.Color, Chrome.RaisedBg.Color);
                var line = Chrome.ContrastRatio(Chrome.Border.Color, Chrome.RaisedBg.Color);
                var onAccent = Chrome.ContrastRatio(Chrome.Accent.Color, Colors.White);
                var chosenRow = Chrome.ContrastRatio(Chrome.Ink.Color, Chrome.AccentSoft.Color);
                Check(chosenRow >= 7, "…la ligne choisie de la Pile porte l'encre à " + chosenRow.ToString("0.0") + ":1");
                Check(AppSettings.HighContrast && Chrome.Ink.Color == Colors.Black && soft >= 7 && faint >= 7 && soft > softBefore + 2 && faint > faintBefore + 3 && line >= 4.5 && onAccent >= 7,
                    "« Augmenter le contraste » (clair) : encre noire, texte secondaire " + softBefore.ToString("0.0") + " → " + soft.ToString("0.0") + ":1, texte pâle " + faintBefore.ToString("0.0") + " → " + faint.ToString("0.0") + ":1, filets " + line.ToString("0.0") + ":1, blanc sur accent " + onAccent.ToString("0.0") + ":1");
                Shot(shell, "lot30-contraste-clair.png");
                Shot(prefs, "lot30-preferences-accessibilite.png");
                AppSettings.DarkTheme = true;
                shell.ApplyAppearanceForProbe();
                await Settle();
                soft = Chrome.ContrastRatio(Chrome.SoftText.Color, Chrome.RaisedBg.Color);
                faint = Chrome.ContrastRatio(Chrome.FaintText.Color, Chrome.RaisedBg.Color);
                Check(Chrome.Ink.Color == Colors.White && soft >= 7 && faint >= 7 && Chrome.ContrastRatio(Chrome.Accent.Color, Chrome.RaisedBg.Color) >= 7, "…au sombre aussi : encre blanche, texte secondaire " + soft.ToString("0.0") + ":1, texte pâle " + faint.ToString("0.0") + ":1");
                Shot(shell, "lot30-contraste-sombre.png");
                AppSettings.DarkTheme = false;
                prefs.SetContrastForProbe(false);
                shell.ApplyAppearanceForProbe();
                await Settle();
                Check(!AppSettings.HighContrast && Chrome.Ink.Color != Colors.Black, "décochée, la palette ordinaire revient");
                prefs.Close();
                await Settle();

                // ================================================ l'Atelier en tuiles
                await ProbeLot30Atelier(shell);
            }
            finally
            {
                AppSettings.HighContrast = contrastBefore;
                AppSettings.DarkTheme = darkBefore;
                shell.ApplyAppearanceForProbe();
                AppSettings.UsefulLinks = linksBefore;
                ColorPalette.Custom.Clear();
                ColorPalette.Custom.AddRange(customBefore);
                ColorPalette.Dismissed.Clear();
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id);
                await Settle();
            }
        }

        /// <summary>RENOMMER DEPUIS LA PILE (04/12, Rémi) : plus de champ dans la Pile, plus de double-clic —
        /// « Renommer… » ouvre une petite fenêtre (le nom, « Renommer », « Annuler »), sans ouvrir l'élément.</summary>
        private static async Task ProbeRename(MainWindow shell, BinderItem open, BinderItem other, BinderItem sheet)
        {
            var binder = shell.Binder;
            var before = InputDialog.AnswerForProbe;
            try
            {
                binder.SelectItem(open.Id, true);
                for (var i = 0; i < 4; i++) await Settle();
                string asked = null;
                InputDialog.AnswerForProbe = delegate(string title) { asked = title; return "Chapitre renommé (sonde)"; };
                binder.Rename(other);
                for (var i = 0; i < 4; i++) await Settle();
                Check(asked == "Renommer" && other.Title == "Chapitre renommé (sonde)", "« Renommer… » ouvre la fenêtre de renommage ; « Renommer » pose le nouveau nom");
                Check(shell.CurrentForProbe == open, "…et l'élément renommé n'est PAS ouvert pour autant : celui d'avant reste à l'écran");
                Check(!binder.GetVisualDescendants().OfType<TextBox>().Any(delegate(TextBox box) { return box.IsEffectivelyVisible && box.Text == other.Title; }), "plus aucun champ de renommage dans la Pile");
                InputDialog.AnswerForProbe = delegate(string title) { return null; };
                binder.Rename(sheet);
                for (var i = 0; i < 3; i++) await Settle();
                Check(sheet.Title == "Fiche du lot 30", "« Annuler » : le nom d'avant reste");
                Check(shell.UndoForProbe() && other.Title == "Chapitre du lot 30", "Ctrl+Z rend l'ancien nom");
            }
            finally { InputDialog.AnswerForProbe = before; }
            other.Title = "Chapitre du lot 30";
            binder.Rebuild();
            await Settle();
        }

        private static async Task ProbeLot30Atelier(MainWindow shell)
        {
            var atelier = shell.AtelierForProbe;
            string opened = null;
            AtelierView.LinkOpener = delegate(string url) { opened = url; };
            try
            {
                // La section repliée ne montre pas l'Atelier ; l'ouvrir la déplie.
                if (!BinderView.CollapsedSections.Contains("Outils")) shell.Binder.ToggleSectionForProbe("Outils");
                await Settle();
                var rows = shell.Binder.TopRowsForProbe();
                Check(rows.Contains("Outils") && !rows.Contains("Atelier"), "repliée, la section Outils ne montre que son nom");
                shell.ShowAtelier();
                await Settle();
                await Settle();
                rows = shell.Binder.TopRowsForProbe();
                Check(atelier.IsVisible && rows.IndexOf("Atelier") == rows.IndexOf("Outils") + 1, "ouvrir l'Atelier déplie la section");
                atelier.ShowForProbe(AtelierView.ToolHome);
                await Settle();
                Func<string, List<string>> tagged = delegate(string prefix)
                {
                    var found = new List<string>();
                    foreach (var border in atelier.GetVisualDescendants().OfType<Border>()) { var tag = border.Tag as string; if (tag != null && tag.StartsWith(prefix) && border.IsEffectivelyVisible) found.Add(tag.Substring(prefix.Length)); }
                    return found;
                };
                // 24/12 : PDFaah est parti dans le DLC « Toolbox » — Marabook seul ne montre
                // que WGYC ; la boîte PDFaah, son aperçu de treize outils et ses composants
                // sont vérifiés par l'essai du module (marabook-dlc-toolbox, Essais/Reprises.cs).
                var boxes = tagged("atelier-box:");
                Check(boxes.Contains("wgyc") && !boxes.Contains("pdfaah") && tagged("atelier-tool:").Count == 0, "l'accueil de l'Atelier : ses boîtes à outils en tuiles — WGYC, sans le DLC Toolbox —, plus d'onglets ni de pastilles (" + string.Join(" ", boxes.ToArray()) + ")");
                var wgycCard = atelier.GetVisualDescendants().OfType<Border>().FirstOrDefault(delegate(Border b) { return "atelier-box:wgyc".Equals(b.Tag); });
                var previews = wgycCard == null ? new List<WrapPanel>() : wgycCard.GetVisualDescendants().OfType<WrapPanel>().Where(delegate(WrapPanel w) { return "atelier-box-preview".Equals(w.Tag); }).ToList();
                Check(previews.Count == 1 && previews[0].Children.Count == 2, "la tuile donne l'aperçu de ses outils (le Conjugueur et les Liens utiles pour WGYC)");
                Shot(shell, "lot30-atelier-accueil.png");

                Check(await atelier.ChooseAsync(AtelierView.BoxWgyc) && atelier.Tool == AtelierView.BoxWgyc, "une tuile ouvre sa boîte");
                await Settle();
                shell.NavigateBackForProbe();
                await Settle();
                Check(atelier.Tool == AtelierView.ToolHome && atelier.IsVisible, "« Précédent » ramène à l'accueil de l'Atelier");

                // ---------------------------------------------- WGYC
                await atelier.ChooseAsync(AtelierView.BoxWgyc);
                await Settle();
                Check(atelier.Tool == AtelierView.BoxWgyc && tagged("atelier-tool:").Count == 1 && tagged("atelier-tool:")[0] == AtelierView.ToolConjugator && atelier.LinkRowsForProbe == 2 + AppSettings.UsefulLinks.Count, "WGYC : le Conjugueur, et les Liens utiles — CNRTL et Wiktionnaire d'office");
                atelier.GetVisualDescendants().OfType<Button>().First(delegate(Button b) { return "atelier-link-open".Equals(b.Tag); }).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(opened == "https://www.cnrtl.fr/", "« Ouvrir » envoie l'adresse au navigateur (" + opened + ")");
                var before = AppSettings.UsefulLinks.Count;
                Check(atelier.AddLink("Piège", "javascript:alert(1)") != null && atelier.AddLink("Piège", "file:///C:/Windows/system32/calc.exe") != null && atelier.AddLink("", "https://exemple.org") != null && AppSettings.UsefulLinks.Count == before, "un lien qui n'est pas une adresse http(s) est refusé ; un lien sans nom aussi");
                Check(atelier.AddLink("Académie française", "www.dictionnaire-academie.fr") == null && AppSettings.UsefulLinks.Count == before + 1 && AppSettings.UsefulLinks[before][1] == "https://www.dictionnaire-academie.fr/" && atelier.AddLink("Encore", "https://www.cnrtl.fr/") != null, "un lien ajouté rejoint la liste (https d'office) ; un doublon est refusé");
                await Settle();
                Shot(shell, "lot30-wgyc.png");
                atelier.GetVisualDescendants().OfType<Button>().First(delegate(Button b) { return "atelier-link-remove".Equals(b.Tag); }).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(AppSettings.UsefulLinks.Count == before, "…et se retire");
                await atelier.ChooseAsync(AtelierView.ToolConjugator);
                await Settle();
                await Settle();
                Check(atelier.Tool == AtelierView.ToolConjugator && atelier.ConjugatorForProbe != null && atelier.ConjugatorForProbe.IsEffectivelyVisible && atelier.ConjugatorForProbe.Bounds.Height > 250 && atelier.ConjugatorForProbe.HeadForProbe == "Saisissez un verbe.", "le Conjugueur s'ouvre DANS la page de WGYC");
                Check(atelier.ConjugatorForProbe.Bounds.Height > atelier.Bounds.Height - 260, "…et prend toute la hauteur de la page (" + Math.Round(atelier.ConjugatorForProbe.Bounds.Height) + " px sur " + Math.Round(atelier.Bounds.Height) + ")");
                var conjugator = atelier.ConjugatorForProbe;
                conjugator.Conjugate("mangeaient");
                for (var i = 0; i < 120 && !conjugator.ShownForProbe.Found && !conjugator.HeadForProbe.StartsWith("Le conjugueur ne répond pas"); i++) await Task.Delay(250);
                await Settle();
                if (conjugator.HeadForProbe.StartsWith("Le conjugueur ne répond pas")) Check(conjugator.MoodSectionsForProbe == 0, "Grammalecte absent de ce build : le Conjugueur de WGYC le dit, sans tableau");
                else Check(conjugator.ShownForProbe.Found && conjugator.HeadForProbe == "manger" && conjugator.MoodSectionsForProbe == 5, "« mangeaient » : le Conjugueur de WGYC dresse le tableau de « manger » (" + conjugator.MoodSectionsForProbe + " modes)");
                Shot(shell, "lot30-conjugueur.png");
                shell.NavigateBackForProbe();
                await Settle();
                Check(atelier.Tool == AtelierView.BoxWgyc, "« Précédent » ramène à WGYC");
                atelier.ShowForProbe(AtelierView.ToolHome);
            }
            finally
            {
                AtelierView.LinkOpener = null;
                atelier.CloseFilesForProbe();
                atelier.ShowForProbe(AtelierView.ToolHome);
                shell.Binder.SelectItem(shell.Project.Category(Project.KeyWritings).Id);
                await Settle();
                await Settle();
                var late = OpenWindow<MessageDialog>();
                if (late != null) late.Close();
            }
        }
    }
}
