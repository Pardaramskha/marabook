using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C1 — le test qui compte le plus : un projet exerçant TOUS les
    /// champs du modèle, Save → Load → comparaison structurelle. C'est lui qui
    /// attrape les champs perdus (AllowWidows du batch 24), les ids en
    /// doublon, la version, et tous les futurs oublis de sérialisation.</summary>
    public static class RoundTripTests
    {
        // Transitoires légitimes : jamais persistés, différents par nature.
        private static readonly HashSet<string> Skip = new HashSet<string>
        {
            "BinderItem.Parent",            // cycle, reconstruit par RelinkParents
            "Project.LoadedFormatVersion",  // 0 avant écriture, 6 après lecture
            "Project.DiskIndex",            // l'index du fichier lu (1.1.0, 30/10), jamais dans le .plot
            "TextParagraph.StartOnRecto",   // posés par le compilateur, jamais
            "TextParagraph.Decor"           //   dans le .plot
        };

        /// <summary>Batch 32 — l'objectif de chapitres : les textes du récit
        /// comptent (dossiers traversés), liminaires et TdM non ; « done »
        /// seul vaut terminé ; les parts sont bornées à 1 ; sans objectif,
        /// rien ne se dessine.</summary>
        private static void BookProgressCounts(Harness t)
        {
            var book = new BinderItem { Kind = ItemKind.Book, Title = "L", Book = new BookInfo { ChapterGoal = 4 } };
            var part = new BinderItem { Kind = ItemKind.Folder, Title = "Partie" };
            book.Children.Add(new BinderItem { Kind = ItemKind.Text, Title = "1", Status = "done" });
            book.Children.Add(new BinderItem { Kind = ItemKind.Text, Title = "2", Status = "revise" });
            book.Children.Add(new BinderItem { Kind = ItemKind.Text, Title = "Faux-titre", NoFolio = true, NotChapter = true, OffToc = true, OffStory = true, ExtraSection = ExtraPages.SectionFront, Status = "done" });
            book.Children.Add(new BinderItem { Kind = ItemKind.Text, Title = "TdM", NoFolio = true, NotChapter = true, OffToc = true, OffStory = true, ExtraSection = ExtraPages.SectionFront, IsToc = true });
            book.Children.Add(new BinderItem { Kind = ItemKind.PageTemplate, Title = "Gabarit" });
            part.Children.Add(new BinderItem { Kind = ItemKind.Text, Title = "3", Status = "done" });
            book.Children.Add(part);
            book.RelinkChildren();

            var progress = BookProgress.Of(book);
            t.Equal(4, progress.Goal, "objectif lu");
            t.Equal(3, progress.Present, "chapitres présents (extras, TdM, gabarit exclus ; dossier traversé)");
            t.Equal(2, progress.Done, "chapitres terminés (l'extra « done » ne compte pas)");
            t.Check(progress.HasGoal, "objectif présent");
            t.Equal(0.75, progress.PresentRatio, "part présente");
            t.Equal(0.5, progress.DoneRatio, "part terminée");

            book.Book.ChapterGoal = 2;
            progress = BookProgress.Of(book);
            t.Equal(1.0, progress.PresentRatio, "part présente bornée à 1 (objectif dépassé)");
            t.Equal(1.0, progress.DoneRatio, "part terminée bornée à 1");

            book.Book.ChapterGoal = 0;
            progress = BookProgress.Of(book);
            t.Check(!progress.HasGoal, "0 = aucun objectif");
            t.Equal(0.0, progress.PresentRatio, "sans objectif, rien à dessiner");
            t.Equal(3, progress.Present, "le compte reste disponible sans objectif");

            t.Equal(0, BookProgress.Of(null).Present, "livre nul : vide");
        }

        /// <summary>29/10 (1.1.0) : les gabarits de pages s'exportent en
        /// .marag (type « marag ») ; un .usgab d'avant (type « usgab ») se lit
        /// encore ; autre chose est refusé.</summary>
        private static void GabaritFileRoundTrip(Harness t, string dir)
        {
            var gabarit = new BinderItem
            {
                Kind = ItemKind.PageTemplate,
                Title = "Gabarit romain",
                TemplateColor = "#336699",
                HeaderRecto = new HeaderFooter { Text = "{titre}", SizePt = 9, Align = "center" },
                FooterVerso = new HeaderFooter { Text = "{folio}", Bold = true },
                HeaderGapMm = 7.5,
                FooterHideFirst = true
            };
            var path = Path.Combine(dir, "romain" + GabaritFile.Extension);
            GabaritFile.Export(gabarit, path);
            t.Check(path.EndsWith(".marag") && File.ReadAllText(path).Contains("\"marag\""), "l'export écrit un .marag de type « marag »");
            var back = GabaritFile.Import(path);
            t.Check(back.Kind == ItemKind.PageTemplate && back.Title == "Gabarit romain" && back.TemplateColor == "#336699"
                && back.HeaderRecto != null && back.HeaderRecto.Text == "{titre}" && back.FooterVerso != null && back.FooterVerso.Bold
                && Math.Abs(back.HeaderGapMm - 7.5) < 0.001 && back.FooterHideFirst, "…et se relit entier");
            t.Check(back.Id != gabarit.Id, "…sous un id neuf");
            var legacy = Path.Combine(dir, "ancien" + GabaritFile.LegacyExtension);
            File.WriteAllText(legacy, File.ReadAllText(path).Replace("\"marag\"", "\"usgab\""), new UTF8Encoding(false));
            var old = GabaritFile.Import(legacy);
            t.Check(old.Title == "Gabarit romain", "un .usgab d'avant (type « usgab ») se lit encore");
            var other = Path.Combine(dir, "autre.marag");
            File.WriteAllText(other, "{\"type\":\"plot\"}", new UTF8Encoding(false));
            var refused = false;
            try { GabaritFile.Import(other); } catch (InvalidDataException) { refused = true; }
            t.Check(refused, "un autre type de fichier est refusé");
            t.Check(GabaritFile.Filter.Contains("*.marag;*.usgab"), "le filtre de fichiers propose les deux extensions");
        }

        public static void Run(Harness t)
        {
            t.Suite("C1 — aller-retour .plot");
            var dir = TestDir();

            FullRoundTrip(t, dir);
            BookProgressCounts(t);
            PageBreakRoundTrip(t, dir);
            HyphenSentinel(t, dir);
            FutureVersionReadOnly(t, dir);
            TruncatedEntryTolerated(t, dir);
            DuplicateIdsReassigned(t, dir);
            DuplicateIdsRefusedAtSave(t, dir);
            DeepJsonRejected(t);
            GabaritFileRoundTrip(t, dir);

            try { Directory.Delete(dir, true); } catch (IOException) { }
        }

        private static string TestDir()
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests");
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ------------------------------------------------------------ cas nominal

        private static void FullRoundTrip(Harness t, string dir)
        {
            var project = BuildFullProject();
            var path = Path.Combine(dir, "full.plot");
            PlotFile.Save(project, path);
            var warnings = new List<string>();
            var loaded = PlotFile.Load(path, warnings);

            t.Equal(0, warnings.Count, "aucune réserve au chargement nominal");
            t.Check(!loaded.ReadOnlyNewerFormat, "format courant : pas de lecture seule");
            var diffs = DeepCompare.Diff(project, loaded, Skip);
            foreach (var diff in diffs) t.Info("diff : " + diff);
            t.Equal(0, diffs.Count, "projet identique champ à champ après aller-retour");
        }

        private static void PageBreakRoundTrip(Harness t, string dir)
        {
            // pb est persisté quand l'utilisateur le pose (v4) — vérifié à part
            // car le champ sert aussi de transitoire de compilation.
            var project = Project.CreateNew();
            var item = new BinderItem { Kind = ItemKind.Text, Title = "pb" };
            item.Document = new TextDocument();
            var paragraph = new TextParagraph { PageBreakBefore = true };
            paragraph.Runs.Add(new TextRun { Text = "après le saut" });
            item.Document.Paragraphs.Add(paragraph);
            project.Category(Project.KeyWritings).Children.Add(item);
            project.RelinkParents();

            var path = Path.Combine(dir, "pb.plot");
            PlotFile.Save(project, path);
            var loaded = PlotFile.Load(path);
            var reread = FindItem(loaded, "pb");
            t.Check(reread.Document.Paragraphs[0].PageBreakBefore,
                "PageBreakBefore persiste (clé pb)");
        }

        private static void HyphenSentinel(Harness t, string dir)
        {
            // A7 : le défaut passe à 3, mais la sentinelle de sérialisation
            // reste 2 — un style réglé à 2 doit survivre à l'aller-retour,
            // et un style neuf doit garder 3.
            t.Equal(3, new ParagraphStyle().HyphenMinAfter,
                "défaut français : 3 lettres minimum rejetées");
            var project = Project.CreateNew();
            project.Styles.Find("body").HyphenMinAfter = 2;
            var fresh = new ParagraphStyle { Id = "neuf", Name = "Neuf" };
            project.Styles.Styles.Add(fresh);
            var path = Path.Combine(dir, "hyphen.plot");
            PlotFile.Save(project, path);
            var loaded = PlotFile.Load(path);
            t.Equal(2, loaded.Styles.Find("body").HyphenMinAfter,
                "un style réglé à 2 reste à 2 (pas de migration)");
            t.Equal(3, loaded.Styles.Find("neuf").HyphenMinAfter,
                "un style neuf porte le nouveau défaut 3");
        }

        // ------------------------------------------------------------ cas dégradés

        private static void FutureVersionReadOnly(Harness t, string dir)
        {
            var path = Path.Combine(dir, "future.plot");
            WriteZip(path, new Dictionary<string, string>
            {
                { "manifest.json", "{\"version\":999,\"name\":\"Futur\",\"binder\":[]}" }
            });
            var loaded = PlotFile.Load(path);
            t.Check(loaded.ReadOnlyNewerFormat,
                "version future → ouvert en lecture seule");
            t.Equal(999, loaded.LoadedFormatVersion, "version future lue");

            WriteZip(path, new Dictionary<string, string>
            {
                { "manifest.json", "{\"name\":\"Sans version\",\"binder\":[]}" }
            });
            var old = PlotFile.Load(path);
            t.Check(!old.ReadOnlyNewerFormat, "version absente = v1, chargement normal");
            t.Equal(1, old.LoadedFormatVersion, "version absente lue comme 1");
        }

        private static void TruncatedEntryTolerated(Harness t, string dir)
        {
            var project = BuildFullProject();
            var path = Path.Combine(dir, "truncated.plot");
            PlotFile.Save(project, path);

            // Tronque le texte d'UN document : le projet doit s'ouvrir quand
            // même, l'item devenir vide et marqué, les autres rester intacts.
            string victim = null;
            foreach (var item in project.AllItems())
                if (item.Kind == ItemKind.Text && item.Title == "Chapitre complet")
                { victim = item.Id; break; }
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                var entry = archive.GetEntry("texts/" + victim + ".json");
                entry.Delete();
                var broken = archive.CreateEntry("texts/" + victim + ".json");
                using (var writer = new StreamWriter(broken.Open(), new UTF8Encoding(false)))
                    writer.Write("{\"paragraphs\":[{\"runs\":[{\"t\":\"tronqu"); // coupé net
            }

            var warnings = new List<string>();
            var loaded = PlotFile.Load(path, warnings);
            var damaged = FindItem(loaded, "Chapitre complet");
            var intact = FindItem(loaded, "Fiche héroïne");
            t.Check(damaged != null, "l'item au texte tronqué existe toujours");
            t.Check(damaged.LoadDamaged, "l'item tronqué est marqué endommagé");
            t.Equal("Chapitre complet", damaged.Title, "titre préservé malgré le texte perdu");
            t.Check(warnings.Count > 0, "le chargement signale la casse");
            t.Check(intact != null && !intact.LoadDamaged
                && intact.Document.Paragraphs.Count > 0,
                "les autres documents restent intacts");
        }

        private static void DuplicateIdsReassigned(Harness t, string dir)
        {
            var path = Path.Combine(dir, "dup.plot");
            WriteZip(path, new Dictionary<string, string>
            {
                { "manifest.json",
                  "{\"version\":6,\"name\":\"Dup\",\"binder\":[{\"id\":\"writings\","
                  + "\"title\":\"Écrits\",\"kind\":\"category\",\"category\":\"writings\","
                  + "\"children\":[{\"id\":\"AAA\",\"title\":\"Un\",\"kind\":\"text\"},"
                  + "{\"id\":\"AAA\",\"title\":\"Deux\",\"kind\":\"text\"}]}]}" },
                { "texts/AAA.json",
                  "{\"paragraphs\":[{\"runs\":[{\"t\":\"partagé\"}]}]}" }
            });
            var warnings = new List<string>();
            var loaded = PlotFile.Load(path, warnings);
            var ids = new HashSet<string>();
            var clash = false;
            foreach (var item in loaded.AllItems())
                if (!ids.Add(item.Id)) clash = true;
            t.Check(!clash, "plus aucun id en doublon après chargement");
            t.Check(warnings.Count > 0, "la réattribution est signalée");
            var one = FindItem(loaded, "Un");
            var two = FindItem(loaded, "Deux");
            t.Check(one != null && two != null, "les deux items survivent");
            t.Equal("partagé", two.Document.ToPlainText(),
                "le contenu est conservé pour l'item ré-identifié");
        }

        private static void DuplicateIdsRefusedAtSave(Harness t, string dir)
        {
            var project = Project.CreateNew();
            var a = new BinderItem { Kind = ItemKind.Text, Title = "A", Id = "X" };
            var b = new BinderItem { Kind = ItemKind.Text, Title = "B", Id = "X" };
            project.Category(Project.KeyWritings).Children.Add(a);
            project.Category(Project.KeyWritings).Children.Add(b);
            project.RelinkParents();
            var path = Path.Combine(dir, "refused.plot");
            t.Throws<InvalidOperationException>(
                delegate { PlotFile.Save(project, path); },
                "deux items de même id : la sauvegarde refuse d'écrire");
        }

        private static void DeepJsonRejected(Harness t)
        {
            var deep = new StringBuilder();
            for (var i = 0; i < 400; i++) deep.Append('[');
            for (var i = 0; i < 400; i++) deep.Append(']');
            t.Throws<JsonException>(
                delegate { Json.Parse(deep.ToString()); },
                "JSON à 400 niveaux : rejet propre en lecture");

            object nested = "fond";
            for (var i = 0; i < 400; i++)
            {
                var box = new Dictionary<string, object>();
                box["v"] = nested;
                nested = box;
            }
            var captured = nested;
            t.Throws<JsonException>(
                delegate { Json.Write(captured); },
                "structure à 400 niveaux : rejet propre en écriture");
        }

        // ------------------------------------------------------------ fixture

        /// <summary>Un projet qui exerce tous les champs persistés du modèle :
        /// arborescence à étages, styles complets, runs de tous formats,
        /// notes, annotations, images, médias, fiches et modèles, livre,
        /// gabarit de pages, pages extra, en-têtes/pieds, journal.</summary>
        private static Project BuildFullProject()
        {
            var project = Project.CreateNew();
            project.Author = "Autrice d'essai";
            // 2.2.0 : le profil de correction du projet, hors de ses valeurs d'office.
            project.ProofProfile = Marabook.Correction.ProofProfile.House();
            project.ProofProfile.Name = "Maison d'essai";
            project.ProofProfile.SetOff(Marabook.Correction.ProofProfile.SubAdverbs, true);
            project.ProofProfile.GrammarOptions["nbsp"] = true;
            project.ProofProfile.RepetitionRadius = 60;
            project.GlobalStylesStamp = "20260922-abc"; // v28
            project.CustomColors.Add("#AA3366");
            project.CustomColors.Add("#004488");
            project.HyphenExceptions.Add("Marabout");
            project.HyphenExceptions.Add("wisteria");
            // — Dictionnaire personnel à entrées (batch 33, v13).
            project.Lexicon.Add(new LexiconEntry
            {
                Word = "Kaladin", Class = LexiconEntry.ClassProper, Gender = "m",
                Plural = LexiconEntry.PluralS, Note = "chef de pont"
            });
            project.Lexicon.Add(new LexiconEntry
            {
                Word = "shardique", Class = LexiconEntry.ClassAdjective, Feminine = "shardique"
            });
            project.Journal.DailyGoal = 500;
            project.Journal.LastCelebrated = "2026-08-07";
            project.Journal.Days.Add(new JournalDay { Date = "2026-08-06", Words = 812 });
            project.Journal.Days.Add(new JournalDay { Date = "2026-08-07", Words = 43 });
            // — Un sprint consigné (b48, v23).
            project.Journal.Sprints.Add(new SprintRecord { Date = "2026-09-14 10:00", Minutes = 25, Elapsed = 25, Words = 412, Goal = 500 });
            project.Page = new PageSetup
            {
                PageWidthMm = 148, PageHeightMm = 210,
                MarginTopMm = 21, MarginBottomMm = 22,
                MarginLeftMm = 28, MarginRightMm = 19,
                Columns = 2, ShowMarginGuides = false, LineNumbers = true,
                Hyphenation = true, FooterPageNumbers = false,
                FooterFont = "Georgia", FooterSizePt = 9
            };

            project.Styles.Styles.Add(new ParagraphStyle
            {
                Id = "special", Name = "Spécial", FontFamily = "Palatino Linotype",
                FontSize = 17.5, Bold = true, Italic = true, Color = "#223344",
                Align = "right", SpaceBefore = 6, SpaceAfter = 7,
                FirstLineIndent = 11, LeftIndent = 13, RightIndent = 9,
                LastLineIndent = 21, LineHeight = 24, Ligatures = false,
                HyphenationEnabled = false, HyphenMinWordLength = 6,
                HyphenMinBefore = 3, HyphenMinAfter = 4, HyphenConsecutiveLimit = 2,
                JustifyWordMin = 85, JustifyWordOpt = 98, JustifyWordMax = 130,
                JustifyLetterMin = -2, JustifyLetterOpt = 1, JustifyLetterMax = 4,
                JustifyGlyphMin = 97, JustifyGlyphOpt = 99, JustifyGlyphMax = 103,
                AutoLeadingPercent = 130, KeepWithPrevious = false,
                KeepNextLines = 2, KeepLinesTogether = true,
                Scope = ParagraphStyle.ScopeBook, OwnerId = "livre-1" // portée (v28)
            });
            // Un séparateur de livre (v28) : contenu, portée, propriétaire.
            project.Styles.Styles.Add(new ParagraphStyle
            {
                Id = "sep-livre", Name = "Séparateur du livre", Content = "~ ~ ~",
                Scope = ParagraphStyle.ScopeBook, OwnerId = "livre-1", Align = "center"
            });

            var template = new SheetTemplate { Name = "Créature" };
            template.Fields.Add(new SheetField { Name = "Espèce", Kind = "text" });
            template.Fields.Add(new SheetField { Name = "Biographie", Kind = "long" });
            project.Templates.Add(template);

            // — Catégorie de fiches (batch 31, v11) : la fiche héroïne vit
            // dans une catégorie personnalisée dont le modèle est « Créature ».
            var bestiaire = new SheetCategory
            {
                Name = "Bestiaire",
                TemplateId = template.Id
            };
            project.SheetCategories.Add(bestiaire);
            // — Sous-catégorie (1.0.5, v37) : une partie du Bestiaire, avec
            // un champ propre (ParentId exercé ici, ExtraFields par la fixture).
            var dragons = new SheetCategory { Name = "Dragons", ParentId = bestiaire.Id };
            dragons.ExtraFields.Add(new SheetField { Name = "Souffle", Kind = "choice", Group = "Pouvoirs" });
            project.SheetCategories.Add(dragons);

            var writings = project.Category(Project.KeyWritings);
            var research = project.Category(Project.KeyResearch);
            var sheets = project.Category(Project.KeySheets);

            // — Le chapitre complet : tous les formats de runs.
            var chapter = new BinderItem
            {
                Kind = ItemKind.Text,
                Title = "Chapitre complet",
                Synopsis = "Le synopsis du chapitre.",
                Notes = "Notes de travail.",
                Icon = "svg:file-text:#AA3366",
                Status = "revise",
                CardColor = "#5588AA",
                Page = new PageSetup { PageWidthMm = 110, PageHeightMm = 180 },
                Header = new HeaderFooter
                {
                    Text = "{titre}", FontFamily = "Georgia", SizePt = 8.5,
                    Bold = true, Italic = false, Align = "left"
                },
                Footer = new HeaderFooter
                {
                    Text = "{page}/{pages}", SizePt = 9, Align = "right",
                    Rich = RichZone("— {page} —")
                }
            };
            chapter.Document = BuildFullDocument(project);
            writings.Children.Add(chapter);

            var child = new BinderItem { Kind = ItemKind.Text, Title = "Scène enfant" };
            child.Document = SimpleDocument("Texte de la scène enfant.");
            chapter.Children.Add(child); // texte-parent, modèle Scrivener

            // — Le livre : métadonnées, gabarit, partie, pages extra, TdM.
            var book = new BinderItem
            {
                Kind = ItemKind.Book,
                Title = "Le Livre",
                Book = new BookInfo
                {
                    Subtitle = "Sous-titre", AuthorOverride = "Nom de plume",
                    Publisher = "Éditions du Marabout", Collection = "Plumes",
                    Isbn = "978-2-1234-5680-3", Year = "2026", BleedMm = 5,
                    Deadline = "2027-03-12", SizeGoal = 80000, SizeUnit = "chars", // b48, v23
                    FlowWarnings = false, // avertissements d'enchaînement débrayés (v40, 18/10)
                    Template = new PageSetup
                    {
                        PageWidthMm = 140, PageHeightMm = 216,
                        MarginTopMm = 20, MarginBottomMm = 20,
                        MarginLeftMm = 30, MarginRightMm = 20
                    }
                }
            };
            writings.Children.Add(book);

            var pageTemplate = new BinderItem
            {
                Kind = ItemKind.PageTemplate,
                Title = "Gabarit courant",
                TemplateColor = "#CC8800",
                HeaderRecto = new HeaderFooter { Text = "{livre}", Align = "right" },
                HeaderVerso = new HeaderFooter { Text = "{titre}", Align = "left" },
                FooterRecto = new HeaderFooter { Text = "{page}", Align = "right", Rich = RichZone("{page}") },
                FooterVerso = new HeaderFooter { Text = "{page}", Align = "left" },
                HeaderGapMm = -4, FooterGapMm = 6,
                // true tous les deux : ces champs sont exclus du filler
                // (spécifiques au Kind), la fixture DOIT les exercer ici.
                HeaderHideFirst = true, FooterHideFirst = true,
                HeaderHideEmpty = true, FooterHideEmpty = true // pages vides (29/12) : exclus du filler aussi
            };
            book.Children.Add(pageTemplate);

            var part = new BinderItem { Kind = ItemKind.Folder, Title = "Partie I", CardColor = "#227755" };
            book.Children.Add(part);
            var inBook = new BinderItem
            {
                Kind = ItemKind.Text,
                Title = "Chapitre du livre",
                PageTemplateId = pageTemplate.Id,
                Page = new PageSetup { PageWidthMm = 140, PageHeightMm = 216 }
            };
            inBook.Document = SimpleDocument("Chapitre dans la partie.");
            part.Children.Add(inBook);
            var extra = new BinderItem { Kind = ItemKind.Text, Title = "Faux-titre", NoFolio = true, NotChapter = true, OffToc = true, OffStory = true, ExtraSection = ExtraPages.SectionFront };
            extra.Document = SimpleDocument("LE LIVRE");
            book.Children.Add(extra);
            var toc = new BinderItem { Kind = ItemKind.Text, Title = "Table des matières", NoFolio = true, NotChapter = true, OffToc = true, OffStory = true, ExtraSection = ExtraPages.SectionFront, IsToc = true };
            toc.Document = SimpleDocument("Sommaire");
            book.Children.Add(toc);

            // — Fiche : modèle, champs, infos libres, portrait.
            var sheet = new BinderItem
            {
                Kind = ItemKind.Sheet,
                Title = "Fiche héroïne",
                TemplateId = template.Id,
                CategoryId = bestiaire.Id, // catégorie de fiches (batch 31)
                Notes = "Fiche importante."
            };
            sheet.FieldValues[template.Fields[0].Id] = "Marabout cendré";
            sheet.FieldValues[template.Fields[1].Id] = "Longue biographie.";
            sheet.FreeInfo.Add(new InfoEntry { Title = "Devise", Value = "Toujours plumer" });
            sheet.FreeInfo.Add(new InfoEntry { Title = "Plumage", Value = "cendré", Group = SheetDefaults.GroupLooks });
            // — Relations (batch 34, v14) : une fiche liée, un nom libre.
            sheet.Relations.Add(new SheetRelation { Kind = "mentor", TargetId = chapter.Id });
            sheet.Relations.Add(new SheetRelation { Kind = "rivale", Name = "La Pie" });
            // — Natures de relation personnalisées du projet (batch 36, v16).
            project.AddRelationKind("Mentor"); // dans le schéma (1.1.0) ET l'ancienne liste
            // — Le schéma des relations (1.1.0) : remanié, il s'écrit ; une forme
            //   passe au filler (genre et voie, exercés à la main : Lane = Partner).
            project.RelationSchema.Find("Ex").Generation = -2; // une relation libre : les familiales sont statiques (1.1.1), le chargement les remet en place
            project.RelationSchema.Find("Ex").Lane = RelationLane.Side;
            project.AddRelationKind("Rivale");
            FixtureFiller.Fill(project.RelationSchema.Find("Amant"), "Gender", "Lane");
            // — Évolution (batch 47, v21) : une étape liée au chapitre, une libre ;
            //   l'épinglé sur le côté = la fiche.
            // — Natures et radar (b47 bis, v22) : un champ « choice » avec
            //   ses options, une info libre typée, le radar du modèle et les
            //   valeurs de la fiche.
            template.Fields.Add(new SheetField { Name = "Statut", Kind = FieldKinds.Choice, Options = new System.Collections.Generic.List<string> { "vivant", "mort" } });
            sheet.FieldValues[template.Fields[template.Fields.Count - 1].Id] = "mort";
            sheet.FreeInfo.Add(new InfoEntry { Title = "Courage", Value = "4", Kind = FieldKinds.Rating });
            template.Radar = true;
            template.RadarMax = 6;
            template.RadarName = "Traits";
            template.RadarAxes.Add(new RadarAxis { Name = "Force" });
            template.RadarAxes.Add(new RadarAxis { Name = "Ruse" });
            template.RadarAxes.Add(new RadarAxis { Name = "Charme" });
            sheet.RadarValues[template.RadarAxes[0].Id] = 3.5;
            sheet.RadarValues[template.RadarAxes[2].Id] = 6;
            sheet.Evolution.Add(new EvolutionEntry { TextId = chapter.Id, Note = "perd une plume" });
            sheet.Evolution.Add(new EvolutionEntry { Note = "étape libre" });
            sheet.ModuleValues["fpdm"] = new System.Collections.Generic.Dictionary<string, string> { { "origin", "Un nom de roi" }, { "food.0", "Pain" } }; // fiche de module (DLC, v27)
            sheet.ModuleValues["vide"] = new System.Collections.Generic.Dictionary<string, string>(); // créée, encore vide : l'entrée survit
            project.SidePinId = sheet.Id;
            // — Les récents (batch 41, v18) : deux items ouverts, le plus
            // récent en tête ; l'épingle du chapitre est remplie par le
            // filler réflexif (bool scalaire) et relue depuis "pinned".
            project.Recents.Add(new RecentEntry { ItemId = chapter.Id, Date = "2026-08-30 10:15:00" });
            project.Recents.Add(new RecentEntry { ItemId = sheet.Id, Date = "2026-08-29 22:40:00" });
            // — Un instantané du chapitre (batch 38, v17) : son document figé,
            // libellé, origine, compte de mots.
            var snapshot = Snapshot.Capture(chapter, "Avant la nuit", SnapshotOrigin.Manual);
            project.Snapshots.Add(snapshot);
            sheet.Document = SimpleDocument("Corps wiki de la fiche.");
            sheet.ImageId = project.AddImage(new byte[] { 137, 80, 78, 71, 1, 2, 3, 4 }, ".png");
            sheets.Children.Add(sheet);

            // — Un plan (batch 35, v15) : relié au livre, une colonne reliée au
            // chapitre, un élément coloré et une note.
            var plan = new BinderItem { Kind = ItemKind.Plan, Title = "Plan du livre", CardColor = "#5B67D8", Plan = new PlanInfo { LinkedItemId = book.Id } };
            var planColumn = new PlanColumn { Title = "Acte I", LinkedTextId = chapter.Id };
            planColumn.Entries.Add(new PlanEntry { Text = "L'incendie", Color = "#C0392B", Intensity = 4 });
            planColumn.Entries.Add(new PlanEntry { Kind = PlanEntry.KindNote, Text = "revoir le rythme" });
            plan.Plan.Columns.Add(planColumn);
            plan.Plan.Columns.Add(new PlanColumn { Title = "Acte II" });
            project.Category(Project.KeyPlans).Children.Add(plan);

            // — Média brut.
            var media = new BinderItem
            {
                Kind = ItemKind.Media,
                Title = "Carnet scanné",
                MediaExtension = ".txt",
                MediaBytes = Encoding.UTF8.GetBytes("contenu du média")
            };
            research.Children.Add(media);
            // — Une carte mentale (v29) : le .tea tel quel dans le .plot.
            project.Category(Project.KeyMindMaps).Children.Add(new BinderItem
            {
                Kind = ItemKind.MindMap, Title = "Carte des lieux", MapBytes = MindMapTests.SampleTea(3, 2, 1)
            });

            // Remplissage RÉFLEXIF par-dessus la fixture manuelle (lot 0.1,
            // batch 26) : tout champ scalaire resté à son défaut reçoit une
            // sentinelle — un champ ajouté au modèle mais oublié par la
            // sérialisation fait échouer FullRoundTrip tout seul. Un objet
            // de CHAQUE type persisté passe au filler ; les sous-objets et
            // les ids croisés restent exercés à la main (voir FixtureFiller).
            // Une police incorporée (v48) : sa face et son fichier, semés à la main ; la bascule
            // (EmbedFonts) est posée par le filler — sans elle, rien ne s'écrit.
            var fontFace = new ProjectFontFace { Family = "Police de la fixture", File = "fixture-police.ttf" };
            project.FontFaces.Add(fontFace);
            project.FontFiles[fontFace.File] = new byte[] { 0, 1, 0, 0, 0, 7, 42, 43, 44, 45, 46, 47 };
            FixtureFiller.Fill(fontFace);
            FixtureFiller.Fill(project);
            FixtureFiller.Fill(project.Lexicon[0]);
            FixtureFiller.Fill(project.Page);
            FixtureFiller.Fill(project.Journal);
            FixtureFiller.Fill(project.Journal.Days[0]);
            // « KeepWithPrevious = false » et « Italic = false » sont des
            // défauts DÉLIBÉRÉS de la fixture (0.5) : déclarés, inviolables.
            FixtureFiller.Fill(project.Styles.Find("special"), "KeepWithPrevious");
            FixtureFiller.Fill(template);
            FixtureFiller.Fill(template.Fields[0]);
            FixtureFiller.Fill(bestiaire);
            FixtureFiller.Fill(chapter);
            FixtureFiller.Fill(chapter.Page);
            FixtureFiller.Fill(chapter.Header, "Italic");
            FixtureFiller.Fill(chapter.Footer);
            FixtureFiller.Fill(book);
            FixtureFiller.Fill(book.Book);
            FixtureFiller.Fill(book.Book.Template);
            FixtureFiller.Fill(pageTemplate);
            FixtureFiller.Fill(part);
            FixtureFiller.Fill(sheet);
            FixtureFiller.Fill(sheet.FreeInfo[0]);
            FixtureFiller.Fill(sheet.Relations[1]);
            FixtureFiller.Fill(sheet.Evolution[1], "TextId"); // l'étape libre : son titre (v25)
            FixtureFiller.Fill(plan);
            FixtureFiller.Fill(plan.Plan);
            FixtureFiller.Fill(plan.Plan.Columns[1]);
            // Kind est une clé fermée (element|note) : le lecteur normalise toute
            // autre valeur — exclue du filler, exercée par la note de la fixture.
            FixtureFiller.Fill(plan.Plan.Columns[0].Entries[0], "Kind");
            FixtureFiller.Fill(media);
            // Json est le document sérialisé (exercé par la capture) ; ItemId
            // référence le chapitre (exercé) — le reste (date, libellé,
            // origine, mots, empreinte) passe au filler.
            FixtureFiller.Fill(snapshot, "Json", "ItemId");

            project.RelinkParents();
            return project;
        }

        private static TextDocument BuildFullDocument(Project project)
        {
            var document = new TextDocument();

            var first = new TextParagraph
            {
                StyleId = "special",
                AlignOverride = "center",
                AllowWidows = true
            };
            first.Runs.Add(new TextRun
            {
                Text = "Tous les formats : ",
                Bold = true, Italic = false, Underline = true, Strike = false,
                Weight = "SemiBold", Tracking = 25.5, FontFamily = "Consolas",
                FontSize = 13.5, Color = "#112233", Highlight = "#FFEE99"
            });
            first.Runs.Add(new TextRun { Text = "annoté", AnnotationId = "ann1" });
            first.Runs.Add(new TextRun { IsLineBreak = true });
            first.Runs.Add(new TextRun { Text = "après le saut de ligne" });
            first.Runs.Add(new TextRun { FootnoteId = "note1" });
            document.Paragraphs.Add(first);

            first.Indent = 12.5; // décalage (v24)
            var list = new TextParagraph { ListKind = "bullet", PageBreakBefore = true, Indent = 0 };
            list.Runs.Add(new TextRun { Text = "une puce" });
            document.Paragraphs.Add(list);
            var numbered = new TextParagraph { ListKind = "number", ListLevel = 1 }; // le niveau (v40)
            numbered.Runs.Add(new TextRun { Text = "un numéro" });
            document.Paragraphs.Add(numbered);

            var rule = new TextParagraph();
            rule.Runs.Add(new TextRun { IsRule = true });
            document.Paragraphs.Add(rule);

            var image = new TextParagraph();
            image.Runs.Add(new TextRun
            {
                ImageId = project.AddImage(new byte[] { 9, 8, 7, 6, 5 }, ".jpg")
            });
            document.Paragraphs.Add(image);

            document.Footnotes.Add(new Footnote { Id = "note1", Text = "La note de bas de page." });
            document.Annotations.Add(new Annotation
            {
                Id = "ann1",
                Text = "Revoir cette formulation.",
                Created = "2026-08-07 10:00",
                Resolved = true
            });

            // Filler réflexif sur un exemplaire de chaque type du pivot
            // (voir BuildFullProject) — les champs déjà exercés sont intacts.
            document.LineSpacing = 1.5; // l'interligne du document (v28)
            FixtureFiller.Fill(first);
            FixtureFiller.Fill(first.Runs[0]);
            FixtureFiller.Fill(document.Footnotes[0]);
            FixtureFiller.Fill(document.Annotations[0]);
            return document;
        }

        private static TextDocument SimpleDocument(string text)
        {
            var document = new TextDocument();
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = text });
            document.Paragraphs.Add(paragraph);
            return document;
        }

        private static TextParagraph RichZone(string text)
        {
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = text, Italic = true, FontSize = 9 });
            return paragraph;
        }

        private static BinderItem FindItem(Project project, string title)
        {
            foreach (var item in project.AllItems())
                if (item.Title == title) return item;
            return null;
        }

        private static void WriteZip(string path, Dictionary<string, string> entries)
        {
            if (File.Exists(path)) File.Delete(path);
            using (var stream = new FileStream(path, FileMode.Create))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                foreach (var kv in entries)
                {
                    var entry = archive.CreateEntry(kv.Key);
                    using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                        writer.Write(kv.Value);
                }
        }
    }
}
