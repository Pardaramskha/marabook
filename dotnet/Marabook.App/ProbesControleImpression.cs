using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Marabook.Model;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>Cible « controle-impression » (2.2.0, lot 9) : le contrôle avant impression dans l'onglet
    /// Publication du livre — il relève, mène à l'écrit, s'écarte et se rétablit, sans rien bloquer.</summary>
    public static partial class Probes
    {
        private static async Task ProbeControleImpression(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- contrôle avant impression : la liste du livre (2.2.0, lot 9)");
            var writings = project.Category(Project.KeyWritings);
            BinderItem book = null;
            try
            {
                book = new BinderItem { Kind = ItemKind.Book, Title = "Les Marées lentes (sonde)", Parent = writings, Book = new BookInfo { Isbn = "978-2-1234-5680-4" } };
                writings.Children.Add(book);
                var titre = SceneText("Page de titre (sonde)", "Les Marées lentes");
                titre.NoFolio = true;
                titre.Footer = new HeaderFooter { Text = "— {page} —" };
                var digue = SceneText("La digue (sonde)", "Le vent tomba.", "", "La suite vint plus tard.", "Achevé d'imprimer sur les presses de l'Imprimerie Exemple.");
                digue.Document.Paragraphs[1].PageBreakBefore = true;
                digue.Document.Paragraphs[2].PageBreakBefore = true;
                foreach (var text in new[] { titre, digue }) { text.Parent = book; book.Children.Add(text); }
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(book.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                var bookView = shell.BookViewForProbe;
                Check(bookView.SelectTabForTutorial("Publication"), "le livre s'ouvre sur son onglet Publication");
                for (var i = 0; i < 2; i++) await Settle();
                var publication = bookView.PublicationForProbe;
                Check(publication.PrintPointsForProbe == null && publication.PrintRowsForProbe() == 0, "avant le contrôle : aucune liste, rien n'est dit « correct »");
                publication.RunPrintCheck();
                for (var i = 0; i < 200 && (publication.PrintRunningForProbe || publication.PrintPointsForProbe == null); i++) await Settle();
                var points = publication.PrintPointsForProbe ?? new List<PrintPoint>();
                Check(points.Any(delegate(PrintPoint p) { return p.Kind == PrintCheck.EmptyPage && p.Item == digue && p.Page == 2; }), "la page vide au milieu de l'écrit est relevée, page 2");
                Check(points.Any(delegate(PrintPoint p) { return p.Kind == PrintCheck.Folio && p.Item == titre && p.Level == PrintCheck.Fault; }), "le numéro sur la page « sans folio » est relevé comme une faute");
                // 30/12 : les contrôles de mise en pages — la page vide de l'écrit porte son numéro.
                var blank = points.FirstOrDefault(delegate(PrintPoint p) { return p.Kind == PrintCheck.BlankDecor && p.Item == digue; });
                Check(blank != null && blank.Level == PrintCheck.Verify && blank.Page == 2, "le numéro imprimé sur la page blanche est relevé, « À vérifier », page 2");
                var late = points.Count(delegate(PrintPoint p)
                {
                    return p.Kind == PrintCheck.LooseLine || p.Kind == PrintCheck.Runt || p.Kind == PrintCheck.LoneOrnament || p.Kind == PrintCheck.BlankDecor || p.Kind == PrintCheck.ShortEnd
                        || p.Kind == PrintCheck.Sheets || p.Kind == PrintCheck.TitleFont || p.Kind == PrintCheck.ColorImage || p.Kind == PrintCheck.MixedSpaces;
                });
                Check(points.All(delegate(PrintPoint p) { return p.Kind != PrintCheck.LooseLine && p.Kind != PrintCheck.Sheets && p.Kind != PrintCheck.BlankDecor || p.Level == PrintCheck.Verify; }),
                    "les contrôles du 30/12 ne sont jamais des fautes (" + late + " points)");
                Check(points.Any(delegate(PrintPoint p) { return p.Kind == PrintCheck.Legal && p.Text.Contains("clé de contrôle"); }) && points.Any(delegate(PrintPoint p) { return p.Text.Contains("Imprimerie Exemple"); }),
                    "l'ISBN à la clé fausse et le texte d'exemple resté en place sont relevés");
                Check(points.Count > 1 && points[0].Level == PrintCheck.Fault && points[points.Count - 1].Level <= points[0].Level && publication.PrintRowsForProbe() == points.Count,
                    "une seule liste, les fautes d'abord (" + publication.PrintRowsForProbe() + " lignes)");
                Shot(publication, "controle-impression.png");

                // ---- écarter, rétablir
                var rows = publication.PrintRowsForProbe();
                Check(publication.PrintClickForProbe(PrintCheck.EmptyPage, "Écarter") && book.Book.PrintDismissed.Count == 1 && publication.PrintRowsForProbe() == rows - 1,
                    "« Écarter » : le point quitte la liste et reste écarté pour ce livre");
                publication.RunPrintCheck();
                for (var i = 0; i < 200 && publication.PrintRunningForProbe; i++) await Settle();
                Check(publication.PrintRowsForProbe() == rows - 1, "au contrôle suivant, il reste écarté");
                publication.PrintShowDismissedForProbe();
                await Settle();
                Check(publication.PrintRowsForProbe() == rows && publication.PrintClickForProbe(PrintCheck.EmptyPage, "Rétablir") && book.Book.PrintDismissed.Count == 0,
                    "« Voir les points écartés », puis « Rétablir » : il revient");

                // ---- y aller
                Check(publication.PrintClickForProbe(PrintCheck.EmptyPage, "Y aller"), "« Y aller » existe sur un point qui a son écrit");
                for (var i = 0; i < 4; i++) await Settle();
                Check(shell.CurrentForProbe == digue, "…et ouvre l'écrit concerné");
            }
            finally
            {
                if (book != null) writings.Children.Remove(book);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
