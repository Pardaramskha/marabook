using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Exchange;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C108 — 2.1.0 (28/12/2026) : LA TABLE DES MATIÈRES RÉGLABLE et
    /// le dépôt ENTRE deux dossiers de la Pile. Ici : les réglages et leur
    /// aller-retour par le .plot, les lignes que la table doit porter (écrits
    /// décochés, hors pagination, parties), la page fabriquée, ce qui la
    /// sépare de la table à jour, la tabulation de conduite du compositeur
    /// (le numéro au bord droit, les points alignés d'une ligne à l'autre),
    /// l'onglet du rail, et la règle de dépôt.</summary>
    public static class TocTests
    {
        private const double PxPerMm = 96.0 / 25.4;

        public static void Run(Harness t)
        {
            t.Suite("C108 — 2.1.0 : la table des matières réglable, le dépôt entre deux dossiers (28/12)");
            Settings(t);
            Lines(t);
            Leaders(t);
            Rail(t);
            Drop(t);
        }

        private static BinderItem Text(string title, string body = "Un texte.")
        {
            return new BinderItem { Kind = ItemKind.Text, Title = title, Document = TextDocument.FromPlainText(body) };
        }

        // ------------------------------------------------------------ réglages

        private static void Settings(Harness t)
        {
            var settings = new TocSettings();
            t.Check(settings.IsDefault && settings.Auto && settings.Bold && settings.Leader == TocSettings.LeaderDots && settings.Title == "Table des matières",
                "d'office : points de conduite, titres en gras, mise à jour automatique");
            t.Check(settings.ShowsFolios && TocSettings.LeaderPattern(TocSettings.LeaderDots) == ". " && TocSettings.LeaderPattern(TocSettings.LeaderNone) == ""
                && TocSettings.LeaderPattern(TocSettings.LeaderInline) == null && TocSettings.LeaderPattern(TocSettings.LeaderNoFolio) == null,
                "les signes : un motif répété, un blanc, ou pas de tabulation du tout");
            foreach (var leader in TocSettings.Leaders)
                t.Check(TocSettings.LeaderName(leader).Length > 0, "le signe « " + leader + " » a un nom");
            settings.Leader = "n'importe quoi";
            settings.Size = 500;
            settings.Gap = -4;
            settings.Font = "  ";
            settings.Clamp();
            t.Check(settings.Leader == TocSettings.LeaderDots && settings.Size == 48 && settings.Gap == 0 && settings.Font == null, "des valeurs intenables sont ramenées dans les bornes");
            var copy = settings.Clone();
            copy.ShowParts = true;
            t.Check(copy.Signature() != settings.Signature() && !copy.IsDefault, "l'empreinte suit chaque réglage");

            // L'aller-retour par le .plot (v49).
            var project = Project.CreateNew();
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Tome", Book = new BookInfo() };
            project.Category(Project.KeyWritings).Children.Add(book);
            var toc = ExtraPages.Create(ExtraPages.KindToc, book, project);
            var plain = ExtraPages.Create(ExtraPages.KindToc, book, project);
            book.Children.Add(toc);
            book.Children.Add(plain);
            book.Children.Add(Text("Un"));
            project.RelinkParents();
            t.Check(toc.Toc != null && toc.Toc.IsDefault && ExtraPages.IsTocPage(toc) && !ExtraPages.IsTocPage(book.Children[2]), "une table neuve porte ses réglages, au défaut");
            toc.Toc.Title = "Sommaire";
            toc.Toc.TitleCaps = false;
            toc.Toc.TitleFont = "Georgia";
            toc.Toc.TitleSize = 32;
            toc.Toc.Font = "Garamond";
            toc.Toc.Size = 14;
            toc.Toc.Bold = false;
            toc.Toc.Leading = 150;
            toc.Toc.Gap = 6;
            toc.Toc.Leader = TocSettings.LeaderDashes;
            toc.Toc.ShowParts = true;
            toc.Toc.Auto = false;
            ExtraPages.FillToc(toc.Document, toc, project, new List<TocLine> { new TocLine { Title = "Un", Folio = 3 } }, 30);
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-toc");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "table.plot");
                PlotFile.Save(project, path);
                var loaded = PlotFile.Load(path);
                var back = loaded.FindById(toc.Id);
                t.Check(back != null && back.Toc != null && back.Toc.Signature() == toc.Toc.Signature(), "les douze réglages d'une table font l'aller-retour par le .plot");
                var untouched = loaded.FindById(plain.Id);
                t.Check(untouched != null && untouched.Toc == null && ExtraPages.SettingsOf(untouched).IsDefault, "une table au défaut n'écrit rien — et se relit au défaut");
                var style = loaded.Styles.Find(ExtraPages.TocStyleId(toc, ExtraPages.TocEntryRole));
                t.Check(style != null && style.Id == ExtraPages.TocStyleId(toc, ExtraPages.TocEntryRole) && style.TabLeader == "- " && style.Scope == ParagraphStyle.ScopeDocument && style.OwnerId == toc.Id,
                    "le style des lignes garde sa tabulation de conduite et sa portée (la table seule)");
                t.Check(loaded.Styles.Find("body").TabLeader == null, "un style ordinaire n'en porte pas");
                t.Equal(49, loaded.LoadedFormatVersion, "le format du jour (v49, la table des matières réglable)");
                var shown = ExtraPages.TocShown(back.Document);
                t.Check(shown.Count == 1 && shown[0].Title == "Un" && shown[0].Folio == 3, "la page enregistrée se relit ligne à ligne");
            }
            finally { Directory.Delete(dir, true); }
        }

        // ------------------------------------------------------------ lignes, page, écart

        private static void Lines(Harness t)
        {
            var project = Project.CreateNew();
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Tome", Book = new BookInfo() };
            project.Category(Project.KeyWritings).Children.Add(book);
            var toc = ExtraPages.Create(ExtraPages.KindToc, book, project);
            var prologue = Text("Prologue");
            var partOne = new BinderItem { Kind = ItemKind.Folder, Title = "Première partie" };
            var one = Text("Un");
            var two = Text("Deux");
            var partTwo = new BinderItem { Kind = ItemKind.Folder, Title = "Seconde partie" };
            var three = Text("Trois");
            var epilogue = Text("Épilogue");
            var outside = new BinderItem { Kind = ItemKind.Folder, Title = BinderItem.OutOfBookTitle, IsOutOfBook = true };
            outside.Children.Add(Text("Notes"));
            partOne.Children.Add(one);
            partOne.Children.Add(two);
            partTwo.Children.Add(three);
            book.Children.Add(toc);
            book.Children.Add(prologue);
            book.Children.Add(partOne);
            book.Children.Add(partTwo);
            book.Children.Add(epilogue);
            book.Children.Add(outside);
            project.RelinkParents();
            var folios = new Dictionary<BinderItem, int> { { prologue, 5 }, { one, 9 }, { two, 21 }, { three, 37 }, { epilogue, 51 } };
            Func<BinderItem, int> folioOf = delegate(BinderItem text) { int folio; return folios.TryGetValue(text, out folio) ? folio : 1; };

            var lines = ExtraPages.TocLines(book, toc.Toc, folioOf);
            t.Check(lines.Count == 5 && lines[0].Title == "Prologue" && lines[0].Folio == 5 && lines[4].Title == "Épilogue" && lines[4].Folio == 51,
                "la table liste les écrits du livre dans l'ordre des pages, avec leur folio — ni elle-même, ni le hors-livre");
            t.Check(lines.TrueForAll(delegate(TocLine line) { return !line.IsPart && !line.InPart; }), "sans les parties : des lignes toutes au même rang");

            two.OffToc = true;
            three.OffPagination = true;
            lines = ExtraPages.TocLines(book, toc.Toc, folioOf);
            t.Check(lines.Count == 4 && lines.Find(delegate(TocLine line) { return line.Title == "Deux"; }) == null, "un écrit décoché n'y est plus");
            t.Check(lines[2].Title == "Trois" && lines[2].Folio == 0, "un écrit hors pagination y reste, sans numéro");
            two.OffToc = false;
            three.OffPagination = false;

            toc.Toc.ShowParts = true;
            lines = ExtraPages.TocLines(book, toc.Toc, folioOf);
            t.Check(lines.Count == 7 && !lines[0].IsPart && !lines[0].InPart && lines[1].IsPart && lines[1].Title == "Première partie" && lines[1].Folio == 0
                && lines[2].InPart && lines[3].InPart && lines[4].IsPart && lines[5].InPart && !lines[6].IsPart && !lines[6].InPart,
                "avec les parties : chaque dossier du livre en intertitre, ses écrits en retrait, l'épilogue de retour au bord");
            toc.Toc.Leader = TocSettings.LeaderNoFolio;
            t.Check(ExtraPages.TocLines(book, toc.Toc, folioOf).TrueForAll(delegate(TocLine line) { return line.Folio == 0; }), "« sans numéro de page » : aucun folio");
            toc.Toc.Leader = TocSettings.LeaderDots;

            // La page fabriquée.
            ExtraPages.FillToc(toc.Document, toc, project, lines, 30);
            var entryId = ExtraPages.TocStyleId(toc, ExtraPages.TocEntryRole);
            var partId = ExtraPages.TocStyleId(toc, ExtraPages.TocPartRole);
            var titleId = ExtraPages.TocStyleId(toc, ExtraPages.TocTitleRole);
            var entries = toc.Document.Paragraphs.FindAll(delegate(TextParagraph p) { return p.StyleId == entryId; });
            var parts = toc.Document.Paragraphs.FindAll(delegate(TextParagraph p) { return p.StyleId == partId; });
            var titles = toc.Document.Paragraphs.FindAll(delegate(TextParagraph p) { return p.StyleId == titleId; });
            t.Check(entries.Count == 5 && parts.Count == 2 && titles.Count == 1, "la page : un titre, deux parties, cinq lignes — un paragraphe chacune, plus de ligne vide entre elles");
            t.Equal("TABLE DES MATIÈRES", titles[0].ToPlainText(), "le titre, en capitales d'office");
            t.Equal("Prologue\t5", entries[0].ToPlainText(), "une ligne : le titre, UNE tabulation, la page — plus de points comptés à la main");
            t.Check(entries[0].Runs.Count == 3 && entries[0].Runs[0].Bold == null && entries[0].Runs[2].Bold == false, "le gras vient du style ; le numéro de page reste maigre");
            t.Check(entries[0].Indent == null && entries[1].Indent == ExtraPages.TocPartIndent, "un écrit rangé sous une partie est en retrait");
            var entryStyle = project.Styles.Find(entryId);
            t.Check(entryStyle.TabLeader == ". " && entryStyle.Bold && entryStyle.FontSize == 16 && Math.Abs(entryStyle.LineHeight - 19.2) < 0.01 && Math.Abs(entryStyle.SpaceAfter - 19.2) < 0.01
                && !entryStyle.HyphenationEnabled && entryStyle.FirstLineIndent == 0,
                "le style des lignes suit les réglages : taille, interligne, espace entre les lignes, signe");
            t.Check(project.Styles.VisibleFor(toc).Contains(entryStyle) && !project.Styles.VisibleFor(one).Contains(entryStyle), "ce style n'appartient qu'à la table : les autres écrits ne le voient pas");
            t.Check(!ExtraPages.TocDriftOf(toc.Document, lines).Any, "fraîchement faite, la table est à jour");

            // Les réglages changent la page.
            toc.Toc.Title = "Sommaire";
            toc.Toc.TitleCaps = false;
            toc.Toc.Bold = false;
            toc.Toc.Size = 12;
            toc.Toc.Leading = 150;
            toc.Toc.Gap = 4;
            toc.Toc.Font = "Georgia";
            toc.Toc.Leader = TocSettings.LeaderInline;
            ExtraPages.FillToc(toc.Document, toc, project, lines, 30);
            entryStyle = project.Styles.Find(entryId);
            t.Check(!entryStyle.Bold && entryStyle.FontSize == 12 && Math.Abs(entryStyle.LineHeight - 18) < 0.01 && entryStyle.SpaceAfter == 4 && entryStyle.FontFamily == "Georgia" && entryStyle.TabLeader == null,
                "police, taille, interligne, espace et signe se règlent — sans dédoubler les styles");
            t.Equal(1, project.Styles.Styles.FindAll(delegate(ParagraphStyle s) { return s.Id == entryId; }).Count, "…un seul style des lignes, réécrit");
            t.Equal("Sommaire", toc.Document.Paragraphs.Find(delegate(TextParagraph p) { return p.StyleId == titleId; }).ToPlainText(), "le titre se choisit");
            t.Check(project.Styles.Find(titleId).FontFamily == "Georgia", "le titre suit la police des lignes tant qu'il n'a pas la sienne");
            entries = toc.Document.Paragraphs.FindAll(delegate(TextParagraph p) { return p.StyleId == entryId; });
            t.Equal("Prologue" + ExtraPages.TocInlineGap + "5", entries[0].ToPlainText(), "« page après le titre » : le numéro suit, sans tabulation");
            t.Check(!ExtraPages.TocDriftOf(toc.Document, lines).Any, "…et la page se relit quand même");
            toc.Toc.Title = "";
            ExtraPages.FillToc(toc.Document, toc, project, lines, 30);
            t.Check(toc.Document.Paragraphs.Find(delegate(TextParagraph p) { return p.StyleId == titleId; }) == null, "sans titre : pas de paragraphe de titre");
            toc.Toc.Leader = TocSettings.LeaderDots;
            ExtraPages.FillToc(toc.Document, toc, project, lines, 30);

            // Ce qui sépare la page de la table à jour.
            folios[two] = 23;
            folios[three] = 39;
            var drift = ExtraPages.TocDriftOf(toc.Document, ExtraPages.TocLines(book, toc.Toc, folioOf));
            t.Check(drift.Any && drift.Changes.Count == 2 && drift.Changes[0] == "« Deux » : p. 21 → p. 23" && drift.Headline == "2 lignes ont changé", "deux pages ont bougé : dit ligne à ligne (" + string.Join(" | ", drift.Changes.ToArray()) + ")");
            folios[two] = 21;
            folios[three] = 37;
            one.Title = "Premier";
            drift = ExtraPages.TocDriftOf(toc.Document, ExtraPages.TocLines(book, toc.Toc, folioOf));
            t.Check(drift.Changes.Count == 2 && drift.Changes[0].StartsWith("Nouvelle ligne : « Premier »") && drift.Changes[1] == "Ligne retirée : « Un »", "un écrit renommé : la ligne d'avant part, la nouvelle arrive");
            one.Title = "Un";
            var late = Text("Quatre");
            partTwo.Children.Add(late);
            late.Parent = partTwo;
            folios[late] = 45;
            drift = ExtraPages.TocDriftOf(toc.Document, ExtraPages.TocLines(book, toc.Toc, folioOf));
            t.Check(drift.Changes.Count == 1 && drift.Changes[0] == "Nouvelle ligne : « Quatre », p. 45" && drift.Headline == "1 ligne a changé", "un écrit de plus dans le livre");
            partTwo.Children.Remove(late);
            three.OffPagination = true;
            drift = ExtraPages.TocDriftOf(toc.Document, ExtraPages.TocLines(book, toc.Toc, folioOf));
            t.Check(drift.Changes.Count == 1 && drift.Changes[0] == "« Trois » : p. 37 → sans numéro", "un écrit sorti de la pagination perd son numéro");
            three.OffPagination = false;
            book.Children.Remove(partTwo);
            book.Children.Insert(1, partTwo);
            drift = ExtraPages.TocDriftOf(toc.Document, ExtraPages.TocLines(book, toc.Toc, folioOf));
            t.Check(drift.Any && drift.Changes[drift.Changes.Count - 1] == "L'ordre des lignes a changé", "des écrits déplacés : l'ordre a changé");
            t.Equal("La table est à jour", new TocDrift().Headline, "rien n'a bougé : elle le dit");

            // Une table d'avant la 2.1.0 (points comptés à la main, style Liminaire) : rien de relisible, donc à refaire.
            var old = new TextDocument();
            var dotted = new TextParagraph { StyleId = ExtraPages.StyleId, AlignOverride = "left" };
            dotted.Runs.Add(new TextRun { Text = "Un", Bold = true });
            dotted.Runs.Add(new TextRun { Text = "............................ 9" });
            old.Paragraphs.Add(dotted);
            t.Check(ExtraPages.TocShown(old).Count == 0 && ExtraPages.TocDriftOf(old, lines).Any, "une table d'avant se reconnaît : elle n'a aucune ligne au nouveau format");

            // Word : un taquet droit avec le signe, et une vraie tabulation.
            toc.Page = new PageSetup { PageWidthMm = 148, PageHeightMm = 210, MarginLeftMm = 20, MarginRightMm = 20 };
            var docx = Path.Combine(Path.GetTempPath(), "marabook-tests-toc.docx");
            try
            {
                Docx.Export(toc.Document, project.Styles, docx, toc.Page);
                string xml;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(docx))
                using (var reader = new StreamReader(zip.GetEntry("word/document.xml").Open()))
                    xml = reader.ReadToEnd();
                t.Check(xml.Contains("<w:tab w:val=\"right\" w:leader=\"dot\"") && xml.Contains("<w:tab/>"), "Word : un taquet droit à points de conduite, et la tabulation de chaque ligne");
            }
            finally { if (File.Exists(docx)) File.Delete(docx); }
        }

        // ------------------------------------------------------------ le compositeur

        private static CompositionEngine Compose(TextDocument document, StyleSheet styles)
        {
            // Colonne de 50 mm = 188,976 px ; stub : 5 px par caractère au corps 10.
            var setup = new PageSetup { PageWidthMm = 100, PageHeightMm = 200.0 / PxPerMm + 40, MarginTopMm = 20, MarginBottomMm = 20, MarginLeftMm = 25, MarginRightMm = 25 };
            var engine = new CompositionEngine(document, styles, setup, null, false, new StubGlyphMetrics());
            engine.ComposeAll();
            return engine;
        }

        private static TextParagraph Entry(string styleId, string title, string folio)
        {
            var paragraph = new TextParagraph { StyleId = styleId };
            paragraph.Runs.Add(new TextRun { Text = title });
            paragraph.Runs.Add(new TextRun { Text = "\t" });
            paragraph.Runs.Add(new TextRun { Text = folio });
            return paragraph;
        }

        private static double RightEdge(ComposedLine line)
        {
            double right = 0;
            foreach (var piece in line.Pieces)
                if (!piece.IsSpace) right = Math.Max(right, piece.Origin.X + piece.VisualWidth());
            return right;
        }

        private static ComposedPiece Dots(ComposedLine line)
        {
            foreach (var piece in line.Pieces)
                if (piece.SourceStart < 0 && piece.HasText) return piece;
            return null;
        }

        private static void Leaders(Harness t)
        {
            const double column = 50 * PxPerMm;
            var styles = StyleSheet.CreateDefault();
            foreach (var style in styles.Styles) { style.FontSize = 10; style.LineHeight = 20; style.FirstLineIndent = 0; style.Align = "left"; style.HyphenationEnabled = false; }
            var entry = styles.Find("body").Clone();
            entry.Id = "entry";
            entry.TabLeader = ". ";
            styles.Styles.Add(entry);

            var document = new TextDocument();
            document.Paragraphs.Add(Entry("entry", "Un", "5"));
            document.Paragraphs.Add(Entry("entry", "Un titre plus long", "123"));
            document.Paragraphs.Add(Entry("body", "Sans", "7"));
            var engine = Compose(document, styles);
            var first = engine.Current.Paragraphs[0].Lines;
            var second = engine.Current.Paragraphs[1].Lines;
            t.Check(first.Count == 1 && second.Count == 1, "une ligne de table tient sur une ligne");
            t.Check(Math.Abs(RightEdge(first[0]) - column) < 0.01 && Math.Abs(RightEdge(second[0]) - column) < 0.01,
                "le numéro de page touche le bord droit, quel que soit le titre (" + RightEdge(first[0]).ToString("0.##") + " / " + RightEdge(second[0]).ToString("0.##") + " pour " + column.ToString("0.##") + ")");
            var dots = Dots(first[0]);
            var dots2 = Dots(second[0]);
            t.Check(dots != null && dots2 != null && dots.Text.StartsWith(". ") && dots.Text.Length > dots2.Text.Length && dots.Text.Replace(". ", "").Length == 0,
                "l'écart se remplit du motif répété — plus le titre est court, plus il y en a");
            // Les points tombent les uns sous les autres : même grille, comptée depuis le bord droit (motif de 10 px).
            var grid = (column - dots.Origin.X) / 10;
            var grid2 = (column - dots2.Origin.X) / 10;
            t.Check(Math.Abs(grid - Math.Round(grid)) < 0.001 && Math.Abs(grid2 - Math.Round(grid2)) < 0.001, "les points sont alignés d'une ligne à l'autre de la table");
            t.Check(dots.Origin.X >= 10 + 2.9 && dots.Origin.X + dots.VisualWidth() <= column - 5 - 2.9, "ils ne collent ni au titre, ni au numéro");
            // Le caret : la tabulation reste UN caractère, entre le titre et le numéro.
            var gap = first[0].Pieces.Find(delegate(ComposedPiece piece) { return piece.Leader != null; });
            t.Check(gap != null && gap.IsSpace && gap.SourceStart == 2 && gap.SourceLength == 1 && gap.CharRights != null && Math.Abs(gap.Origin.X + gap.CharRights[0] - (column - 5)) < 0.01,
                "la tabulation occupe un seul caractère du texte, large de tout l'écart");
            t.Check(first[0].Start == 0 && first[0].End == 4 && first[0].EndsParagraph, "…et la ligne couvre bien tout le paragraphe");
            // Un style sans tabulation de conduite : comme avant, rien ne bouge.
            var plain = engine.Current.Paragraphs[2].Lines;
            t.Check(plain.Count == 1 && Dots(plain[0]) == null && RightEdge(plain[0]) < column - 50, "dans un style ordinaire, une tabulation ne pousse rien");

            // Un motif vide : un blanc, le numéro au bord droit.
            entry.TabLeader = "";
            var blank = Compose(document, styles).Current.Paragraphs[0].Lines[0];
            t.Check(Dots(blank) == null && Math.Abs(RightEdge(blank) - column) < 0.01, "« aucun » : rien entre le titre et la page, qui reste au bord droit");

            // Un titre trop long : il passe à la ligne, et la conduite ne lâche jamais son numéro.
            entry.TabLeader = ". ";
            var longDocument = new TextDocument();
            longDocument.Paragraphs.Add(Entry("entry", "Un titre qui remplit toute la ligne là", "12"));
            longDocument.Paragraphs.Add(Entry("entry", "Un titre vraiment long qui déborde largement de la colonne", "345"));
            var longEngine = Compose(longDocument, styles);
            var tight = longEngine.Current.Paragraphs[0].Lines;
            t.Check(tight.Count == 2 && tight[1].Pieces.Exists(delegate(ComposedPiece piece) { return piece.Leader != null; }) && Math.Abs(RightEdge(tight[1]) - column) < 0.01
                && Dots(tight[1]) != null && Dots(tight[0]) == null,
                "un titre qui remplit sa ligne : la conduite et le numéro passent ensemble à la suivante, d'une marge à l'autre");
            var wrapped = longEngine.Current.Paragraphs[1].Lines;
            t.Check(wrapped.Count == 2 && Math.Abs(RightEdge(wrapped[1]) - column) < 0.01 && Dots(wrapped[0]) == null && Dots(wrapped[1]) != null,
                "un titre sur deux lignes : les points partent de la fin du titre, sur sa dernière ligne");

            // Justifié : la conduite a déjà rempli la ligne, les espaces ne s'étirent pas.
            entry.Align = "justify";
            var justified = Compose(longDocument, styles).Current.Paragraphs[1].Lines[1];
            t.Check(Math.Abs(RightEdge(justified) - column) < 0.01 && !justified.Loose, "une ligne à conduite ne se justifie pas par-dessus");
        }

        // ------------------------------------------------------------ le rail

        private static void Rail(Harness t)
        {
            var offered = RightPanels.Offered(ItemKind.Text, false, false, false, false, true);
            t.Check(offered.Length > 1 && offered[0] == RightPanel.Inspector && offered[1] == RightPanel.Toc, "une table des matières ouverte offre son menu, juste sous le Général");
            t.Check(Array.IndexOf(offered, RightPanel.Image) < 0 && Array.IndexOf(offered, RightPanel.Correction) < 0 && Array.IndexOf(offered, RightPanel.Versions) < 0
                && Array.IndexOf(offered, RightPanel.Search) > 0 && Array.IndexOf(offered, RightPanel.Notebook) > 0,
                "…sans image, correction ni versions (la page est fabriquée) ; la recherche et le carnet restent");
            t.Check(ReferenceEquals(offered, RightPanels.Offered(ItemKind.Text, false, false, false, false, true)), "le même tableau à chaque appel : le rail ne se rebâtit pas pour rien");
            t.Check(Array.IndexOf(RightPanels.Offered(ItemKind.Text), RightPanel.Toc) < 0 && Array.IndexOf(RightPanels.Offered(ItemKind.Book), RightPanel.Toc) < 0, "un écrit ordinaire, un livre : pas de menu « Table des matières »");
            t.Check(RightPanels.Available(RightPanel.Toc, false, true, ItemKind.Text, false, false, false, false, false, false, true), "disponible tant qu'on est dans la table");
            t.Check(!RightPanels.Available(RightPanel.Toc, false, true, ItemKind.Text) && !RightPanels.Available(RightPanel.Toc, true, true, ItemKind.Text, false, false, false, false, false, false, true),
                "…pas ailleurs, ni colonne masquée");
            t.Check(!RightPanels.Available(RightPanel.Correction, false, true, ItemKind.Text, false, false, false, false, false, false, true)
                && RightPanels.Available(RightPanel.Inspector, false, true, ItemKind.Text, false, false, false, false, false, false, true), "dans la table : le Général oui, la correction non");
            t.Check(RightPanels.DescribesCurrent(RightPanel.Toc), "il décrit ce qu'on a sous la main : rangé avec le Général, au-dessus du filet des outils");
            t.Check(RightPanels.Name(RightPanel.Toc) == "toc" && RightPanels.Parse("toc") == RightPanel.Toc, "son nom persisté");
        }

        // ------------------------------------------------------------ le dépôt dans la Pile

        private static void Drop(Harness t)
        {
            // Une ligne ordinaire : la moitié haute insère avant, la moitié basse après.
            t.Check(PileDrop.ZoneOf(2, 24, false, false, false, false) == PileDrop.Zone.Before && PileDrop.ZoneOf(20, 24, false, false, false, false) == PileDrop.Zone.After,
                "sur un écrit : moitié haute = avant lui, moitié basse = après lui");
            // Un dossier : ses bords insèrent à côté, son milieu range dedans.
            t.Check(PileDrop.ZoneOf(3, 24, true, false, false, false) == PileDrop.Zone.Before, "le bord haut d'un dossier : AVANT lui, pas dedans");
            t.Check(PileDrop.ZoneOf(12, 24, true, false, false, false) == PileDrop.Zone.Inside, "le milieu d'un dossier : dedans, comme toujours");
            t.Check(PileDrop.ZoneOf(21, 24, true, false, false, false) == PileDrop.Zone.After, "le bord bas d'un dossier replié : APRÈS lui — de quoi poser un écrit entre deux dossiers");
            t.Check(PileDrop.ZoneOf(21, 24, true, false, true, false) == PileDrop.Zone.Inside, "le bord bas d'un dossier déplié : dedans (le filet tombe au-dessus de son premier écrit)");
            t.Check(PileDrop.ZoneOf(3, 24, true, true, false, false) == PileDrop.Zone.Inside && PileDrop.ZoneOf(21, 24, true, true, false, false) == PileDrop.Zone.Inside, "une racine de la Pile n'a pas de voisins : toujours dedans");
            t.Check(PileDrop.ZoneOf(3, 24, true, false, false, true) == PileDrop.Zone.Inside, "Ctrl force l'imbrication");
            t.Check(PileDrop.ZoneOf(5, 0, true, false, false, false) == PileDrop.Zone.Inside && PileDrop.ZoneOf(5, 0, false, false, false, false) == PileDrop.Zone.After, "sans hauteur connue : la règle d'avant");

            // Les index : un livre « Prologue, Partie 1 (Un, Deux), Partie 2 (Trois), Épilogue ».
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Tome" };
            var prologue = Text("Prologue");
            var partOne = new BinderItem { Kind = ItemKind.Folder, Title = "Partie 1" };
            var one = Text("Un");
            var two = Text("Deux");
            var partTwo = new BinderItem { Kind = ItemKind.Folder, Title = "Partie 2" };
            var three = Text("Trois");
            var epilogue = Text("Épilogue");
            foreach (var child in new[] { prologue, partOne, partTwo, epilogue }) { book.Children.Add(child); child.Parent = book; }
            foreach (var child in new[] { one, two }) { partOne.Children.Add(child); child.Parent = partOne; }
            partTwo.Children.Add(three);
            three.Parent = partTwo;

            // « Deux » sort de la Partie 1 pour se poser ENTRE les deux parties.
            t.Check(PileDrop.ParentFor(partOne, PileDrop.Zone.After) == book && PileDrop.IndexFor(two, partOne, PileDrop.Zone.After) == 2, "après la Partie 1 : dans le livre, à l'index 2");
            t.Check(PileDrop.ParentFor(partTwo, PileDrop.Zone.Before) == book && PileDrop.IndexFor(two, partTwo, PileDrop.Zone.Before) == 2, "avant la Partie 2 : la même place");
            new Marabook.History.MoveItemAction(two, PileDrop.ParentFor(partTwo, PileDrop.Zone.Before), PileDrop.IndexFor(two, partTwo, PileDrop.Zone.Before)).Do();
            t.Check(book.Children.Count == 5 && book.Children[1] == partOne && book.Children[2] == two && book.Children[3] == partTwo && two.Parent == book && partOne.Children.Count == 1,
                "l'écrit est ENTRE les deux dossiers, plus dans l'un d'eux");
            // Un frère déplacé plus bas dans le même parent : l'index tient compte de son retrait.
            t.Equal(3, PileDrop.IndexFor(prologue, partTwo, PileDrop.Zone.After), "le prologue glissé après la Partie 2 : l'index est compté une fois lui retiré");
            t.Equal(0, PileDrop.IndexFor(epilogue, prologue, PileDrop.Zone.Before), "l'épilogue glissé avant le prologue : en tête");
            t.Check(PileDrop.ParentFor(partTwo, PileDrop.Zone.Inside) == partTwo && PileDrop.IndexFor(two, partTwo, PileDrop.Zone.Inside) == -1, "dedans : en queue du dossier");
        }
    }
}
