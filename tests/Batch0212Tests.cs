using System;
using System.IO;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C95 — 2.0.0, lot du 02/12 (Rémi) : la recherche sur un livre ou
    /// un écrit DÉSIGNÉ, la place où l'on a laissé un écrit (aller-retour
    /// .plot, champ optionnel), l'action « Annoter la sélection ».</summary>
    public static class Batch0212Tests
    {
        public static void Run(Harness t)
        {
            t.Suite("C95 — 2.0.0 : recherche désignée, place retrouvée, raccourci d'annotation (02/12)");

            var project = Project.CreateNew();
            var writings = project.Category(Project.KeyWritings);
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Le livre" };
            var one = new BinderItem { Kind = ItemKind.Text, Title = "Un", Document = TextDocument.FromPlainText("Le marabout dort.") };
            var two = new BinderItem { Kind = ItemKind.Text, Title = "Deux", Document = TextDocument.FromPlainText("Le marabout veille.") };
            var outside = new BinderItem { Kind = ItemKind.Text, Title = "Dehors", Document = TextDocument.FromPlainText("Un marabout passe.") };
            book.Children.Add(one);
            book.Children.Add(two);
            writings.Children.Add(book);
            writings.Children.Add(outside);
            project.RelinkParents();
            var query = SearchQuery.Create("marabout", false, false, true, false);

            Func<BinderItem, SearchKind, int> total = delegate(BinderItem chosen, SearchKind kind)
            {
                var targets = ProjectSearch.Collect(project, SearchScope.Chosen, chosen, kind, false);
                return ProjectSearch.Run(targets, query, 1000, TimeSpan.FromSeconds(10), System.Threading.CancellationToken.None).Total;
            };
            t.Equal(3, ProjectSearch.Run(ProjectSearch.Collect(project, SearchScope.Project, null, SearchKind.All, false), query, 1000, TimeSpan.FromSeconds(10), System.Threading.CancellationToken.None).Total, "le projet entier : trois occurrences");
            t.Equal(2, total(book, SearchKind.All), "un livre désigné : ses deux écrits, pas celui du dehors");
            t.Equal(1, total(two, SearchKind.All), "un écrit désigné : lui seul");
            t.Equal(1, total(outside, SearchKind.All), "…même hors de tout livre");
            t.Equal(0, total(null, SearchKind.All), "rien de désigné : rien de fouillé (jamais le projet par mégarde)");
            t.Equal(2, total(book, SearchKind.Texts), "le filtre par nature vaut dans le livre désigné");
            t.Equal(0, total(book, SearchKind.Sheets), "…et y écarte ce qui n'en est pas");
            t.Equal(2, ProjectSearch.Collect(project, SearchScope.Document, one, SearchKind.All, false).Count == 1 ? 2 : -1, "les portées d'avant ne bougent pas (document courant : un seul élément)");

            // La place où l'on a laissé l'écrit.
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-view");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            try
            {
                one.View = new[] { 12, 34, 9, 120, -18 };
                var path = Path.Combine(dir, "place.plot");
                PlotFile.Save(project, path);
                var loaded = PlotFile.Load(path);
                var back = loaded.FindById(one.Id);
                t.Check(back != null && back.View != null && back.View.Length == 5 && back.View[0] == 12 && back.View[1] == 34 && back.View[2] == 9 && back.View[3] == 120 && back.View[4] == -18,
                    "la place d'un écrit (caret, ligne du haut, décalage négatif compris) fait l'aller-retour par le .plot");
                var untouched = loaded.FindById(two.Id);
                t.Check(untouched != null && untouched.View == null, "un écrit jamais quitté n'en porte pas");
                t.Check(!File.ReadAllText(path).Contains("\"view\":[") || File.ReadAllText(path).Split(new[] { "\"view\"" }, StringSplitOptions.None).Length == 2, "…et n'écrit rien dans le fichier");
                t.Equal(49, loaded.LoadedFormatVersion, "le format du jour (v49, la table des matières réglable)");
            }
            finally { Directory.Delete(dir, true); }

            // « Annoter la sélection » : une action à raccourci, sans raccourci d'office.
            var annotate = AppSettings.Definition("add-annotation");
            t.Check(annotate != null && annotate.DefaultGesture == null && annotate.Name == "Annoter la sélection", "« Annoter la sélection » est une action des Préférences, sans raccourci d'origine");
            t.Check(AppSettings.Gesture("add-annotation") == null || AppSettings.Shortcuts.ContainsKey("add-annotation"), "…donc muette tant qu'on ne lui en donne pas");
        }
    }
}
