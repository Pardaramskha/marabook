using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C123 — le contrôle avant impression (2.2.0, lot 9, Print/PrintCheck.cs) : chaque contrôle a un
    /// livre d'essai qui le déclenche et un qui ne le déclenche pas ; une information qui manque donne « non
    /// vérifié » ; un point écarté le reste, pour ce livre, jusque dans le .plot. Textes inventés.</summary>
    public static class PrintCheckTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C123 — contrôle avant impression (2.2.0)");
            LoneTitle(t);
            EmptyPage(t);
            SplitWord(t);
            Folio(t);
            Legal(t);
            Books(t);
            Dismissed(t);
        }

        private static TextParagraph Paragraph(string text, string style = "body", bool pageBreak = false)
        {
            var paragraph = new TextParagraph { StyleId = style, PageBreakBefore = pageBreak };
            paragraph.Runs.Add(new TextRun { Text = text });
            return paragraph;
        }

        private static Composition Compose(BinderItem text)
        {
            return Composer.Compose(text.Document, StyleSheet.CreateDefault(), new PageSetup(), null, new StubGlyphMetrics());
        }

        private static BinderItem Book(Project project, out BinderItem text, string isbn = "978-2-1234-5680-3")
        {
            var writings = project.Category(Project.KeyWritings);
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Les Marées lentes", Parent = writings, Book = new BookInfo { Isbn = isbn } };
            writings.Children.Add(book);
            text = Add(book, "La jetée");
            return book;
        }

        private static BinderItem Add(BinderItem book, string title)
        {
            var text = new BinderItem { Kind = ItemKind.Text, Title = title, Parent = book };
            book.Children.Add(text);
            return text;
        }

        private static List<PrintPoint> Of(List<PrintPoint> points, string kind)
        {
            return points.FindAll(delegate(PrintPoint p) { return p.Kind == kind; });
        }

        /// <summary>Le rang du paragraphe qui ferme la première page, -1 sans seconde page.</summary>
        private static int LastOfFirstPage(Composition composition)
        {
            if (composition.Pages.Count < 2 || composition.Pages[0].Lines.Count == 0) return -1;
            var lines = composition.Pages[0].Lines;
            return lines[lines.Count - 1].ParagraphIndex;
        }

        private static void LoneTitle(Harness t)
        {
            // On cherche combien de lignes de corps mènent le titre à la dernière ligne de la page.
            var text = new BinderItem { Kind = ItemKind.Text, Title = "La jetée" };
            var found = -1;
            for (var n = 5; n < 120 && found < 0; n++)
            {
                text.Document = Document(n, "Le retour des barques", false);
                if (LastOfFirstPage(Compose(text)) == n) found = n;
            }
            t.Check(found > 0, "un livre d'essai place un titre sur la dernière ligne d'une page (" + found + " lignes avant lui)");
            if (found < 0) return;
            var points = PrintCheck.ScanPages(text, Compose(text));
            t.Check(points.Count == 1 && points[0].Kind == PrintCheck.LoneTitle && points[0].Level == PrintCheck.Verify && points[0].Page == 1 && points[0].Paragraph == found,
                "le titre seul en bas de page est relevé, « À vérifier », avec sa page et son paragraphe (" + points.Count + ")");
            t.Check(points.Count == 1 && points[0].Text.Contains("Le retour des barques") && points[0].Advice.Length > 0, "le point nomme le titre et dit quoi faire");
            text.Document = Document(found - 4, "Le retour des barques", false);
            t.Equal(0, PrintCheck.ScanPages(text, Compose(text)).Count, "le même titre plus haut dans la page : rien");
            text.Document = Document(found, "Le retour des barques", true);
            t.Equal(0, Of(PrintCheck.ScanPages(text, Compose(text)), PrintCheck.LoneTitle).Count, "un saut de page voulu après le titre (page de partie) : rien");
            text.Document = Document(found, "Une ligne de corps ordinaire", false);
            text.Document.Paragraphs[found].StyleId = "body";
            t.Equal(0, PrintCheck.ScanPages(text, Compose(text)).Count, "une ligne de corps en bas de page n'est pas un titre");
        }

        private static TextDocument Document(int before, string title, bool breakAfter)
        {
            var document = new TextDocument();
            for (var i = 0; i < before; i++) document.Paragraphs.Add(Paragraph("La mer montait."));
            document.Paragraphs.Add(Paragraph(title, "title2"));
            document.Paragraphs.Add(Paragraph("Elles rentrèrent à la nuit.", "body", breakAfter));
            document.Paragraphs.Add(Paragraph("Personne ne les attendait."));
            return document;
        }

        private static void EmptyPage(Harness t)
        {
            var text = new BinderItem { Kind = ItemKind.Text, Title = "La digue" };
            text.Document = new TextDocument();
            text.Document.Paragraphs.Add(Paragraph("Le vent tomba."));
            text.Document.Paragraphs.Add(Paragraph("", "body", true));
            text.Document.Paragraphs.Add(Paragraph("La suite vint plus tard.", "body", true));
            var points = PrintCheck.ScanPages(text, Compose(text));
            t.Check(points.Count == 1 && points[0].Kind == PrintCheck.EmptyPage && points[0].Page == 2 && points[0].Level == PrintCheck.Verify, "une page vide au milieu d'un écrit est relevée, page 2 (" + points.Count + ")");
            text.Document.Paragraphs.RemoveAt(2);
            t.Equal(0, PrintCheck.ScanPages(text, Compose(text)).Count, "la page blanche qui ferme l'écrit (« Unifier ») est voulue : rien");
            text.Document.Paragraphs.RemoveAt(1);
            t.Equal(0, PrintCheck.ScanPages(text, Compose(text)).Count, "un écrit d'une page : rien");
        }

        private static void SplitWord(Harness t)
        {
            // Le compositeur évite le mot coupé d'une page à l'autre quand il le peut ; il en reste (constaté
            // ici même, veuves autorisées ou non). On cherche un tel cas.
            var text = new BinderItem { Kind = ItemKind.Text, Title = "Le chenal" };
            var found = false;
            Composition composition = null;
            for (var n = 0; n < 80 && !found; n++)
            {
                text.Document = Long(n, true);
                composition = Compose(text);
                for (var i = 0; i < composition.Pages.Count - 1 && !found; i++)
                {
                    var lines = composition.Pages[i].Lines;
                    if (lines.Count > 0 && lines[lines.Count - 1].Line.Hyphenated) found = true;
                }
            }
            if (!found)
            {
                t.Info("aucune composition d'essai ne coupe un mot en bas de page : contrôle vérifié sur une page fabriquée");
                composition = Compose(text);
                if (composition.Pages.Count > 1 && composition.Pages[0].Lines.Count > 0)
                {
                    var lines = composition.Pages[0].Lines;
                    lines[lines.Count - 1].Line.Hyphenated = true;
                    lines[lines.Count - 1].Line.EndsParagraph = false;
                    found = true;
                }
            }
            t.Check(found, "un livre d'essai coupe un mot en bas de page");
            if (!found) return;
            var points = Of(PrintCheck.ScanPages(text, composition), PrintCheck.SplitWord);
            t.Check(points.Count >= 1 && points[0].Level == PrintCheck.Verify && points[0].Advice.Contains("Passage"), "le mot coupé d'une page à l'autre est relevé, avec son passage (" + points.Count + ")");
            // Le même volume en mots courts, que rien ne coupe.
            text.Document = new TextDocument();
            for (var i = 0; i < 200; i++) text.Document.Paragraphs.Add(Paragraph("La mer est là, le vent se lève, et la nuit va, sur le sel et le sable gris du bas de la côte."));
            var plain = Compose(text);
            t.Check(plain.Pages.Count > 1 && Of(PrintCheck.ScanPages(text, plain), PrintCheck.SplitWord).Count == 0, "plusieurs pages sans mot coupé en bas de page : rien");
        }

        private static TextDocument Long(int before, bool allowWidows)
        {
            var document = new TextDocument();
            for (var i = 0; i < before; i++) document.Paragraphs.Add(Paragraph("La mer montait."));
            var words = new System.Text.StringBuilder();
            for (var i = 0; i < 900; i++) words.Append(i % 3 == 0 ? "extraordinairement " : i % 3 == 1 ? "incompréhensiblement " : "la marée redescendait ");
            var paragraph = Paragraph(words.ToString().Trim());
            paragraph.AllowWidows = allowWidows;
            document.Paragraphs.Add(paragraph);
            return document;
        }

        private static void Folio(Harness t)
        {
            var text = new BinderItem { Kind = ItemKind.Text, Title = "Page de titre", NoFolio = true };
            text.Footer = new HeaderFooter { Text = "— {page} —" };
            var point = PrintCheck.ScanFolio(text, null, 1);
            t.Check(point != null && point.Level == PrintCheck.Fault && point.Advice.Contains("pied"), "« sans folio » avec {page} dans le pied : une faute, qui nomme le pied");
            text.Footer = new HeaderFooter { Text = "{titre}" };
            t.Check(PrintCheck.ScanFolio(text, null, 1) == null, "un pied sans numéro : rien");
            text.Footer = new HeaderFooter { Text = "{page}" };
            text.NoFolio = false;
            t.Check(PrintCheck.ScanFolio(text, null, 1) == null, "un écrit qui porte son folio : rien");
            text.NoFolio = true;
            text.OffPagination = true;
            t.Check(PrintCheck.ScanFolio(text, null, 1) == null, "hors pagination : le jeton ne donne aucun numéro, rien");
        }

        private static void Legal(Harness t)
        {
            t.Check(PrintCheck.IsbnValid("978-2-1234-5680-3") == true && PrintCheck.IsbnValid("9782123456803") == true, "un ISBN-13 à la clé juste");
            t.Check(PrintCheck.IsbnValid("978-2-1234-5680-4") == false, "…à la clé fausse");
            t.Check(PrintCheck.IsbnValid("2-1234-5680-2") == true && PrintCheck.IsbnValid("2-1234-5680-X") == false, "un ISBN-10, clé juste et clé fausse");
            t.Check(PrintCheck.IsbnValid("978-2-1234") == null && PrintCheck.IsbnValid("abc") == null, "ni dix ni treize chiffres : illisible");

            var project = Project.CreateNew();
            BinderItem text;
            var book = Book(project, out text, "978-2-1234-5680-4");
            text.Document.Paragraphs.Add(Paragraph("Achevé d'imprimer sur les presses de l'Imprimerie Exemple."));
            text.Document.Paragraphs.Add(Paragraph("ISBN — 000-0-0000000-0-0"));
            var texts = new List<BinderItem> { text };
            var points = PrintCheck.ScanLegal(book, texts);
            t.Check(points.Exists(delegate(PrintPoint p) { return p.Level == PrintCheck.Fault && p.Text.Contains("clé de contrôle"); }), "un ISBN à la clé fausse : une faute");
            t.Equal(2, points.FindAll(delegate(PrintPoint p) { return p.Text.Contains("texte d'exemple"); }).Count, "deux textes d'exemple restés en place : deux fautes, qui mènent à leur paragraphe");
            t.Check(points.Exists(delegate(PrintPoint p) { return p.Key == PrintCheck.Legal + "|depot" && p.Level == PrintCheck.Verify; }), "aucune mention de dépôt légal : à vérifier");
            t.Check(!points.Exists(delegate(PrintPoint p) { return p.Key == PrintCheck.Legal + "|imprimeur"; }), "l'imprimeur est nommé : rien");

            book.Book.Isbn = "978-2-1234-5680-3";
            text.Document.Paragraphs.Clear();
            text.Document.Paragraphs.Add(Paragraph("Achevé d'imprimer par l'imprimerie Garance, à Vannes."));
            text.Document.Paragraphs.Add(Paragraph("Dépôt légal — mars 2027"));
            t.Equal(0, PrintCheck.ScanLegal(book, texts).Count, "ISBN juste, dépôt légal et imprimeur nommés : rien");

            book.Book.Isbn = "";
            text.Document.Paragraphs.Clear();
            points = PrintCheck.ScanLegal(book, texts);
            t.Check(points.Count == 2 && points.TrueForAll(delegate(PrintPoint p) { return p.Level == PrintCheck.Unverified && p.Text.Contains("non vérifié"); }),
                "sans ISBN et sans texte : « non vérifié », jamais « correct » (" + points.Count + ")");
        }

        private static void Books(Harness t)
        {
            // Un livre d'une page, sans image.
            var project = Project.CreateNew();
            BinderItem text;
            var book = Book(project, out text);
            text.Document.Paragraphs.Add(Paragraph("Dépôt légal — mars 2027. Imprimé à Vannes."));
            var points = PrintCheck.Run(book, project, Compose);
            t.Equal(0, points.Count, "un livre d'une page, sans image, en règle : aucun point");
            // Un écrit qui ne se compose pas : non vérifié.
            points = PrintCheck.Run(book, project, delegate(BinderItem item) { return null; });
            t.Check(points.Count == 1 && points[0].Kind == PrintCheck.NotComposed && points[0].Level == PrintCheck.Unverified, "un écrit qui n'a pu être mis en pages : « non vérifié »");
            points = PrintCheck.Run(book, project, delegate(BinderItem item) { throw new InvalidOperationException("essai"); });
            t.Check(points.Count == 1 && points[0].Level == PrintCheck.Unverified, "…même quand la composition plante");
            t.Equal("Faute", PrintCheck.LevelLabel(PrintCheck.Fault), "les mots de la correction : Faute");
            t.Equal("À vérifier", PrintCheck.LevelLabel(PrintCheck.Verify), "…À vérifier");
            // Un livre de 500 pages et plus : dix écrits.
            var pages = 0;
            for (var i = 0; i < 9; i++) Add(book, "Chapitre " + (i + 2));
            foreach (var chapter in book.Children)
            {
                chapter.Document.Paragraphs.Clear();
                for (var p = 0; p < 2400; p++) chapter.Document.Paragraphs.Add(Paragraph("La mer montait, lente, et le vent portait le sel jusqu'aux maisons du haut."));
            }
            var watch = Stopwatch.StartNew();
            points = PrintCheck.Run(book, project, delegate(BinderItem item) { var c = Compose(item); pages += c.Pages.Count; return c; });
            watch.Stop();
            t.Check(pages >= 500, "un livre de " + pages + " pages est contrôlé en " + watch.ElapsedMilliseconds + " ms");
            t.Check(Of(points, PrintCheck.LoneTitle).Count == 0 && Of(points, PrintCheck.EmptyPage).Count == 0 && Of(points, PrintCheck.NotComposed).Count == 0, "…sans faux point sur un texte uni");
        }

        private static void Dismissed(Harness t)
        {
            var project = Project.CreateNew();
            BinderItem text;
            var book = Book(project, out text);
            text.Document.Paragraphs.Add(Paragraph("Le vent tomba."));
            var points = PrintCheck.Run(book, project, Compose);
            t.Check(points.Count == 2, "deux points : dépôt légal et imprimeur (" + points.Count + ")");
            if (points.Count != 2) return;
            PrintCheck.Dismiss(book, points[0]);
            PrintCheck.Dismiss(book, points[0]);
            t.Check(PrintCheck.IsDismissed(book, points[0]) && !PrintCheck.IsDismissed(book, points[1]) && book.Book.PrintDismissed.Count == 1, "un point écarté l'est une fois, l'autre reste");
            var again = PrintCheck.Run(book, project, Compose);
            t.Check(PrintCheck.IsDismissed(book, again[0]), "au contrôle suivant, le point écarté est reconnu");
            var path = Path.Combine(Path.GetTempPath(), "marabook-test-controle-" + Guid.NewGuid().ToString("N") + ".plot");
            try
            {
                PlotFile.Save(project, path);
                var loaded = PlotFile.Load(path);
                var loadedBook = loaded.FindById(book.Id);
                t.Check(loadedBook != null && loadedBook.Book.PrintDismissed.Count == 1 && loadedBook.Book.PrintDismissed[0] == points[0].Key, "le point écarté le reste, pour ce livre, dans le .plot");
                PrintCheck.Restore(book, points[0]);
                PlotFile.Save(project, path);
                loaded = PlotFile.Load(path);
                t.Equal(0, loaded.FindById(book.Id).Book.PrintDismissed.Count, "rétabli, il n'est plus écrit (clé facultative)");
            }
            finally { try { File.Delete(path); } catch (Exception) { } }
        }
    }
}
