using System;
using System.Collections.Generic;
using Marabook.Exchange;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C108 — les sections personnalisées du Texte libre d'une fiche
    /// (2.0.0, 23/12) : la marque « {{agregat|…}} » (lecture, écriture,
    /// échappement, retrait), l'agrégat (champ Fiche liée, [[lien]], nom seul,
    /// texte, catégorie, fiches écartées et ajoutées), le bloc du dialecte
    /// Markdown et la source dépliée des exports.</summary>
    public static class SheetSectionsTests
    {
        private static BinderItem Sheet(Project project, SheetCategory category, string title)
        {
            var sheet = new BinderItem { Kind = ItemKind.Sheet, Title = title, CategoryId = category.Id, TemplateId = category.TemplateId, Document = new TextDocument() };
            sheet.Parent = project.Category(Project.KeySheets);
            project.Category(Project.KeySheets).Children.Add(sheet);
            return sheet;
        }

        private static string Titles(List<AggregateEntry> entries)
        {
            var titles = new List<string>();
            foreach (var entry in entries) titles.Add(entry.Item.Title + (entry.Added ? "+" : "") + (entry.Excluded ? "-" : ""));
            return string.Join(",", titles.ToArray());
        }

        public static void Run(Harness t)
        {
            t.Suite("C108 — sections personnalisées d'une fiche : la marque, l'agrégat, le dialecte, les exports (2.0.0)");

            // ---- la marque
            var aggregate = new Aggregate { Title = "Habitants | [[du]] {lieu} = 100 %", Field = "Lieu de résidence", Loose = true };
            aggregate.Excluded.Add("aaa");
            aggregate.Added.Add("bbb");
            var markup = aggregate.Markup();
            t.Check(markup.StartsWith("{{agregat|") && markup.EndsWith("}}") && markup.IndexOf("[[", StringComparison.Ordinal) < 0 && markup.IndexOf('\n') < 0,
                "la marque tient sur une ligne, sans crochets : jamais prise pour un lien (" + markup + ")");
            var source = "Avant.\n" + markup + "\nAprès.";
            var found = SheetSections.Find(source);
            t.Equal(1, found.Count, "une marque dans la source");
            t.Check(found[0].Start == 7 && found[0].End == 7 + markup.Length && found[0].Raw == markup, "…à sa place, mot pour mot");
            var back = Aggregate.From(found[0]);
            t.Equal(aggregate.Title, back.Title, "le titre revient tel quel, barres, crochets, accolades et pour-cent compris");
            t.Check(back.Field == "Lieu de résidence" && back.Loose && back.CategoryId == null && back.TargetId == null && back.Text == null, "le champ et l'option reviennent ; rien d'inventé");
            t.Check(back.Excluded.Count == 1 && back.Excluded[0] == "aaa" && back.Added.Count == 1 && back.Added[0] == "bbb", "les fiches écartées et ajoutées reviennent");
            t.Equal(markup, back.Markup(), "relue puis réécrite, la marque est la même");
            t.Equal(0, SheetSections.Find("{{inconnue|a=b}} et {{ agregat }} et {agregat}").Count, "une sorte inconnue ou une marque mal formée reste du texte");
            t.Equal(1, SheetSections.Find("{{agregat}}").Count, "une marque sans réglage se lit");
            t.Check(SheetSections.AloneOnLine(source, found[0]) && !SheetSections.AloneOnLine("a " + markup, SheetSections.Find("a " + markup)[0]), "seule sur sa ligne, ou non");
            t.Equal("Avant.\nAprès.", SheetSections.Replace(source, found[0], null), "retirée, elle emporte sa ligne");
            t.Equal("Avant.\n{{agregat}}\nAprès.", SheetSections.Replace(source, found[0], "{{agregat}}"), "réécrite sur place");
            t.Check(SheetSections.Replace("autre chose de la même longueur que la source, ou presque", found[0], null) == null, "une marque qui n'est plus là où on l'a lue : rien n'est touché");
            var masked = SheetSections.Mask(source);
            t.Check(masked.Length == source.Length && masked.StartsWith("Avant.\n ") && masked.EndsWith("\nAprès.") && masked.IndexOf("agregat", StringComparison.Ordinal) < 0, "blanchie à longueur égale pour le correcteur");
            t.Check(SheetSections.At(source, 10) != null && SheetSections.At(source, 2) == null, "la marque sous un offset");

            // ---- l'agrégat
            var project = Project.CreateNew();
            var characters = project.SheetCategories[0];
            var places = project.SheetCategories[1];
            var template = project.FindTemplate(characters.TemplateId);
            var home = new SheetField { Name = "Lieu de résidence", Kind = FieldKinds.Text };
            var birth = new SheetField { Name = "Lieu de naissance", Kind = FieldKinds.Sheet };
            template.Fields.Add(home);
            template.Fields.Add(birth);
            var sheets = project.Category(Project.KeySheets);
            sheets.Children.Clear();
            var manis = Sheet(project, places, "Mànis");
            var other = Sheet(project, places, "Port-Vieux");
            var linked = Sheet(project, characters, "Alba");
            linked.FieldValues[home.Id] = "Quartier haut de [[Mànis]]";
            var alias = Sheet(project, characters, "Bren");
            alias.FieldValues[home.Id] = "[[manis|la ville blanche]]";
            var named = Sheet(project, characters, "Cyr");
            named.FieldValues[home.Id] = "Manis, rue des Tanneurs";
            var homonym = Sheet(project, characters, "Dune");
            homonym.FieldValues[home.Id] = "La Mànis délétère";
            var derived = Sheet(project, characters, "Elke");
            derived.FieldValues[home.Id] = "Chez les Mànisiens";
            var born = Sheet(project, characters, "Fen");
            born.FieldValues[birth.Id] = manis.Id;
            var free = Sheet(project, characters, "Gil");
            free.FreeInfo.Add(new InfoEntry { Title = "lieu de résidence", Value = "[[Mànis]]" });
            var elsewhere = Sheet(project, characters, "Hod");
            elsewhere.FieldValues[home.Id] = "[[Port-Vieux]]";
            var placeToo = Sheet(project, places, "Faubourg");
            placeToo.FreeInfo.Add(new InfoEntry { Title = "Dépend de", Value = "[[Mànis]]" });
            var gone = Sheet(project, characters, "Jetée");
            gone.FieldValues[home.Id] = "[[Mànis]]";
            sheets.Children.Remove(gone);
            project.Trash.Children.Add(gone);
            gone.Parent = project.Trash;
            project.RelinkParents();
            project.ForgetIndex();

            var strict = new Aggregate { CategoryId = characters.Id, Field = home.Id };
            t.Equal("Alba,Bren,Gil", Titles(strict.Entries(project, manis)), "Personnages dont « Lieu de résidence » porte un LIEN vers Mànis — le champ libre du même nom compte, le nom nu non, la corbeille jamais");
            var loose = new Aggregate { CategoryId = characters.Id, Field = home.Id, Loose = true };
            t.Equal("Alba,Bren,Cyr,Dune,Gil", Titles(loose.Entries(project, manis)), "avec le nom seul : « Manis » sans accent et « Mànis délétère » entrent, « Mànisiens » non (mot entier)");
            loose.Excluded.Add(homonym.Id);
            loose.Added.Add(elsewhere.Id);
            loose.Added.Add(linked.Id); // déjà trouvée : pas deux fois
            loose.Added.Add("fantome");
            t.Equal("Alba,Bren,Cyr,Gil,Hod+", Titles(loose.Entries(project, manis)), "l'homonyme écarté sort, la fiche ajoutée entre — une seule fois, les fantômes ignorés");
            t.Equal("Alba,Bren,Cyr,Dune-,Gil,Hod+", Titles(loose.All(project, manis)), "la fenêtre voit aussi l'écartée, marquée");
            var relu = Aggregate.From(SheetSections.Find(loose.Markup())[0]);
            t.Equal("Alba,Bren,Cyr,Gil,Hod+", Titles(relu.Entries(project, manis)), "relu de sa marque, l'agrégat liste pareil");

            var bySheet = new Aggregate { CategoryId = characters.Id, Field = birth.Id };
            t.Equal("Fen", Titles(bySheet.Entries(project, manis)), "un champ « Fiche liée » qui désigne la fiche");
            var anyField = new Aggregate { CategoryId = characters.Id };
            t.Equal("Alba,Bren,Fen,Gil", Titles(anyField.Entries(project, manis)), "n'importe quel champ des Personnages");
            var everywhere = new Aggregate();
            t.Equal("Alba,Bren,Faubourg,Fen,Gil", Titles(everywhere.Entries(project, manis)), "toutes les fiches, n'importe quel champ — ni Mànis elle-même");
            var byName = new Aggregate { Field = "lieu de residence" };
            t.Equal("Alba,Bren,Gil", Titles(byName.Entries(project, manis)), "le champ donné par son NOM, casse et accents ignorés (toutes les fiches)");
            var elsewhereTarget = new Aggregate { CategoryId = characters.Id, Field = home.Id, TargetId = other.Id };
            t.Equal("Hod", Titles(elsewhereTarget.Entries(project, manis)), "une autre fiche de référence que celle qui porte l'agrégat");
            t.Equal("", Titles(new Aggregate { TargetId = "disparue" }.Entries(project, manis)), "une référence disparue : une liste vide, pas un plantage");
            var byText = new Aggregate { CategoryId = characters.Id, Field = home.Id, Text = "tanneurs" };
            t.Equal("Cyr", Titles(byText.Entries(project, manis)), "la référence est un texte : il se cherche dans le champ");
            var byTextSheet = new Aggregate { Field = birth.Id, Text = "mànis" };
            t.Equal("Fen", Titles(byTextSheet.Entries(project, manis)), "…et dans le TITRE de la fiche d'un champ « Fiche liée »");

            home.Name = "Résidence";
            t.Equal("Alba,Bren", Titles(strict.Entries(project, manis)), "le champ renommé : l'agrégat tient (il le connaît par son id) ; le champ libre à l'ancien nom n'en est plus");
            t.Check(strict.FieldName(project) == "Résidence" && strict.Describe(project, manis).Contains("Résidence") && strict.Describe(project, manis).Contains("Mànis"), "il se décrit avec le nom courant (" + strict.Describe(project, manis) + ")");
            home.Name = "Lieu de résidence";

            t.Check(Aggregate.ContainsName("L'île d'Ys.", "ys") && !Aggregate.ContainsName("Lys", "ys") && !Aggregate.ContainsName("", "ys") && !Aggregate.ContainsName("Ys", " "), "le nom en mot entier");

            // ---- le dialecte et la source dépliée
            strict.Title = "Habitants";
            var body = "# Mànis\n\nLa ville.\n" + strict.Markup() + "\nLa suite.";
            var blocks = MarkdownDialect.Parse(body);
            t.Check(blocks.Count == 4 && blocks[0].Kind == MdBlockKind.Heading && blocks[1].Kind == MdBlockKind.Paragraph && blocks[2].Kind == MdBlockKind.Section && blocks[3].Kind == MdBlockKind.Paragraph,
                "la marque fait un bloc à elle seule, entre deux paragraphes (" + blocks.Count + " blocs)");
            t.Check(blocks[2].Section != null && body.Substring(blocks[2].Section.Start, blocks[2].Section.End - blocks[2].Section.Start) == strict.Markup(), "…dont les offsets sont ceux de la source entière");
            var inline = MarkdownDialect.Parse("Voir " + strict.Markup() + " ici.");
            t.Check(inline.Count == 3 && inline[1].Kind == MdBlockKind.Section, "au milieu d'une ligne : le texte d'avant, le bloc, le texte d'après");
            t.Equal(0, MarkdownDialect.Parse("```\n" + strict.Markup() + "\n```").FindAll(delegate(MdBlock b) { return b.Kind == MdBlockKind.Section; }).Count, "dans un bloc de code, la marque reste du code");

            var expanded = SheetSections.Expand(body, project, manis);
            t.Equal("# Mànis\n\nLa ville.\n**Habitants**\n\n- [[Alba]]\n- [[Bren]]\n- [[Gil]]\nLa suite.", expanded, "dépliée : le titre en gras, une puce et un lien par fiche");
            var list = MarkdownDialect.Parse(expanded).FindAll(delegate(MdBlock b) { return b.Kind == MdBlockKind.ListItem; });
            t.Check(list.Count == 3 && list[0].Inlines.Count == 1 && list[0].Inlines[0].WikiTarget == "Alba", "…que le dialecte lit comme une liste de liens");
            t.Equal("Rien.", SheetSections.Expand("Rien.", project, manis), "sans section, la source est rendue telle quelle");
            t.Check(SheetSections.Expand(new Aggregate { TargetId = "disparue" }.Markup(), project, manis).Contains("Aucune fiche"), "un agrégat vide le dit");

            // L'Encyclopédie exporte la liste, pas la marque.
            manis.Document = TextDocument.FromPlainText(body);
            var document = Encyclopedia.Build(project, EncyclopediaSelection.All(), new EncyclopediaOptions());
            var exported = document.FindByTitle("Mànis");
            t.Check(exported != null && exported.BodyMarkdown.Contains("- [[Alba]]") && exported.BodyMarkdown.IndexOf("{{", StringComparison.Ordinal) < 0, "l'Encyclopédie reçoit la liste dépliée, jamais la marque");
        }
    }
}
