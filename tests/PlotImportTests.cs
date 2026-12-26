using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C99 — 2.0.0 (04/12) : importer depuis un autre .plot — ce qui s'offre, « Tout » et le
    /// détail, ce qui suit un élément sans qu'on le demande (style, modèle, catégorie, calendrier,
    /// monde, image), les conflits dits avant (double, titre pris, style qui diffère, modèle du même
    /// nom, police déjà incorporée), les polices incorporées, et l'annulation d'un bloc.</summary>
    public static class PlotImportTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C99 — importer depuis un .plot : choix, dépendances, conflits, annulation");
            Details(t);
            Whole(t);
            SameOrigin(t);
        }

        private sealed class Fixture
        {
            public Project Source;
            public BinderItem Book, Chapter, Gabarit, Loose, Hero, Other, Frise;
            public ParagraphStyle Boxed, Body;
            public SheetTemplate Template, Odd;
            public SheetCategory Category;
            public TimeSystem System;
            public World World;
            public string ImageId, FieldId;
        }

        private static Fixture Build()
        {
            var f = new Fixture { Source = Project.CreateNew() };
            var source = f.Source;
            var writings = source.Category(Project.KeyWritings);
            f.Boxed = new ParagraphStyle { Name = "Encadré", FontFamily = "Georgia", FontSize = 15 };
            source.Styles.Styles.Add(f.Boxed);
            f.Body = source.Styles.Find("body");
            f.Body.FontFamily = "EB Garamond";
            f.ImageId = source.AddImage(new byte[] { 1, 2, 3, 4, 5 }, ".png");

            f.Book = new BinderItem { Kind = ItemKind.Book, Title = "Le Livre des Marées", Book = new BookInfo() };
            f.Gabarit = new BinderItem { Kind = ItemKind.PageTemplate, Title = "Gabarit du livre" };
            f.Chapter = Text("Chapitre des vagues", f.Boxed.Id, "Un passage encadré.");
            f.Chapter.PageTemplateId = f.Gabarit.Id;
            f.Chapter.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = f.ImageId });
            Put(f.Book, f.Gabarit);
            Put(f.Book, f.Chapter);
            Put(writings, f.Book);
            f.Loose = Text("Notes volantes", "body", "Du corps de texte.");
            Put(writings, f.Loose);

            f.Template = source.Templates[0];
            f.FieldId = f.Template.Fields[0].Id;
            f.Category = source.SheetCategories[0];
            f.Odd = new SheetTemplate { Name = source.Templates[1].Name };
            f.Odd.Fields.Add(new SheetField { Name = "Un champ que personne d'autre n'a" });
            source.Templates.Add(f.Odd);
            f.Hero = new BinderItem { Kind = ItemKind.Sheet, Title = "Maëlle", TemplateId = f.Template.Id, CategoryId = f.Category.Id };
            f.Hero.FieldValues[f.FieldId] = "une valeur";
            f.Other = new BinderItem { Kind = ItemKind.Sheet, Title = "Le Phare", TemplateId = f.Odd.Id };
            f.Other.FieldValues[f.Odd.Fields[0].Id] = "à part";
            f.Hero.Relations.Add(new SheetRelation { Kind = "Ami", TargetId = f.Other.Id });
            Put(source.Category(Project.KeySheets), f.Hero);
            Put(source.Category(Project.KeySheets), f.Other);

            f.World = new World { Name = "Thalassa" };
            f.System = new TimeSystem { Name = "Calendrier des marées", WorldId = f.World.Id };
            source.Worlds.Add(f.World);
            source.TimeSystems.Add(f.System);
            f.Frise = new BinderItem { Kind = ItemKind.Timeline, Title = "Chronique", Timeline = new TimelineInfo { SystemId = f.System.Id } };
            Put(source.Category(Project.KeyTimelines), f.Frise);

            source.Lexicon.Add(new LexiconEntry { Word = "marégraphe" });
            source.Lexicon.Add(new LexiconEntry { Word = "estran" });
            source.EmbedFonts = true;
            ProjectFonts.Add(source, "EB Garamond", 400, false, false, new byte[] { 0, 1, 0, 0, 9, 9, 9, 9 }, ".ttf");
            ProjectFonts.Add(source, "Georgia", 400, false, false, new byte[] { 0, 1, 0, 0, 8, 8, 8 }, ".ttf");
            return f;
        }

        private static BinderItem Text(string title, string styleId, string words)
        {
            var item = new BinderItem { Kind = ItemKind.Text, Title = title };
            var paragraph = new TextParagraph { StyleId = styleId };
            paragraph.Runs.Add(new TextRun { Text = words });
            item.Document.Paragraphs.Add(paragraph);
            return item;
        }

        private static void Put(BinderItem parent, BinderItem child)
        {
            child.Parent = parent;
            parent.Children.Add(child);
        }

        private static bool Has(Project project, ParagraphStyle style) { return project.Styles.Styles.Contains(style); }

        private static bool Warns(List<PlotImport.Note> notes, string fragment)
        {
            return notes.Exists(delegate(PlotImport.Note note) { return note.Warning && note.Text.Contains(fragment); });
        }

        private static bool Says(List<PlotImport.Note> notes, string fragment)
        {
            return notes.Exists(delegate(PlotImport.Note note) { return note.Text.Contains(fragment); });
        }

        // ------------------------------------------------------------ au détail

        private static void Details(Harness t)
        {
            var f = Build();
            var target = Project.CreateNew();
            target.Lexicon.Add(new LexiconEntry { Word = "estran" });
            var import = new PlotImport(f.Source, target);

            var sections = import.Sections();
            t.Check(sections.Count == 3 && sections[0].CategoryKey == Project.KeyWritings && sections[1].CategoryKey == Project.KeySheets && sections[2].CategoryKey == Project.KeyTimelines,
                "les sections qui ont quelque chose à donner : Écrits, Fiches, Frises (ni l'Accueil, ni la Corbeille, ni les sections vides)");
            var rows = import.Rows(sections[0]);
            t.Check(rows.Count == 4 && rows[1].Item == f.Book && rows[2].Item == f.Chapter && rows[2].Depth == 1 && !rows.Exists(delegate(PlotImport.Row row) { return row.Item == f.Gabarit; }),
                "les éléments d'une section, avec leur profondeur ; un gabarit de pages ne se prend pas seul");
            t.Check(!import.HasSelection && import.TakenCount == 0, "rien de coché : rien à importer");
            t.Check(import.FrameCount(PlotImport.FrameStyles) == 1 && import.FrameCount(PlotImport.FrameTime) == 2 && import.FrameCount(PlotImport.FrameLexicon) == 1
                && import.FrameCount(PlotImport.FrameFonts) == 2 && import.FrameCount(PlotImport.FrameSheets) == 1,
                "le cadre : ce que ce projet n'a pas — un style, un calendrier et son monde, un mot sur deux, deux polices, un modèle à part");
            t.Check(Says(import.Preview(), "incorpore 2 polices") && !Warns(import.Preview(), "incorpore"), "les polices incorporées du projet importé sont dites d'entrée (sans alarme tant que rien n'est pris)");

            // Le livre : son chapitre et son gabarit suivent, le style « Encadré » et l'image aussi.
            import.Checked.Add(f.Book.Id);
            t.Check(import.IsTaken(f.Chapter) && import.IsInherited(f.Chapter) && import.IsTaken(f.Book) && !import.IsInherited(f.Book) && !import.IsTaken(f.Loose), "un élément coché emporte ce qu'il contient");
            t.Equal(3, import.TakenCount, "le livre, son chapitre, son gabarit");
            var preview = import.Preview();
            t.Check(Says(preview, "1 style") && Says(preview, "1 image") && Warns(preview, "incorpore 2 polices"), "l'aperçu : un style et une image suivront ; les polices incorporées ne sont pas prises, c'est dit en alerte");
            // La fiche héroïne, sans celle qu'elle cite.
            import.Checked.Add(f.Hero.Id);
            import.Checked.Add(f.Frise.Id);
            t.Check(Warns(import.Preview(), "1 renvoi vise"), "une relation vers une fiche qui n'est pas importée est dite");
            t.Check(f.Source.FindById(f.Book.Id) != null && target.FindById(f.Book.Id) == null && !Has(target, f.Boxed), "l'aperçu ne touche à rien");

            var fieldHere = target.Templates[0].Fields[0].Id;
            var outcome = import.Apply();
            t.Check(!outcome.Empty && outcome.ItemCount == 5 && outcome.Items.Count == 3 && outcome.Summary.StartsWith("Importé : 5 éléments"), "l'import : cinq éléments, trois posés à la racine de leur section (" + outcome.Summary + ")");
            t.Check(target.FindById(f.Book.Id) == f.Book && f.Book.Parent == target.Category(Project.KeyWritings) && f.Chapter.Parent == f.Book && f.Gabarit.Parent == f.Book && f.Chapter.PageTemplateId == f.Gabarit.Id,
                "le livre est dans les Écrits de ce projet, avec son chapitre et son gabarit");
            t.Check(f.Source.FindById(f.Book.Id) == null && f.Source.FindById(f.Loose.Id) != null, "…et a quitté le projet relu (ce qui n'était pas coché y reste)");
            t.Check(Has(target, f.Boxed) && f.Chapter.Document.Paragraphs[0].StyleId == f.Boxed.Id, "son style a suivi");
            t.Check(target.FindImage(f.ImageId) != null && target.FindImage(f.ImageId).Bytes.Length == 5, "son image a suivi");
            t.Check(f.Hero.Parent == target.Category(Project.KeySheets) && f.Hero.TemplateId == target.Templates[0].Id && f.Hero.TemplateId != f.Template.Id,
                "la fiche se rattache au modèle du même nom de ce projet (mêmes champs)");
            t.Check(f.Hero.FieldValues.Count == 1 && f.Hero.FieldValues.ContainsKey(fieldHere) && f.Hero.FieldValues[fieldHere] == "une valeur", "…ses valeurs suivent, champ pour champ");
            t.Check(f.Hero.CategoryId == target.SheetCategories[0].Id && target.SheetCategories.Count == f.Source.SheetCategories.Count, "…et à la catégorie du même nom, sans doublon");
            t.Check(target.Templates.Count == Project.CreateNew().Templates.Count, "aucun modèle en double");
            t.Check(target.TimeSystems.Contains(f.System) && target.Worlds.Contains(f.World) && f.Frise.Timeline.SystemId == f.System.Id, "la frise est venue avec son calendrier, et le calendrier avec son monde");
            t.Check(target.Lexicon.Count == 1 && !target.EmbedFonts && target.FontFaces.Count == 0, "ni le dictionnaire ni les polices, qui n'étaient pas cochés");

            // Ce projet se relit.
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c99-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "recu.plot");
                PlotFile.Save(target, path);
                var warnings = new List<string>();
                var loaded = PlotFile.Load(path, warnings);
                var chapter = loaded.FindById(f.Chapter.Id);
                t.Check(warnings.Count == 0 && chapter != null && chapter.Document.Paragraphs[0].StyleId == f.Boxed.Id && loaded.Styles.Styles.Exists(delegate(ParagraphStyle style) { return style.Id == f.Boxed.Id; }) && loaded.FindImage(f.ImageId) != null
                    && loaded.FindById(f.Hero.Id) != null && loaded.FindById(f.Frise.Id) != null, "enregistré puis relu : tout ce qui est importé revient, sans réserve");
            }
            finally { Directory.Delete(dir, true); }

            // L'annulation d'un bloc, puis le rétablissement.
            outcome.Revert();
            t.Check(target.FindById(f.Book.Id) == null && target.FindById(f.Hero.Id) == null && !Has(target, f.Boxed) && target.FindImage(f.ImageId) == null
                && !target.TimeSystems.Contains(f.System) && !target.Worlds.Contains(f.World), "annulé : les éléments, le style, l'image, le calendrier et le monde repartent");
            outcome.Reapply();
            outcome.Reapply();
            t.Check(target.FindById(f.Book.Id) == f.Book && target.Category(Project.KeyWritings).Children.FindAll(delegate(BinderItem item) { return item == f.Book; }).Count == 1
                && target.Styles.Styles.FindAll(delegate(ParagraphStyle style) { return style == f.Boxed; }).Count == 1, "rétabli (même deux fois) : tout revient, une seule fois");
        }

        // ------------------------------------------------------------ tout

        private static void Whole(Harness t)
        {
            var f = Build();
            var target = Project.CreateNew();
            target.Styles.Find("body").FontFamily = "Arial";
            var clash = new BinderItem { Kind = ItemKind.Sheet, Title = "maelle" };
            Put(target.Category(Project.KeySheets), clash);
            ProjectFonts.Add(target, "Georgia", 400, false, false, new byte[] { 0, 1, 0, 0, 7 }, ".ttf");
            var import = new PlotImport(f.Source, target);
            import.SelectAll();
            t.Check(import.HasSelection && import.IsTaken(f.Book) && import.IsTaken(f.Loose) && import.IsTaken(f.Hero) && import.IsTaken(f.Other) && import.IsTaken(f.Frise)
                && import.CheckedFrames.Count == PlotImport.Frames.Length, "« Tout » : chaque élément de chaque section et tout le cadre");
            var preview = import.Preview();
            t.Check(Warns(preview, "2 titres sont déjà pris") && Says(preview, "« Maëlle »") && Says(preview, "« Nouvel écrit »"), "un titre déjà pris (sans casse ni accents) est dit");
            t.Check(Warns(preview, "Le style « Corps ") || Warns(preview, "existe déjà ici et diffère"), "un style du même identifiant qui diffère : celui de ce projet est gardé, c'est dit");
            t.Check(Warns(preview, "arrive à part, « (importé) »"), "un modèle du même nom aux champs différents arrive à part, c'est dit");
            t.Check(Says(preview, "Polices incorporées à importer : « EB Garamond »") && Says(preview, "sera activée dans ce projet"), "les polices à importer sont nommées, et l'incorporation qui s'active est dite");
            t.Check(Warns(preview, "Déjà incorporée dans ce projet : « Georgia »"), "une police déjà incorporée ici : c'est la version de ce projet qui est gardée, c'est dit");
            t.Check(!Says(preview, "renvoi"), "tout est pris : plus aucun renvoi sans cible");

            var mine = target.FontFaces[0];
            var outcome = import.Apply();
            t.Equal(8, outcome.ItemCount, "tout : huit éléments (le gabarit et le premier écrit du projet compris)");
            t.Check(f.Hero.Relations[0].TargetId == f.Other.Id && target.FindById(f.Other.Id) == f.Other, "la relation tient : sa cible est venue avec");
            t.Check(f.Other.TemplateId == f.Odd.Id && target.Templates.Contains(f.Odd) && f.Odd.Name.EndsWith(" (importé)") && f.Other.FieldValues.ContainsKey(f.Odd.Fields[0].Id), "le modèle à part est là, renommé, et sa fiche le suit");
            t.Check(target.Styles.Find("body").FontFamily == "Arial" && f.Loose.Document.Paragraphs[0].StyleId == "body", "le style du même identifiant est resté celui de ce projet");
            t.Check(target.Lexicon.Count == 2, "les mots du dictionnaire sont arrivés");
            t.Check(target.EmbedFonts && ProjectFonts.Has(target, "EB Garamond") && ProjectFonts.FacesOf(target, "Georgia").Count == 1 && ProjectFonts.FacesOf(target, "Georgia")[0] == mine && outcome.FontsChanged,
                "les polices : « EB Garamond » incorporée ici, l'incorporation activée, « Georgia » restée celle de ce projet");
            outcome.Revert();
            t.Check(!target.EmbedFonts && !ProjectFonts.Has(target, "EB Garamond") && target.FontFiles.Count == 1 && target.Lexicon.Count == 0 && !target.Templates.Contains(f.Odd) && target.FindById(f.Other.Id) == null,
                "annulé : polices, mots, modèle et éléments repartent, l'incorporation revient à ce qu'elle était");

            // Rien à prendre.
            var empty = new PlotImport(Project.CreateNew(), Project.CreateNew());
            empty.SelectAll();
            t.Check(empty.CheckedFrames.Count == 0 && empty.Sections().Count == 1 && empty.TakenCount == 1 && empty.Preview().Count == 1 && Warns(empty.Preview(), "1 titre est déjà pris"), "un projet neuf n'a que son premier écrit à donner (dont le titre est pris), et aucun cadre que l'autre n'ait");
        }

        // ------------------------------------------------------------ la même origine

        private static void SameOrigin(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c99-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var f = Build();
                var path = Path.Combine(dir, "origine.plot");
                PlotFile.Save(f.Source, path);
                var target = PlotFile.Load(path);
                var source = PlotFile.Load(path);
                var before = new List<BinderItem>(target.AllItems()).Count;
                var import = new PlotImport(source, target);
                import.Checked.Add(f.Hero.Id);
                import.Checked.Add(f.Other.Id);
                import.Checked.Add(f.Book.Id);
                var preview = import.Preview();
                t.Check(Warns(preview, "existent déjà dans ce projet sous le même identifiant") && Warns(preview, "en double"), "deux projets de la même origine : les éléments qui existent déjà sont dits, ils arriveront en double");
                t.Check(!Says(preview, "style") && !Says(preview, "image"), "…leur cadre et leurs images sont déjà là : rien d'autre ne suit");
                var outcome = import.Apply();
                var after = new List<BinderItem>(target.AllItems());
                t.Equal(before + 5, after.Count, "cinq éléments de plus, rien de remplacé");
                var ids = new HashSet<string>();
                var unique = true;
                foreach (var item in after) if (!ids.Add(item.Id)) unique = false;
                t.Check(unique, "aucun identifiant en double dans le projet");
                var hero = outcome.Items.Find(delegate(BinderItem item) { return item.Title == "Maëlle"; });
                var other = outcome.Items.Find(delegate(BinderItem item) { return item.Title == "Le Phare"; });
                var book = outcome.Items.Find(delegate(BinderItem item) { return item.Kind == ItemKind.Book; });
                t.Check(hero != null && other != null && hero.Id != f.Hero.Id && hero.Relations[0].TargetId == other.Id && target.FindById(f.Hero.Id).Relations[0].TargetId == f.Other.Id,
                    "la relation de la fiche importée vise la fiche importée avec elle ; celle d'ici vise toujours celle d'ici");
                var chapter = book == null ? null : book.Children.Find(delegate(BinderItem item) { return item.Kind == ItemKind.Text; });
                var gabarit = book == null ? null : book.Children.Find(delegate(BinderItem item) { return item.Kind == ItemKind.PageTemplate; });
                t.Check(chapter != null && gabarit != null && chapter.PageTemplateId == gabarit.Id && gabarit.Id != f.Gabarit.Id && chapter.Document.Paragraphs[0].StyleId == f.Boxed.Id
                    && chapter.Document.Paragraphs[0].Runs[0].Text == "Un passage encadré.", "le chapitre importé cite le gabarit importé avec lui ; son texte et son style n'ont pas bougé");
                t.Check(target.Images.Count == 1 && target.Styles.Styles.Count == source.Styles.Styles.Count, "ni image ni style en double");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
