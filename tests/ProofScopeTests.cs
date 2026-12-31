using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C125 — les écrits exclus des relevés de correction d'un livre (31/12/2026, 2.2.0) : par
    /// livre, relus du .plot, et sans clé écrite quand rien n'est exclu.</summary>
    public static class ProofScopeTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C125 — écrits exclus des relevés de correction d'un livre (2.2.0)");

            var project = Project.CreateNew();
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Tome", Book = new BookInfo() };
            var one = new BinderItem { Kind = ItemKind.Text, Title = "Un", Document = TextDocument.FromPlainText("un chapitre") };
            var draft = new BinderItem { Kind = ItemKind.Text, Title = "Brouillon", Document = TextDocument.FromPlainText("un brouillon") };
            foreach (var text in new[] { one, draft }) { text.Parent = book; book.Children.Add(text); }
            var writings = project.Category(Project.KeyWritings);
            book.Parent = writings;
            writings.Children.Add(book);
            var loose = new BinderItem { Kind = ItemKind.Text, Title = "Hors livre", Document = TextDocument.FromPlainText("seul"), Parent = writings };
            writings.Children.Add(loose);

            t.Check(!ProofScope.IsExcluded(one) && !ProofScope.IsExcluded(draft), "d'office, aucun écrit n'est exclu");
            t.Check(ProofScope.SetExcluded(draft, true) && !ProofScope.SetExcluded(draft, true), "exclure le brouillon change le livre, une seule fois");
            t.Check(ProofScope.IsExcluded(draft) && !ProofScope.IsExcluded(one), "seul le brouillon est exclu");
            t.Check(!ProofScope.SetExcluded(loose, true) && !ProofScope.IsExcluded(loose), "un écrit hors d'un livre ne s'exclut pas");
            t.Check(!ProofScope.SetExcluded(book, true), "un livre ne s'exclut pas de lui-même");
            var kept = ProofScope.Kept(new[] { one, draft, loose });
            t.Check(kept.Count == 2 && kept[0] == one && kept[1] == loose, "la correction lit les écrits moins les exclus");
            t.Equal(1, ProofScope.ExcludedCount(book, new[] { one, draft }), "le livre compte ses exclus");

            // Un « ignoré ici » rétabli : sa ligne « Écarté » sort du carnet, les autres restent.
            var flat = ProofNotebook.Flat(one.Document);
            var dismissed = ProofNotebook.Record(project, one, flat, 0, 3, 8, null, "regle-inventee", "");
            var done = ProofNotebook.Record(project, one, flat, 0, 0, 2, "Un", "regle-inventee", "");
            t.Check(dismissed != null && done != null && project.Notebook.Count == 2, "le carnet reçoit une ligne écartée et une ligne faite");
            var spot = new ProofSpot { Rule = "regle-inventee", Start = 3, Anchor = ProofSpot.AnchorOf(flat[0]) };
            t.Equal(0, ProofNotebook.ForgetDismissed(project, one, new ProofSpot { Rule = "regle-inventee", Start = 0, Anchor = spot.Anchor }), "une ligne faite au même écrit ne s'oublie pas");
            t.Equal(0, ProofNotebook.ForgetDismissed(project, one, new ProofSpot { Rule = "autre-regle", Start = 3, Anchor = spot.Anchor }), "une autre règle au même endroit non plus");
            t.Equal(1, ProofNotebook.ForgetDismissed(project, one, spot), "rétablir l'ignoré ici retire sa ligne « Écarté » du carnet");
            t.Check(project.Notebook.Count == 1 && project.Notebook[0] == done, "la ligne faite reste au carnet");
            project.Notebook.Clear();

            // Le contrôle avant impression : chaque contrôle a sa catégorie, un inconnu va à la dernière.
            t.Equal("Bas et fins de page", Marabook.Print.PrintCheck.CategoryOf(Marabook.Print.PrintCheck.LoneTitle), "un titre seul en bas de page : bas et fins de page");
            t.Equal("Lignes et coupures", Marabook.Print.PrintCheck.CategoryOf(Marabook.Print.PrintCheck.LooseLine), "une ligne lâche : lignes et coupures");
            t.Equal("Livre et mentions légales", Marabook.Print.PrintCheck.CategoryOf("controle-inconnu"), "un contrôle inconnu se range à la dernière catégorie");

            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c125-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "exclus.plot");
                PlotFile.Save(project, path);
                var again = PlotFile.Load(path).FindById(book.Id);
                t.Check(again != null && again.Book.ProofExcluded.Count == 1 && again.Book.ProofExcluded[0] == draft.Id, "relus du .plot, les écrits exclus sont là");
                t.Check(ProofScope.SetExcluded(draft, false) && !ProofScope.IsExcluded(draft), "le brouillon revient dans les relevés");
                PlotFile.Save(project, path);
                t.Check(!File.ReadAllText(path).Contains("proofExcluded"), "sans écrit exclu, le .plot n'écrit pas la clé");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
