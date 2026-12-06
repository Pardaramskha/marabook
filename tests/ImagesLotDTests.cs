using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Model;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C104 — le chantier des images (05/12/2026), lot D : la mise en
    /// page « revue ». D1 : de VRAIES COLONNES dans le compositeur (la page se
    /// remplit colonne par colonne, gouttière réglable, notes en pleine
    /// largeur, image dans sa colonne ou sur plusieurs). D5 : la grille de
    /// lignes de base (les lignes de deux colonnes se font face). D3 : la
    /// mosaïque (plusieurs images rangées d'un geste, en rangées ou en grille). D4 :
    /// les emplacements d'image vides et leurs gabarits. D2 : les blocs de texte
    /// (exergue, encadré, chapô).</summary>
    public static class ImagesLotDTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C104 — images, lot D : colonnes du compositeur, image sur N colonnes, grille de lignes de base, mosaïque (05/12)");
            Geometry(t);
            Columns(t);
            ColumnBreaks(t);
            ColumnNotes(t);
            ColumnImages(t);
            ColumnEdits(t);
            BaselineGrid(t);
            Mosaic(t);
            Slots(t);
            Blocks(t);
            Persistence(t);
            Fixes0612(t);
        }

        // ------------------------------------------------------------ correctifs du 06/12

        private static void Fixes0612(Harness t)
        {
            var project = Project.CreateNew();
            var setup = new PageSetup();
            const string sentence = "Une phrase assez longue pour tenir sur plusieurs lignes quand le bloc est étroit, et sur une seule quand il est large.";

            // Le bloc de texte se tire en hauteur : il n'attend plus son texte.
            var pull = Block(ImageLayout.BlockPull, sentence);
            pull.Image.Width = 220;
            var document = Document(10, pull, 1);
            var auto = BlockOn(Compose(project, document, setup), pull);
            var autoHeight = auto.Rect.Height;
            var autoLines = auto.CaptionLines.Count;
            pull.Image.BlockHeight = autoHeight + 80;
            var engine = Compose(project, document, setup);
            var tall = BlockOn(engine, pull);
            t.Check(Near(tall.Rect.Height, autoHeight + 80) && tall.CaptionLines.Count == autoLines && !tall.BlockOverset && Whole(engine) && Overlaps(engine, 0, tall) == 0,
                "un bloc de texte tiré plus haut que son texte garde cette hauteur (" + tall.Rect.Height.ToString("0.#") + " px contre " + autoHeight.ToString("0.#") + " d'office), le texte courant le contourne");
            var above = tall.CaptionLines[0].Y - tall.Rect.Y;
            var last = tall.CaptionLines[tall.CaptionLines.Count - 1];
            var below = tall.Rect.Bottom - (last.Y + last.Line.Height);
            t.Check(Math.Abs(above - below) < 1.5 && above > 30, "…un exergue s'y centre entre ses deux filets");
            pull.Image.BlockKind = ImageLayout.BlockBox;
            var box = BlockOn(Compose(project, document, setup), pull);
            t.Check(Near(box.Rect.Height, autoHeight + 80) && box.CaptionLines[0].Y - box.Rect.Y < 12, "…un encadré garde son texte en tête");
            pull.Image.BlockKind = null;
            pull.Image.BlockHeight = 40;
            engine = Compose(project, document, setup);
            var low = BlockOn(engine, pull);
            t.Check(Near(low.Rect.Height, 40) && low.BlockOverset && low.CaptionLines.Count < autoLines && Inside(low) && Whole(engine),
                "tiré plus bas que son texte, il garde sa hauteur : les lignes qui n'y tiennent pas ne se posent pas, et il se signale en excès");
            pull.Image.BlockHeight = 5;
            t.Check(Near(BlockOn(Compose(project, document, setup), pull).Rect.Height, CompositionEngine.BlockMinHeightPx), "…jamais plus bas que " + CompositionEngine.BlockMinHeightPx + " px");
            pull.Image.BlockHeight = 0;
            var again = BlockOn(Compose(project, document, setup), pull);
            t.Check(Near(again.Rect.Height, autoHeight) && !again.BlockOverset && again.CaptionLines.Count == autoLines, "remise à zéro, la hauteur suit de nouveau le texte");
            t.Check(!new ImageLayout { BlockHeight = 50 }.SameAs(new ImageLayout()), "la hauteur fixée compte dans le placement");

            // Le pas « auto » de la grille se lit, grille posée ou non.
            var styles = StyleSheet.CreateDefault();
            var body = styles.Find("body");
            var step = (body.LineHeight > 1 ? body.LineHeight : body.FontSize * Math.Max(100, body.AutoLeadingPercent) / 100.0);
            t.Check(Near(Compose(project, Uneven(20), new PageSetup()).AutoGridStepPx(), step)
                && Near(Compose(project, Uneven(20), new PageSetup { BaselineGrid = true, BaselineStepPt = 18 }).AutoGridStepPx(), step),
                "le pas « auto » de la grille se lit sans la grille, et sous un pas choisi (" + step.ToString("0.##") + " px)");

            // Le fond perdu affiché et la hauteur du bloc s'enregistrent.
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c104b-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var saved = Project.CreateNew();
                var text = saved.Category(Project.KeyWritings).Children[0];
                text.Document = TextDocument.FromPlainText("Bloc :");
                var fixedBlock = Block(ImageLayout.BlockBox, "Titre\nTexte");
                fixedBlock.Image.BlockHeight = 123.5;
                text.Document.Paragraphs[0].Runs.Add(fixedBlock);
                text.Document.Paragraphs[0].Runs.Add(Block(ImageLayout.BlockPull, "Libre"));
                text.Page = new PageSetup { ShowBleed = true };
                var path = Path.Combine(dir, "correctifs.plot");
                Marabook.Persistence.PlotFile.Save(saved, path);
                var item = Marabook.Persistence.PlotFile.Load(path).Category(Project.KeyWritings).Children[0];
                var blocks = new List<ImageLayout>();
                foreach (var run in item.Document.Paragraphs[0].Runs) if (run.IsTextBlock) blocks.Add(run.Image);
                t.Check(item.Page != null && item.Page.ShowBleed && blocks.Count == 2 && Near(blocks[0].BlockHeight, 123.5) && Near(blocks[1].BlockHeight, 0),
                    "le .plot rend le fond perdu affiché et la hauteur fixée d'un bloc");
                t.Check(!new PageSetup().ShowBleed, "le fond perdu ne se montre pas d'office");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ------------------------------------------------------------ aides

        private static readonly byte[] PngHead = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };

        private static byte[] Png(int width, int height, int salt)
        {
            var bytes = new byte[40];
            Array.Copy(PngHead, bytes, PngHead.Length);
            bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16); bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
            bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16); bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;
            bytes[24] = 8; bytes[25] = 6;
            bytes[39] = (byte)salt;
            return bytes;
        }

        private const string Filler = "Le vent tournait sur la lande et les herbes hautes pliaient sous lui comme une mer lente. ";

        private static TextDocument Document(int paragraphs, TextRun image = null, int anchorParagraph = 0)
        {
            var document = new TextDocument();
            for (var i = 0; i < paragraphs; i++)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = Filler + Filler + Filler });
                if (i == anchorParagraph && image != null) paragraph.Runs.Add(image);
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }

        private static CompositionEngine Compose(Project project, TextDocument document, PageSetup setup, int folioOffset = 0)
        {
            var engine = new CompositionEngine(document, StyleSheet.CreateDefault(), setup, project, true, new StubGlyphMetrics());
            engine.FolioOffset = folioOffset;
            engine.ComposeAll();
            return engine;
        }

        private static PageSetup Setup(int columns, double gapMm = PageSetup.DefaultColumnGapMm)
        {
            return new PageSetup { Columns = columns, ColumnGapMm = gapMm };
        }

        private static bool Near(double a, double b) { return Math.Abs(a - b) < 0.05; }

        /// <summary>L'étendue horizontale de l'encre d'une ligne, depuis le bord gauche de la zone de texte.</summary>
        private static void Extent(ComposedLine line, out double min, out double max)
        {
            min = double.MaxValue;
            max = double.MinValue;
            foreach (var piece in line.Pieces)
            {
                if (!piece.HasText) continue;
                min = Math.Min(min, piece.Origin.X);
                max = Math.Max(max, piece.Origin.X + piece.VisualWidth());
            }
        }

        /// <summary>Les lignes qui sortent de leur colonne (à 0,5 px près).</summary>
        private static int Strays(CompositionEngine engine)
        {
            var setup = engine.Current.Setup;
            var count = 0;
            foreach (var page in engine.Current.Pages)
                foreach (var placed in page.Lines)
                {
                    double min, max;
                    Extent(placed.Line, out min, out max);
                    if (min > max) continue;
                    var x0 = setup.ColumnXPx(placed.Column);
                    if (min < x0 - 0.5 || max > x0 + setup.ColumnWidthPx + 0.5) count++;
                }
            return count;
        }

        /// <summary>Le texte posé, dans l'ordre des lignes : chaque paragraphe couvert de 0 à sa fin, sans trou ni retour.</summary>
        private static bool Whole(CompositionEngine engine)
        {
            var paragraph = 0;
            var offset = 0;
            foreach (var page in engine.Current.Pages)
                foreach (var placed in page.Lines)
                {
                    if (placed.ParagraphIndex != paragraph)
                    {
                        if (placed.ParagraphIndex != paragraph + 1 || offset != engine.Current.Paragraphs[paragraph].FlatLength) return false;
                        paragraph++;
                        offset = 0;
                    }
                    if (placed.Line.Start != offset) return false;
                    offset = placed.Line.End;
                }
            return paragraph == engine.Current.Paragraphs.Count - 1 && offset == engine.Current.Paragraphs[paragraph].FlatLength;
        }

        private static PlacedImage First(CompositionEngine engine, out int pageIndex)
        {
            for (var k = 0; k < engine.Current.Pages.Count; k++)
                if (engine.Current.Pages[k].Images.Count > 0) { pageIndex = k; return engine.Current.Pages[k].Images[0]; }
            pageIndex = -1;
            return null;
        }

        /// <summary>Les lignes de la page qui mordent sur l'emprise d'une image.</summary>
        private static int Overlaps(CompositionEngine engine, int pageIndex, PlacedImage image)
        {
            var count = 0;
            var left = engine.Current.LeftPxFor(pageIndex);
            foreach (var placed in engine.Current.Pages[pageIndex].Lines)
            {
                double min, max;
                Extent(placed.Line, out min, out max);
                if (min > max) continue;
                if (placed.Y + placed.Line.Height <= image.Hold.Y + 0.5 || placed.Y >= image.Hold.Bottom - 0.5) continue;
                if (left + max <= image.Hold.X + 0.5 || left + min >= image.Hold.Right - 0.5) continue;
                count++;
            }
            return count;
        }

        // ------------------------------------------------------------ D1 : la géométrie

        private static void Geometry(Harness t)
        {
            var one = new PageSetup();
            t.Check(one.ColumnCount == 1 && Near(one.ColumnWidthPx, one.ContentWidthPx) && Near(one.ColumnGapPx, 0) && Near(one.ColumnXPx(0), 0),
                "à une colonne, la colonne est la zone de texte entière, sans gouttière");
            var two = Setup(2);
            var gap = 5 * PageSetup.PxPerMm;
            t.Check(Near(two.ColumnGapPx, gap) && Near(two.ColumnWidthPx, (two.ContentWidthPx - gap) / 2) && Near(two.ColumnXPx(1), two.ColumnWidthPx + gap),
                "à deux colonnes, la gouttière (5 mm d'office) est ôtée et le reste partagé");
            var three = Setup(3, 8);
            t.Check(Near(three.ColumnXPx(2) + three.ColumnWidthPx, three.ContentWidthPx), "la dernière colonne finit au bord droit de la zone de texte");
            t.Check(two.ColumnAt(10) == 0 && two.ColumnAt(two.ColumnXPx(1) + 10) == 1 && two.ColumnAt(-50) == 0 && two.ColumnAt(5000) == 1
                && two.ColumnAt(two.ColumnWidthPx + gap * 0.4) == 0 && two.ColumnAt(two.ColumnWidthPx + gap * 0.6) == 1,
                "une abscisse dit sa colonne ; la gouttière se partage entre ses deux voisines");
            t.Check(new PageSetup { Columns = 9 }.ColumnCount == PageSetup.MaxColumns && new PageSetup { Columns = 0 }.ColumnCount == 1, "le nombre de colonnes est borné (1 à " + PageSetup.MaxColumns + ")");
            var crushed = new PageSetup { Columns = 4, ColumnGapMm = 500 };
            t.Check(crushed.ColumnWidthPx >= PageSetup.MinColumnPx - 0.01 && Near(crushed.ColumnXPx(3) + crushed.ColumnWidthPx, crushed.ContentWidthPx),
                "une gouttière démesurée cède : chaque colonne garde de quoi composer");
        }

        // ------------------------------------------------------------ D1 : les colonnes

        private static void Columns(Harness t)
        {
            var project = Project.CreateNew();

            // Une colonne : rien ne change — les lignes posées SONT celles des paragraphes.
            var single = Compose(project, Document(30), new PageSetup());
            var same = true;
            foreach (var page in single.Current.Pages)
                foreach (var placed in page.Lines)
                    if (placed.Column != 0 || !ReferenceEquals(placed.Line, single.Current.Paragraphs[placed.ParagraphIndex].Lines[placed.LineIndex])) same = false;
            t.Check(same, "à une colonne, rien ne change : chaque ligne posée est celle de son paragraphe, colonne 0");

            foreach (var columns in new[] { 2, 3, 4 })
            {
                var engine = Compose(project, Document(60), Setup(columns));
                var setup = engine.Current.Setup;
                var pages = engine.Current.Pages;
                t.Equal(0, Strays(engine), columns + " colonnes : aucune ligne ne sort de sa colonne");
                t.Check(Whole(engine), columns + " colonnes : tout le texte est posé, dans l'ordre de lecture");
                // Chaque colonne repart du haut de la zone ; ses lignes descendent.
                var ordered = true;
                var used = new HashSet<int>();
                var tops = 0;
                foreach (var page in pages)
                {
                    var column = -1;
                    var y = 0.0;
                    foreach (var placed in page.Lines)
                    {
                        if (placed.Column != column)
                        {
                            if (placed.Column < column) ordered = false;
                            column = placed.Column;
                            y = placed.Y;
                            if (Near(placed.Y, engine.Current.TopPx)) tops++;
                        }
                        else if (placed.Y < y - 0.01) ordered = false;
                        y = placed.Y;
                        used.Add(placed.Column);
                        if (placed.Y + placed.Line.Height > engine.Current.PageHeightPx - engine.Current.BottomPx + 0.5) ordered = false;
                    }
                }
                t.Check(ordered && used.Count == columns, columns + " colonnes : les colonnes se suivent de gauche à droite, chacune de haut en bas, sans déborder");
                t.Check(tops >= columns, columns + " colonnes : chaque colonne repart du haut de la zone de texte");
                // Les lignes sont composées à la largeur d'une colonne.
                var widest = 0.0;
                foreach (var paragraph in engine.Current.Paragraphs)
                    foreach (var line in paragraph.Lines)
                    {
                        double min, max;
                        Extent(line, out min, out max);
                        if (min <= max) widest = Math.Max(widest, max);
                    }
                t.Check(widest <= setup.ColumnWidthPx + 0.5 && widest > setup.ColumnWidthPx * 0.8, columns + " colonnes : les paragraphes sont composés à la largeur d'une colonne");
            }

            // Deux colonnes tiennent sur moins de pages que le même texte composé étroit sur une seule.
            var twoColumns = Compose(project, Document(60), Setup(2));
            var narrow = new PageSetup();
            narrow.MarginRightMm += (narrow.PageWidthMm - narrow.MarginLeftMm - narrow.MarginRightMm) / 2 + PageSetup.DefaultColumnGapMm / 2;
            var oneNarrow = Compose(project, Document(60), narrow);
            t.Check(twoColumns.Current.Pages.Count * 2 >= oneNarrow.Current.Pages.Count && twoColumns.Current.Pages.Count * 2 <= oneNarrow.Current.Pages.Count + 1,
                "deux colonnes par page : moitié moins de pages qu'une colonne de même largeur (" + twoColumns.Current.Pages.Count + " contre " + oneNarrow.Current.Pages.Count + ")");

            // Une ligne décalée garde les mêmes signes que sa ligne d'origine, et sa copie ne se refait pas.
            var second = default(PlacedLine);
            foreach (var placed in twoColumns.Current.Pages[0].Lines) if (placed.Column == 1) { second = placed; break; }
            var origin = twoColumns.Current.Paragraphs[second.ParagraphIndex].Lines[second.LineIndex];
            t.Check(second.Line != null && !ReferenceEquals(second.Line, origin) && second.Line.Start == origin.Start && second.Line.End == origin.End
                && second.Line.Pieces.Count == origin.Pieces.Count && Near(second.Line.X - origin.X, twoColumns.Current.Setup.ColumnXPx(1))
                && Near(origin.Pieces[0].Origin.X + twoColumns.Current.Setup.ColumnXPx(1), second.Line.Pieces[0].Origin.X),
                "dans la deuxième colonne, la ligne posée est une copie décalée : la ligne du paragraphe ne bouge pas");
            t.Equal(int.MaxValue, twoColumns.Repaginate(), "une repagination sans changement ne signale aucune page (les copies décalées sont gardées)");

            // Pages en miroir : les colonnes suivent la zone de texte de chaque page.
            var verso = Compose(project, Document(60), Setup(2), 1);
            t.Equal(0, Strays(verso), "sur une page de gauche comme sur une page de droite, les colonnes restent dans la zone de texte");
        }

        // ------------------------------------------------------------ D1 : sauts, solidarités, veuves

        private static void ColumnBreaks(Harness t)
        {
            var project = Project.CreateNew();
            // Un saut de page dans la deuxième colonne ferme la PAGE.
            var document = Document(8);
            document.Paragraphs[5].PageBreakBefore = true;
            var engine = Compose(project, document, Setup(2));
            var pageOf = -1;
            var columnOf = -1;
            for (var k = 0; k < engine.Current.Pages.Count; k++)
                foreach (var placed in engine.Current.Pages[k].Lines)
                    if (placed.ParagraphIndex == 5 && pageOf < 0) { pageOf = k; columnOf = placed.Column; }
            t.Check(pageOf == 1 && columnOf == 0 && Whole(engine), "un saut de page ferme la page entière : le paragraphe repart en première colonne de la suivante");

            // Veuves et orphelines : la règle des deux lignes vaut d'une colonne à l'autre.
            var loose = 0;
            var held = 0;
            var lost = 0;
            for (var words = 0; words < 40; words += 2)
            {
                foreach (var allow in new[] { true, false })
                {
                    var text = new TextDocument();
                    var head = new TextParagraph { AllowWidows = allow };
                    var lead = new StringBuilder();
                    for (var w = 0; w < words; w++) lead.Append("mot ");
                    head.Runs.Add(new TextRun { Text = lead.Append(Filler).ToString() });
                    text.Paragraphs.Add(head);
                    for (var i = 0; i < 40; i++)
                    {
                        var paragraph = new TextParagraph { AllowWidows = allow };
                        paragraph.Runs.Add(new TextRun { Text = Filler + Filler + Filler });
                        text.Paragraphs.Add(paragraph);
                    }
                    var composed = Compose(project, text, Setup(2));
                    if (!Whole(composed)) lost++;
                    var stragglers = Stragglers(composed);
                    if (allow) loose += stragglers; else held += stragglers;
                }
            }
            t.Check(loose > 0, "sans contrôle, des lignes restent seules en bas ou en haut d'une colonne : " + loose);
            t.Equal(0, held, "avec le contrôle, ni veuve ni orpheline d'une colonne à l'autre");
            t.Equal(0, lost, "…et aucune ligne perdue");
        }

        /// <summary>Les lignes laissées seules au passage d'une colonne (ou d'une page) à la suivante.</summary>
        private static int Stragglers(CompositionEngine engine)
        {
            // Les colonnes de tout le document, à la file.
            var frames = new List<List<PlacedLine>>();
            foreach (var page in engine.Current.Pages)
            {
                var column = -1;
                foreach (var placed in page.Lines)
                {
                    if (placed.Column != column) { frames.Add(new List<PlacedLine>()); column = placed.Column; }
                    frames[frames.Count - 1].Add(placed);
                }
            }
            var count = 0;
            for (var k = 0; k + 1 < frames.Count; k++)
            {
                var p = frames[k][frames[k].Count - 1].ParagraphIndex;
                if (frames[k + 1][0].ParagraphIndex != p) continue;
                int here = 0, there = 0;
                var startsHere = false;
                foreach (var line in frames[k]) if (line.ParagraphIndex == p) { here++; if (line.Line.Start == 0) startsHere = true; }
                foreach (var line in frames[k + 1]) if (line.ParagraphIndex == p) there++;
                var endsThere = frames[k + 1][frames[k + 1].Count - 1].ParagraphIndex != p || k + 2 >= frames.Count || frames[k + 2][0].ParagraphIndex != p;
                if (startsHere && here == 1) count++;
                if (endsThere && there == 1) count++;
            }
            return count;
        }

        // ------------------------------------------------------------ D1 : les notes de bas de page

        private static void ColumnNotes(Harness t)
        {
            var project = Project.CreateNew();
            // Une note appelée du HAUT DE LA DEUXIÈME colonne : son bloc, au bas de la
            // page, rogne aussi la première — qui a été remplie avant de le savoir.
            var document = Document(14);
            var long_ = new StringBuilder();
            for (var i = 0; i < 12; i++) long_.Append("Une note de bas de page qui prend de la place au pied de la page. ");
            var note = new Footnote { Text = long_.ToString() };
            document.Footnotes.Add(note);
            var plain = Compose(project, Document(14), Setup(2));
            // Le paragraphe qui ouvre la deuxième colonne de la première page.
            var opener = -1;
            foreach (var placed in plain.Current.Pages[0].Lines) if (placed.Column == 1) { opener = placed.ParagraphIndex; break; }
            document.Paragraphs[opener + 1].Runs.Add(new TextRun { Text = "1", FootnoteId = note.Id });
            var engine = Compose(project, document, Setup(2));
            var page = -1;
            for (var k = 0; k < engine.Current.Pages.Count; k++) if (engine.Current.Pages[k].NoteLines.Count > 0) page = k;
            t.Check(page >= 0, "la note est posée au bas de sa page");
            var rule = engine.Current.Pages[page].NotesRuleY;
            var over = 0;
            var columns = new HashSet<int>();
            foreach (var placed in engine.Current.Pages[page].Lines)
            {
                columns.Add(placed.Column);
                if (placed.Y + placed.Line.Height > rule + 0.5) over++;
            }
            t.Check(columns.Count == 2 && over == 0, "aucune colonne ne descend sur le bloc des notes, pas même celles remplies avant l'appel");
            double min = double.MaxValue, max = double.MinValue;
            foreach (var placed in engine.Current.Pages[page].NoteLines)
            {
                double a, b;
                Extent(placed.Line, out a, out b);
                if (a <= b) { min = Math.Min(min, a); max = Math.Max(max, b); }
            }
            t.Check(max > engine.Current.Setup.ColumnWidthPx + 20 && max <= engine.Current.Setup.ContentWidthPx + 0.5, "les notes se composent sur toute la largeur de la zone de texte");
            t.Check(Whole(engine), "…et tout le texte reste posé");
        }

        // ------------------------------------------------------------ D1 : les images

        private static void ColumnImages(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(1600, 1000, 21), ".png");
            int page;

            // Une image simple, large : réduite à SA colonne, centrée dedans.
            var setup = Setup(2);
            var simple = Compose(project, Document(20, new TextRun { ImageId = id, Image = new ImageLayout { Width = 900, Height = 562.5 } }, 1), setup);
            var placed = First(simple, out page);
            var left = simple.Current.LeftPxFor(page);
            t.Check(placed != null && placed.Rect.Width <= setup.ColumnWidthPx + 0.5 && placed.Rect.X >= left - 0.5 && placed.Rect.Right <= left + setup.ColumnWidthPx + 0.5,
                "une image trop large tient dans la colonne de son ancre");
            t.Check(Near(placed.Area.Width, setup.ColumnWidthPx) && Near(placed.Area.X, left), "…et la composition dit sa zone : la colonne");
            t.Equal(0, Overlaps(simple, page, placed), "le texte des deux colonnes ne mord pas sur elle");
            t.Check(Whole(simple) && Strays(simple) == 0, "…et reste entier, chacun dans sa colonne");

            // Ancrée dans la deuxième colonne : elle y reste.
            var plain = Compose(project, Document(20), setup);
            var opener = -1;
            foreach (var line in plain.Current.Pages[0].Lines) if (line.Column == 1) { opener = line.ParagraphIndex; break; }
            var inSecond = Compose(project, Document(20, new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 125 } }, opener + 1), setup);
            placed = First(inSecond, out page);
            var x1 = inSecond.Current.LeftPxFor(page) + setup.ColumnXPx(1);
            t.Check(placed != null && page == 0 && placed.Rect.X >= x1 - 0.5 && placed.Rect.Right <= x1 + setup.ColumnWidthPx + 0.5,
                "une image ancrée dans la deuxième colonne se pose dans la deuxième colonne");

            // Sur deux colonnes d'un texte à trois.
            var three = Setup(3);
            var spanning = Compose(project, Document(30, new TextRun { ImageId = id, Image = new ImageLayout { Width = 900, Height = 562.5, ColumnSpan = 2 } }, 1), three);
            placed = First(spanning, out page);
            left = spanning.Current.LeftPxFor(page);
            var twoWide = 2 * three.ColumnWidthPx + three.ColumnGapPx;
            t.Check(placed != null && Near(placed.Rect.Width, twoWide) && Near(placed.Rect.X, left), "« sur 2 colonnes » : l'image couvre deux colonnes et leur gouttière");
            t.Equal(0, Overlaps(spanning, page, placed), "…et le texte des colonnes couvertes la contourne");
            var thirdBeside = 0;
            foreach (var line in spanning.Current.Pages[page].Lines)
                if (line.Column == 2 && line.Y + line.Line.Height > placed.Hold.Y && line.Y < placed.Hold.Bottom) thirdBeside++;
            t.Check(thirdBeside > 0 && Whole(spanning) && Strays(spanning) == 0, "…tandis que la troisième colonne coule à côté, sans s'interrompre");

            // Sur toutes les colonnes, ancrée dans la dernière : la zone revient à gauche.
            var plain3 = Compose(project, Document(30), three);
            var third = -1;
            foreach (var line in plain3.Current.Pages[0].Lines) if (line.Column == 2) { third = line.ParagraphIndex; break; }
            var full = Compose(project, Document(30, new TextRun { ImageId = id, Image = new ImageLayout { Width = 2000, Height = 500, ColumnSpan = 3, Framed = true, PinV = ImageLayout.PinTop } }, third + 1), three);
            placed = First(full, out page);
            t.Check(placed != null && Near(placed.Rect.Width, three.ContentWidthPx) && Near(placed.Rect.X, full.Current.LeftPxFor(page)) && Near(placed.Hold.Y, full.Current.TopPx),
                "sur toutes les colonnes et ancrée en haut : un bandeau sur la largeur de la zone, d'où que parte son ancre");
            t.Equal(0, Overlaps(full, page, placed), "…que les trois colonnes laissent libre");
            t.Check(Whole(full), "…sans rien perdre du texte");

            // Posée à la main : la colonne sous son centre, pas celle de son ancre.
            var dropped = new ImageLayout { Width = 120, Height = 80, X = setup.ColumnXPx(1) + 30, Y = 200 };
            var byHand = Compose(project, Document(20, new TextRun { ImageId = id, Image = dropped }, 0), setup);
            placed = First(byHand, out page);
            t.Check(placed != null && Near(placed.Rect.X, byHand.Current.LeftPxFor(page) + setup.ColumnXPx(1) + 30) && Near(placed.Area.X, byHand.Current.LeftPxFor(page) + setup.ColumnXPx(1)),
                "une image glissée dans la deuxième colonne y reste, même ancrée dans la première");
            t.Equal(0, Overlaps(byHand, page, placed), "…et le texte de cette colonne la contourne");
            var astride = new ImageLayout { Width = 120, Height = 80, X = setup.ColumnWidthPx - 90, Y = 200 };
            placed = First(Compose(project, Document(20, new TextRun { ImageId = id, Image = astride }, 0), setup), out page);
            t.Check(placed != null && placed.Rect.Right <= simple.Current.LeftPxFor(page) + setup.ColumnWidthPx + 0.5, "à cheval sur la gouttière, elle est ramenée dans la colonne la plus proche de son centre");

            // Placement libre : les colonnes ne la retiennent pas.
            var free = new ImageLayout { Width = 300, Height = 100, X = setup.ColumnWidthPx - 150, Y = 200, Free = true, Framed = true };
            placed = First(Compose(project, Document(20, new TextRun { ImageId = id, Image = free }, 0), setup), out page);
            t.Check(placed != null && Near(placed.Rect.Width, 300) && Near(placed.Rect.X, simple.Current.LeftPxFor(page) + setup.ColumnWidthPx - 150), "en placement libre, une image enjambe les colonnes à sa guise");

            // Bord extérieur, dans la colonne de l'ancre.
            var pinned = Compose(project, Document(20, new TextRun { ImageId = id, Image = new ImageLayout { Width = 100, Height = 70, Framed = true, PinH = ImageLayout.PinOuter, Wrap = ImageLayout.WrapAround } }, 1), setup);
            placed = First(pinned, out page);
            t.Check(placed != null && Near(placed.Rect.Right, pinned.Current.LeftPxFor(page) + setup.ColumnWidthPx), "« bord extérieur » se lit dans la colonne de l'ancre");
            t.Check(Strays(pinned) == 0 && Whole(pinned), "…et le texte habillé à côté reste dans sa colonne");

            // Une colonne : la zone est celle d'avant.
            placed = First(Compose(project, Document(6, new TextRun { ImageId = id, Image = new ImageLayout { Width = 900, Height = 562.5, ColumnSpan = 3 } }, 1), new PageSetup()), out page);
            t.Check(placed != null && Near(placed.Rect.Width, new PageSetup().ContentWidthPx), "à une colonne, « sur N colonnes » ne change rien");
        }

        // ------------------------------------------------------------ D1 : la frappe

        private static void ColumnEdits(Harness t)
        {
            var project = Project.CreateNew();
            var document = Document(30);
            var engine = Compose(project, document, Setup(2));
            var before = engine.Current.Pages.Count;
            // Une frappe dans un paragraphe de la deuxième colonne.
            var target = -1;
            foreach (var placed in engine.Current.Pages[0].Lines) if (placed.Column == 1) target = placed.ParagraphIndex;
            document.Paragraphs[target].Runs[0].Text = "Ajout. " + document.Paragraphs[target].Runs[0].Text;
            var first = engine.RecomposeParagraph(target);
            t.Check(first == 0 && Whole(engine) && Strays(engine) == 0 && engine.Current.Pages.Count == before, "une frappe dans la deuxième colonne recompose son paragraphe sur place");
            // Un paragraphe retiré, un autre ajouté.
            document.Paragraphs.RemoveAt(2);
            engine.ParagraphRemoved(2, -1);
            var added = new TextParagraph();
            added.Runs.Add(new TextRun { Text = Filler });
            document.Paragraphs.Insert(4, added);
            engine.ParagraphInserted(4);
            t.Check(Whole(engine) && Strays(engine) == 0, "paragraphes retirés et ajoutés : les colonnes se recalent");
            // Le nombre de colonnes change : tout se recompose.
            engine.Current.Setup.Columns = 3;
            engine.ComposeAll();
            var used = new HashSet<int>();
            foreach (var placed in engine.Current.Pages[0].Lines) used.Add(placed.Column);
            t.Check(used.Count == 3 && Whole(engine) && Strays(engine) == 0, "passer de deux à trois colonnes recompose tout à la nouvelle largeur");
        }

        // ------------------------------------------------------------ D5 : la grille de lignes de base

        /// <summary>Un texte aux hauteurs inégales : titres, citations, corps espacé.</summary>
        private static TextDocument Uneven(int paragraphs)
        {
            var document = new TextDocument();
            for (var i = 0; i < paragraphs; i++)
            {
                var paragraph = new TextParagraph { StyleId = i % 7 == 0 ? "title1" : i % 5 == 0 ? "title2" : i % 4 == 0 ? "quote" : "body" };
                paragraph.Runs.Add(new TextRun { Text = i % 7 == 0 || i % 5 == 0 ? "Un intertitre" : Filler + Filler + Filler });
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }

        /// <summary>Les lignes dont le haut n'est pas sur un cran de la grille.</summary>
        private static int OffGrid(CompositionEngine engine, double step)
        {
            var count = 0;
            foreach (var page in engine.Current.Pages)
                foreach (var placed in page.Lines)
                {
                    var steps = (placed.Y - engine.Current.TopPx) / step;
                    if (Math.Abs(steps - Math.Round(steps)) > 0.001) count++;
                }
            return count;
        }

        /// <summary>Les veuves et les orphelines : une colonne qui finit sur la
        /// première ligne d'un paragraphe qui en a d'autres, ou qui commence
        /// par la dernière d'un paragraphe entamé avant elle.</summary>
        private static int Lonely(CompositionEngine engine)
        {
            var groups = new List<List<PlacedLine>>();
            foreach (var page in engine.Current.Pages)
            {
                var byColumn = new SortedDictionary<int, List<PlacedLine>>();
                foreach (var placed in page.Lines)
                {
                    if (placed.ParagraphIndex < 0) continue;
                    List<PlacedLine> list;
                    if (!byColumn.TryGetValue(placed.Column, out list)) byColumn[placed.Column] = list = new List<PlacedLine>();
                    list.Add(placed);
                }
                foreach (var pair in byColumn) groups.Add(pair.Value);
            }
            var count = 0;
            for (var g = 0; g + 1 < groups.Count; g++)
            {
                var last = groups[g][groups[g].Count - 1];
                var first = groups[g + 1][0];
                var lastCount = engine.Current.Paragraphs[last.ParagraphIndex].Lines.Count;
                var firstCount = engine.Current.Paragraphs[first.ParagraphIndex].Lines.Count;
                if (last.LineIndex == 0 && lastCount >= 2 && groups[g].Count > 1) count++;
                if (first.LineIndex > 0 && first.LineIndex == firstCount - 1 && groups[g].Count > 1) count++;
            }
            return count;
        }

        private static void BaselineGrid(Harness t)
        {
            var project = Project.CreateNew();
            var id = project.AddImage(Png(600, 400, 31), ".png");
            var styles = StyleSheet.CreateDefault();
            var body = styles.Find("body");
            var step = (body.LineHeight > 1 ? body.LineHeight : body.FontSize * Math.Max(100, body.AutoLeadingPercent) / 100.0);

            // Sans grille : rien ne change, et les deux colonnes ne tombent pas en face.
            var off = Compose(project, Uneven(60), Setup(2));
            t.Check(Near(off.Current.GridStepPx, 0) && OffGrid(off, step) > 0, "sans grille, titres et citations décalent les lignes : elles ne tombent pas sur un pas régulier");

            // Avec : chaque ligne sur un cran, dans les deux colonnes.
            var on = Compose(project, Uneven(60), new PageSetup { Columns = 2, BaselineGrid = true });
            t.Check(Near(on.Current.GridStepPx, step), "la grille prend d'office l'interligne du style Corps (" + step.ToString("0.##") + " px)");
            t.Equal(0, OffGrid(on, step), "avec la grille, le haut de chaque ligne est sur un cran");
            t.Check(Whole(on) && Strays(on) == 0, "…tout le texte reste posé, chacun dans sa colonne");
            var bottom = on.Current.PageHeightPx - on.Current.BottomPx;
            var over = 0;
            foreach (var page in on.Current.Pages)
                foreach (var placed in page.Lines)
                    if (placed.Y + placed.Line.Height > bottom + 0.5) over++;
            t.Equal(0, over, "…et aucune ligne ne déborde le bas de la zone de texte");
            // En face : toute ligne du corps de la deuxième colonne a sa jumelle de hauteur possible dans la première.
            var ys = new HashSet<long>();
            var facing = true;
            foreach (var placed in on.Current.Pages[0].Lines)
            {
                var key = (long)Math.Round((placed.Y - on.Current.TopPx) / step);
                if (placed.Column == 0) ys.Add(key);
            }
            var shared = 0;
            foreach (var placed in on.Current.Pages[0].Lines)
                if (placed.Column == 1 && ys.Contains((long)Math.Round((placed.Y - on.Current.TopPx) / step))) shared++;
            t.Check(facing && shared > 10, "les lignes des deux colonnes se font face (" + shared + " à la même hauteur sur la première page)");
            t.Check(on.Current.Pages.Count >= off.Current.Pages.Count, "la grille ne fait jamais gagner de place : " + on.Current.Pages.Count + " pages contre " + off.Current.Pages.Count);

            // Une colonne : le registre recto / verso.
            var book = Compose(project, Uneven(60), new PageSetup { BaselineGrid = true });
            t.Equal(0, OffGrid(book, step), "à une colonne aussi : les lignes du recto et du verso tombent aux mêmes hauteurs");

            // Un pas choisi.
            var chosen = Compose(project, Uneven(40), new PageSetup { BaselineGrid = true, BaselineStepPt = 18 });
            t.Check(Near(chosen.Current.GridStepPx, 24) && OffGrid(chosen, 24) == 0, "un pas de 18 pt : la grille fait 24 px, toutes les lignes s'y posent");
            t.Check(Near(Compose(project, Uneven(10), new PageSetup { BaselineStepPt = 18 }).Current.GridStepPx, 0), "un pas sans la grille allumée ne fait rien");

            // Autour d'une image : la ligne qui reprend dessous retombe sur la grille.
            var withImage = Compose(project, Document(20, new TextRun { ImageId = id, Image = new ImageLayout { Width = 200, Height = 133, Wrap = ImageLayout.WrapAround, X = 0, Y = 77 } }, 1),
                new PageSetup { Columns = 2, BaselineGrid = true });
            int page0;
            var placedImage = First(withImage, out page0);
            t.Check(placedImage != null && OffGrid(withImage, step) == 0 && Overlaps(withImage, page0, placedImage) == 0 && Whole(withImage),
                "le long d'une image habillée, les lignes restent sur la grille sans mordre sur elle");

            // Veuves et orphelines (06/12) : la grille ne défait pas leur correction, à aucun pas.
            var lonely = 0;
            var marks = 0;
            var strayMarks = 0;
            foreach (var columns in new[] { 1, 2 })
                foreach (var stepPt in new[] { 0.0, 11, 13, 16, 20 })
                {
                    var varied = new TextDocument();
                    for (var i = 0; i < 90; i++)
                    {
                        var paragraph = new TextParagraph { StyleId = i % 11 == 0 ? "title2" : "body" };
                        var text = i % 11 == 0 ? "Un intertitre" : "";
                        for (var k = 0; i % 11 != 0 && k <= (i * 7) % 5; k++) text += Filler;
                        paragraph.Runs.Add(new TextRun { Text = text });
                        varied.Paragraphs.Add(paragraph);
                    }
                    var gridded = Compose(project, varied, new PageSetup { Columns = columns, BaselineGrid = true, BaselineStepPt = stepPt });
                    lonely += Lonely(gridded);
                    foreach (var page in gridded.Current.Pages)
                        foreach (var mark in page.WidowMarks)
                        {
                            marks++;
                            var steps = (mark.Y - gridded.Current.TopPx) / gridded.Current.GridStepPx;
                            if (mark.Y < gridded.Current.TopPx - 0.5 || mark.Y > gridded.Current.PageHeightPx - gridded.Current.BottomPx) strayMarks++;
                        }
                }
            t.Equal(0, lonely, "avec la grille, à une ou deux colonnes et à tous les pas : ni veuve ni orpheline (" + marks + " corrections marquées)");
            t.Check(marks > 0 && strayMarks == 0, "…et chaque marqueur de correction reste dans la zone de texte");

            // La frappe garde la grille.
            var document = Uneven(30);
            var typed = Compose(project, document, new PageSetup { Columns = 2, BaselineGrid = true });
            document.Paragraphs[3].Runs[0].Text = "Ajout. " + document.Paragraphs[3].Runs[0].Text;
            typed.RecomposeParagraph(3);
            t.Check(OffGrid(typed, step) == 0 && Whole(typed), "une frappe recompose sans quitter la grille");
        }

        // ------------------------------------------------------------ D3 : la mosaïque

        private static void Mosaic(Harness t)
        {
            t.Check(ImageMosaic.ColumnsFor(1) == 1 && ImageMosaic.ColumnsFor(2) == 2 && ImageMosaic.ColumnsFor(3) == 3 && ImageMosaic.ColumnsFor(4) == 2
                && ImageMosaic.ColumnsFor(6) == 3 && ImageMosaic.ColumnsFor(12) == 4, "une mosaïque range deux à quatre images par rangée, selon leur nombre");

            // En rangées : proportions gardées, chaque rangée pleine remplit la largeur.
            var ratios = new List<double> { 1.5, 1.5, 0.667, 1.5, 1.5, 1.0, 0.667 };
            const double width = 600;
            const double gap = 10;
            var target = ImageMosaic.TargetRowHeight(ratios.Count, width, gap);
            var boxes = ImageMosaic.Justified(ratios, width, gap, target);
            t.Equal(ratios.Count, boxes.Count, "en rangées : un rectangle par image");
            var kept = true;
            var ordered = true;
            var rows = new List<List<Box>>();
            for (var i = 0; i < boxes.Count; i++)
            {
                if (Math.Abs(boxes[i].Width / boxes[i].Height - ratios[i]) > 0.001) kept = false;
                if (rows.Count == 0 || !Near(rows[rows.Count - 1][0].Y, boxes[i].Y)) rows.Add(new List<Box>());
                else if (boxes[i].X < rows[rows.Count - 1][rows[rows.Count - 1].Count - 1].Right + gap - 0.01) ordered = false;
                rows[rows.Count - 1].Add(boxes[i]);
            }
            t.Check(kept, "…chaque image garde ses proportions : rien n'est rogné");
            var filled = true;
            var level = true;
            for (var r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                foreach (var box in row) if (!Near(box.Height, row[0].Height)) level = false;
                if (r < rows.Count - 1 && !Near(row[row.Count - 1].Right, width)) filled = false;
                if (r > 0 && !Near(row[0].Y, rows[r - 1][0].Bottom + gap)) ordered = false;
            }
            t.Check(rows.Count >= 2 && filled && level && ordered, "…les images d'une rangée ont la même hauteur, chaque rangée pleine remplit la largeur, dans l'ordre (" + rows.Count + " rangées)");
            var lastRow = rows[rows.Count - 1];
            t.Check(lastRow[lastRow.Count - 1].Right <= width + 0.01 && lastRow[0].Height <= target * 1.25 + 0.01, "…la dernière rangée, incomplète, ne grossit pas pour remplir la largeur");
            var pair = ImageMosaic.Justified(new List<double> { 1.5, 1.5 }, width, gap, ImageMosaic.TargetRowHeight(2, width, gap));
            t.Check(pair.Count == 2 && Near(pair[0].Y, pair[1].Y) && Near(pair[1].Right, width), "deux images tiennent côte à côte sur une rangée");
            t.Check(ImageMosaic.Justified(new List<double>(), width, gap, 100).Count == 0 && ImageMosaic.Justified(new List<double> { 0, double.NaN }, width, gap, 100).Count == 2,
                "aucune image : rien ; des proportions illisibles sont prises pour carrées");

            // En grille : des cases égales.
            var grid = ImageMosaic.Uniform(5, width, gap, 3, 1.5);
            var equal = grid.Count == 5;
            foreach (var box in grid) if (!Near(box.Width, grid[0].Width) || !Near(box.Height, grid[0].Height)) equal = false;
            t.Check(equal && Near(grid[2].Right, width) && Near(grid[0].Width / grid[0].Height, 1.5) && Near(grid[3].Y, grid[0].Bottom + gap) && Near(grid[4].X, grid[1].X),
                "en grille : cinq cases égales, trois par rangée, la quatrième à la ligne");
            t.Check(Near(ImageMosaic.CellRatioFor(new List<double> { 1.5, 1.4, 0.7 }), 1.5) && Near(ImageMosaic.CellRatioFor(new List<double> { 0.7, 0.66, 1.5 }), 2.0 / 3.0)
                && Near(ImageMosaic.CellRatioFor(new List<double> { 1.0, 1.1, 0.9 }), 1), "le format des cases suit celui de la plupart des images : paysage, portrait ou carré");

            // Trop haute pour la page : réduite d'un bloc, centrée.
            var tall = ImageMosaic.Uniform(12, width, gap, 2, 1);
            var fitted = ImageMosaic.FitHeight(tall, width, 500);
            t.Check(ImageMosaic.HeightOf(tall) > 500 && Near(ImageMosaic.HeightOf(fitted), 500) && Near(fitted[0].Width / fitted[0].Height, 1)
                && Near(fitted[0].X, width - fitted[1].Right), "une mosaïque plus haute que la page est réduite d'un bloc, sans déformer, et centrée");
            t.Check(ReferenceEquals(ImageMosaic.FitHeight(grid, width, 5000)[0].GetType(), grid[0].GetType()) && Near(ImageMosaic.HeightOf(ImageMosaic.FitHeight(grid, width, 5000)), ImageMosaic.HeightOf(grid)),
                "…et laissée telle quelle quand elle tient");

            // Posée dans une page : les images sont là où la mosaïque les a mises, le texte coule au-dessus et en dessous.
            var project = Project.CreateNew();
            var setup = new PageSetup();
            var placedBoxes = ImageMosaic.Justified(new List<double> { 1.5, 1.5, 1.5, 1.5 }, setup.ContentWidthPx, ImageMosaic.DefaultGapPx,
                ImageMosaic.TargetRowHeight(4, setup.ContentWidthPx, ImageMosaic.DefaultGapPx));
            var document = Document(12);
            for (var i = 0; i < placedBoxes.Count; i++)
            {
                var id = project.AddImage(Png(600, 400, 40 + i), ".png");
                document.Paragraphs[1].Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { X = placedBoxes[i].X, Y = 150 + placedBoxes[i].Y, Width = placedBoxes[i].Width, Height = placedBoxes[i].Height } });
            }
            var engine = Compose(project, document, setup);
            var images = engine.Current.Pages[0].Images;
            var exact = images.Count == 4;
            var clear = 0;
            for (var i = 0; exact && i < 4; i++)
            {
                var image = images.Find(delegate(PlacedImage candidate) { return ReferenceEquals(candidate.Run, document.Paragraphs[1].Runs[1 + i]); });
                if (image == null || !Near(image.Rect.X, engine.Current.LeftPxFor(0) + placedBoxes[i].X) || !Near(image.Rect.Y, engine.Current.TopPx + 150 + placedBoxes[i].Y)
                    || !Near(image.Rect.Width, placedBoxes[i].Width)) exact = false;
                else clear += Overlaps(engine, 0, image);
            }
            t.Check(exact && clear == 0 && Whole(engine), "posées dans la page, les quatre images tiennent leur place et le texte coule au-dessus et en dessous de la mosaïque");
        }

        // ------------------------------------------------------------ D4 : les emplacements d'image

        private static void Slots(Harness t)
        {
            // Les gabarits : des cases sur un quadrillage, qui se touchent à un intervalle près.
            const double width = 600;
            const double gap = 10;
            var sound = ImageMosaic.Presets.Length >= 6;
            var seen = new HashSet<string>();
            foreach (var preset in ImageMosaic.Presets)
            {
                var boxes = ImageMosaic.BoxesOf(preset, width, gap);
                if (boxes.Count != preset.Cells.Length || !seen.Add(preset.Id) || string.IsNullOrEmpty(preset.Name) || !ReferenceEquals(ImageMosaic.FindPreset(preset.Id), preset)) sound = false;
                var right = 0.0;
                for (var i = 0; i < boxes.Count; i++)
                {
                    right = Math.Max(right, boxes[i].Right);
                    if (boxes[i].Width < 1 || boxes[i].Height < 1 || boxes[i].X < -0.01) sound = false;
                    for (var j = 0; j < i; j++)
                        if (boxes[i].X < boxes[j].Right - 0.01 && boxes[j].X < boxes[i].Right - 0.01 && boxes[i].Y < boxes[j].Bottom - 0.01 && boxes[j].Y < boxes[i].Bottom - 0.01) sound = false;
                }
                if (!Near(right, width)) sound = false;
            }
            t.Check(sound && ImageMosaic.FindPreset("inconnu") == null, "chaque gabarit d'emplacements remplit la largeur, sans que deux cases se chevauchent (" + ImageMosaic.Presets.Length + " gabarits)");
            var bigTwo = ImageMosaic.BoxesOf(ImageMosaic.FindPreset("big-two"), width, gap);
            t.Check(bigTwo.Count == 3 && Near(bigTwo[0].Bottom, bigTwo[2].Bottom) && Near(bigTwo[1].X, bigTwo[0].Right + gap) && Near(bigTwo[2].Y, bigTwo[1].Bottom + gap)
                && Near(bigTwo[0].Width, 2 * bigTwo[1].Width + gap), "« une grande, deux petites » : la grande couvre deux cases et leur intervalle, les petites s'empilent à côté");

            // Un emplacement dans une page : un cadre posé, que le texte contourne, et rien dans le PDF.
            t.Check(new TextRun { ImageId = ImageLayout.SlotId }.IsImageSlot && !new TextRun { ImageId = "abc" }.IsImageSlot && !new TextRun { Text = "a" }.IsImageSlot,
                "un emplacement d'image se reconnaît à son identifiant");
            var project = Project.CreateNew();
            var setup = new PageSetup();
            var document = Document(10);
            var boxesIn = ImageMosaic.BoxesOf(ImageMosaic.FindPreset("big-two"), setup.ContentWidthPx, ImageMosaic.DefaultGapPx);
            foreach (var box in boxesIn)
                document.Paragraphs[1].Runs.Add(new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout { Framed = true, Fit = ImageLayout.FitFill, X = box.X, Y = 120 + box.Y, Width = box.Width, Height = box.Height } });
            var engine = Compose(project, document, setup);
            var images = engine.Current.Pages[0].Images;
            var placed = images.Count == 3;
            var crossing = 0;
            foreach (var image in images)
            {
                if (!image.Slot || image.Readable) placed = false;
                crossing += Overlaps(engine, 0, image);
            }
            t.Check(placed && Near(images[0].Rect.Width, boxesIn[0].Width) && Near(images[0].Rect.Y, engine.Current.TopPx + 120) && crossing == 0 && Whole(engine),
                "trois emplacements vides tiennent leur place dans la page, et le texte les contourne comme des images");
            var pdf = Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { new PdfPart { Composition = engine.Current } }, new PdfExportOptions { Title = "Emplacements" }));
            t.Check(!pdf.Contains("/Subtype /Image"), "un emplacement vide ne laisse rien dans le PDF");

            // Rempli : la même place, la même taille, l'image rognée au cadre.
            var id = project.AddImage(Png(900, 300, 61), ".png");
            var first = document.Paragraphs[1].Runs[1];
            first.ImageId = id;
            engine = Compose(project, document, setup);
            var filled = engine.Current.Pages[0].Images.Find(delegate(PlacedImage candidate) { return ReferenceEquals(candidate.Run, first); });
            t.Check(filled != null && !filled.Slot && filled.Readable && Near(filled.Rect.Width, boxesIn[0].Width) && Near(filled.Rect.Height, boxesIn[0].Height)
                && filled.Frame != null && filled.Frame.Clips, "rempli, l'emplacement garde sa place et sa taille : l'image remplit le cadre, son surplus rogné");

            // Le gestionnaire d'export signale les emplacements restés vides.
            var planned = Project.CreateNew();
            var chapter = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre à emplacements" };
            planned.Category(Project.KeyWritings).Children.Add(chapter);
            planned.RelinkParents();
            var slotted = new TextParagraph();
            slotted.Runs.Add(new TextRun { Text = "Deux emplacements. " });
            slotted.Runs.Add(new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout { Framed = true, Width = 100, Height = 60 } });
            slotted.Runs.Add(new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout { Framed = true, Width = 100, Height = 60 } });
            chapter.Document.Paragraphs.Add(slotted);
            var bat = Marabook.Exchange.ExportPresets.Find(Marabook.Exchange.ExportPresets.BuiltIn(), Marabook.Exchange.ExportPresets.Bat).Clone();
            var plan = Marabook.Exchange.ExportPlan.Build(planned, new[] { chapter.Id }, bat, null);
            Marabook.Exchange.ExportWarning told = null;
            foreach (var warning in plan.Warnings) if (warning.Text.Contains("emplacement")) told = warning;
            t.Check(told != null && told.Text.StartsWith("2 emplacements d'image") && told.Level == Marabook.Exchange.ExportWarning.Info && told.Detail.Contains("Chapitre à emplacements")
                && plan.WeakImages(planned, bat).Count == 0, "l'export signale les emplacements restés vides, et l'écrit du premier : " + (told == null ? "-" : told.Text));

            // Les exports qui recoulent le texte passent l'emplacement sans broncher.
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c104-slots-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "emplacements.docx");
                Marabook.Exchange.Docx.Export(document, StyleSheet.CreateDefault(), path, new PageSetup(), null, project);
                string xml;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                using (var reader = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8))
                    xml = reader.ReadToEnd();
                var drawings = xml.Split(new[] { "<w:drawing>" }, StringSplitOptions.None).Length - 1;
                t.Check(drawings == 1, "Word : seule l'image posée sort, les deux emplacements vides sont passés (" + drawings + " dessin)");
                var markdown = Marabook.Exchange.MarkdownExchange.Export(document);
                t.Check(markdown != null && !markdown.Contains(ImageLayout.SlotId), "Markdown : pas de trace des emplacements vides");

                // Le .plot rend les emplacements.
                var saved = Project.CreateNew();
                var text = saved.Category(Project.KeyWritings).Children[0];
                text.Document = TextDocument.FromPlainText("Emplacements :");
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout { Framed = true, Fit = ImageLayout.FitFill, X = 10, Y = 20, Width = 200, Height = 100 } });
                var plot = Path.Combine(dir, "emplacements.plot");
                Marabook.Persistence.PlotFile.Save(saved, plot);
                var back = Marabook.Persistence.PlotFile.Load(plot).Category(Project.KeyWritings).Children[0].Document.Paragraphs[0].Runs;
                var slot = back.Find(delegate(TextRun run) { return run.ImageId != null; });
                t.Check(slot != null && slot.IsImageSlot && slot.Image != null && slot.Image.Framed && Near(slot.Image.Width, 200) && Near(slot.Image.Height, 100),
                    "le .plot rend un emplacement vide, son cadre et sa taille");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        // ------------------------------------------------------------ D2 : les blocs de texte

        private static TextRun Block(string kind, string text, double width = 0)
        {
            return new TextRun { ImageId = ImageLayout.BlockId, Image = new ImageLayout { Framed = true, BlockKind = kind, Text = text, Width = width } };
        }

        private static PlacedImage BlockOn(CompositionEngine engine, TextRun run)
        {
            foreach (var page in engine.Current.Pages)
                foreach (var image in page.Images)
                    if (ReferenceEquals(image.Run, run)) return image;
            return null;
        }

        /// <summary>Les lignes du bloc tiennent-elles toutes dans son cadre ?</summary>
        private static bool Inside(PlacedImage block)
        {
            if (block == null || block.CaptionLines == null || block.CaptionLines.Count == 0) return false;
            foreach (var line in block.CaptionLines)
            {
                double min, max;
                Extent(line.Line, out min, out max);
                if (line.Y < block.Rect.Y - 0.05 || line.Y + line.Line.Height > block.Rect.Bottom + 0.05) return false;
                if (max > min && (block.CaptionLeft + min < block.Rect.X - 0.05 || block.CaptionLeft + max > block.Rect.Right + 0.05)) return false;
            }
            return true;
        }

        private static void Blocks(Harness t)
        {
            t.Check(Block(ImageLayout.BlockPull, "a").IsTextBlock && !Block(ImageLayout.BlockPull, "a").IsImageSlot && !new TextRun { ImageId = "abc" }.IsTextBlock
                && new ImageLayout().ActiveBlockKind == ImageLayout.BlockPull && new ImageLayout { BlockKind = "?" }.ActiveBlockKind == ImageLayout.BlockPull
                && new ImageLayout { BlockKind = ImageLayout.BlockBox }.ActiveBlockKind == ImageLayout.BlockBox
                && !new ImageLayout { Text = "a" }.SameAs(new ImageLayout { Text = "b" }) && !new ImageLayout { BlockKind = ImageLayout.BlockLead }.SameAs(new ImageLayout()),
                "un bloc de texte se reconnaît à son identifiant ; son genre d'office est l'exergue ; son texte et son genre comptent dans son placement");
            t.Check(TextBlocks.ParagraphsOf("Un\r\n\r\n  Deux  \nTrois\r").Count == 3 && TextBlocks.ParagraphsOf(null).Count == 0 && TextBlocks.Kinds.Length == 3,
                "le texte d'un bloc : un paragraphe par ligne, les lignes vides passées");

            var project = Project.CreateNew();
            var setup = new PageSetup();
            const string sentence = "Une phrase assez longue pour tenir sur plusieurs lignes quand le bloc est étroit, et sur une seule quand il est large.";

            // Un exergue attaché à sa ligne : la largeur de la zone, la hauteur de son texte, le texte courant autour.
            var pull = Block(ImageLayout.BlockPull, sentence);
            var document = Document(10, pull, 1);
            var engine = Compose(project, document, setup);
            var placed = BlockOn(engine, pull);
            t.Check(placed != null && placed.Block == ImageLayout.BlockPull && !placed.Readable && !placed.Slot && Near(placed.Rect.Width, setup.ContentWidthPx),
                "un exergue sans largeur prend celle de la zone de texte");
            t.Check(Inside(placed) && Overlaps(engine, 0, placed) == 0 && Whole(engine), "…ses lignes tiennent dans son cadre, le texte courant passe au-dessus et en dessous, rien ne se perd");
            var bodyHeight = engine.Current.Pages[0].Lines[0].Line.Height;
            t.Check(placed.CaptionLines[0].Line.Height > bodyHeight * 1.2, "…composé plus grand que le corps (" + placed.CaptionLines[0].Line.Height.ToString("0.#") + " contre " + bodyHeight.ToString("0.#") + " px)");
            double min, max;
            Extent(placed.CaptionLines[placed.CaptionLines.Count - 1].Line, out min, out max);
            t.Check(Math.Abs((placed.CaptionLeft + (min + max) / 2) - (placed.Rect.X + placed.Rect.Width / 2)) < 1.5, "…et centré dans son cadre");

            // Plus étroit : plus de lignes, un cadre plus haut — la hauteur suit le texte, pas un réglage.
            var wideLines = placed.CaptionLines.Count;
            var wideHeight = placed.Rect.Height;
            pull.Image.Width = 220;
            pull.Image.Height = 10;
            engine = Compose(project, document, setup);
            placed = BlockOn(engine, pull);
            t.Check(placed != null && Near(placed.Rect.Width, 220) && placed.CaptionLines.Count > wideLines && placed.Rect.Height > wideHeight && Inside(placed),
                "rétréci, le bloc se recompose : plus de lignes, un cadre plus haut (" + wideLines + " puis " + placed.CaptionLines.Count + " lignes)");

            // Habillé : le texte courant passe à côté.
            pull.Image.Wrap = ImageLayout.WrapAround;
            pull.Image.X = 0;
            pull.Image.Y = 150;
            engine = Compose(project, document, setup);
            placed = BlockOn(engine, pull);
            var beside = 0;
            foreach (var line in engine.Current.Pages[0].Lines)
                if (line.Y + line.Line.Height > placed.Rect.Y + 1 && line.Y < placed.Rect.Bottom - 1) beside++;
            t.Check(placed != null && placed.Wrap && beside > 0 && Overlaps(engine, 0, placed) == 0 && Whole(engine), "habillé « de part et d'autre », le texte courant coule à côté du bloc (" + beside + " lignes)");

            // L'encadré : un fond, des marges, son premier paragraphe en titre. Le chapô : en gras.
            var box = Block(ImageLayout.BlockBox, "Le titre\nLe corps de l'encadré, en romain.");
            engine = Compose(project, Document(6, box, 1), setup);
            placed = BlockOn(engine, box);
            t.Check(placed != null && placed.Block == ImageLayout.BlockBox && placed.CaptionLines.Count == 2 && placed.CaptionLeft > placed.Rect.X + 5
                && placed.CaptionLines[0].Y > placed.Rect.Y + 5 && Inside(placed) && placed.CaptionLines[0].Line.Height < bodyHeight,
                "un encadré : deux paragraphes, en retrait des bords du fond, composés un peu plus petit que le corps");
            var lead = Block(ImageLayout.BlockLead, "Le chapô annonce le texte.");
            engine = Compose(project, Document(6, lead, 0), setup);
            placed = BlockOn(engine, lead);
            t.Check(placed != null && placed.Block == ImageLayout.BlockLead && Near(placed.CaptionLeft, placed.Rect.X) && placed.CaptionLines.Count == 1 && placed.CaptionLines[0].Line.Height > bodyHeight,
                "un chapô : au bord de son cadre, plus grand que le corps");
            var empty = Block(ImageLayout.BlockPull, null);
            engine = Compose(project, Document(4, empty, 0), setup);
            placed = BlockOn(engine, empty);
            t.Check(placed != null && placed.CaptionLines != null && placed.CaptionLines.Count == 0 && placed.Rect.Height >= 24 && Whole(engine), "un bloc vide garde une hauteur saisissable");

            // En colonnes : dans sa colonne, ou en travers de toutes.
            var columns = Setup(2);
            var title = Block(ImageLayout.BlockLead, "Un chapô en travers des deux colonnes de la page.");
            var columnDocument = Document(14, title, 0);
            engine = Compose(project, columnDocument, columns);
            placed = BlockOn(engine, title);
            t.Check(placed != null && Near(placed.Rect.Width, columns.ColumnWidthPx), "dans un texte en colonnes, le bloc tient dans sa colonne");
            title.Image.ColumnSpan = PageSetup.MaxColumns;
            engine = Compose(project, columnDocument, columns);
            placed = BlockOn(engine, title);
            t.Check(placed != null && Near(placed.Rect.Width, columns.ContentWidthPx) && Inside(placed) && Overlaps(engine, 0, placed) == 0 && Whole(engine),
                "…ou s'étend sur toute la largeur : les deux colonnes commencent sous lui");

            // Le PDF : le fond de l'encadré et les filets de l'exergue.
            var plainPdf = Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { new PdfPart { Composition = Compose(project, Document(6), setup).Current } }, new PdfExportOptions { Title = "Blocs" }));
            var boxPdf = Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { new PdfPart { Composition = Compose(project, Document(6, box, 1), setup).Current } }, new PdfExportOptions { Title = "Blocs" }));
            var pullPdf = Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { new PdfPart { Composition = Compose(project, Document(6, Block(ImageLayout.BlockPull, "Exergue."), 1), setup).Current } }, new PdfExportOptions { Title = "Blocs" }));
            Func<string, int> fills = delegate(string pdf) { return ImagesLotCTests.Operators(pdf).Split(new[] { " re f\n" }, StringSplitOptions.None).Length - 1; };
            t.Check(fills(boxPdf) == fills(plainPdf) + 1 && fills(pullPdf) == fills(plainPdf) + 2 && boxPdf.Length > plainPdf.Length && !boxPdf.Contains("/Subtype /Image"),
                "le PDF porte le fond de l'encadré et les deux filets de l'exergue — sans image");

            // Les formats qui recoulent le texte : le bloc rejoint son paragraphe.
            var flow = Document(3, Block(ImageLayout.BlockPull, "La phrase en exergue."), 1);
            flow.Paragraphs[2].Runs.Add(Block(ImageLayout.BlockBox, "Titre\nCorps."));
            var flat = TextBlocks.Flatten(flow);
            var noBlock = flat.Paragraphs.Count == flow.Paragraphs.Count && !TextBlocks.Any(flat) && TextBlocks.Any(flow);
            var second = flat.Paragraphs[1].Runs;
            var third = flat.Paragraphs[2].Runs;
            t.Check(noBlock && second.Count >= 3 && second[second.Count - 2].IsLineBreak && second[second.Count - 1].Text == "La phrase en exergue." && second[second.Count - 1].Italic == true,
                "versé dans le texte, l'exergue suit son paragraphe, à la ligne, en italique — le nombre de paragraphes ne change pas");
            t.Check(third[third.Count - 1].Text == "Corps." && third[third.Count - 1].Bold != true && third[third.Count - 3].Text == "Titre" && third[third.Count - 3].Bold == true,
                "…l'encadré, son titre en gras puis son corps");
            t.Check(ReferenceEquals(TextBlocks.Flatten(flat), flat) && ReferenceEquals(flat.Paragraphs[0], flow.Paragraphs[0]) && TextBlocks.Any(flow),
                "…un document sans bloc est rendu tel quel, et le document d'origine n'est pas touché");
            var markdown = Marabook.Exchange.MarkdownExchange.Export(flow);
            t.Check(markdown.Contains("La phrase en exergue.") && markdown.Contains("Corps.") && !markdown.Contains(ImageLayout.BlockId + ")"), "Markdown : le texte des blocs sort avec le texte");
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c104-blocs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "blocs.docx");
                Marabook.Exchange.Docx.Export(flow, StyleSheet.CreateDefault(), path, new PageSetup(), null, project);
                string xml;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                using (var reader = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8))
                    xml = reader.ReadToEnd();
                t.Check(xml.Contains("La phrase en exergue.") && xml.Contains("Corps.") && !xml.Contains("<w:drawing>"), "Word : le texte des blocs sort avec le texte, sans dessin");

                var saved = Project.CreateNew();
                var text = saved.Category(Project.KeyWritings).Children[0];
                text.Document = TextDocument.FromPlainText("Blocs :");
                text.Document.Paragraphs[0].Runs.Add(Block(ImageLayout.BlockBox, "Titre\nCorps.", 240));
                text.Document.Paragraphs[0].Runs.Add(Block(ImageLayout.BlockPull, "Exergue."));
                var plot = Path.Combine(dir, "blocs.plot");
                Marabook.Persistence.PlotFile.Save(saved, plot);
                var back = Marabook.Persistence.PlotFile.Load(plot).Category(Project.KeyWritings).Children[0].Document.Paragraphs[0].Runs.FindAll(delegate(TextRun run) { return run.IsTextBlock; });
                t.Check(back.Count == 2 && back[0].Image.Text == "Titre\nCorps." && back[0].Image.BlockKind == ImageLayout.BlockBox && Near(back[0].Image.Width, 240) && back[0].Image.Framed
                    && back[1].Image.Text == "Exergue." && back[1].Image.BlockKind == null, "le .plot rend les blocs de texte : leur texte, leur genre, leur largeur");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        // ------------------------------------------------------------ le .plot

        private static void Persistence(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-c104-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var text = project.Category(Project.KeyWritings).Children[0];
                var id = project.AddImage(Png(600, 400, 22), ".png");
                text.Document = TextDocument.FromPlainText("Images :");
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 150, Height = 100, ColumnSpan = 2 } });
                text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 80, Height = 60 } });
                text.Page = new PageSetup { Columns = 4, ColumnGapMm = 7.5 };
                var path = Path.Combine(dir, "lot-d.plot");
                Marabook.Persistence.PlotFile.Save(project, path);
                var loaded = Marabook.Persistence.PlotFile.Load(path);
                var item = loaded.Category(Project.KeyWritings).Children[0];
                var back = new List<ImageLayout>();
                foreach (var run in item.Document.Paragraphs[0].Runs) if (run.ImageId != null) back.Add(run.Image);
                t.Check(item.Page != null && item.Page.Columns == 4 && Near(item.Page.ColumnGapMm, 7.5), "le .plot rend quatre colonnes et leur gouttière");
                t.Check(back.Count == 2 && back[0].ColumnSpan == 2 && back[1].ColumnSpan == 0, "…et l'image sur deux colonnes");
                string json = null;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                    foreach (var entry in zip.Entries)
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                        {
                            var content = reader.ReadToEnd();
                            if (content.Contains("\"ispan\"")) json = content;
                        }
                t.Check(json != null && json.Split(new[] { "\"ispan\"" }, StringSplitOptions.None).Length == 2, "une image dans sa colonne n'écrit pas la clé");

                // La gouttière d'office ne s'écrit pas : un .plot sans colonnes ne change pas.
                text.Page = new PageSetup { Columns = 2 };
                Marabook.Persistence.PlotFile.Save(project, path);
                var silent = true;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                    foreach (var entry in zip.Entries)
                        using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                            if (reader.ReadToEnd().Contains("columnGapMm")) silent = false;
                t.Check(silent, "la gouttière d'office (5 mm) n'est pas écrite");
                text.Page = new PageSetup { BaselineGrid = true, BaselineStepPt = 13.5, ShowBaselineGrid = true };
                Marabook.Persistence.PlotFile.Save(project, path);
                var grid = Marabook.Persistence.PlotFile.Load(path).Category(Project.KeyWritings).Children[0].Page;
                t.Check(grid != null && grid.BaselineGrid && Near(grid.BaselineStepPt, 13.5) && grid.ShowBaselineGrid, "le .plot rend la grille de lignes de base, son pas et son affichage");
                t.Check(new ImageLayout { ColumnSpan = 2 }.ActiveSpan == 2 && new ImageLayout { ColumnSpan = 2, Free = true }.ActiveSpan == 1
                    && new ImageLayout { ColumnSpan = 2, Framed = true, PinV = ImageLayout.PinLine }.ActiveSpan == 1
                    && !new ImageLayout { ColumnSpan = 2 }.SameAs(new ImageLayout()),
                    "« sur N colonnes » vaut pour l'image simple et le cadre, pas en placement libre ni dans la ligne");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
