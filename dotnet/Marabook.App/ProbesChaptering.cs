using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    /// <summary>SONDE DU CHAPITRAGE (02/12/2026, Rémi) : « Chapitrage &amp; Pagination… » au clic droit d'un
    /// écrit de livre (et pas ailleurs), la fenêtre — ses cases, leurs dépendances, ses modèles, son
    /// résumé, l'état « mixte » sur plusieurs écrits —, la pose annulable, et ce qui suit dans
    /// l'application : folio de l'écrit ouvert, icône de la Pile, étiquette du tableau du livre.
    /// MARABOOK_PROBE_ONLY=chapitrage la joue seule.</summary>
    public static partial class Probes
    {
        private static async Task ProbeChaptering(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- le chapitrage : « Chapitrage & Pagination… » remplace la page extra (2.0.0)");
            var added = new List<BinderItem>();
            try
            {
                shell.HideVeilForProbe();
                var writings = project.Category(Project.KeyWritings);
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre (sonde du chapitrage)", Book = new BookInfo() };
                book.Parent = writings; writings.Children.Add(book); added.Add(book);
                Func<string, string, BinderItem> text = delegate(string title, string body)
                {
                    var item = new BinderItem { Kind = ItemKind.Text, Title = title, Document = TextDocument.FromPlainText(body), Page = book.Book.Template.Clone() };
                    item.Parent = book; book.Children.Add(item);
                    return item;
                };
                var dedication = text("Dédicace (sonde)", "Pour Léa.");
                Chaptering.Legacy(ExtraPages.SectionFront).ApplyTo(dedication);
                var one = text("Chapitre un (sonde)", "Léa dort dans la maison du littoral.");
                var letter = text("Lettre (sonde)", "Chère Léa, je pars demain.");
                var two = text("Chapitre deux (sonde)", "Léa part à Paris.");
                var loose = new BinderItem { Kind = ItemKind.Text, Title = "Écrit libre (sonde du chapitrage)", Document = TextDocument.FromPlainText("Seul.") };
                loose.Parent = writings; writings.Children.Add(loose); added.Add(loose);
                shell.Binder.ExpandForProbe(book.Id);
                await Settle();

                // ================================================== le clic droit
                var labels = MenuLabels(shell.Binder.BuildContextMenu(one));
                Check(labels.Contains("Chapitrage & Pagination…"), "clic droit sur un écrit de livre : « Chapitrage & Pagination… »");
                Check(!labels.Any(delegate(string label) { return label.ToLowerInvariant().Contains("extra"); }), "…et plus aucune « page extra » au menu");
                Check(!MenuLabels(shell.Binder.BuildContextMenu(loose)).Contains("Chapitrage & Pagination…"), "pas sur un écrit hors livre");
                Check(!MenuLabels(shell.Binder.BuildContextMenu(book)).Contains("Chapitrage & Pagination…"), "ni sur le livre lui-même");

                // ================================================== la fenêtre, sur un chapitre
                var dialog = ChapteringDialog.BuildForProbe(new List<BinderItem> { one });
                dialog.Show();
                for (var i = 0; i < 2; i++) await Settle();
                Check(dialog.PaginatedForProbe.IsChecked == true && dialog.FolioForProbe.IsChecked == true && dialog.ChapterForProbe.IsChecked == true
                    && dialog.InTocForProbe.IsChecked == true && dialog.StoryForProbe.IsChecked == true && dialog.ChartsForProbe.IsChecked == true,
                    "un chapitre : six cases au positif, toutes cochées — paginé, folioté, chapitre, listé, du récit, tracé au graphique");
                var boxLabels = new[] { dialog.PaginatedForProbe, dialog.FolioForProbe, dialog.ChapterForProbe, dialog.InTocForProbe, dialog.StoryForProbe, dialog.ChartsForProbe }
                    .Select(delegate(CheckBox box) { return ((TextBlock)box.Content).Text; }).ToList();
                Check(boxLabels.All(delegate(string label) { return !label.StartsWith("Ne pas") && !label.Contains("exclure"); })
                    && boxLabels[2].StartsWith("Compter comme un chapitre") && boxLabels[5] == "Tracer dans les graphiques de mots",
                    "plus aucun libellé en négatif : « Compter comme un chapitre… », « Tracer dans les graphiques de mots »");
                Check((string)dialog.PlaceForProbe.SelectedItem == "Corps du texte" && dialog.PlaceForProbe.ItemCount == 4, "sa place : « Corps du texte », parmi quatre");
                Check(dialog.SummaryLinesForProbe == 4, "le résumé dit ce que ça fait (un titre et trois phrases : " + dialog.SummaryLinesForProbe + " lignes)");

                // — La liste des écrits du livre, à gauche : l'aperçu.
                Check(dialog.ListForProbe.ItemCount == 4, "à gauche, les quatre écrits du livre, dans l'ordre des pages (" + dialog.ListForProbe.ItemCount + ")");
                Check(dialog.ListForProbe.SelectedItems.Count == 1 && "« Chapitre un (sonde) »" == dialog.HeadingForProbe, "l'écrit visé y est choisi, et la fenêtre le nomme");
                Check(dialog.DotsForProbe(one) == "●●●●●●" && dialog.DotsForProbe(dedication) == "●○○○○●", "une pastille par réglage : pleines pour un chapitre ; la dédicace ne garde que ses pages comptées et le graphique (" + dialog.DotsForProbe(dedication) + ")");
                Check(dialog.ListForProbe.Bounds.Height > 100 && dialog.ListForProbe.Bounds.Height < dialog.Bounds.Height, "la liste tient dans la hauteur des réglages (" + Math.Round(dialog.ListForProbe.Bounds.Height) + " px)");
                Shot(dialog, "chapitrage-chapitre.png");

                // — Hors pagination : la case du folio se grise.
                dialog.PaginatedForProbe.IsChecked = false;
                await Settle();
                Check(!dialog.FolioForProbe.IsEnabled && dialog.FolioForProbe.IsChecked == false && dialog.ResultForProbe(one).OffPagination, "« Compter ses pages » décoché : pas de numéro à afficher, la case du folio se grise");
                Check(dialog.DotsForProbe(one) == "○○●●●●" && dialog.RowChangedForProbe(one) && !dialog.RowChangedForProbe(two), "la ligne de l'écrit suit aussitôt, marquée « modifié »");
                dialog.PaginatedForProbe.IsChecked = true;
                await Settle();
                Check(dialog.FolioForProbe.IsChecked == true && !dialog.RowChangedForProbe(one) && dialog.ChangesForProbe == "Aucun changement.", "recochée : le folio revient, plus rien de modifié");
                // — Hors récit : ce n'est plus un chapitre.
                dialog.StoryForProbe.IsChecked = false;
                await Settle();
                Check(dialog.ChapterForProbe.IsChecked == false && !dialog.ChapterForProbe.IsEnabled && dialog.ResultForProbe(one).NotChapter && dialog.ResultForProbe(one).OffStory,
                    "hors récit : « Compter comme un chapitre » se décoche et se grise");
                // — Les modèles.
                var presets = dialog.GetVisualDescendants().OfType<Button>().Where(delegate(Button b) { return "chaptering-preset".Equals(b.Tag); }).ToList();
                Check(presets.Count == 4, "quatre modèles en tête : Chapitre, Intertexte, Page de partie, Page hors récit (" + presets.Count + ")");
                if (presets.Count == 4)
                {
                    presets[3].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    await Settle();
                    Check(dialog.ResultForProbe(one).Equals(Chaptering.Paratext(ExtraPages.SectionFront)) && (string)dialog.PlaceForProbe.SelectedItem == "Liminaire — avant le corps du texte",
                        "« Page hors récit » : tout se règle d'un geste, rangée en liminaire");
                    Shot(dialog, "chapitrage-hors-recit.png");
                    presets[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    await Settle();
                    Check(dialog.ResultForProbe(one).Equals(Chaptering.Interlude()) && dialog.ChapterForProbe.IsEnabled && dialog.ChapterForProbe.IsChecked == false, "« Intertexte » : du récit, pas un chapitre, dans le corps du texte");
                }

                // — Passer à un autre écrit par la liste : ce qu'on a réglé sur le premier ATTEND.
                dialog.SelectForProbe(two);
                await Settle();
                Check(dialog.HeadingForProbe == "« Chapitre deux (sonde) »" && dialog.ChapterForProbe.IsChecked == true && dialog.ChapterForProbe.IsEnabled, "un clic dans la liste : la fenêtre passe au chapitre deux, avec SES réglages");
                Check(dialog.ResultForProbe(one).Equals(Chaptering.Interlude()) && dialog.RowChangedForProbe(one), "…ceux du chapitre un restent en attente");
                dialog.InTocForProbe.IsChecked = false;
                await Settle();
                Check(dialog.ResultsForProbe().Count == 2 && dialog.ChangesForProbe.StartsWith("2 écrits modifiés"), "deux écrits modifiés, que « Appliquer » posera ensemble (" + dialog.ChangesForProbe + ")");
                Shot(dialog, "chapitrage-liste.png");
                dialog.SelectForProbe(one);
                await Settle();
                Check(dialog.ChapterForProbe.IsChecked == false && dialog.StoryForProbe.IsChecked == true, "revenu au chapitre un : on retrouve ce qu'on y avait réglé");
                Check(Chaptering.Of(one).Equals(Chaptering.Chapter()) && Chaptering.Of(two).Equals(Chaptering.Chapter()), "la fenêtre ne touche à rien tant qu'on n'applique pas");
                dialog.Close();
                await Settle();

                // ================================================== une ancienne page extra y reporte ses options
                dialog = ChapteringDialog.BuildForProbe(new List<BinderItem> { dedication });
                Check(dialog.PaginatedForProbe.IsChecked == true && dialog.FolioForProbe.IsChecked == false && dialog.ChapterForProbe.IsChecked == false
                    && dialog.InTocForProbe.IsChecked == false && dialog.StoryForProbe.IsChecked == false && dialog.ChartsForProbe.IsChecked == true
                    && (string)dialog.PlaceForProbe.SelectedItem == "Liminaire — avant le corps du texte",
                    "une ancienne page extra reporte ses options : comptée, sans folio, ni chapitre, ni table, ni récit, tracée — liminaire");
                Check(dialog.ResultsForProbe().Count == 0, "…et l'ouvrir ne la modifie pas");
                dialog.Close();

                // ================================================== plusieurs écrits : l'état « mixte »
                dialog = ChapteringDialog.BuildForProbe(new List<BinderItem> { dedication, one, two });
                dialog.Show();
                for (var i = 0; i < 2; i++) await Settle();
                Check(dialog.ListForProbe.SelectedItems.Count == 3 && dialog.HeadingForProbe == "3 écrits", "trois écrits visés : trois lignes choisies dans la liste");
                Check(dialog.PaginatedForProbe.IsChecked == true && dialog.FolioForProbe.IsChecked == null && dialog.StoryForProbe.IsChecked == null && dialog.ChartsForProbe.IsChecked == true,
                    "ce qui est commun est coché ou non, ce qui diffère est « mixte »");
                Check(dialog.PlaceForProbe.ItemCount == 5 && (string)dialog.PlaceForProbe.SelectedItem == "(inchangé)", "…la place aussi : « (inchangé) »");
                Check(dialog.ResultsForProbe().Count == 0, "sans rien toucher, rien ne change pour aucun");
                dialog.ChartsForProbe.IsChecked = false;
                await Settle();
                Check(dialog.ResultForProbe(dedication).OffCharts && dialog.ResultForProbe(one).OffCharts && dialog.ResultForProbe(dedication).NoFolio && !dialog.ResultForProbe(one).NoFolio
                    && dialog.FolioForProbe.IsChecked == null && dialog.ResultsForProbe().Count == 3,
                    "un réglage touché vaut pour tous ; les « mixtes » gardent la valeur de chacun");
                Shot(dialog, "chapitrage-plusieurs.png");
                dialog.Close();
                await Settle();

                // ================================================== la pose, ce qui suit, l'annulation
                shell.Binder.SelectItem(two.Id);
                for (var i = 0; i < 6; i++) await Settle();
                var before = shell.Editor.FolioOffset;
                Check(before >= 6, "le chapitre deux ouvre après la dédicace, le chapitre un et la lettre (" + before + " pages avant lui)");
                Check(ItemIcons.DefaultSvg(letter) == "document" && ItemIcons.DefaultSvg(dedication) == "extra-document", "dans la Pile : l'icône d'un chapitre, celle d'une page hors chapitre");
                ChapteringDialog.AnswerForProbe = delegate(List<BinderItem> targets)
                {
                    var answer = Chaptering.Interlude();
                    answer.OffPagination = true;
                    return answer;
                };
                shell.OpenChapteringForProbe(new List<BinderItem> { letter });
                for (var i = 0; i < 4; i++) await Settle();
                Check(letter.OffPagination && letter.NotChapter && !letter.OffStory, "appliqué : la lettre est un intertexte hors pagination");
                Check(shell.Editor.FolioOffset == before - 2, "le chapitre deux, ouvert, gagne les deux pages de la lettre (" + shell.Editor.FolioOffset + " au lieu de " + before + ")");
                Check(ItemIcons.DefaultSvg(letter) == "extra-document", "la Pile montre la lettre « hors chapitre »");
                Check(BookProgress.Of(book).Present == 2, "le livre compte deux chapitres");
                Check(shell.UndoForProbe() && !letter.OffPagination && !letter.NotChapter, "Annuler rend à la lettre son chapitrage");
                for (var i = 0; i < 3; i++) await Settle();
                Check(shell.Editor.FolioOffset == before, "…et au chapitre deux son folio (" + shell.Editor.FolioOffset + ")");
                ChapteringDialog.AnswerForProbe = delegate(List<BinderItem> targets) { return null; };
                shell.OpenChapteringForProbe(new List<BinderItem> { letter });
                await Settle();
                Check(Chaptering.Of(letter).Equals(Chaptering.Chapter()), "fenêtre annulée : rien ne bouge");

                // ================================================== le folio à l'écran
                ChapteringDialog.AnswerForProbe = delegate(List<BinderItem> targets) { var answer = Chaptering.Chapter(); answer.NoFolio = true; return answer; };
                shell.OpenChapteringForProbe(new List<BinderItem> { two });
                for (var i = 0; i < 4; i++) await Settle();
                Check(two.NoFolio && two.IsChapter && PageDecor.For(two, project).SuppressFolio, "« Afficher le numéro de page » décoché sur l'écrit ouvert : son décor n'imprime plus le folio, il reste un chapitre");
                Shot(shell.Editor, "chapitrage-sans-folio.png");
                shell.UndoForProbe();
                for (var i = 0; i < 3; i++) await Settle();

                // ================================================== le tableau du livre
                Chaptering.Interlude().ApplyTo(letter);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(book.Id);
                for (var i = 0; i < 6; i++) await Settle();
                var board = shell.BookViewForProbe.TextsForProbe;
                var badges = board.GetVisualDescendants().OfType<TextBlock>().Where(delegate(TextBlock b) { return "chaptering-badge".Equals(b.Tag); }).Select(delegate(TextBlock b) { return b.Text; }).ToList();
                Check(badges.Contains("Liminaire") && badges.Contains("Hors chapitre") && badges.Count == 2, "le tableau du livre étiquette la dédicace « Liminaire » et la lettre « Hors chapitre », pas les chapitres (" + string.Join(", ", badges.ToArray()) + ")");
                Shot(shell.BookViewForProbe, "chapitrage-tableau-du-livre.png");
            }
            finally
            {
                ChapteringDialog.AnswerForProbe = null;
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                var first = project.Category(Project.KeyWritings).Children.FirstOrDefault(delegate(BinderItem each) { return each.Kind == ItemKind.Text; });
                if (first != null) shell.Binder.SelectItem(first.Id);
                await Settle();
            }
        }
    }
}
