using System;
using System.Collections.Generic;
using Marabook.Correction;
using Marabook.History;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C50 — 1.0.5 : les SOUS-CATÉGORIES de fiches (modèle hérité
    /// de l'ensemble, champs propres composés, ordre d'affichage, .plot v37,
    /// orphelines) et l'HYGIÈNE DES LIENS (renommage qui recible les
    /// [[liens]], corbeille vidée qui purge relations et fiches liées).</summary>
    public static class SubCategoryTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C50 — sous-catégories de fiches et hygiène des liens (1.0.5)");
            Hierarchy(t);
            Composition(t);
            RoundTrip(t);
            RenameFollowsLinks(t);
            TrashPurgesRelations(t);
            BreakFolder(t);
            StyleMacros(t);
            ActiveScopeAndMissing(t);
        }

        /// <summary>1.0.5-a : le projet actif (un spectre d'écrits), les écrits
        /// d'un spectre, les mots inconnus restreints au spectre, les fiches
        /// manquantes avec leurs pastilles.</summary>
        private static void ActiveScopeAndMissing(Harness t)
        {
            var project = Project.CreateNew();
            var writings = project.Category(Project.KeyWritings);
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre", Book = new BookInfo() };
            var part = new BinderItem { Kind = ItemKind.Folder, Title = "Partie" };
            var c1 = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre 1" };
            var c2 = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre 2" };
            var extra = new BinderItem { Kind = ItemKind.Text, Title = "Faux-titre", NoFolio = true, NotChapter = true, OffToc = true, OffStory = true, ExtraSection = ExtraPages.SectionFront };
            var loose = new BinderItem { Kind = ItemKind.Text, Title = "Note libre" };
            c1.Document.Paragraphs.Clear(); c1.Document.Paragraphs.Add(Paragraph("Ils virent Nardra. Nardra sourit, puis Nardra partit vers Riune avec Zelandra. Zelandra et Zelandra encore."));
            c2.Document.Paragraphs.Clear(); c2.Document.Paragraphs.Add(Paragraph("Riune dormait. Zorglub aussi."));
            loose.Document.Paragraphs.Clear(); loose.Document.Paragraphs.Add(Paragraph("Zorglub, Zorglub et Zorglub."));
            part.Children.Add(c1);
            book.Children.Add(part);
            book.Children.Add(c2);
            book.Children.Add(extra);
            writings.Children.Add(book);
            writings.Children.Add(loose);
            var keira = new BinderItem { Kind = ItemKind.Sheet, Title = "Zelandra", CategoryId = project.SheetCategories[0].Id, TemplateId = project.SheetCategories[0].TemplateId };
            project.Category(Project.KeySheets).Children.Add(keira);
            project.RelinkParents();

            t.Equal(null, project.ActiveScope(), "sans projet actif : rien");
            project.ActiveScopeId = book.Id;
            t.Equal(book, project.ActiveScope(), "le livre est le projet actif");
            project.ActiveScopeId = keira.Id;
            t.Equal(null, project.ActiveScope(), "une fiche ne peut pas l'être");
            project.ActiveScopeId = "disparu";
            t.Equal(null, project.ActiveScope(), "un id disparu non plus");
            t.Equal("Chapitre 1|Chapitre 2", string.Join("|", project.TextsIn(book).ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "les écrits d'un livre, parties traversées, pages extra exclues");
            t.Equal("Chapitre 1", string.Join("|", project.TextsIn(part).ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "les écrits d'un dossier");
            t.Equal("Chapitre 1", string.Join("|", project.TextsIn(c1).ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "un écrit seul vaut pour lui");
            var everything = project.TextsIn(null);
            t.Check(everything.Contains(c1) && everything.Contains(c2) && everything.Contains(loose) && !everything.Contains(extra), "null = tous les écrits (pages extra exclues)");

            var dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dict");
            var aff = System.IO.Path.Combine(dir, "fr-toutesvariantes.aff");
            var dic = System.IO.Path.Combine(dir, "fr-toutesvariantes.dic");
            if (System.IO.File.Exists(aff) && System.IO.File.Exists(dic))
            {
                var checker = new SpellChecker(Correction.Hunspell.SpellEngine.Load(aff, dic));
                var all = UnknownWords.Collect(project, checker, null);
                var inBook = UnknownWords.Collect(project, checker, project.TextsIn(book));
                var names = new List<string>();
                foreach (var u in inBook) names.Add(u.Word + "×" + u.Count);
                t.Equal("Nardra×3, Zelandra×3, Riune×2, Zorglub×1", string.Join(", ", names.ToArray()), "mots inconnus du livre seul (" + string.Join(", ", names.ToArray()) + ")");
                t.Check(all.Count >= inBook.Count && all.Find(delegate(UnknownWord u) { return u.Word == "Zorglub"; }).Count == 4, "tout le projet compte aussi la note libre");
                t.Check(inBook.Find(delegate(UnknownWord u) { return u.Word == "Zelandra"; }).HasSheet && !inBook.Find(delegate(UnknownWord u) { return u.Word == "Nardra"; }).HasSheet, "la pastille « fiche éponyme » sur Zelandra, pas sur Nardra");
            }

            project.Lexicon.Add(LexiconEntry.Simple("Riune"));
            var missing = MissingNames.Collect(project, project.TextsIn(book), delegate(string w) { return LexiconEntry.FindByForm(project.Lexicon, w) != null; });
            var found = new List<string>();
            foreach (var m in missing) found.Add(m.Name + "×" + m.Count + (m.HasSheet ? "·fiche" : "") + (m.InLexicon ? "·dico" : ""));
            found.Sort(string.CompareOrdinal);
            t.Equal("Nardra×3, Zelandra×3·fiche", string.Join(", ", found.ToArray()), "les noms récurrents du livre (trois fois, deux hors début de phrase), avec leurs pastilles (" + string.Join(", ", found.ToArray()) + ")");
            var nardra = missing.Find(delegate(MissingName m) { return m.Name == "Nardra"; });
            t.Check(missing.Count == 2 && nardra != null && !nardra.HasSheet && nardra.Where == "Chapitre 1", "Nardra n'a pas de fiche, le premier endroit est dit");
            // Une fiche « Nardra Vel » sert « Nardra » par son composant ; avec
            // l'entrée du dictionnaire en plus, le nom n'est plus proposé.
            var vel = new BinderItem { Kind = ItemKind.Sheet, Title = "Nardra Vel", CategoryId = project.SheetCategories[0].Id, TemplateId = project.SheetCategories[0].TemplateId };
            project.Category(Project.KeySheets).Children.Add(vel);
            project.RelinkParents();
            var served = MissingNames.Collect(project, project.TextsIn(book), delegate(string w) { return LexiconEntry.FindByForm(project.Lexicon, w) != null; });
            var nardra2 = served.Find(delegate(MissingName m) { return m.Name == "Nardra"; });
            t.Check(nardra2 != null && nardra2.HasSheet, "« Nardra Vel » sert « Nardra » (composant du titre) : pastille fiche");
            project.Lexicon.Add(LexiconEntry.Simple("Nardra"));
            var gone = MissingNames.Collect(project, project.TextsIn(book), delegate(string w) { return LexiconEntry.FindByForm(project.Lexicon, w) != null; });
            t.Check(gone.Find(delegate(MissingName m) { return m.Name == "Nardra"; }) == null && gone.Count == 1, "fiche ET dictionnaire : Nardra n'est plus proposé, Zelandra reste");
            // Le prénom d'une fiche compte aussi (Presence.NamesOf : Nom, Prénom, Alias).
            var template = project.FindTemplate(project.SheetCategories[0].TemplateId);
            SheetField firstName = null;
            foreach (var f in template.Fields) if (f.Name == "Prénom") firstName = f;
            if (firstName != null)
            {
                vel.Title = "Capitaine";
                vel.FieldValues[firstName.Id] = "Nardra";
                t.Check(MissingNames.KnownSheetNameKeys(project).Contains(NameExtractor.Key("Nardra")), "un prénom de fiche est un nom connu");
            }
        }

        /// <summary>Les macros de styles (1.0.5) : un style porte un geste, la
        /// touche le retrouve (modificateurs exacts), le doublon se nomme, le
        /// geste fait l'aller-retour des styles (.plot v38 et réglages).</summary>
        private static void StyleMacros(Harness t)
        {
            var sheet = StyleSheet.CreateDefault();
            var body = sheet.Styles[0];
            var title = new ParagraphStyle { Name = "Titre", Shortcut = "Ctrl+D1" };
            var quote = new ParagraphStyle { Name = "Citation", Shortcut = "Ctrl+Shift+D1" };
            sheet.Styles.Add(title);
            sheet.Styles.Add(quote);
            t.Equal(title, Settings.StyleShortcuts.Find(sheet.Styles, "D1", Settings.KeyModifiers.Control), "Ctrl+1 → Titre");
            t.Equal(quote, Settings.StyleShortcuts.Find(sheet.Styles, "D1", Settings.KeyModifiers.Control | Settings.KeyModifiers.Shift), "Ctrl+Maj+1 → Citation (modificateurs exacts)");
            t.Equal(null, Settings.StyleShortcuts.Find(sheet.Styles, "D1", Settings.KeyModifiers.None), "1 seul → rien");
            t.Equal(null, Settings.StyleShortcuts.Find(sheet.Styles, "D2", Settings.KeyModifiers.Control), "Ctrl+2 → rien");
            t.Equal(title, Settings.StyleShortcuts.Holder(sheet.Styles, "Ctrl+D1", quote.Id), "le doublon se nomme (hors le style qu'on règle)");
            t.Equal(null, Settings.StyleShortcuts.Holder(sheet.Styles, "Ctrl+D1", title.Id), "…pas avec soi-même");
            var node = Persistence.PlotFile.BuildStyles(sheet);
            var back = Persistence.PlotFile.ReadStylesNode(node);
            ParagraphStyle backTitle = null, backBody = null;
            foreach (var style in back.Styles) { if (style.Id == title.Id) backTitle = style; if (style.Id == body.Id) backBody = style; }
            t.Equal("Ctrl+D1", backTitle == null ? null : backTitle.Shortcut, "le geste fait l'aller-retour (clé « shortcut »)");
            t.Check(backBody != null && string.IsNullOrEmpty(backBody.Shortcut), "un style sans geste n'en a toujours pas");
        }

        /// <summary>« Casser le dossier » (1.0.5) : les fiches, sous-dossiers
        /// compris, rejoignent la racine Fiches dans l'ordre, le dossier part
        /// à la corbeille avec ce qui lui reste ; Ctrl+Z remet tout.</summary>
        private static void BreakFolder(Harness t)
        {
            var project = Project.CreateNew();
            var sheets = project.Category(Project.KeySheets);
            var folder = new BinderItem { Kind = ItemKind.Folder, Title = "Héros" };
            var inner = new BinderItem { Kind = ItemKind.Folder, Title = "Anciens" };
            var a = new BinderItem { Kind = ItemKind.Sheet, Title = "A" };
            var b = new BinderItem { Kind = ItemKind.Sheet, Title = "B" };
            var c = new BinderItem { Kind = ItemKind.Sheet, Title = "C" };
            var media = new BinderItem { Kind = ItemKind.Media, Title = "Carte" };
            var outside = new BinderItem { Kind = ItemKind.Sheet, Title = "Z" };
            folder.Children.Add(a);
            inner.Children.Add(b);
            folder.Children.Add(inner);
            folder.Children.Add(media);
            folder.Children.Add(c);
            sheets.Children.Add(folder);
            sheets.Children.Add(outside);
            project.RelinkParents();

            var collected = new List<BinderItem>();
            BreakFolderAction.CollectSheets(folder, collected);
            t.Equal("A|B|C", string.Join("|", collected.ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "les fiches du dossier, sous-dossiers compris, dans l'ordre");

            var history = new HistoryManager();
            var action = new BreakFolderAction(folder, sheets, project.Trash);
            history.Run(action);
            t.Equal(3, action.SheetsMoved, "trois fiches renvoyées");
            t.Equal("Z|A|B|C", string.Join("|", sheets.Children.ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "à la racine Fiches, à la suite, dans l'ordre");
            t.Check(a.Parent == sheets && b.Parent == sheets, "les parents suivent");
            t.Check(folder.Parent == project.Trash && project.Trash.Children.Contains(folder), "le dossier est à la corbeille");
            t.Check(folder.Children.Contains(inner) && inner.Children.Count == 0 && folder.Children.Contains(media), "…avec son sous-dossier vidé et son import");

            history.Undo();
            t.Equal("Héros|Z", string.Join("|", sheets.Children.ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "Ctrl+Z : le dossier revient à sa place");
            t.Equal("A|Anciens|Carte|C", string.Join("|", folder.Children.ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "…avec son contenu dans l'ordre");
            t.Check(inner.Children.Contains(b) && b.Parent == inner, "…la fiche du sous-dossier aussi");
            t.Equal(0, project.Trash.Children.Count, "…et la corbeille rendue");
            history.Redo();
            t.Equal("Z|A|B|C", string.Join("|", sheets.Children.ConvertAll(delegate(BinderItem i) { return i.Title; }).ToArray()), "Ctrl+Y rejoue");
        }

        private static void Hierarchy(Harness t)
        {
            var project = Project.CreateNew();
            var character = project.SheetCategories[0];
            var place = project.SheetCategories[1];
            var heroes = project.AddSubCategory(character, "Héros");
            var extras = project.AddSubCategory(character, "Figurants");
            t.Check(heroes != null && heroes.IsSub && heroes.ParentId == character.Id, "une sous-catégorie naît sous son ensemble");
            t.Equal(character, project.ParentOf(heroes), "ParentOf");
            t.Equal(character, project.TopOf(heroes), "TopOf d'une sous-catégorie = l'ensemble");
            t.Equal(place, project.TopOf(place), "TopOf d'une catégorie = elle-même");
            t.Equal(null, project.AddSubCategory(heroes, "Encore"), "pas de sous-sous-catégorie");
            t.Equal(project.SheetCategories.IndexOf(character) + 1, project.SheetCategories.IndexOf(heroes), "posée juste après son parent");
            t.Equal(project.SheetCategories.IndexOf(heroes) + 1, project.SheetCategories.IndexOf(extras), "la deuxième après la première");
            t.Equal("Héros|Figurants", string.Join("|", project.SubCategoriesOf(character).ConvertAll(delegate(SheetCategory c) { return c.Name; }).ToArray()), "SubCategoriesOf dans l'ordre");
            t.Equal(0, project.SubCategoriesOf(place).Count, "l'autre catégorie n'en a pas");
            t.Equal(project.SheetCategories.Count - 2, project.TopCategories().Count, "TopCategories exclut les sous-catégories");
            var ordered = project.OrderedCategories();
            t.Equal(project.SheetCategories.Count, ordered.Count, "OrderedCategories les a toutes");
            t.Equal(character, ordered[0], "ensemble d'abord");
            t.Equal(heroes, ordered[1], "puis ses sous-catégories");
            t.Equal("Personnage › Héros", project.CategoryPath(heroes), "chemin d'une sous-catégorie");
            t.Equal("Lieu", project.CategoryPath(place), "chemin d'une catégorie = son nom");

            // Le modèle est HÉRITÉ : changer celui de l'ensemble change celui
            // de la sous-catégorie.
            t.Equal(character.TemplateId, project.BaseTemplateIdOf(heroes), "modèle de base hérité");
            character.TemplateId = place.TemplateId;
            t.Equal(place.TemplateId, project.BaseTemplateIdOf(heroes), "le modèle de l'ensemble change → celui de la sous-catégorie aussi");
            character.TemplateId = project.CharacterTemplate().Id;

            var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = "Keira", CategoryId = heroes.Id, TemplateId = project.BaseTemplateIdOf(heroes) };
            project.Category(Project.KeySheets).Children.Add(sheet);
            project.RelinkParents();
            t.Equal(heroes, project.SheetCategoryOf(sheet), "la fiche est de sa sous-catégorie");
            t.Equal(character, project.TopSheetCategoryOf(sheet), "… et de l'ensemble");
            t.Check(Modules.ForSheet(project, sheet) != null, "les modules regardent l'ensemble (pas de plantage)");

            // Une sous-catégorie orpheline redevient une catégorie.
            var orphan = new SheetCategory { Name = "Perdue", ParentId = "nulle-part" };
            orphan.ExtraFields.Add(new SheetField { Name = "Trace" });
            project.SheetCategories.Add(orphan);
            t.Equal(null, project.ParentOf(orphan), "parent inconnu = pas de parent");
            t.Check(project.TopCategories().Contains(orphan), "une orpheline compte comme catégorie");
            project.EnsureSheetCategories();
            t.Equal(null, orphan.ParentId, "EnsureSheetCategories la tranche (ParentId effacé)");
            t.Equal(1, orphan.ExtraFields.Count, "… sans perdre ses champs");
        }

        private static void Composition(Harness t)
        {
            var project = Project.CreateNew();
            var character = project.SheetCategories[0];
            var template = project.FindTemplate(character.TemplateId);
            var heroes = project.AddSubCategory(character, "Héros");
            var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = "Keira", CategoryId = heroes.Id, TemplateId = character.TemplateId };
            project.Category(Project.KeySheets).Children.Add(sheet);
            project.RelinkParents();

            t.Equal(template, project.TemplateOf(sheet), "sans champ propre : le modèle de base tel quel (même objet)");
            var power = new SheetField { Name = "Pouvoir", Kind = "text", Group = "Héroïsme" };
            var oath = new SheetField { Name = "Serment", Kind = "multiline", Group = SheetDefaults.GroupPersonality };
            heroes.ExtraFields.Add(power);
            heroes.ExtraFields.Add(oath);
            var composed = project.TemplateOf(sheet);
            t.Check(composed != template, "avec des champs propres : une composition");
            t.Equal(template.Id, composed.Id, "même id que le modèle de base");
            t.Equal(template.Name, composed.Name, "même nom");
            t.Equal(template.Fields.Count + 2, composed.Fields.Count, "les champs du modèle PUIS les propres");
            t.Equal(power, composed.Fields[composed.Fields.Count - 2], "le champ propre est partagé, pas copié");
            t.Check(composed.HasSection("Héroïsme"), "une section nommée par un champ propre est ajoutée");
            t.Equal(template.Sections.Count + 1, composed.Sections.Count, "une seule section de plus (Personnalité existait)");
            t.Equal(template.Fields.Count, project.FindTemplate(character.TemplateId).Fields.Count, "le modèle de base n'a pas bougé");
            t.Equal(template.Relations, composed.Relations, "les réglages (relations…) suivent le modèle de base");

            // Une valeur rangée par id de champ : visible par la recherche.
            sheet.FieldValues[power.Id] = "Lame de givre";
            var found = false;
            foreach (var field in sheet.SearchFields(project))
                if (field.Kind == SearchField.KindField && field.RefId == power.Id && field.Text == "Lame de givre") found = true;
            t.Check(found, "la recherche voit la valeur d'un champ propre");

            // Une fiche de la catégorie d'ensemble ne voit PAS les champs de
            // la sous-catégorie.
            var other = new BinderItem { Kind = ItemKind.Sheet, Title = "Passant", CategoryId = character.Id, TemplateId = character.TemplateId };
            project.Category(Project.KeySheets).Children.Add(other);
            project.RelinkParents();
            t.Equal(template, project.TemplateOf(other), "une fiche de l'ensemble : le modèle de base seul");

            // Sans modèle de base : un modèle au nom de la sous-catégorie.
            sheet.TemplateId = null;
            var bare = project.TemplateOf(sheet);
            t.Check(bare != null && bare.Fields.Count == 2 && bare.Name == "Héros", "sans modèle : les seuls champs propres, au nom de la sous-catégorie");

            // Le clone d'une catégorie copie ses champs.
            var clone = heroes.Clone();
            t.Equal(2, clone.ExtraFields.Count, "Clone : les champs propres");
            t.Check(clone.ExtraFields[0] != power && clone.ExtraFields[0].Id == power.Id, "… copiés, mêmes ids");
        }

        private static void RoundTrip(Harness t)
        {
            var project = Project.CreateNew();
            var character = project.SheetCategories[0];
            var heroes = project.AddSubCategory(character, "Héros");
            var power = new SheetField { Name = "Pouvoir", Kind = "choice", Group = "Héroïsme" };
            power.Options.Add("feu");
            power.Options.Add("givre");
            heroes.ExtraFields.Add(power);
            heroes.Color = "#A1B2C3";
            var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = "Keira", CategoryId = heroes.Id, TemplateId = character.TemplateId };
            sheet.FieldValues[power.Id] = "givre";
            project.ActiveScopeId = sheet.Id;
            project.Category(Project.KeySheets).Children.Add(sheet);
            project.RelinkParents();

            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-tests-c50");
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "sous-categories.plot");
            try
            {
                Persistence.PlotFile.Save(project, path);
                var loaded = Persistence.PlotFile.Load(path);
                t.Equal(47, loaded.LoadedFormatVersion, "écrit en v47 (v37 sous-catégories, v38 macros, v39 couleur et projet actif, v40 niveaux de liste, v41 tags, objectifs, icônes, v42 onglets, v43 graphe, v44 ignorés par écrit, v45 encyclopédie, v46 frises, v47 relectures)");
                var back = loaded.FindSheetCategory(heroes.Id);
                t.Equal("#A1B2C3", back == null ? null : back.Color, "la couleur de la sous-catégorie fait l'aller-retour");
                t.Equal(sheet.Id, loaded.ActiveScopeId, "le projet actif aussi (même si c'est une fiche ici : ActiveScope() le refuse)");
                t.Equal(null, loaded.ActiveScope(), "une fiche n'est pas un spectre d'écrits");
                t.Check(back != null && back.IsSub && back.ParentId == character.Id, "la sous-catégorie revient sous son parent");
                t.Equal(1, back.ExtraFields.Count, "… avec son champ propre");
                t.Equal("choice|Héroïsme|feu,givre", back.ExtraFields[0].Kind + "|" + back.ExtraFields[0].Group + "|" + string.Join(",", back.ExtraFields[0].Options.ToArray()), "nature, section et options du champ propre");
                t.Equal(power.Id, back.ExtraFields[0].Id, "même id de champ");
                var keira = loaded.FindByTitle("Keira");
                t.Equal("givre", loaded.TemplateOf(keira).Fields[loaded.TemplateOf(keira).Fields.Count - 1].Id == power.Id ? keira.FieldValues[power.Id] : "", "la valeur du champ propre est rangée par id, lue par le modèle composé");
                t.Equal(back, loaded.SheetCategoryOf(keira), "la fiche retrouve sa sous-catégorie");
            }
            finally
            {
                try { System.IO.Directory.Delete(dir, true); } catch { }
            }
        }

        private static TextParagraph Paragraph(string text)
        {
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = text });
            return paragraph;
        }

        private static void RenameFollowsLinks(Harness t)
        {
            var project = Project.CreateNew();
            var sheets = project.Category(Project.KeySheets);
            var writings = project.Category(Project.KeyWritings);
            var keira = new BinderItem { Kind = ItemKind.Sheet, Title = "Keira", CategoryId = project.SheetCategories[0].Id, TemplateId = project.SheetCategories[0].TemplateId };
            var other = new BinderItem { Kind = ItemKind.Sheet, Title = "Varenh", CategoryId = project.SheetCategories[0].Id, TemplateId = project.SheetCategories[0].TemplateId };
            var text = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre 1" };
            text.Document.Paragraphs.Clear();
            text.Document.Paragraphs.Add(Paragraph("Voici [[Keira]] et [[ keira |la guerrière]] ; [[Varenh]] aussi, et [[KEIRA|elle]]."));
            text.Document.Paragraphs.Add(Paragraph("Un autre paragraphe sans elle."));
            text.Notes = "Penser à [[Keira]].";
            var template = project.FindTemplate(keira.TemplateId);
            var firstText = template.Fields[0];
            other.FieldValues[firstText.Id] = "Sœur de [[Keira]]";
            sheets.Children.Add(keira);
            sheets.Children.Add(other);
            writings.Children.Add(text);
            project.RelinkParents();

            t.Equal(5, LinkHygiene.CountLinksTo(project, "keira"), "cinq liens visent Keira (casse ignorée)");
            var plan = LinkHygiene.Retarget(project, "Keira", "Keira Varenh");
            t.Equal(5, plan.Occurrences, "le plan recible les cinq");
            t.Equal(2, plan.Items.Count, "dans deux items (l'écrit — ses notes comptent avec lui — et l'autre fiche)");
            t.Equal(0, LinkHygiene.Retarget(project, "Keira", "Keira").Occurrences, "même titre : rien");
            t.Equal(5, LinkHygiene.Retarget(project, "Keira", "KEIRA").Occurrences, "une casse corrigée : les liens suivent la graphie");

            var history = new HistoryManager();
            history.Run(new RenameItemAction(keira, "Keira Varenh", project));
            t.Equal("Keira Varenh", keira.Title, "renommée");
            var flat = PivotEdit.FlatText(text.Document.Paragraphs[0]);
            t.Equal("Voici [[Keira Varenh]] et [[Keira Varenh|la guerrière]] ; [[Varenh]] aussi, et [[Keira Varenh|elle]].", flat,
                "[[Keira]] suit le nom, [[Keira|mots]] garde ses mots, [[Varenh]] ne bouge pas");
            t.Equal("Penser à [[Keira Varenh]].", text.Notes, "les notes suivent");
            t.Equal("Sœur de [[Keira Varenh]]", other.FieldValues[firstText.Id], "le champ de l'autre fiche suit");
            t.Equal(0, LinkHygiene.CountLinksTo(project, "Keira"), "plus rien ne vise l'ancien nom");
            t.Equal(5, LinkHygiene.CountLinksTo(project, "Keira Varenh"), "tout vise le nouveau");
            t.Equal(keira, project.FindByTitle("Keira Varenh"), "la cible se résout");

            history.Undo();
            t.Equal("Keira", keira.Title, "Ctrl+Z : le titre revient");
            t.Equal("Voici [[Keira]] et [[ keira |la guerrière]] ; [[Varenh]] aussi, et [[KEIRA|elle]].", PivotEdit.FlatText(text.Document.Paragraphs[0]), "… et les liens tels qu'ils étaient (espaces et casse compris)");
            t.Equal("Sœur de [[Keira]]", other.FieldValues[firstText.Id], "… le champ aussi");
            history.Redo();
            t.Equal("Voici [[Keira Varenh]] et [[Keira Varenh|la guerrière]] ; [[Varenh]] aussi, et [[Keira Varenh|elle]].", PivotEdit.FlatText(text.Document.Paragraphs[0]), "Ctrl+Y : le même plan rejoué");

            // Un item qui n'est PAS la cible du titre (homonyme : la fiche
            // gagne sur l'écrit) ne recible rien.
            var homonym = new BinderItem { Kind = ItemKind.Text, Title = "Varenh" };
            writings.Children.Add(homonym);
            project.RelinkParents();
            history.Run(new RenameItemAction(homonym, "Varenh (écrit)", project));
            t.Check(PivotEdit.FlatText(text.Document.Paragraphs[0]).Contains("[[Varenh]]"), "renommer l'homonyme qui n'est pas la cible laisse les liens");
            // Sans projet : un renommage nu, comme avant.
            history.Run(new RenameItemAction(other, "Varenh la Rouge"));
            t.Check(PivotEdit.FlatText(text.Document.Paragraphs[0]).Contains("[[Varenh]]"), "sans projet : rien ne suit");
        }

        private static void TrashPurgesRelations(Harness t)
        {
            var project = Project.CreateNew();
            var sheets = project.Category(Project.KeySheets);
            var character = project.SheetCategories[0];
            var template = project.FindTemplate(character.TemplateId);
            var mentorField = new SheetField { Name = "Mentor", Kind = FieldKinds.Sheet };
            template.Fields.Add(mentorField);
            var a = new BinderItem { Kind = ItemKind.Sheet, Title = "A", CategoryId = character.Id, TemplateId = template.Id };
            var b = new BinderItem { Kind = ItemKind.Sheet, Title = "B", CategoryId = character.Id, TemplateId = template.Id };
            var c = new BinderItem { Kind = ItemKind.Sheet, Title = "C", CategoryId = character.Id, TemplateId = template.Id };
            a.Relations.Add(new SheetRelation { Kind = "Mentor", TargetId = b.Id });
            a.Relations.Add(new SheetRelation { Kind = "Rivale", TargetId = c.Id });
            a.Relations.Add(new SheetRelation { Kind = "Ami", Name = "Un libre" });
            a.FieldValues[mentorField.Id] = b.Id;
            c.FieldValues[mentorField.Id] = c.Id;
            sheets.Children.Add(a);
            sheets.Children.Add(b);
            sheets.Children.Add(c);
            project.RelinkParents();

            // B part à la corbeille (relations intactes : restaurable), puis
            // la corbeille est vidée.
            sheets.Children.Remove(b);
            b.Parent = project.Trash;
            project.Trash.Children.Add(b);
            t.Equal(3, a.Relations.Count, "à la corbeille : les relations restent");
            var history = new HistoryManager();
            var empty = new EmptyTrashAction(project.Trash, project);
            history.Run(empty);
            t.Equal(0, project.Trash.Children.Count, "corbeille vidée");
            t.Equal(2, a.Relations.Count, "la relation vers B est partie");
            t.Equal("Rivale|Ami", a.Relations[0].Kind + "|" + a.Relations[1].Kind, "… les autres restent, dans l'ordre");
            t.Equal("", a.FieldValues[mentorField.Id], "le champ « Fiche liée » vers B est vidé");
            t.Equal(c.Id, c.FieldValues[mentorField.Id], "un champ vers une fiche vivante reste");
            t.Equal(2, empty.OrphansRemoved, "deux orphelins retirés");

            history.Undo();
            t.Equal(1, project.Trash.Children.Count, "Ctrl+Z : B revient à la corbeille");
            t.Equal(3, a.Relations.Count, "… et la relation vers B aussi");
            t.Equal("Mentor", a.Relations[0].Kind, "… à sa place");
            t.Equal(b.Id, a.FieldValues[mentorField.Id], "… et le champ");
            history.Redo();
            t.Equal(2, a.Relations.Count, "Ctrl+Y : purgée de nouveau");
        }
    }
}
