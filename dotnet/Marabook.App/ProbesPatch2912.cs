using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>SONDE DU LOT DU 29/12/2026 (2.1.0, Rémi) : la place d'un écrit
    /// changée dans « Chapitrage &amp; Pagination » sans plantage ; le ruban à
    /// onglets des gabarits et les masquages des pages vides ; les Tailles en
    /// tête de Statistiques ; le calculateur d'impression de « Gabarits &amp;
    /// Format ». MARABOOK_PROBE_ONLY=retouches2912 la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbePatch2912(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- place d'un écrit sans plantage, ruban des gabarits, pages vides, Tailles en Statistiques, calculateur d'impression (2.1.0, 29/12)");
            var added = new List<BinderItem>();
            var skinBefore = AppSettings.Skin;
            ChapteringDialog dialog = null;
            try
            {
                shell.HideVeilForProbe();
                AppSettings.Skin = "modern";
                shell.ApplyAppearanceForProbe();
                var writings = project.Category(Project.KeyWritings);
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre (sonde du 29/12)", Book = new BookInfo() };
                book.Parent = writings; writings.Children.Add(book); added.Add(book);
                var dedication = new BinderItem { Kind = ItemKind.Text, Title = "Dédicace (sonde)", Document = TextDocument.FromPlainText("À qui de droit."), Page = book.Book.Template.Clone() };
                Chaptering.Paratext(ExtraPages.SectionFront).ApplyTo(dedication);
                dedication.Parent = book; book.Children.Add(dedication);
                var texts = new List<BinderItem>();
                for (var i = 1; i <= 3; i++)
                {
                    var text = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre " + i + " (sonde)", Document = TextDocument.FromPlainText("Texte du chapitre " + i + "."), Page = book.Book.Template.Clone() };
                    text.Parent = book; book.Children.Add(text); texts.Add(text);
                }
                var gabarit = new BinderItem { Kind = ItemKind.PageTemplate, Title = "Roman (sonde)" };
                gabarit.Parent = book; book.Children.Add(gabarit);
                texts[0].PageTemplateId = gabarit.Id;
                shell.Binder.Rebuild();
                shell.Binder.ExpandForProbe(book.Id);
                await Settle();

                // ================================================== la place d'un écrit (plantage du 28/12)
                dialog = ChapteringDialog.OpenForTutorial(shell, new List<BinderItem> { dedication });
                for (var i = 0; i < 2; i++) await Settle();
                var place = dialog.PlaceForProbe;
                Check(place.ItemCount == 4 && (string)place.SelectedItem == "Liminaire — avant le corps du texte", "Chapitrage : une liminaire, sa place parmi quatre");
                string failure = null;
                try
                {
                    place.IsDropDownOpen = true;
                    await Settle();
                    place.SelectedIndex = 2; // « Page de fin » : le geste qui plantait
                    await Settle();
                    place.IsDropDownOpen = false;
                    await Settle();
                }
                catch (Exception error) { failure = error.GetType().Name + " : " + error.Message; }
                Check(failure == null, "une liminaire passe en page de fin sans erreur" + (failure == null ? "" : " (" + failure + ")"));
                Check(dialog.ResultForProbe(dedication).Place == ExtraPages.SectionBack && place.ItemCount == 4 && (string)place.SelectedItem == "Page de fin — après le corps du texte",
                    "…sa place en attente est « Page de fin », la liste garde ses quatre lignes");
                failure = null;
                try
                {
                    for (var index = 0; index < 4; index++) { place.SelectedIndex = index; await Settle(); }
                    place.SelectedIndex = 3;
                    await Settle();
                }
                catch (Exception error) { failure = error.GetType().Name + " : " + error.Message; }
                Check(failure == null && dialog.ResultForProbe(dedication).Place == ExtraPages.SectionAnnex, "les quatre places tour à tour, puis « Annexe » : rien ne casse" + (failure == null ? "" : " (" + failure + ")"));
                // Plusieurs écrits de places différentes : « (inchangé) », puis une place pour tous.
                dialog.SelectForProbe(dedication, texts[0]);
                await Settle();
                Check(place.ItemCount == 5 && (string)place.SelectedItem == "(inchangé)", "deux écrits de places différentes : « (inchangé) » en tête");
                failure = null;
                try { place.SelectedIndex = 3; for (var i = 0; i < 2; i++) await Settle(); } // « Page de fin », la ligne « (inchangé) » comptée
                catch (Exception error) { failure = error.GetType().Name + " : " + error.Message; }
                Check(failure == null && dialog.ResultForProbe(dedication).Place == ExtraPages.SectionBack && dialog.ResultForProbe(texts[0]).Place == ExtraPages.SectionBack,
                    "une place choisie pour les deux : posée chez les deux, sans erreur" + (failure == null ? "" : " (" + failure + ")"));
                Check(place.ItemCount == 4 && (string)place.SelectedItem == "Page de fin — après le corps du texte", "…et « (inchangé) » s'en va, la place choisie reste montrée (" + place.ItemCount + ", " + place.SelectedItem + ")");
                dialog.Close();
                dialog = null;
                await Settle();

                // ================================================== le ruban des gabarits
                shell.Binder.SelectItem(gabarit.Id);
                for (var i = 0; i < 3; i++) await Settle();
                var view = shell.TemplateViewForProbe;
                var ribbon = view.RibbonForProbe;
                var heads = ribbon == null ? new List<string>() : ribbon.Items.OfType<TabItem>().Select(delegate(TabItem tab) { return tab.Header as string; }).ToList();
                Check(view.IsVisible && ribbon != null && ribbon.Classes.Contains("ribbon") && string.Join(", ", heads.ToArray()) == "Texte, Variables, Position, Pages, Gabarit",
                    "le gabarit porte un ruban à onglets, celui de l'éditeur : " + string.Join(", ", heads.ToArray()));
                Check(view.GetVisualDescendants().OfType<Control>().Any(delegate(Control c) { return "template-mode-preview".Equals(c.Tag); }), "« Modifier » / « Aperçu » sont à droite des onglets");
                Check(view.FontPickerForProbe != null && view.ZoneForProbe(true, false) != null, "l'onglet « Texte » porte la police ; les zones sont là");
                Shot(view, "gabarit-ruban-texte.png");
                ribbon.SelectedIndex = 3;
                for (var i = 0; i < 2; i++) await Settle();
                var emptyHeader = view.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(delegate(CheckBox b) { return "template-empty-header".Equals(b.Tag); });
                var emptyFooter = view.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(delegate(CheckBox b) { return "template-empty-footer".Equals(b.Tag); });
                var firstHeader = view.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(delegate(CheckBox b) { return "template-hide-header".Equals(b.Tag); });
                Check(emptyHeader != null && emptyFooter != null && firstHeader != null && emptyHeader.IsChecked != true && emptyFooter.IsChecked != true,
                    "onglet « Pages » : première page, et pages vides — « Sans en-tête », « Sans folio », décochées");
                Shot(view, "gabarit-ruban-pages.png");
                var historyBefore = shell.HistoryCountForProbe;
                if (emptyFooter != null) { emptyFooter.IsChecked = true; emptyFooter.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); }
                await Settle();
                Check(gabarit.FooterHideEmpty && !gabarit.HeaderHideEmpty && shell.HistoryCountForProbe == historyBefore + 1, "« Sans folio » coché : dans le gabarit, une étape de l'historique");
                Check(shell.UndoForProbe() && !gabarit.FooterHideEmpty, "…qu'un Ctrl+Z défait");
                await Settle();
                Check(view.RibbonForProbe != null && view.RibbonForProbe.SelectedIndex == 3, "la vue refaite reste sur l'onglet « Pages »");
                shell.RedoForProbe();
                await Settle();
                Check(gabarit.FooterHideEmpty, "Ctrl+Y le rend");
                view.RibbonForProbe.SelectedIndex = 0;
                await Settle();

                // — Une page vide composée avec les vraies polices.
                var document = new TextDocument();
                var first = new TextParagraph(); first.Runs.Add(new TextRun { Text = "Du texte." }); document.Paragraphs.Add(first);
                var blank = new TextParagraph { PageBreakBefore = true }; blank.Runs.Add(new TextRun { Text = "  " }); document.Paragraphs.Add(blank);
                document.Paragraphs.Add(new TextParagraph());
                var last = new TextParagraph { PageBreakBefore = true }; last.Runs.Add(new TextRun { Text = "La suite." }); document.Paragraphs.Add(last);
                var engine = new Marabook.Print.CompositionEngine(document, project.Styles, book.Book.Template, project, true, new AvaloniaFontEngine());
                engine.ComposeAll();
                var composition = engine.Current;
                Check(composition.Pages.Count == 3 && !composition.IsEmptyPage(0) && composition.IsEmptyPage(1) && !composition.IsEmptyPage(2),
                    "composée aux vraies polices : la page d'espaces et de lignes vides est vide, pas ses voisines (" + composition.Pages.Count + " pages)");

                // — Le PDF : sur la page vide, l'en-tête et / ou le folio se taisent ; ailleurs, rien ne change.
                var pdfSizes = new List<int>();
                foreach (var flags in new[] { new[] { false, false }, new[] { true, false }, new[] { false, true }, new[] { true, true } })
                {
                    var decorated = new Marabook.Print.CompositionEngine(document, project.Styles, book.Book.Template, project, true, new AvaloniaFontEngine());
                    decorated.DefaultDecor = new PageDecor
                    {
                        Title = "Chapitre",
                        HeaderRecto = new HeaderFooter { Text = "{titre}" }, HeaderVerso = new HeaderFooter { Text = "{titre}" },
                        FooterRecto = new HeaderFooter { Text = "— {page} —" }, FooterVerso = new HeaderFooter { Text = "— {page} —" },
                        HeaderHideEmpty = flags[0], FooterHideEmpty = flags[1]
                    };
                    decorated.ComposeAll();
                    var bytes = Marabook.Print.PdfWriter.Build(new[] { new Marabook.Print.PdfPart { Composition = decorated.Current } }, new Marabook.Print.PdfExportOptions());
                    // Le contenu de la page vide (la deuxième) : son flux, mesuré.
                    var text = System.Text.Encoding.GetEncoding(28591).GetString(bytes);
                    var lengths = System.Text.RegularExpressions.Regex.Matches(text, @"/Filter /FlateDecode /Length (\d+) >>\s+stream");
                    pdfSizes.Add(lengths.Count >= 2 ? int.Parse(lengths[1].Groups[1].Value) : -1);
                }
                Check(pdfSizes[0] > 0 && pdfSizes[1] < pdfSizes[0] && pdfSizes[2] < pdfSizes[0] && pdfSizes[3] < pdfSizes[1] && pdfSizes[3] < pdfSizes[2],
                    "PDF, page vide : « sans en-tête » retire l'en-tête, « sans folio » le pied, les deux ensemble tout le décor (flux de " + string.Join(" / ", pdfSizes.Select(delegate(int n) { return n.ToString(); }).ToArray()) + " octets)");

                // ================================================== les Tailles, en tête de Statistiques
                shell.Binder.SelectItem(book.Id);
                for (var i = 0; i < 3; i++) await Settle();
                var bookView = shell.BookViewForProbe;
                bookView.SelectTabForTutorial("Statistiques");
                for (var i = 0; i < 2; i++) await Settle();
                var stats = bookView.StatsForProbe;
                var sizes = stats.GetLogicalDescendants().OfType<Grid>().FirstOrDefault(delegate(Grid g) { return "stats-sizes".Equals(g.Tag); });
                var labels = sizes == null ? new List<string>() : sizes.Children.OfType<TextBlock>().Where(delegate(TextBlock b) { return "size-label".Equals(b.Tag); }).Select(delegate(TextBlock b) { return b.Text; }).ToList();
                Check(sizes != null && labels.Count == 3 && labels[0].StartsWith("Récit") && labels[2] == "Livre entier", "Statistiques : les Tailles — récit, hors récit, livre entier (" + string.Join(" | ", labels.ToArray()) + ")");
                Check(sizes != null && stats.Children.IndexOf(sizes) == 1, "…tout en haut de l'onglet, sous leur titre");
                Shot(stats, "statistiques-tailles.png");
                bookView.SelectTabForTutorial("Publication");
                for (var i = 0; i < 2; i++) await Settle();
                var publication = bookView.PublicationForProbe;
                Check(!publication.GetLogicalDescendants().OfType<TextBlock>().Any(delegate(TextBlock b) { return "size-label".Equals(b.Tag) || b.Text == "Tailles"; }) && publication.RowsForProbe() > 0,
                    "Publication : la check-list seule, plus de Tailles");

                // ================================================== le calculateur d'impression
                bookView.SelectTabForTutorial("Gabarits & Format");
                for (var i = 0; i < 3; i++) await Settle();
                var calculator = bookView.CalculatorForProbe;
                Check(calculator != null && calculator.IsEffectivelyVisible && AstrolabeUi.CountTools(calculator) == 1, "Gabarits & Format : le calculateur d'impression, cerclé du bleu des outils");
                var total = shell.BookViewForProbe.PageCounter == null ? -1 : BookFlow.Analyse(book, shell.BookViewForProbe.PageCounter).Total;
                Check(total > 0 && calculator.PagesForProbe.Text == total.ToString(), "il reprend le nombre de pages du livre composé (" + calculator.PagesForProbe.Text + " pour " + total + ")");
                calculator.PagesForProbe.Text = "96";
                calculator.PaperForProbe.SelectedIndex = 5; // couché satin 115 g, main 0,85 : l'exemple de Coollibri
                calculator.BindingForProbe.SelectedIndex = 0;
                await Settle();
                await Task.Delay(30); // TextChanged part au tour de boucle suivant
                await Settle();
                var result = calculator.ResultForProbe;
                Check(result != null && Math.Abs(result.BlockMm - 4.692) < 1e-6 && calculator.SpineForProbe.StartsWith("Tranche ≈ ") && calculator.SpineForProbe.EndsWith(" mm"),
                    "96 pages en couché 115 g, dos carré collé : bloc de 4,692 mm — « " + calculator.SpineForProbe + " »");
                Check(calculator.PaperForProbe.SelectedIndex == 5 && calculator.GramsForProbe.Text == "115" && calculator.DetailsForProbe.Contains("Couverture à plat") && calculator.DetailsForProbe.Contains("Poids"), "le papier choisi remplit grammage et main ; le détail dit la couverture à plat et le poids");
                Shot(calculator, "calculateur-impression.png");
                calculator.BulkForProbe.Text = "1,8";
                await Settle();
                Check(calculator.PaperForProbe.SelectedIndex == PrintEstimate.Papers.Length - 1 && calculator.ResultForProbe != null && Math.Abs(calculator.ResultForProbe.SheetMm - 0.207) < 1e-6,
                    "une main tapée (1,8) : le papier passe à « Personnalisé… », le calcul suit");
                calculator.PagesForProbe.Text = "30";
                calculator.BindingForProbe.SelectedIndex = 3; // agrafé
                await Settle();
                Check(calculator.ResultForProbe != null && calculator.ResultForProbe.Pages == 32 && calculator.SpineForProbe.StartsWith("Épaisseur ≈ "), "agrafé, 30 pages : arrondi à 32, pas de tranche à imprimer — « " + calculator.SpineForProbe + " »");
                calculator.PagesForProbe.Text = "abc";
                await Settle();
                await Task.Delay(30);
                Check(calculator.ResultForProbe == null && calculator.SpineForProbe == "Tranche : —", "un nombre de pages illisible : pas de calcul, pas d'erreur");
                calculator.BindingForProbe.SelectedIndex = 0;
                calculator.PaperForProbe.SelectedIndex = 0;
                var fromBook = calculator.GetLogicalDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "print-pages-from-book".Equals(b.Tag); });
                await Task.Delay(30);
                await Settle();
                if (fromBook != null) fromBook.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Settle();
                await Task.Delay(30);
                await Settle();
                // Revenir sur l'onglet ne perd pas le nombre repris, ni ne le prend pour une frappe.
                bookView.SelectTabForTutorial("Textes");
                await Settle();
                bookView.SelectTabForTutorial("Gabarits & Format");
                for (var i = 0; i < 2; i++) await Settle();
                Check(calculator.PaperForProbe.SelectedIndex == 0 && calculator.PagesForProbe.Text == total.ToString() && calculator.WarningsForProbe > 0, "« reprendre du livre » rend ses " + total + " pages — trop peu pour un dos carré collé : le calculateur le dit");
                var templatesBoard = bookView.GetVisualDescendants().OfType<CorkboardView>().FirstOrDefault(delegate(CorkboardView c) { return c.IsEffectivelyVisible && !c.BookTexts; });
                Check(templatesBoard != null && templatesBoard.Bounds.Height >= 300, "le tableau des gabarits reste sous le calculateur (" + (templatesBoard == null ? "-" : templatesBoard.Bounds.Height.ToString("0")) + " px)");
                Shot(bookView, "gabarits-format.png");
                bookView.SelectTabForTutorial("Textes");
                await Settle();
            }
            catch (Exception error)
            {
                Check(false, "la sonde du lot du 29/12 est allée au bout (" + error.GetType().Name + " : " + error.Message + ")");
            }
            finally
            {
                if (dialog != null) dialog.Close();
                AppSettings.Skin = skinBefore;
                shell.ApplyAppearanceForProbe();
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                var first = project.Category(Project.KeyWritings).Children.FirstOrDefault(delegate(BinderItem each) { return each.Kind == ItemKind.Text; });
                if (first != null) shell.Binder.SelectItem(first.Id);
                await Settle();
            }
        }
    }
}
