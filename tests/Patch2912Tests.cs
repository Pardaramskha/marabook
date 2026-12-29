using System;
using System.Collections.Generic;
using System.Text;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C110 — 2.1.0, le lot du 29/12/2026 (Rémi) : l'en-tête et le
    /// folio qui se taisent sur les pages VIDES d'un gabarit (une page sans
    /// texte : ni lignes vides, ni espaces, ni saut de page n'en sont) ; le
    /// calculateur d'impression (tranche, couverture à plat, poids).</summary>
    public static class Patch2912Tests
    {
        public static void Run(Harness t)
        {
            t.Suite("C110 — 2.1.0 : en-tête et folio masqués sur les pages vides, calculateur d'impression (29/12)");
            EmptyPages(t);
            Gabarit(t);
            Calculator(t);
        }

        private static TextParagraph Paragraph(string text, bool pageBreak)
        {
            var paragraph = new TextParagraph { PageBreakBefore = pageBreak };
            paragraph.Runs.Add(new TextRun { Text = text });
            return paragraph;
        }

        private static Composition Compose(PageDecor decor)
        {
            var document = new TextDocument();
            document.Paragraphs.Add(Paragraph("Chapitre un, du texte.", false));
            document.Paragraphs.Add(Paragraph("", true));      // une page de lignes vides…
            document.Paragraphs.Add(Paragraph("   ", false));  // …et d'espaces
            document.Paragraphs.Add(Paragraph("", false));
            document.Paragraphs.Add(Paragraph("La suite.", true));
            var engine = new CompositionEngine(document, StyleSheet.CreateDefault(), new PageSetup(), null, true, new StubGlyphMetrics());
            engine.DefaultDecor = decor;
            engine.ComposeAll();
            return engine.Current;
        }

        private static PageDecor Decor(bool hideHeader, bool hideFooter)
        {
            return new PageDecor
            {
                Title = "Chapitre",
                HeaderRecto = new HeaderFooter { Text = "{titre}" }, HeaderVerso = new HeaderFooter { Text = "{titre}" },
                FooterRecto = new HeaderFooter { Text = "{page}" }, FooterVerso = new HeaderFooter { Text = "{page}" },
                HeaderHideEmpty = hideHeader, FooterHideEmpty = hideFooter
            };
        }

        private static void EmptyPages(Harness t)
        {
            var composition = Compose(Decor(false, false));
            t.Equal(3, composition.Pages.Count, "trois pages : du texte, une page de lignes vides et d'espaces, du texte");
            t.Check(!composition.IsEmptyPage(0) && !composition.IsEmptyPage(2), "une page qui porte du texte n'est pas vide");
            t.Check(composition.IsEmptyPage(1), "des lignes vides, des espaces et un saut de page ne sont pas du texte : la page est vide");
            t.Check(composition.Pages[1].Lines.Count > 0, "…bien qu'elle porte des lignes (ce n'est pas un verso d'imposition)");

            // Le rendu (écran et PDF) se vérifie dans la sonde, aux vraies polices : avec les
            // métriques d'essai, un PDF ne porte aucun texte.
            var full = new TextDocument();
            full.Paragraphs.Add(Paragraph("Une seule page, pleine.", false));
            var engine = new CompositionEngine(full, StyleSheet.CreateDefault(), new PageSetup(), null, true, new StubGlyphMetrics());
            engine.ComposeAll();
            t.Check(engine.Current.Pages.Count == 1 && !engine.Current.IsEmptyPage(0), "un écrit d'une page pleine n'a pas de page vide");
            var nothing = new TextDocument();
            nothing.Paragraphs.Add(Paragraph("", false));
            engine = new CompositionEngine(nothing, StyleSheet.CreateDefault(), new PageSetup(), null, true, new StubGlyphMetrics());
            engine.ComposeAll();
            t.Check(engine.Current.IsEmptyPage(0), "un écrit sans un mot : sa page est vide");
        }

        private static void Gabarit(Harness t)
        {
            var gabarit = new BinderItem { Kind = ItemKind.PageTemplate, Title = "Roman" };
            var before = GabaritFile.Capture(gabarit);
            gabarit.HeaderHideEmpty = true;
            gabarit.FooterHideEmpty = true;
            var after = GabaritFile.Capture(gabarit);
            t.Check(before != after, "l'état d'un gabarit porte les masquages des pages vides (ils s'annulent)");
            GabaritFile.Restore(gabarit, before);
            t.Check(!gabarit.HeaderHideEmpty && !gabarit.FooterHideEmpty, "restauré : décochés");
            GabaritFile.Restore(gabarit, after);
            t.Check(gabarit.HeaderHideEmpty && gabarit.FooterHideEmpty, "…rétabli : cochés");
            var twin = GabaritFile.Duplicate(gabarit);
            t.Check(twin.HeaderHideEmpty && twin.FooterHideEmpty, "un gabarit copié les garde");
            var clone = gabarit.Duplicate(false);
            t.Check(clone.HeaderHideEmpty && clone.FooterHideEmpty, "un gabarit dupliqué dans la Pile aussi");

            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-test-" + Guid.NewGuid().ToString("N") + ".marag");
            try
            {
                GabaritFile.Export(gabarit, path);
                var read = GabaritFile.Import(path);
                t.Check(read.HeaderHideEmpty && read.FooterHideEmpty, "exporté en .marag puis importé : les masquages suivent");
            }
            finally { try { System.IO.File.Delete(path); } catch (Exception) { } }

            // Le décor d'un écrit qui porte le gabarit.
            var project = Project.CreateNew();
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre", Book = new BookInfo() };
            var writings = project.Category(Project.KeyWritings);
            book.Parent = writings; writings.Children.Add(book);
            gabarit.Parent = book; book.Children.Add(gabarit);
            var text = new BinderItem { Kind = ItemKind.Text, Title = "Un", Document = TextDocument.FromPlainText("x"), Parent = book, PageTemplateId = gabarit.Id };
            book.Children.Add(text);
            var decor = PageDecor.For(text, project);
            t.Check(decor.HeaderHideEmpty && decor.FooterHideEmpty, "le décor d'un écrit reprend les masquages de son gabarit");
            text.PageTemplateId = null;
            decor = PageDecor.For(text, project);
            t.Check(!decor.HeaderHideEmpty && !decor.FooterHideEmpty, "sans gabarit : rien n'est masqué");
        }

        private static void Calculator(Harness t)
        {
            // L'exemple de Coollibri : 96 pages en 115 g, main 0,85 → (115/1000) × 0,85 × 48.
            var glued = PrintEstimate.BindingOf(PrintEstimate.Glued);
            var result = PrintEstimate.Compute(96, 115, 0.85, glued, 300, 148, 210, 3);
            t.Check(Math.Abs(result.SheetMm - 0.09775) < 1e-9 && Math.Abs(result.BlockMm - 4.692) < 1e-9, "96 pages en 115 g, main 0,85 : un bloc de 4,692 mm (" + result.BlockMm + ")");
            t.Check(Math.Abs(result.SpineMm - (4.692 + 0.6)) < 1e-9, "la tranche ajoute les deux plats d'une couverture de 300 g : 5,292 mm (" + result.SpineMm + ")");
            t.Check(Math.Abs(result.CoverWidthMm - (2 * 148 + result.SpineMm + 6)) < 1e-9 && Math.Abs(result.CoverHeightMm - 216) < 1e-9, "couverture à plat : deux pages, la tranche, le fond perdu de chaque côté");
            t.Equal(0, result.Warnings.Count, "rien à signaler pour 96 pages en dos carré collé de plus de 5 mm");

            // Le papier compte : à grammage égal, un bouffant est plus épais.
            var offset = PrintEstimate.Compute(200, 80, 1.25, glued, 300, 148, 210, 3);
            var bulky = PrintEstimate.Compute(200, 80, 1.6, glued, 300, 148, 210, 3);
            t.Check(Math.Abs(offset.BlockMm - 10) < 1e-9 && Math.Abs(bulky.BlockMm - 12.8) < 1e-9, "200 pages en 80 g : 10 mm en offset (main 1,25), 12,8 mm en bouffant (main 1,6)");
            t.Check(bulky.WeightG > 0 && Math.Abs(offset.WeightG - bulky.WeightG) < 1.0, "…pour presque le même poids (seule la tranche de la couverture change)");
            // 100 feuilles A5 de 80 g = 248,6 g, plus la couverture.
            t.Check(offset.WeightG > 248 && offset.WeightG < 280, "200 pages A5 en 80 g : environ 270 g (" + Math.Round(offset.WeightG) + ")");

            // La reliure compte.
            var sewn = PrintEstimate.Compute(200, 80, 1.25, PrintEstimate.BindingOf(PrintEstimate.Sewn), 300, 148, 210, 3);
            t.Check(Math.Abs(sewn.SpineMm - offset.SpineMm - 1) < 1e-9, "un dos cousu collé : 1 mm de plus");
            var hard = PrintEstimate.Compute(200, 80, 1.25, PrintEstimate.BindingOf(PrintEstimate.Hard), 300, 148, 210, 3);
            t.Check(Math.Abs(hard.SpineMm - (10 + 2 * PrintEstimate.BoardMm)) < 1e-9, "un cartonné : le bloc et ses deux cartons");
            var stapled = PrintEstimate.Compute(30, 90, 1.25, PrintEstimate.BindingOf(PrintEstimate.Stapled), 250, 148, 210, 3);
            t.Check(stapled.Pages == 32 && stapled.Notes.Count == 1 && !stapled.HasSpine, "un agrafé va par cahiers de 4 pages : 30 → 32, sans dos à imprimer");
            t.Check(Math.Abs(stapled.CoverWidthMm - (2 * 148 + 6)) < 1e-9, "…sa couverture n'a pas de tranche");
            var odd = PrintEstimate.Compute(151, 90, 1.25, glued, 300, 148, 210, 0);
            t.Check(odd.Pages == 152 && odd.Sheets == 76, "un nombre impair de pages s'arrondit à la feuille : 151 → 152");

            // Les bornes.
            var thin = PrintEstimate.Compute(40, 90, 1.25, glued, 300, 148, 210, 3);
            t.Check(thin.Warnings.Count == 2, "40 pages en dos carré collé : trop peu de pages, et une tranche trop étroite pour un titre (" + thin.Warnings.Count + ")");
            var thick = PrintEstimate.Compute(900, 90, 1.25, glued, 300, 148, 210, 3);
            t.Check(thick.Warnings.Count == 1 && thick.Warnings[0].Contains("700"), "900 pages en dos carré collé : au-delà du maximum courant");
            var big = PrintEstimate.Compute(100, 90, 1.25, PrintEstimate.BindingOf(PrintEstimate.Stapled), 250, 148, 210, 3);
            t.Check(big.Warnings.Count == 1, "100 pages agrafées : trop pour une piqûre à cheval");
            var none = PrintEstimate.Compute(0, 90, 1.25, glued, 300, 148, 210, 3);
            t.Check(none.BlockMm == 0 && none.Sheets == 0, "zéro page : pas de bloc, pas d'erreur");

            t.Check(PrintEstimate.Papers[PrintEstimate.Papers.Length - 1].Custom, "le dernier papier de la liste est « Personnalisé… »");
            foreach (var paper in PrintEstimate.Papers)
                t.Check(paper.Grams >= 60 && paper.Grams <= 200 && paper.Bulk >= 0.7 && paper.Bulk <= 2.2, "papier « " + paper.Name + " » : un grammage et une main plausibles");
            t.Equal(PrintEstimate.Glued, PrintEstimate.BindingOf("inconnue").Key, "une reliure inconnue : le dos carré collé");
        }
    }
}
