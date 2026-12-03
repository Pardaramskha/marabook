using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C97 — LES RELECTURES (2.0.0, 02/12/2026), jalon 1 : l'aller-retour.
    /// La fiche de relecture (les deux d'office, la moyenne, les critères
    /// disqualifiants, ce qui manque) ; l'envoi (une version par écrit, jamais
    /// évincée) ; le .beta (ce qui part, ce qui ne part pas, l'aller-retour du
    /// fichier) ; le relecteur qui annote ; le retour rapatrié posé sur le
    /// texte envoyé ; le report sur un texte qui a bougé ; le .plot v47 ; le
    /// .loupe.</summary>
    public static class BetaReadingTests
    {
        private static TextDocument Doc(params string[] paragraphs)
        {
            return TextDocument.FromPlainText(string.Join("\n", paragraphs));
        }

        /// <summary>Le relecteur annote : le passage [start, end[ du paragraphe.</summary>
        private static Annotation Annotate(TextDocument document, int paragraph, int start, int end, string text, string kind)
        {
            var annotation = new Annotation { Text = text, Kind = kind, Created = "2026-12-02 10:00" };
            var id = annotation.Id;
            PivotEdit.ApplyFormat(document.Paragraphs[paragraph], start, end, delegate(TextRun run) { run.AnnotationId = id; });
            document.Annotations.Add(annotation);
            return annotation;
        }

        private static int Count(string text, string piece)
        {
            var count = 0;
            for (var at = text.IndexOf(piece, StringComparison.Ordinal); at >= 0; at = text.IndexOf(piece, at + piece.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        /// <summary>Vrai si chaque ligne de la table xref désigne bien « n 0 obj ».</summary>
        private static bool XrefHolds(byte[] pdf)
        {
            var text = System.Text.Encoding.Latin1.GetString(pdf);
            var start = text.LastIndexOf("startxref", StringComparison.Ordinal);
            if (start < 0) return false;
            var xref = int.Parse(text.Substring(start + 9, text.IndexOf("%%EOF", start, StringComparison.Ordinal) - start - 9).Trim());
            if (string.CompareOrdinal(text, xref, "xref", 0, 4) != 0) return false;
            var lines = text.Substring(xref).Split('\n');
            var count = int.Parse(lines[1].Split(' ')[1]);
            for (var n = 1; n < count; n++)
            {
                var offset = int.Parse(lines[2 + n].Substring(0, 10));
                var expected = n + " 0 obj";
                if (string.CompareOrdinal(text, offset, expected, 0, expected.Length) != 0) return false;
            }
            return count > 5;
        }

        public static void Run(Harness t)
        {
            t.Suite("C97 — les relectures : fiches, envoi, .beta, retour, report (02/12)");

            // ================================================== la fiche
            var committee = ReviewSheet.Committee();
            var scores = committee.Blocks.FindAll(delegate(ReviewBlock b) { return b.Kind == ReviewBlockKind.Score; });
            t.Equal(11, scores.Count, "la fiche « Comité de lecture » : onze critères notés, comme le modèle de Rémi");
            t.Equal(2, scores.FindAll(delegate(ReviewBlock b) { return b.Disqualifying; }).Count, "…dont deux disqualifiants (ligne éditoriale, faisabilité)");
            t.Check(committee.First(ReviewBlockKind.Header).Fields.Count == 5 && committee.First(ReviewBlockKind.Choice).Options.Count == 5
                && committee.First(ReviewBlockKind.Flags).Options.Count == 4 && committee.First(ReviewBlockKind.Average) != null,
                "…un en-tête à cinq champs, un avis global à cinq niveaux, quatre signalements, une moyenne");
            t.Check(ReviewSheet.BetaReading().Blocks.Count > 0 && ReviewSheet.Defaults().Count == 2, "deux fiches d'office : « Comité de lecture » et « Bêta-lecture »");

            var answers = new ReviewAnswers();
            t.Check(ReviewMath.Average(committee, answers, 5) == null && ReviewMath.AverageText(committee, answers, 5) == "—", "rien de noté : pas de moyenne");
            answers.Ensure(scores[0].Id).Score = 4;
            answers.Ensure(scores[1].Id).Score = 3;
            answers.Ensure(scores[2].Id).Score = 5;
            t.Equal("4,0 / 5", ReviewMath.AverageText(committee, answers, 5), "la moyenne ne compte que les critères notés");
            t.Equal("16,0 / 20", ReviewMath.AverageText(committee, answers, 20), "…et se ramène à l'échelle demandée");
            int total;
            t.Check(ReviewMath.Scored(committee, answers, out total) == 3 && total == 11, "trois critères notés sur onze");
            t.Equal(0, ReviewMath.Disqualified(committee, answers).Count, "une ligne éditoriale à 4 ne disqualifie rien");
            answers.Ensure(scores[10].Id).Score = 1;
            var out1 = ReviewMath.Disqualified(committee, answers);
            t.Check(out1.Count == 1 && out1[0].Title == "Faisabilité éditoriale", "la note la plus basse sur un critère disqualifiant : il est relevé");
            answers.Ensure(scores[3].Id).Score = 1;
            t.Equal(1, ReviewMath.Disqualified(committee, answers).Count, "…la même note sur un critère ordinaire ne l'est pas");
            // Deux échelles : chaque critère pèse pareil.
            var mixed = new ReviewSheet();
            mixed.Blocks.Add(new ReviewBlock { Kind = ReviewBlockKind.Score, Title = "A", Scale = 5 });
            mixed.Blocks.Add(new ReviewBlock { Kind = ReviewBlockKind.Score, Title = "B", Scale = 20 });
            var mixedAnswers = new ReviewAnswers();
            mixedAnswers.Ensure(mixed.Blocks[0].Id).Score = 5;
            mixedAnswers.Ensure(mixed.Blocks[1].Id).Score = 10;
            t.Equal("7,5 / 10", ReviewMath.AverageText(mixed, mixedAnswers, 10), "des échelles différentes : chaque critère pèse pareil (5/5 et 10/20 = 7,5/10)");

            var verdictBlock = committee.First(ReviewBlockKind.Choice);
            t.Equal("", ReviewMath.Verdict(committee, answers), "pas d'avis global tant qu'il n'est pas choisi");
            answers.Ensure(verdictBlock.Id).Choice = 1;
            t.Equal("★★★★ Favorable", ReviewMath.Verdict(committee, answers), "l'avis global choisi est le verdict de la fiche");
            var missing = ReviewMath.Missing(committee, answers);
            t.Check(missing.Count == 6 + 5 && !missing.Contains(verdictBlock) && !missing.Contains(committee.First(ReviewBlockKind.Flags)),
                "ce qui reste à remplir : les textes libres et les critères sans note — ni l'avis donné, ni les signalements (" + missing.Count + ")");
            t.Check(ReviewMath.FieldValue(ReviewField.SourceSigns, "T", "A", 123456, 20000, 83) == "123" + " " + "456"
                || ReviewMath.FieldValue(ReviewField.SourceSigns, "T", "A", 123456, 20000, 83) == "123 456",
                "l'en-tête : les signes du manuscrit, en chiffres lisibles");
            t.Check(ReviewMath.FieldValue("", "T", "A", 1, 1, 1) == null && ReviewMath.FieldValue(ReviewField.SourceTitle, "T", "A", 1, 1, 1) == "T", "…le titre ; un champ libre reste à remplir");
            t.Check(ReviewMath.EstimatedPages(0) == 0 && ReviewMath.EstimatedPages(10) == 1 && ReviewMath.EstimatedPages(3001) == 3, "les pages estimées : 1 500 signes la page");

            // ---- le JSON d'une fiche et de ses réponses
            answers.Ensure(committee.First(ReviewBlockKind.Flags).Id).Flags.Add(2);
            answers.Ensure(committee.First(ReviewBlockKind.Text).Id).Text = "Un résumé.";
            answers.Fields[committee.First(ReviewBlockKind.Header).Fields[2].Id] = "Imaginaire";
            var sheetBack = ReviewJson.ReadSheet(Json.Parse(Json.Write(ReviewJson.BuildSheet(committee))));
            t.Check(sheetBack.Id == committee.Id && sheetBack.Blocks.Count == committee.Blocks.Count && sheetBack.Name == "Comité de lecture", "la fiche fait l'aller-retour du JSON");
            var same = true;
            for (var i = 0; i < committee.Blocks.Count; i++)
            {
                var a = committee.Blocks[i];
                var b = sheetBack.Blocks[i];
                if (a.Id != b.Id || a.Kind != b.Kind || a.Title != b.Title || a.Hint != b.Hint || a.Scale != b.Scale || a.Disqualifying != b.Disqualifying
                    || a.Options.Count != b.Options.Count || a.Fields.Count != b.Fields.Count || a.Lines != b.Lines) same = false;
            }
            t.Check(same, "…bloc par bloc : nature, titre, consigne, échelle, drapeau, options, champs");
            var answersBack = ReviewJson.ReadAnswers(Json.Parse(Json.Write(ReviewJson.BuildAnswers(answers))));
            t.Check(answersBack.Of(scores[0].Id).Score == 4 && answersBack.Of(verdictBlock.Id).Choice == 1
                && answersBack.Of(committee.First(ReviewBlockKind.Flags).Id).Flags.Contains(2) && answersBack.Of(committee.First(ReviewBlockKind.Text).Id).Text == "Un résumé."
                && answersBack.Field(committee.First(ReviewBlockKind.Header).Fields[2].Id) == "Imaginaire",
                "les réponses aussi : note, choix, signalement coché, texte, champ d'en-tête");
            var unknown = ReviewJson.ReadSheet(Json.Parse("{\"name\":\"X\",\"blocks\":[{\"kind\":\"hologramme\",\"title\":\"Futur\"}]}"));
            t.Check(unknown.Blocks.Count == 1 && unknown.Blocks[0].Kind == ReviewBlockKind.Text && unknown.Blocks[0].Title == "Futur", "un bloc d'une nature inconnue se lit comme un texte libre : rien n'est perdu");

            // ---- le .loupe
            var loupe = LoupeFile.Deserialize(LoupeFile.Serialize(committee));
            t.Check(loupe.Id != committee.Id && loupe.Blocks.Count == committee.Blocks.Count && loupe.Name == committee.Name, "un .loupe rend la fiche, sous un identifiant neuf");
            t.Throws<InvalidDataException>(delegate { LoupeFile.Deserialize("{\"autre\":1}"); }, "un JSON qui n'est pas un .loupe est refusé");
            t.Throws<InvalidDataException>(delegate { LoupeFile.Deserialize("pas du json"); }, "…un fichier quelconque aussi");
            t.Equal("Comité de lecture.loupe", LoupeFile.SuggestedName(committee), "son nom de fichier proposé");

            // ---- la fiche en PDF : vierge = un formulaire à remplir ; remplie = ses réponses imprimées
            var blankPdf = Marabook.Print.SheetPdf.Build(committee, null, null, null);
            var blankText = System.Text.Encoding.Latin1.GetString(blankPdf);
            t.Check(blankText.StartsWith("%PDF-1.6") && blankText.TrimEnd().EndsWith("%%EOF") && blankText.Contains("/AcroForm") && blankText.Contains("/NeedAppearances true"),
                "la fiche vierge est un PDF à formulaire");
            // 5 champs d'en-tête + 5 textes libres + 11 commentaires + 1 moyenne + 1 « précisions » = 23 zones de texte ;
            // 4 cases à cocher ; 11 critères notés + 1 avis global = 12 groupes à choix unique.
            t.Equal(23, Count(blankText, "/FT /Tx"), "…ses zones de texte : en-tête, textes libres, commentaires, moyenne, précisions");
            t.Equal(4 + 12, Count(blankText, "/FT /Btn"), "…quatre cases à cocher et douze choix uniques (onze notes, l'avis global)");
            t.Check(Count(blankText, "/N << /n") == 55 && Count(blankText, "/N << /o") == 5, "…soixante boutons : cinq notes par critère, cinq avis");
            t.Check(XrefHolds(blankPdf), "…sa table de références désigne bien chaque objet");
            t.Check(Count(blankText, "/Type /Page ") >= 2 && blankText.Contains("page 1 sur "), "…sur plusieurs pages, numérotées au pied");
            var filledPdf = Marabook.Print.SheetPdf.Build(committee, answers, "Clara", "Le Désert");
            var filledText = System.Text.Encoding.Latin1.GetString(filledPdf);
            t.Check(!filledText.Contains("/AcroForm") && Count(filledText, "/FT /") == 0 && filledText.Contains("relecture de Clara") && filledText.Contains("(Un r\u00E9sum\u00E9.)") && filledText.Contains("(Imaginaire)") && XrefHolds(filledPdf),
                "la fiche remplie n'a plus de champ : le relecteur, ses textes et l'en-tête y sont imprimés");
            t.Check(filledText.Contains("Crit\u00E8re disqualifiant \u00E0 la note la plus basse : Faisabilit\u00E9 \u00E9ditoriale."), "…le critère disqualifiant tombé y est relevé");
            t.Check(!blankText.Contains("\u2605") && !blankText.Contains("(?"), "les étoiles de l'avis sont dessinées, pas écrites dans une police qui ne les a pas");
            // Un bloc n'est jamais coupé à son titre : un texte libre de seize lignes en bas de page part sur la suivante.
            var tall = new ReviewSheet { Name = "Hauteur" };
            for (var i = 0; i < 6; i++) tall.Blocks.Add(new ReviewBlock { Kind = ReviewBlockKind.Text, Title = "Bloc " + i, Lines = 12 });
            var tallText = System.Text.Encoding.Latin1.GetString(Marabook.Print.SheetPdf.Build(tall, null, null, null));
            t.Check(Count(tallText, "/Type /Page ") == 2 && Count(tallText, "/FT /Tx") == 6 && XrefHolds(System.Text.Encoding.Latin1.GetBytes(tallText)), "six grands blocs : quatre sur la première page, deux sur la seconde, aucun coupé");
            t.Check(Marabook.Print.SheetPdf.Wrap("un deux trois quatre cinq", false, 10, 60).Count > 1 && Marabook.Print.SheetPdf.Wrap("court", false, 10, 200).Count == 1
                && Math.Abs(Marabook.Print.SheetPdf.TextWidth("Aé", false, 10) - (6.67 + 5.56)) < 0.01, "le texte passe à la ligne à la largeur donnée ; une lettre accentuée a la chasse de sa lettre nue");

            // ================================================== l'envoi
            var project = Project.CreateNew();
            project.Name = "Le Désert des arbres";
            project.Author = "Rémi";
            t.Equal(2, project.ReviewSheets.Count, "un projet neuf a ses deux fiches de relecture d'office");
            var writings = project.Category(Project.KeyWritings);
            var one = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre un", Document = Doc("Il pleuvait sur la ville depuis trois jours.", "Personne ne s'en plaignait vraiment.", "Marthe ferma la fenêtre.") };
            var two = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre deux", Document = Doc("Le lendemain, le soleil revint.") };
            writings.Children.Add(one);
            writings.Children.Add(two);
            project.RelinkParents();
            // Une annotation de l'auteur, avant l'envoi : elle ne doit pas partir.
            var mine = Annotate(one.Document, 0, 3, 12, "à revoir", "");
            var sending = ReviewFlow.Send(project, new List<BinderItem> { one, two }, "Le Désert — premier jet", project.ReviewSheets[0], "Soyez francs.", "2027-01-15", false, new[] { "Clara", " Yannis ", "Clara" }, null);
            t.Check(project.ReviewSendings.Count == 1 && sending.Texts.Count == 2 && sending.Readers.Count == 2 && sending.Readers[1] == "Yannis", "l'envoi est retenu : deux écrits, deux relecteurs nommés (rognés, sans doublon)");
            t.Check(sending.Sheet != null && sending.Sheet != project.ReviewSheets[0] && sending.Sheet.Blocks.Count == project.ReviewSheets[0].Blocks.Count, "…la fiche jointe est une copie figée");
            var sentOne = ReviewFlow.SnapshotOf(project, sending.Find(one.Id));
            t.Check(sentOne != null && sentOne.Origin == SnapshotOrigin.Review && !sentOne.IsAutomatic && sentOne.DisplayLabel.StartsWith("Envoyé en relecture"), "une version « Envoyé en relecture » par écrit");
            t.Equal(sending.Texts[0].Words + sending.Texts[1].Words, sending.Words, "…les mots de l'envoi");
            // Jamais évincée : vingt-cinq versions manuelles plus tard, elle est toujours là.
            for (var i = 0; i < 25; i++)
            {
                one.Document.Paragraphs[2].Runs[0].Text = "Marthe ferma la fenêtre " + i + ".";
                SnapshotStore.Capture(project, one, "v" + i, SnapshotOrigin.Manual, 5);
            }
            one.Document.Paragraphs[2].Runs[0].Text = "Marthe ferma la fenêtre.";
            t.Check(ReviewFlow.SnapshotOf(project, sending.Find(one.Id)) != null && SnapshotStore.Of(project, one.Id).Count == 5, "la version d'envoi n'est jamais évincée par le plafond (5 gardées, elle comprise)");

            // ================================================== le .beta
            var package = BetaFile.Build(project, sending, "Clara", 0);
            t.Check(package.Texts.Count == 2 && package.Title == "Le Désert — premier jet" && package.Author == "Rémi" && package.Reader == "Clara" && package.Message == "Soyez francs.", "le paquet : deux écrits, le titre, l'auteur, le destinataire, le mot de l'auteur");
            t.Check(package.Texts[0].Document.Annotations.Count == 0 && package.Texts[0].Document.AnnotationOrder(false).Count == 0, "les annotations de l'auteur ne partent pas");
            t.Equal(sentOne.Document.ToPlainText(), package.Texts[0].Document.ToPlainText(), "le texte qui part est celui de la version d'envoi, au caractère près");
            t.Check(package.Texts[0].Signs > 0 && package.Signs == package.Texts[0].Signs + package.Texts[1].Signs && package.PagesForSheet == 1, "les signes du manuscrit, et ses pages estimées");
            sending.AuthorHidden = true;
            t.Equal("", BetaFile.Build(project, sending, "", 0).Author, "auteur masqué : son nom ne part pas");
            sending.AuthorHidden = false;
            t.Equal("Le Désert — premier jet — pour Clara.beta", BetaFile.SuggestedName(package.Title, "Clara", false), "le nom du fichier envoyé");
            t.Equal("Le Désert — premier jet — relecture de Clara.beta", BetaFile.SuggestedName(package.Title, "Clara", true), "…et celui du fichier rendu");

            var dir = Path.Combine(Path.GetTempPath(), "marabook-c97-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var betaPath = Path.Combine(dir, "envoi.beta");
                BetaFile.Save(package, betaPath);
                t.Check(BetaFile.LooksLikeBeta(betaPath), "le fichier écrit se reconnaît comme une relecture");
                using (var archive = ZipFile.OpenRead(betaPath))
                {
                    var names = new List<string>();
                    foreach (var entry in archive.Entries) names.Add(entry.FullName);
                    t.Check(names.Contains("beta.json") && names.Contains("styles.json") && names.Contains("page.json") && names.Contains("sheet.json")
                        && names.Contains("reading.json") && names.Contains("texts/" + one.Id + ".json") && names.Count == 7,
                        "l'archive : manifeste, styles, page, fiche, lecture, un fichier par écrit — et rien d'autre (" + names.Count + " entrées)");
                }

                // ---- le relecteur ouvre, annote, remplit, rend
                var opened = BetaFile.Load(betaPath);
                t.Check(!opened.NewerFormat && opened.SendingId == sending.Id && opened.Texts.Count == 2 && opened.Sheet != null && opened.Deadline == "2027-01-15" && opened.Reader == "Clara",
                    "le relecteur ouvre le .beta : l'envoi, les écrits, la fiche, l'échéance");
                t.Equal(package.Texts[0].Document.ToPlainText(), opened.Texts[0].Document.ToPlainText(), "…le texte est intact");
                List<BinderItem> readerItems;
                var readerProject = BetaFile.ToProject(opened, out readerItems);
                t.Check(readerItems.Count == 2 && readerItems[0].Id == one.Id && readerItems[0].Document == opened.Texts[0].Document && readerProject.FindById(two.Id) != null,
                    "le projet de travail du mode relecture porte les documents du paquet eux-mêmes");
                opened.PrefillHeader();
                var header = opened.Sheet.First(ReviewBlockKind.Header);
                t.Check(opened.Reading.Answers.Field(header.Fields[0].Id) == "Le Désert — premier jet" && opened.Reading.Answers.Field(header.Fields[1].Id) == "Rémi"
                    && opened.Reading.Answers.Field(header.Fields[2].Id) == "" && opened.Reading.Answers.Field(header.Fields[4].Id) == "1",
                    "l'en-tête de la fiche se remplit seul : titre, auteur, pages — la collection reste à dire");
                opened.Reading.Answers.Fields[header.Fields[0].Id] = "Titre corrigé";
                opened.PrefillHeader();
                t.Equal("Titre corrigé", opened.Reading.Answers.Field(header.Fields[0].Id), "…sans écraser ce que le relecteur a corrigé");
                opened.Reading.Answers.Fields[header.Fields[4].Id] = "999";
                opened.Reading.Answers.Fields[header.Fields[3].Id] = "trafiqué";
                opened.PrefillHeader();
                t.Check(opened.Reading.Answers.Field(header.Fields[4].Id) == "1" && opened.Reading.Answers.Field(header.Fields[3].Id) != "trafiqué" && ReviewField.IsComputed(ReviewField.SourcePages) && !ReviewField.IsComputed(ReviewField.SourceTitle),
                    "…mais les signes et les pages, que Marabook compte, sont toujours recalculés");

                var typo = Annotate(readerItems[0].Document, 0, 3, 11, "« pleuvait » deux fois dans la page", ReviewKinds.Repetition);
                var love = Annotate(readerItems[0].Document, 2, 0, 6, "J'adore Marthe.", ReviewKinds.Love);
                // Une remarque à cheval sur deux paragraphes.
                var across = new Annotation { Text = "Transition abrupte", Kind = ReviewKinds.Question, Created = "2026-12-02 10:05" };
                PivotEdit.ApplyFormat(readerItems[0].Document.Paragraphs[0], 32, 44, delegate(TextRun run) { run.AnnotationId = across.Id; });
                PivotEdit.ApplyFormat(readerItems[0].Document.Paragraphs[1], 0, 8, delegate(TextRun run) { run.AnnotationId = across.Id; });
                readerItems[0].Document.Annotations.Add(across);
                Annotate(readerItems[1].Document, 0, 0, 12, "", "");
                t.Equal(4, opened.NoteCount, "quatre remarques posées par le relecteur");
                opened.Reading.Reader = "Clara";
                opened.Reading.Answers.Ensure(opened.Sheet.Blocks[2].Id).Score = 4;
                opened.Reading.ReadItems.Add(one.Id);
                opened.Reading.LastItemId = two.Id;
                opened.Reading.LastParagraph = 0;
                t.Check(!opened.Reading.HasBookmark, "pas de marque-page tant que le relecteur n'en pose pas");
                opened.Reading.BookmarkItemId = one.Id;
                opened.Reading.BookmarkParagraph = 2;
                opened.Reading.Rendered = true;
                opened.Reading.ReturnedAt = "2026-12-10 18:30";
                var returnedPath = Path.Combine(dir, "rendu.beta");
                BetaFile.Save(opened, returnedPath);
                BetaFile.Save(opened, returnedPath); // réenregistrer par-dessus : écriture atomique
                t.Check(File.Exists(returnedPath) && !File.Exists(returnedPath + ".tmp"), "enregistrer deux fois : le fichier est remplacé, aucun temporaire ne traîne");

                // ---- l'auteur rapatrie
                var back = BetaFile.Load(returnedPath);
                t.Check(back.Reading.HasBookmark && back.Reading.BookmarkItemId == one.Id && back.Reading.BookmarkParagraph == 2, "le marque-page posé voyage avec le fichier");
                t.Check(back.Reading.Rendered && back.Reading.Reader == "Clara" && back.Reading.LastItemId == two.Id && back.Reading.ReadItems.Count == 1 && back.NoteCount == 4,
                    "le fichier rendu garde la lecture : rendu, le nom, le marque-page, les écrits lus, les remarques");
                var r = BetaFile.ToReturn(back);
                t.Check(r.SendingId == sending.Id && r.Reader == "Clara" && r.Rendered && r.ReturnedAt == "2026-12-10 18:30" && r.Notes.Count == 4 && r.Answers != null && r.Answers.Of(opened.Sheet.Blocks[2].Id).Score == 4,
                    "le retour : l'envoi, le relecteur, quatre remarques, la fiche remplie");
                var note0 = r.Notes.Find(delegate(ReviewNote n) { return n.Id == typo.Id; });
                t.Check(note0 != null && note0.ItemId == one.Id && note0.Paragraph == 0 && note0.Start == 3 && note0.End == 11 && note0.EndParagraph == 0 && note0.Quote == "pleuvait" && note0.Kind == ReviewKinds.Repetition,
                    "une remarque garde sa place exacte, le passage cité et sa nature");
                var noteAcross = r.Notes.Find(delegate(ReviewNote n) { return n.Id == across.Id; });
                t.Check(noteAcross != null && noteAcross.Paragraph == 0 && noteAcross.Start == 32 && noteAcross.EndParagraph == 1 && noteAcross.End == 8 && noteAcross.Quote.Contains("\n"),
                    "une remarque à cheval sur deux paragraphes aussi");
                t.Check(r.NotesFor(one.Id) == 3 && r.NotesFor(two.Id) == 1, "les remarques se comptent par écrit");
                t.Equal("4 remarques, une fiche remplie", ReviewFlow.Describe(r), "le compte rendu du retour");
                var kinds = ReviewFlow.KindCounts(r.Notes);
                t.Check(kinds.Count == 4 && kinds[0].Key == ReviewKinds.Repetition && kinds[3].Key == "" && kinds[3].Value == 1, "…ses natures, dans l'ordre, les remarques sans nature en dernier");

                t.Check(ReviewFlow.Store(project, r) == null && project.ReviewReturns.Count == 1, "le retour est rangé dans le projet");
                var again = BetaFile.ToReturn(back);
                var replaced = ReviewFlow.Store(project, again);
                t.Check(replaced == r && project.ReviewReturns.Count == 1 && again.Id == r.Id, "le même relecteur qui rend une seconde fois REMPLACE son retour");
                r = again;

                // ---- le texte envoyé, avec les retours
                var overlay = ReviewFlow.Overlay(sentOne.Document, one.Id, ReviewFlow.ReturnsOf(project, sending.Id), sending.Id);
                t.Check(overlay.Annotations.Count == 4 && overlay.FindAnnotation(mine.Id) != null, "sur la version d'envoi : les trois remarques de Clara, à côté de l'annotation de l'auteur");
                var posed = overlay.FindAnnotation(typo.Id);
                t.Check(posed != null && posed.Author == "Clara" && posed.Kind == ReviewKinds.Repetition && posed.Source == sending.Id && overlay.AnnotatedText(typo.Id) == "pleuvait",
                    "chaque remarque y tombe juste, avec son auteur, sa nature et son envoi");
                t.Check(overlay.AnnotatedText(across.Id).StartsWith("trois jours.") && sentOne.Document.Annotations.Count == 1, "…même à cheval ; la version elle-même n'est pas touchée");
                t.Equal(sentOne.Document.ToPlainText(), overlay.ToPlainText(), "le texte n'a pas bougé d'un caractère");

                // ---- le report sur le texte courant, qui a bougé
                one.Document.Paragraphs.Insert(0, new TextParagraph { Runs = { new TextRun { Text = "Un prologue ajouté depuis." } } });
                one.Document.Paragraphs[3].Runs.Clear();
                one.Document.Paragraphs[3].Runs.Add(new TextRun { Text = "Elle tira les rideaux." }); // « Marthe ferma la fenêtre. » a été récrit
                var report = ReviewFlow.Report(one.Document, one.Id, r, sending.Id);
                t.Check(report.Placed == 2 && report.Fallback == 1 && report.Lost == 0 && report.Already == 0, "report sur un texte qui a bougé : deux remarques retrouvent leur passage, une se pose sur son paragraphe (" + report.Describe() + ")");
                t.Equal("pleuvait", one.Document.AnnotatedText(typo.Id), "…le passage retrouvé un paragraphe plus bas");
                var fallback = one.Document.FindAnnotation(love.Id);
                t.Check(fallback != null && fallback.Text.StartsWith("« Marthe »") && fallback.Text.EndsWith("J'adore Marthe.") && fallback.Author == "Clara", "…la remarque sans passage cite ce qu'elle visait");
                var second = ReviewFlow.Report(one.Document, one.Id, r, sending.Id);
                t.Check(second.Already == 3 && second.Placed == 0 && one.Document.Annotations.Count == 4, "reporter deux fois ne double rien");
                var gone = ReviewFlow.Report(null, "disparu", new ReviewReturn { Notes = { new ReviewNote { ItemId = "disparu" } } }, sending.Id);
                t.Equal(1, gone.Lost, "un écrit qui n'existe plus : la remarque est comptée perdue, sans casse");

                // ================================================== le .plot v47
                var plotPath = Path.Combine(dir, "projet.plot");
                PlotFile.Save(project, plotPath);
                var loaded = PlotFile.Load(plotPath);
                t.Check(loaded.ReviewSheets.Count == 2 && loaded.ReviewSendings.Count == 1 && loaded.ReviewReturns.Count == 1, "le .plot garde les fiches, l'envoi et le retour");
                var loadedSending = loaded.ReviewSendings[0];
                t.Check(loadedSending.Id == sending.Id && loadedSending.Title == sending.Title && loadedSending.Deadline == "2027-01-15" && loadedSending.Message == "Soyez francs."
                    && loadedSending.Readers.Count == 2 && loadedSending.Texts.Count == 2 && loadedSending.Sheet != null && loadedSending.Texts[0].SnapshotId == sentOne.Id,
                    "…l'envoi entier : titre, échéance, mot, relecteurs, écrits et leur version, fiche");
                var loadedReturn = loaded.ReviewReturns[0];
                var loadedAcross = loadedReturn.Notes.Find(delegate(ReviewNote n) { return n.Id == across.Id; });
                t.Check(loadedReturn.Reader == "Clara" && loadedReturn.Rendered && loadedReturn.Notes.Count == 4 && loadedAcross != null && loadedAcross.EndParagraph == 1 && loadedAcross.Quote == noteAcross.Quote
                    && loadedReturn.Answers.Of(opened.Sheet.Blocks[2].Id).Score == 4 && loadedReturn.ReadItems.Count == 1,
                    "…le retour entier : relecteur, remarques à leur place, fiche, écrits lus");
                var loadedSnapshot = ReviewFlow.SnapshotOf(loaded, loadedSending.Texts[0]);
                t.Check(loadedSnapshot != null && loadedSnapshot.Origin == SnapshotOrigin.Review, "…la version d'envoi, toujours d'origine « relecture »");
                var loadedAnnotation = loaded.FindById(one.Id).Document.FindAnnotation(typo.Id);
                t.Check(loadedAnnotation != null && loadedAnnotation.Author == "Clara" && loadedAnnotation.Kind == ReviewKinds.Repetition && loadedAnnotation.Source == sending.Id,
                    "une annotation reportée garde son auteur, sa nature et son envoi");
                var loadedMine = loaded.FindById(one.Id).Document.FindAnnotation(mine.Id);
                t.Check(loadedMine != null && loadedMine.Author == "" && loadedMine.Kind == "" && loadedMine.Source == "", "…une annotation de l'auteur reste ce qu'elle était");

                // ---- retirer un envoi
                ReviewFlow.RemoveSending(loaded, loadedSending);
                t.Check(loaded.ReviewSendings.Count == 0 && loaded.ReviewReturns.Count == 0 && loadedSnapshot.Origin == SnapshotOrigin.Manual, "retirer un envoi emporte ses retours ; sa version d'envoi redevient une version ordinaire");
                t.Check(loaded.FindById(one.Id).Document.FindAnnotation(typo.Id) != null, "…ce qui avait été reporté sur le texte y reste");

                // ---- un .plot sans relectures n'en écrit pas ; un projet d'avant reçoit les fiches d'office
                var bare = Project.CreateNew();
                bare.ReviewSheets.Clear();
                var barePath = Path.Combine(dir, "nu.plot");
                PlotFile.Save(bare, barePath);
                using (var archive = ZipFile.OpenRead(barePath))
                    t.Check(archive.GetEntry("reviews/reviews.json") == null, "sans fiche ni envoi, le .plot n'a pas d'entrée de relectures");
                t.Equal(0, PlotFile.Load(barePath).ReviewSheets.Count, "…et qui a supprimé ses fiches ne les voit pas revenir");

                // ---- un .beta d'un format plus récent : lu, jamais réécrit
                var futurePath = Path.Combine(dir, "futur.beta");
                File.Copy(returnedPath, futurePath);
                using (var archive = ZipFile.Open(futurePath, ZipArchiveMode.Update))
                {
                    var entry = archive.GetEntry("beta.json");
                    string json;
                    using (var reader = new StreamReader(entry.Open())) json = reader.ReadToEnd();
                    entry.Delete();
                    var replacement = archive.CreateEntry("beta.json");
                    using (var writer = new StreamWriter(replacement.Open())) writer.Write(json.Replace("\"beta\":1", "\"beta\":99"));
                }
                var future = BetaFile.Load(futurePath);
                t.Check(future.NewerFormat && future.Texts.Count == 2, "un .beta d'un Marabook plus récent se lit au mieux");
                t.Throws<InvalidOperationException>(delegate { BetaFile.Save(future, futurePath); }, "…mais ne se réécrit pas");
                var notBeta = Path.Combine(dir, "autre.beta");
                File.WriteAllText(notBeta, "ceci n'est pas une archive");
                t.Check(!BetaFile.LooksLikeBeta(notBeta) && !BetaFile.LooksLikeBeta(plotPath), "un fichier quelconque, ou un .plot, n'est pas pris pour une relecture");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
