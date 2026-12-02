using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Marabook.Print;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C96 — LE CHAPITRAGE (02/12/2026), qui remplace la « page extra » :
    /// six réglages à part sur un écrit de livre (pagination, folio, chapitre,
    /// table des matières, récit, graphiques) et sa place. Ici : les jeux
    /// d'office et leur description, ce que chaque réglage change (chapitres,
    /// récit, table des matières, folios, graphique), l'aller-retour du .plot,
    /// et la CONVERSION d'une page extra d'avant — qui doit se comporter
    /// exactement comme avant.</summary>
    public static class ChapteringTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C96 — le chapitrage, qui remplace la page extra (02/12)");

            // ---- un chapitre ordinaire : tout est faux, tout compte
            var plain = new BinderItem { Kind = ItemKind.Text, Title = "Un" };
            t.Check(plain.IsStory && plain.IsChapter && plain.InToc && plain.ShowsFolio, "d'office, un écrit est un chapitre : récit, table des matières, folio");
            t.Check(Chaptering.Of(plain).Equals(Chaptering.Chapter()), "…ses réglages sont ceux du modèle « Chapitre »");
            t.Equal("Chapitre", Chaptering.Of(plain).PresetName(), "…que la fenêtre nomme");

            // ---- les modèles
            var interlude = new BinderItem { Kind = ItemKind.Text, Title = "Interlude" };
            Chaptering.Interlude().ApplyTo(interlude);
            t.Check(interlude.IsStory && !interlude.IsChapter && interlude.InToc && interlude.ShowsFolio, "un intertexte : du récit, listé, folioté — mais pas un chapitre");
            var divider = new BinderItem { Kind = ItemKind.Text, Title = "Première partie" };
            Chaptering.Divider().ApplyTo(divider);
            t.Check(!divider.IsStory && !divider.IsChapter && divider.InToc && !divider.ShowsFolio && !divider.OffPagination && divider.OffCharts && divider.ExtraSection == null,
                "une page de partie : dans le corps du texte, comptée sans numéro, hors récit, listée dans la table");
            var title = new BinderItem { Kind = ItemKind.Text, Title = "Titre" };
            Chaptering.Paratext(ExtraPages.SectionBack).ApplyTo(title);
            t.Check(!title.IsStory && !title.InToc && !title.ShowsFolio && title.ExtraSection == ExtraPages.SectionBack, "une page hors récit garde la place qu'on lui donne");
            t.Equal("Page hors récit", Chaptering.Of(title).PresetName(), "…et se reconnaît");
            var custom = Chaptering.Interlude();
            custom.OffToc = true;
            t.Check(custom.PresetName() == null, "des réglages faits main ne portent pas de nom de modèle");
            t.Check(!custom.Equals(Chaptering.Interlude()) && custom.Clone().Equals(custom), "égalité et copie des réglages");

            // ---- l'ancienne page extra, à l'identique
            var legacy = Chaptering.Legacy(null);
            t.Check(!legacy.OffPagination && legacy.NoFolio && legacy.NotChapter && legacy.OffToc && legacy.OffStory && !legacy.OffCharts && legacy.Place == ExtraPages.SectionFront,
                "l'ancienne page extra : comptée dans la pagination, sans folio, hors chapitres, hors table, hors récit, tracée au graphique — liminaire faute de section");
            t.Check(Chaptering.DefaultsFor(ExtraPages.KindThanks).Equals(Chaptering.Legacy(ExtraPages.SectionBack)), "une page créée par le menu reporte ces réglages, à la place de sa sorte");
            var created = ExtraPages.Create(ExtraPages.KindIndex, null, Project.CreateNew());
            t.Check(Chaptering.Of(created).Equals(Chaptering.Legacy(ExtraPages.SectionAnnex)) && created.ExtraKind == ExtraPages.KindIndex, "…ExtraPages.Create les pose, et garde la sorte");

            // ---- la description en clair
            var words = string.Join(" | ", Chaptering.Chapter().Describe().ToArray());
            t.Check(words.Contains("numérotées à la suite") && words.Contains("C'est un chapitre") && words.Contains("le liste."), "un chapitre se décrit : numéroté, chapitre, listé");
            var off = new Chaptering { OffPagination = true, OffStory = true, NotChapter = true, OffCharts = true };
            words = string.Join(" | ", off.Describe().ToArray());
            t.Check(words.Contains("hors pagination") && words.Contains("hors récit") && words.Contains("sans numéro de page") && words.Contains("graphiques"), "hors pagination, hors récit, listé sans numéro, écarté des graphiques : tout est dit");
            t.Equal(3, Chaptering.Interlude().Describe().Count, "trois phrases sans les graphiques, une de plus avec");

            // ---- un livre : liminaire, deux chapitres, un intertexte, une page de partie, une page de fin
            var project = Project.CreateNew();
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Tome", Book = new BookInfo { ChapterGoal = 3 } };
            project.Category(Project.KeyWritings).Children.Add(book);
            var front = Text("Dédicace", "Pour Léa.");
            Chaptering.Legacy(ExtraPages.SectionFront).ApplyTo(front);
            var part = Text("Première partie", "PREMIÈRE PARTIE");
            Chaptering.Divider().ApplyTo(part);
            var one = Text("Un", "Léa dort dans la maison.");
            var between = Text("Lettre", "Chère Léa, je pars.");
            Chaptering.Interlude().ApplyTo(between);
            var two = Text("Deux", "Léa part à Paris.");
            two.Status = "done";
            var back = Text("Remerciements", "Merci.");
            Chaptering.Legacy(ExtraPages.SectionBack).ApplyTo(back);
            foreach (var item in new[] { front, part, one, between, two, back }) book.Children.Add(item);
            project.RelinkParents();

            var chapters = new List<BinderItem>();
            BookProgress.Chapters(book, chapters);
            t.Equal("Un,Deux", Titles(chapters), "les chapitres : ni la lettre, ni la page de partie, ni les pages hors récit");
            var story = new List<BinderItem>();
            BookProgress.StoryTexts(book, story);
            t.Equal("Un,Lettre,Deux", Titles(story), "le récit : les chapitres ET l'intertexte");
            var progress = BookProgress.Of(book);
            t.Check(progress.Present == 2 && progress.Done == 1 && progress.Goal == 3, "l'objectif de chapitres ne compte que les chapitres (" + progress.Present + " présents, " + progress.Done + " terminé)");
            t.Equal("Un,Lettre,Deux", Titles(project.TextsIn(book)), "les totaux de mots du projet suivent le récit");
            var listed = new List<BinderItem>();
            var flow = new List<BinderItem>();
            BookFlow.Texts(book, flow);
            foreach (var item in flow) if (item.InToc) listed.Add(item);
            t.Equal("Première partie,Un,Lettre,Deux", Titles(listed), "la table des matières : ce qui veut y figurer, récit ou non, dans l'ordre des pages");
            t.Check(Chaptering.Badge(front) == "Liminaire" && Chaptering.Badge(back) == "Page de fin" && Chaptering.Badge(between) == "Hors chapitre" && Chaptering.Badge(part) == "Hors chapitre" && Chaptering.Badge(one) == null,
                "l'étiquette du tableau : la place, ou « Hors chapitre » dans le corps du texte ; rien sur un chapitre");
            t.Check(ExtraPages.SectionOf(one) == null && ExtraPages.SectionOf(part) == null && ExtraPages.SectionOf(front) == ExtraPages.SectionFront, "la place : le corps du texte n'en a pas");
            t.Equal(1, ExtraPages.InsertIndex(book, ExtraPages.SectionFront), "une liminaire neuve va après les liminaires de tête — une page de partie n'en est pas une");
            t.Check(!Outline.Counts(front) && Outline.Counts(between) && !Outline.Counts(part), "le tableau (outliner) suit le récit");

            // ---- la pagination : les pages comptées avant un écrit
            var pages = new Dictionary<string, int> { { front.Id, 1 }, { part.Id, 1 }, { one.Id, 5 }, { between.Id, 2 }, { two.Id, 4 }, { back.Id, 1 } };
            Func<BinderItem, int> pagesOf = delegate(BinderItem item) { return pages[item.Id]; };
            t.Equal(0, BookFlow.FolioOffset(book, front, pagesOf), "le premier écrit ouvre le livre");
            t.Equal(2, BookFlow.FolioOffset(book, part, pagesOf), "une page impaire avant lui : un verso blanc, il ouvre un recto");
            t.Equal(4, BookFlow.FolioOffset(book, one, pagesOf), "l'ancienne page extra COMPTE dans la pagination (elle n'a seulement pas de numéro) : le chapitre un ouvre au folio 5");
            front.OffPagination = true;
            part.OffPagination = true;
            t.Equal(0, BookFlow.FolioOffset(book, one, pagesOf), "liminaire et page de partie hors pagination : le chapitre un ouvre au folio 1");
            t.Equal(6, BookFlow.FolioOffset(book, between, pagesOf), "…la suite s'enchaîne (5 pages, un verso blanc)");
            between.OffPagination = true;
            t.Equal(6, BookFlow.FolioOffset(book, two, pagesOf), "un intertexte hors pagination : le chapitre deux reprend là où le un s'était arrêté");
            t.Equal(6, BookFlow.FolioOffset(book, between, pagesOf), "…et lui-même garde la parité de sa place (rang pair = il ouvre un recto)");
            t.Check(!front.ShowsFolio && !between.ShowsFolio, "hors pagination, pas de numéro à imprimer");
            t.Check(BookFlow.Analyse(book, pagesOf).Total == 17, "le total PHYSIQUE des pages du livre ne change pas (" + BookFlow.Analyse(book, pagesOf).Total + ")");
            t.Check(PageDecor.For(between, project).OffPagination && PageDecor.For(between, project).SuppressFolio && !PageDecor.For(two, project).SuppressFolio, "le décor des pages porte le réglage");
            t.Equal("p.  / 9", new HeaderFooter { Text = "p. {page} / {pages}" }.Expand(0, 9, "", ""), "le jeton {page} d'une page hors pagination est vide");
            front.OffPagination = false; part.OffPagination = false; between.OffPagination = false;

            // ---- le numéro IMPRIMÉ d'un livre compilé (PDF) : à part du rang physique
            var compiled = new TextDocument();
            var offDecor = new PageDecor { OffPagination = true, SuppressFolio = true };
            var onDecor = new PageDecor();
            compiled.Paragraphs.Add(Paragraph("Dédicace", offDecor, false));
            compiled.Paragraphs.Add(Paragraph("Chapitre un", onDecor, true));
            compiled.Paragraphs.Add(Paragraph("Suite du chapitre un", onDecor, true));
            compiled.Paragraphs.Add(Paragraph("Illustration", offDecor, true));
            compiled.Paragraphs.Add(Paragraph("Chapitre deux", onDecor, true));
            var engine = new CompositionEngine(compiled, StyleSheet.CreateDefault(), new PageSetup(), null, false, new StubGlyphMetrics());
            engine.ComposeAll();
            var composition = engine.Current;
            t.Equal(5, composition.Pages.Count, "cinq pages composées");
            t.Check(composition.PrintedFolioOf(0) == 0 && composition.PrintedFolioOf(1) == 1 && composition.PrintedFolioOf(2) == 2 && composition.PrintedFolioOf(3) == 0 && composition.PrintedFolioOf(4) == 3,
                "numéros imprimés : – 1 2 – 3 (" + composition.PrintedFolioOf(0) + " " + composition.PrintedFolioOf(1) + " " + composition.PrintedFolioOf(2) + " " + composition.PrintedFolioOf(3) + " " + composition.PrintedFolioOf(4) + ")");
            t.Check(composition.FolioOf(4) == 5 && composition.PrintedPages == 3, "le rang physique reste 5 (recto / verso) ; {pages} lit 3 pages comptées");
            var single = new TextDocument();
            single.Paragraphs.Add(Paragraph("Seul", null, false));
            var alone = new CompositionEngine(single, StyleSheet.CreateDefault(), new PageSetup(), null, false, new StubGlyphMetrics());
            alone.ComposeAll();
            alone.Current.FolioOffset = 6;
            t.Equal(7, alone.Current.PrintedFolioOf(0), "un écrit seul (l'éditeur) : son folio de livre, comme avant");
            alone.Current.DefaultDecor = offDecor;
            t.Equal(0, alone.Current.PrintedFolioOf(0), "…ou aucun numéro s'il est hors pagination");

            // ---- le graphique : écarté d'office
            t.Check(!BookChart.IsExcluded(book, front) && BookChart.IsExcluded(book, part), "la page de partie est écartée d'office du graphique, l'ancienne page extra y reste");
            var shown = new List<BinderItem>();
            var away = new List<BinderItem>();
            t.Check(!BookChart.Split(book, flow, shown, away) && away.Count == 1 && shown.Count == 5 && book.Book.ChartExcluded.Count == 0, "l'écart d'office ne s'écrit pas dans la liste du livre");
            t.Check(!BookChart.SetExcluded(book, part, true), "l'écarter à la main en plus ne change rien");
            t.Check(BookChart.SetExcluded(book, part, false) && !part.OffCharts && !BookChart.IsExcluded(book, part), "la remettre dans le graphique décoche son réglage");
            part.OffCharts = true;

            // ---- un gabarit s'applique désormais à tout écrit
            var template = new BinderItem { Kind = ItemKind.PageTemplate, Title = "Gabarit", HeaderRecto = new HeaderFooter { Text = "{titre}" } };
            book.Children.Add(template);
            project.RelinkParents();
            front.PageTemplateId = template.Id;
            t.Check(PageDecor.For(front, project).HeaderRecto != null && PageDecor.For(front, project).HeaderRecto.Text == "{titre}", "un gabarit s'applique à une page hors récit (l'ancienne page extra l'ignorait)");
            front.PageTemplateId = null;

            // ---- le .plot : aller-retour, puis un fichier d'AVANT le chapitrage
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c96-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                between.OffPagination = true;
                var toc = ExtraPages.Create(ExtraPages.KindToc, book, project);
                Chaptering.Chapter().ApplyTo(toc); // une table dont on a tout recoché : rien à écrire, sauf l'objet vide
                toc.ExtraSection = ExtraPages.SectionFront;
                book.Children.Insert(1, toc);
                front.PageTemplateId = template.Id; // posé sans effet du temps de la page extra
                project.RelinkParents();
                var path = Path.Combine(dir, "livre.plot");
                PlotFile.Save(project, path);
                var loaded = PlotFile.Load(path, new List<string>());
                foreach (var item in new[] { front, part, one, between, two, back, toc })
                {
                    var twin = loaded.FindById(item.Id);
                    t.Check(twin != null && Chaptering.Of(twin).Equals(Chaptering.Of(item)), "aller-retour du chapitrage de « " + item.Title + " »");
                }
                t.Check(loaded.FindById(toc.Id).IsToc && !loaded.FindById(toc.Id).OffToc, "une table des matières aux réglages décochés n'est pas reprise pour une page d'avant");
                t.Equal(template.Id, loaded.FindById(front.Id).PageTemplateId, "un gabarit posé sous le chapitrage est gardé");
                var manifest = ReadManifest(path);
                t.Check(!manifest.Contains("\"extra\"") && manifest.Contains("\"chaptering\"") && manifest.Contains("\"offPagination\""), "le fichier n'écrit plus « extra », mais « chaptering »");
                t.Check(CountOf(manifest, "\"chaptering\"") == 5, "…seulement là où un réglage est posé (et sur la table des matières) : " + CountOf(manifest, "\"chaptering\"") + " objets pour 7 écrits");

                // Le même fichier comme l'aurait écrit Marabook avant le 02/12 : « extra » à la place de l'objet.
                var old = Path.Combine(dir, "ancien.plot");
                Rewrite(path, old, delegate(string text) { return Regex.Replace(text, "\"chaptering\"\\s*:\\s*\\{[^}]*\\}", "\"extra\": true"); });
                t.Check(ReadManifest(old).Contains("\"extra\": true") && !ReadManifest(old).Contains("\"chaptering\""), "(le fichier d'avant est bien fabriqué)");
                var converted = PlotFile.Load(old, new List<string>());
                var oldBack = converted.FindById(back.Id);
                t.Check(Chaptering.Of(oldBack).Equals(Chaptering.Legacy(ExtraPages.SectionBack)), "une page extra d'avant est convertie : mêmes effets, sa section gardée");
                var oldFront = converted.FindById(front.Id);
                t.Check(Chaptering.Of(oldFront).Equals(Chaptering.Legacy(ExtraPages.SectionFront)) && !oldFront.IsStory && !oldFront.InToc && !oldFront.ShowsFolio && !oldFront.OffPagination,
                    "…hors récit, hors table, sans folio, mais comptée dans la pagination — comme avant");
                t.Check(oldFront.PageTemplateId == null, "…et le gabarit qu'elle portait sans effet lui est retiré : elle ne change pas d'allure");
                t.Check(Chaptering.Of(converted.FindById(toc.Id)).Equals(Chaptering.Legacy(ExtraPages.SectionFront)) && converted.FindById(toc.Id).IsToc, "la table des matières d'avant aussi");
                t.Check(converted.FindById(one.Id).IsChapter && converted.FindById(two.Id).IsChapter, "les chapitres restent des chapitres");
                var oldStory = new List<BinderItem>();
                BookProgress.StoryTexts(converted.FindById(book.Id), oldStory);
                t.Equal("Un,Deux", Titles(oldStory), "le récit du vieux livre : ce qui n'était pas extra");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        private static BinderItem Text(string title, string text)
        {
            return new BinderItem { Kind = ItemKind.Text, Title = title, Document = TextDocument.FromPlainText(text) };
        }

        private static TextParagraph Paragraph(string text, PageDecor decor, bool newPage)
        {
            var paragraph = new TextParagraph { StyleId = "body", PageBreakBefore = newPage, Decor = decor };
            paragraph.Runs.Add(new TextRun { Text = text });
            return paragraph;
        }

        private static string Titles(IEnumerable<BinderItem> items)
        {
            var titles = new List<string>();
            foreach (var item in items) titles.Add(item.Title);
            return string.Join(",", titles.ToArray());
        }

        private static int CountOf(string text, string needle)
        {
            var count = 0;
            for (var at = text.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        /// <summary>Tout le JSON du .plot, bout à bout (la Pile peut vivre dans plusieurs entrées).</summary>
        private static string ReadManifest(string path)
        {
            var all = new StringBuilder();
            using (var archive = new ZipArchive(new FileStream(path, FileMode.Open, FileAccess.Read), ZipArchiveMode.Read))
                foreach (var entry in archive.Entries)
                {
                    if (!entry.FullName.EndsWith(".json")) continue;
                    using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) all.Append(reader.ReadToEnd()).Append('\n');
                }
            return all.ToString();
        }

        /// <summary>Recopie un .plot en retouchant ses entrées JSON.</summary>
        private static void Rewrite(string source, string target, Func<string, string> edit)
        {
            using (var input = new ZipArchive(new FileStream(source, FileMode.Open, FileAccess.Read), ZipArchiveMode.Read))
            using (var output = new ZipArchive(new FileStream(target, FileMode.Create), ZipArchiveMode.Create))
                foreach (var entry in input.Entries)
                {
                    var copy = output.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                    if (entry.FullName.EndsWith(".json"))
                    {
                        string text;
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) text = reader.ReadToEnd();
                        using (var writer = new StreamWriter(copy.Open(), new UTF8Encoding(false))) writer.Write(edit(text));
                    }
                    else
                    {
                        using (var from = entry.Open())
                        using (var to = copy.Open()) from.CopyTo(to);
                    }
                }
        }
    }
}
