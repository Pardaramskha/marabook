using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>SONDE DES SECTIONS PERSONNALISÉES (23/12/2026, Rémi) : l'agrégat
    /// posé dans le Texte libre d'une fiche — le bloc qui recouvre la marque dans
    /// l'éditeur, le bloc du miroir (liste, écarter, supprimer), la fenêtre de
    /// réglage, l'effacement d'un bloc — et la touche « &lt; &gt; » de macOS.
    /// MARABOOK_PROBE_ONLY=sections la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeSections()
        {
            Console.WriteLine("-- sections personnalisées d'une fiche : l'agrégat (2.0.0)");
            Window window = null;
            try
            {
                // — macOS : la touche « < > » n'est pas la virgule.
                Check(MacKeys.Resolve(Key.OemComma, PhysicalKey.IntlBackslash, "<") == Key.Oem102 && MacKeys.Resolve(Key.OemComma, PhysicalKey.Backquote, "<") == Key.Oem102
                    && MacKeys.Resolve(Key.OemPeriod, PhysicalKey.Backquote, ">") == Key.Oem102, "clavier français : la touche « < > » se lit Oem102, plus « virgule » (⌘< n'ouvre plus « Ouvrir par le nom »)");
                Check(MacKeys.Resolve(Key.OemComma, PhysicalKey.M, ",") == Key.OemComma && MacKeys.Resolve(Key.OemComma, PhysicalKey.Comma, "<") == Key.OemComma
                    && MacKeys.Resolve(Key.OemPeriod, PhysicalKey.Period, ">") == Key.OemPeriod && MacKeys.Resolve(Key.A, PhysicalKey.Q, "a") == Key.A,
                    "…la vraie virgule (azerty comme qwerty), Maj+virgule d'un clavier américain et les autres touches ne bougent pas");

                var project = Project.CreateNew();
                var characters = project.SheetCategories[0];
                var places = project.SheetCategories[1];
                var template = project.FindTemplate(characters.TemplateId);
                var home = new SheetField { Name = "Lieu de résidence", Kind = FieldKinds.Text };
                template.Fields.Add(home);
                var sheets = project.Category(Project.KeySheets);
                sheets.Children.Clear();
                Func<SheetCategory, string, string, BinderItem> make = delegate(SheetCategory category, string title, string lives)
                {
                    var item = new BinderItem { Kind = ItemKind.Sheet, Title = title, CategoryId = category.Id, TemplateId = category.TemplateId, Document = new TextDocument() };
                    if (lives != null) item.FieldValues[home.Id] = lives;
                    sheets.Children.Add(item);
                    return item;
                };
                var manis = make(places, "Mànis", null);
                var alba = make(characters, "Alba", "[[Mànis]]");
                make(characters, "Bren", "Quartier haut de [[Mànis]]");
                var dune = make(characters, "Dune", "La Mànis délétère");
                var hod = make(characters, "Hod", "Port-Vieux");
                project.RelinkParents();
                project.ForgetIndex();

                var aggregate = new Aggregate { Title = "Habitants", CategoryId = characters.Id, Field = home.Id, Loose = true };
                manis.Document = TextDocument.FromPlainText("# Mànis\n\nLa ville blanche.\n" + aggregate.Markup() + "\nLa suite du texte.");

                var view = new SheetView();
                view.SetProject(project);
                window = new Window { Width = 1100, Height = 700, Content = view, Title = "Sections (sonde)", ShowInTaskbar = false };
                window.Show();
                await Settle();
                view.LoadItem(manis, project.TemplateOf(manis));
                view.SelectTabForTutorial("Texte libre");
                for (var i = 0; i < 3; i++) await Settle();

                // — L'éditeur : un bloc par-dessus la marque.
                var box = view.BodyBox;
                var overlay = view.SectionOverlayForProbe;
                var block = overlay.BlockForProbe(0);
                Check(overlay.Sections.Count == 1 && block != null && block.IsVisible, "une marque dans le texte : un bloc par-dessus, dans l'éditeur");
                var label = block == null ? null : block.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => Equals(t.Tag, "section-label"));
                var labelText = label == null ? "" : string.Concat(label.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
                Check(labelText.Contains("Agrégat") && labelText.Contains("Habitants") && labelText.Contains("3 fiches"), "…il dit la sorte, le titre et le compte (" + labelText + ")");
                var presenter = box.FindDescendantOfType<Avalonia.Controls.Presenters.TextPresenter>();
                Check(block != null && presenter != null && block.Bounds.Width >= presenter.Bounds.Width - 2 && block.Bounds.Height >= 14 && block.Bounds.Height < 60,
                    "…sur toute la largeur du texte, haut d'une ligne (" + (block == null ? "-" : Math.Round(block.Bounds.Width) + " × " + Math.Round(block.Bounds.Height)) + ")");
                Check(block != null && block.GetVisualDescendants().OfType<Button>().Count(b => Equals(b.Tag, "section-edit") || Equals(b.Tag, "section-remove")) == 2, "…avec « Modifier » et « Supprimer »");
                Shot(view, "sections-editeur.png");

                // — Le caret ne s'arrête jamais dans la marque.
                var section = overlay.Sections[0];
                Ui.Select(box, section.Start - 1, 0);
                await Settle();
                Ui.Select(box, section.Start + 5, 0); // comme une flèche vers la droite ou le bas
                await Settle();
                Check(box.CaretIndex == section.End + 1, "en descendant, le caret saute la marque : il passe à la ligne d'après (" + box.CaretIndex + " pour " + (section.End + 1) + ")");
                Ui.Select(box, section.End - 3, 0); // comme une flèche vers la gauche ou le haut
                await Settle();
                Check(box.CaretIndex == section.Start - 1, "en remontant, il passe à la ligne d'avant (" + box.CaretIndex + " pour " + (section.Start - 1) + ")");

                // — Le miroir : le bloc, sa liste, écarter une fiche.
                view.SetMirrorForTutorial(true);
                for (var i = 0; i < 3; i++) await Settle();
                Func<Border> card = delegate { return view.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => Equals(b.Tag, "section-card")); };
                Func<List<string>> listed = delegate
                {
                    var found = card();
                    return found == null ? new List<string>() : found.GetVisualDescendants().OfType<DockPanel>().Where(p => Equals(p.Tag, "section-entry"))
                        .Select(p => p.Children.OfType<TextBlock>().Skip(1).First().Text).ToList();
                };
                Check(card() != null && string.Join(",", listed()) == "Alba,Bren,Dune", "miroir : le bloc liste les fiches trouvées, nom seul compris (" + string.Join(",", listed()) + ")");
                Shot(view, "sections-miroir.png");
                var drop = card() == null ? null : card().GetVisualDescendants().OfType<Button>().Where(b => Equals(b.Tag, "section-drop")).Skip(2).FirstOrDefault();
                if (drop != null) drop.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for (var i = 0; i < 3; i++) await Settle();
                Check(string.Join(",", listed()) == "Alba,Bren" && Aggregate.From(SheetSections.Find(box.Text)[0]).Excluded.Contains(dune.Id), "écarter « Dune » (l'homonyme) : elle sort de la liste, la marque s'en souvient");
                Check(manis.Document.ToPlainText() == box.Text && box.Text.Contains("La suite du texte."), "…la fiche est modifiée d'autant, le reste du texte intact");

                // — Modifier : la fenêtre rend l'agrégat réglé.
                AggregateDialog.AnswerForProbe = delegate(Aggregate current)
                {
                    current.Title = "Résidents";
                    current.Added.Add(hod.Id);
                    return current;
                };
                var edit = card().GetVisualDescendants().OfType<Button>().First(b => Equals(b.Tag, "section-edit"));
                edit.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for (var i = 0; i < 3; i++) await Settle();
                Check(string.Join(",", listed()) == "Alba,Bren,Hod" && box.Text.Contains("titre=Résidents"), "« Modifier » : le titre change, la fiche ajoutée à la main entre (" + string.Join(",", listed()) + ")");
                AggregateDialog.AnswerForProbe = null;

                // — La fenêtre elle-même.
                var dialog = AggregateDialog.BuildForProbe(window, project, manis, Aggregate.From(SheetSections.Find(box.Text)[0]));
                dialog.Show();
                for (var i = 0; i < 3; i++) await Settle();
                var rows = dialog.GetVisualDescendants().OfType<CheckBox>().Where(c => Equals(c.Tag, "aggregate-entry")).ToList();
                Check(rows.Count == 4 && rows.Count(r => r.IsChecked == true) == 3, "la fenêtre montre les quatre fiches, l'écartée décochée (" + rows.Count + " lignes, " + rows.Count(r => r.IsChecked == true) + " cochées)");
                var fieldBox = dialog.GetVisualDescendants().OfType<ComboBox>().First(c => Equals(c.Tag, "aggregate-field"));
                Check(fieldBox.SelectedItem is ComboBoxItem && Equals(((ComboBoxItem)fieldBox.SelectedItem).Content, "Lieu de résidence"), "…le champ visé y est choisi par son nom");
                var away = rows.FirstOrDefault(r => r.IsChecked != true);
                if (away != null) away.IsChecked = true;
                for (var i = 0; i < 3; i++) await Settle();
                var result = dialog.ResultForProbe();
                Check(result.Excluded.Count == 0 && result.Title == "Résidents" && result.Added.Count == 1, "recocher l'écartée la rappelle ; le reste est gardé");
                await Settle();
                Shot(dialog, "sections-fenetre.png");
                dialog.Close();
                await Settle();

                // — Un nouvel agrégat par le bouton de la barre ; puis effacer un bloc d'un Retour arrière.
                AggregateDialog.AnswerForProbe = delegate(Aggregate current) { return new Aggregate { Title = "Second", CategoryId = characters.Id }; };
                Ui.Select(box, box.Text.Length, 0);
                view.InsertAggregate();
                for (var i = 0; i < 3; i++) await Settle();
                AggregateDialog.AnswerForProbe = null;
                var two = SheetSections.Find(box.Text);
                Check(two.Count == 2 && SheetSections.AloneOnLine(box.Text, two[1]) && overlay.Sections.Count == 2 && overlay.BlockForProbe(1) != null, "le bouton de la barre pose un second agrégat, sur une ligne à lui, avec son bloc");
                Ui.Select(box, two[1].End, 0);
                box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Back, Source = box });
                for (var i = 0; i < 3; i++) await Settle();
                Check(SheetSections.Find(box.Text).Count == 1 && !box.Text.Contains("{{agregat|titre=Second") && box.Text.IndexOf("}}}", StringComparison.Ordinal) < 0, "Retour arrière après un bloc : il part d'un coup, jamais une marque rongée");

                // — Supprimer, par le bloc de l'éditeur.
                var remove = overlay.BlockForProbe(0).GetVisualDescendants().OfType<Button>().First(b => Equals(b.Tag, "section-remove"));
                remove.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                for (var i = 0; i < 3; i++) await Settle();
                Check(SheetSections.Find(box.Text).Count == 0 && overlay.Sections.Count == 0 && card() == null && box.Text.StartsWith("# Mànis\n\nLa ville blanche.\nLa suite du texte."),
                    "« Supprimer » : la marque et sa ligne partent, le bloc aussi — dans l'éditeur comme au miroir");

                // — Le rendu wiki lit la liste dépliée.
                manis.Document = TextDocument.FromPlainText("Texte.\n" + aggregate.Markup());
                var wiki = SheetWiki.Build(manis, project.TemplateOf(manis), project, manis.Document.ToPlainText(), true, null, null, null);
                var host = new Window { Width = 500, Height = 600, Content = wiki, ShowInTaskbar = false };
                host.Show();
                await Settle();
                var wikiText = string.Join(" ", wiki.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Inlines != null && t.Inlines.Count > 0 ? string.Concat(t.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : t.Text));
                Check(wikiText.Contains("Habitants") && wikiText.Contains("Alba") && wikiText.Contains("Bren") && !wikiText.Contains("{{"), "le rendu wiki montre le titre et la liste, jamais la marque");
                host.Close();

                // — Une fiche qui RESTE affichée suit un lien posé ailleurs (24/12).
                view.LoadItem(manis, project.TemplateOf(manis));
                view.SelectTabForTutorial("Texte libre");
                for (var i = 0; i < 3; i++) await Settle();
                Func<string> blockText = delegate
                {
                    var shown = view.SectionOverlayForProbe.BlockForProbe(0);
                    var text = shown == null ? null : shown.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => Equals(t.Tag, "section-label"));
                    return text == null ? "" : string.Concat(text.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
                };
                var countBefore = blockText();
                hod.FieldValues[home.Id] = "[[Mànis]]";
                project.ForgetIndex();
                view.RefreshSections();
                for (var i = 0; i < 2; i++) await Settle();
                Check(view.HasSections && countBefore.Contains("3 fiches") && blockText().Contains("4 fiches"), "un lien posé dans une autre fiche : l'agrégat resté à l'écran se recompte (« " + countBefore + " » → « " + blockText() + " »)");

                // — La recherche du projet ne lit pas la marque d'un agrégat (24/12).
                var hits = ProjectSearch.Run(ProjectSearch.Collect(project, SearchScope.Project, null, SearchKind.All, false), SearchQuery.Create("agregat", false, false, true, false), 50, TimeSpan.FromSeconds(3), System.Threading.CancellationToken.None);
                var texts = ProjectSearch.Run(ProjectSearch.Collect(project, SearchScope.Project, null, SearchKind.All, false), SearchQuery.Create("Texte", false, false, true, false), 50, TimeSpan.FromSeconds(3), System.Threading.CancellationToken.None);
                Check(hits.Total == 0 && texts.Total >= 1, "la recherche du projet ignore la marque de l'agrégat (" + hits.Total + ") et trouve toujours le texte autour (" + texts.Total + ")");

                // — Un lien de date dans un champ d'une ligne se lit comme un lien (24/12).
                alba.FieldValues[home.Id] = "né le [[date:Chronique@E5.878|12 Mars 878]] à [[Mànis]]";
                string followed = null;
                view.LinkClicked += delegate(string target) { followed = target; };
                view.LoadItem(alba, project.TemplateOf(alba));
                var tabs = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(view).OfType<TabControl>().FirstOrDefault();
                if (tabs != null) tabs.SelectedIndex = 0; // l'onglet des champs
                for (var i = 0; i < 3; i++) await Settle();
                var face = view.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(p => Equals(p.Tag, "field-link-face") && p.IsEffectivelyVisible);
                var faceText = face == null ? "" : string.Concat(face.Children.OfType<TextBlock>().Select(t => t.Text));
                Check(face != null && faceText == "né le 12 Mars 878 à Mànis", "un lien de date dans un champ : la zone montre « 12 Mars 878 », plus la notation brute (" + faceText + ")");
                var chip = face == null ? null : face.Children.OfType<TextBlock>().FirstOrDefault(t => Equals(t.Tag, "field-link"));
                Check(chip != null && chip.Foreground == Chrome.Time && alba.FieldValues[home.Id].Contains("[[date:Chronique@E5.878|12 Mars 878]]"), "…à la teinte du temps, et la valeur du champ n'est pas réécrite");
                var linkBox = face == null ? null : ((Grid)face.Parent.Parent).Children.OfType<TextBox>().FirstOrDefault();
                if (linkBox != null) linkBox.Focus();
                for (var i = 0; i < 2; i++) await Settle();
                Check(linkBox != null && linkBox.IsFocused && !face.IsEffectivelyVisible && linkBox.Text.StartsWith("né le [[date:"), "…la zone qui prend le clavier rend la notation, pour la modifier");
                GC.KeepAlive(followed);
                GC.KeepAlive(alba);
            }
            catch (Exception error) { Check(false, "sonde des sections : " + error); }
            finally
            {
                AggregateDialog.AnswerForProbe = null;
                if (window != null) window.Close();
            }
        }
    }
}
