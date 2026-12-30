using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>La sonde du CONFORT DE CORRECTION (2.0.0, 29/11/2026, Rémi en pleine relecture) : le
    /// menu du clic droit d'un mot mal orthographié, la largeur des menus qui expliquent, le caret
    /// d'une fenêtre qui n'est plus devant, les réponses de la grammaire qui ne hachent plus le
    /// défilement d'un long écrit annoté, les boutons des bulles d'annotation, Ctrl+F qui prend la
    /// sélection. Les clics sont de VRAIS clics (souris de la plateforme sans écran) : le menu et les
    /// boutons passent par le chemin de l'auteur. MARABOOK_PROBE_ONLY=correction la joue seule.</summary>
    public static partial class Probes
    {
        private static void ProbeMouse(TopLevel top, Point point, MouseButton button, bool down)
        {
            ProbeInput.Button(top, point, button, down);
        }

        /// <summary>Un clic d'auteur : la pression, le temps d'un doigt (les tâches de fond passent), le relâchement.</summary>
        private static async Task ProbeClick(TopLevel top, Point point, MouseButton button)
        {
            ProbeInput.MoveTo(top, point);
            ProbeMouse(top, point, button, true);
            await Task.Delay(140);
            await Dispatcher.UIThread.InvokeAsync(delegate { }, DispatcherPriority.Background);
            ProbeMouse(top, point, button, false);
            await Settle();
        }

        private static List<string> MenuTexts(ContextMenu menu)
        {
            var texts = new List<string>();
            if (menu == null) return texts;
            foreach (var entry in menu.Items) texts.Add(entry is Separator ? "—" : Ui.MenuText(entry) ?? "?");
            return texts;
        }

        private static Button BubbleButton(ComposedView composed, string tip)
        {
            return composed.AnnotationBubbleLayer.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(delegate(Button button) { return tip.Equals(ToolTip.GetTip(button) as string); });
        }

        private static async Task ProbeCorrection(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- le confort de correction (2.0.0, 29/11)");
            var added = new List<BinderItem>();
            var perfBefore = Perf.Enabled;
            var rulersBefore = AppSettings.ShowRulers;
            var annotationsBefore = AppSettings.ShowAnnotations;
            var composed = shell.Editor.Composed;
            try
            {
                shell.HideVeilForProbe(); // la coquille allumée : de vrais clics y arrivent
                AppSettings.ShowAnnotations = true;
                var writings = project.Category(Project.KeyWritings);
                var top = TopLevel.GetTopLevel(shell);

                // ================================================== le menu du clic droit
                var text = new BinderItem
                {
                    Kind = ItemKind.Text,
                    Title = "Correction (sonde)",
                    Document = TextDocument.FromPlainText(
                        "Keira avait un tezte sur les pommes à relire.\n"
                        + "Les enfants mange des pommes dans le jardin du marabout.\n"
                        + "Un passage que l'on annote pour la relecture.")
                };
                text.Parent = writings;
                writings.Children.Add(text);
                added.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                for (var i = 0; i < 5; i++) await Settle();
                Check(shell.VisibleView == "editor" && composed.HasItem, "l'écrit de la sonde est ouvert");

                const string rule = "Accord avec le sujet « Les enfants » : le verbe devrait être à la troisième personne du pluriel, "
                    + "puisque son sujet est un groupe nominal au pluriel — vérifiez aussi que rien, entre le sujet et le verbe, ne vous a fait perdre l'accord de vue.";
                var first = PivotEdit.FlatText(text.Document.Paragraphs[0]);
                var second = PivotEdit.FlatText(text.Document.Paragraphs[1]);
                var spelling = new Correction.Finding
                {
                    ParagraphIndex = 0, Start = first.IndexOf("tezte", StringComparison.Ordinal), Length = 5, Category = Correction.FindingCategory.Spelling,
                    Message = "Mot inconnu : « tezte »", CheckerId = "spelling", RuleId = "spelling", Word = "tezte", Suggestions = new List<string> { "texte" }
                };
                var grammar = new Correction.Finding
                {
                    ParagraphIndex = 1, Start = second.IndexOf("mange", StringComparison.Ordinal), Length = 5, Category = Correction.FindingCategory.Grammar,
                    Message = rule, CheckerId = "grammar", RuleId = "sonde_accord", Word = "", Suggestions = new List<string> { "mangent" }
                };
                var providerBefore = composed.SuggestionProvider;
                composed.SuggestionProvider = null; // les propositions de la sonde, telles quelles
                composed.SetFindings(new List<Correction.Finding> { spelling, grammar });
                await Settle();

                composed.PlaceCaretForProbe(0, spelling.Start + 2);
                await Settle();
                var point = composed.CaretPointForProbe();
                await ProbeClick(top, point.Value, MouseButton.Right);
                var menu = Ui.OpenMenuForProbe;
                var texts = MenuTexts(menu);
                var cut = texts.IndexOf("Couper");
                Check(menu != null && menu.IsOpen && cut > 0, "un vrai clic droit sur un mot mal orthographié ouvre le menu (" + string.Join(" · ", texts.Take(9).ToArray()) + "…)");
                Check(texts.Count > 0 && texts[0] == spelling.Message && texts.IndexOf("texte") == 1 && texts.IndexOf("Ignorer ici") < cut && texts.FindIndex(delegate(string t) { return t.StartsWith("Ajouter « tezte »"); }) < cut,
                    "…l'orthographe D'ABORD : le signalement, « texte », Ignorer ici et Ajouter au dictionnaire passent avant Couper / Copier / Coller");
                Check(cut > 0 && texts[cut - 1] == "—" && texts.IndexOf("Coller") > cut && texts.FindIndex(delegate(string t) { return t.StartsWith("Synonymes de") || t.StartsWith("Conjuguer"); }) > cut,
                    "…un filet, puis l'édition, puis les outils du mot, comme avant");
                if (menu != null) menu.Close();
                await Settle();

                composed.PlaceCaretForProbe(1, grammar.Start + 2);
                await Settle();
                point = composed.CaretPointForProbe();
                await ProbeClick(top, point.Value, MouseButton.Right);
                await Settle();
                menu = Ui.OpenMenuForProbe;
                texts = MenuTexts(menu);
                var note = texts.IndexOf(rule);
                Check(menu != null && menu.IsOpen && texts.Count > 0 && texts[0] == "Couper" && note > texts.IndexOf("Coller"),
                    "sur une faute de grammaire, rien ne change de place : l'édition d'abord, le signalement ensuite");
                var noteItem = note < 0 ? null : menu.Items[note] as MenuItem;
                var label = noteItem == null ? null : noteItem.Header as TextBlock;
                Check(label != null && label.TextWrapping == TextWrapping.Wrap && label.MaxWidth == Ui.MenuNoteWidth && ReferenceEquals(label.Foreground, ComposedRenderer.FindingPen(grammar).Brush),
                    "la phrase qui explique la règle est bornée à " + Ui.MenuNoteWidth + " px et peut revenir à la ligne, à la couleur de sa catégorie");
                if (label != null && label.Bounds.Width > 0)
                {
                    var oneLine = label.FontSize * 1.6;
                    Check(label.Bounds.Width <= Ui.MenuNoteWidth + 1 && label.Bounds.Height > oneLine * 2 && menu.Bounds.Width < 520,
                        "…mesuré menu ouvert : " + rule.Length + " signes tiennent sur " + Math.Round(label.Bounds.Height / (label.FontSize * 1.35)) + " lignes, le menu fait " + Math.Round(menu.Bounds.Width) + " px de large");
                    Shot(menu, "correction-menu-grammaire.png");
                }
                else Console.WriteLine("  [sonde] le menu n'est pas mesuré sur cette plateforme : largeur réelle sautée");
                if (menu != null) menu.Close();
                await Settle();
                composed.SuggestionProvider = providerBefore;

                // ================================================== le caret d'une fenêtre qui n'est plus devant
                composed.FocusSurface();
                composed.PlaceCaretForProbe(1, 4);
                composed.WindowActiveForProbe = true;
                composed.RefreshCaretNow();
                Check(composed.CaretShownForProbe, "fenêtre devant : le caret est là");
                composed.WindowActiveForProbe = false;
                composed.RefreshCaretNow();
                var hidden = !composed.CaretShownForProbe;
                await Task.Delay(1250); // deux battements
                await Settle();
                Check(hidden && !composed.CaretShownForProbe, "fenêtre passée derrière (autre application, autre écran) : le caret s'éteint, et ne clignote plus");
                composed.PlaceCaretForProbe(1, 6);
                Check(!composed.CaretShownForProbe, "…même si le texte bouge pendant ce temps");
                composed.WindowActiveForProbe = true;
                composed.RefreshCaretNow();
                Check(composed.CaretShownForProbe, "…il revient avec la fenêtre");
                composed.WindowActiveForProbe = null;

                // ================================================== Ctrl+F prend la sélection
                var apples = second.IndexOf("pommes", StringComparison.Ordinal);
                composed.SelectRange(1, apples, apples + 6);
                await Settle();
                shell.Editor.ShowSearch();
                await Settle();
                Check(shell.Editor.SearchBarShownForProbe && shell.Editor.SearchTextForProbe == "pommes", "Ctrl+F sur un mot surligné : il est déjà dans le champ (« " + shell.Editor.SearchTextForProbe + " »)");
                Check(shell.Editor.SearchInfoForProbe == "2 occurrences", "…et compté tout de suite (" + shell.Editor.SearchInfoForProbe + ")");
                await Task.Delay(1300);
                await Settle();
                int caretParagraph, caretOffset;
                composed.GetCaret(out caretParagraph, out caretOffset);
                Check(caretParagraph == 1 && composed.SelectedPlainText() == "pommes", "…sans quitter l'occurrence où l'on est : pas de saut vers la première de l'écrit");
                var found = shell.Editor.SearchForProbe("pommes", false);
                composed.GetCaret(out caretParagraph, out caretOffset);
                Check(caretParagraph == 0, "…Entrée mène à l'occurrence suivante (reprise au début : " + found + ")");
                var whole = shell.Editor.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(delegate(ToggleButton button) { return "search-whole-word".Equals(button.Tag); });
                var oldBox = shell.Editor.GetVisualDescendants().OfType<CheckBox>().Any(delegate(CheckBox box) { return "Mot entier".Equals(box.Content as string); });
                Check(whole != null && !(whole is CheckBox) && !oldBox && "Mot entier".Equals(ToolTip.GetTip(whole) as string) && whole.Classes.Contains(Theme.Owned),
                    "« Mot entier » est le bouton à bascule « Mot » du panneau Recherche, plus une case à cocher");
                shell.Editor.TypeSearchForProbe("pomme");
                await Settle();
                var loose = shell.Editor.SearchInfoForProbe;
                if (whole != null) whole.IsChecked = true;
                await Settle();
                Check(loose == "2 occurrences" && shell.Editor.SearchInfoForProbe == "Aucun résultat", "…et il fait son office : « pomme » en mot entier ne trouve plus « pommes » (" + loose + " → " + shell.Editor.SearchInfoForProbe + ")");
                if (whole != null) whole.IsChecked = false;
                shell.Editor.TypeSearchForProbe("");
                shell.Editor.HideSearch();
                await Settle();

                // ================================================== les boutons des bulles d'annotation
                composed.FocusSurface();
                composed.SelectRange(2, 3, 10);
                await Settle();
                shell.Editor.CreateAnnotation();
                for (var i = 0; i < 4; i++) await Settle();
                var annotation = text.Document.Annotations.Count == 1 ? text.Document.Annotations[0] : null;
                var resolve = BubbleButton(composed, "Marquer comme traitée");
                Check(annotation != null && resolve != null, "une annotation posée : sa bulle est dépliée, avec Résoudre et Supprimer");
                if (annotation != null && resolve != null)
                {
                    await ProbeClick(top, resolve.TranslatePoint(new Point(resolve.Bounds.Width / 2, resolve.Bounds.Height / 2), top).Value, MouseButton.Left);
                    for (var i = 0; i < 3; i++) await Settle();
                    Check(annotation.Resolved, "un vrai clic sur « Résoudre » résout l'annotation (la bulle ne se replie plus sous le doigt)");
                    var reopen = BubbleButton(composed, "Réactiver l'annotation");
                    Check(reopen != null, "…la bulle reste dépliée, et propose « Rouvrir »");
                    var remove = BubbleButton(composed, "Supprimer le commentaire");
                    if (remove != null) await ProbeClick(top, remove.TranslatePoint(new Point(remove.Bounds.Width / 2, remove.Bounds.Height / 2), top).Value, MouseButton.Left);
                    for (var i = 0; i < 3; i++) await Settle();
                    Check(remove != null && text.Document.Annotations.Count == 0 && text.Document.AnnotationOrder(false).Count == 0, "un vrai clic sur « Supprimer » retire l'annotation, commentaire et ancres");
                }

                // ================================================== un long écrit annoté, la grammaire qui répond
                var big = new StringBuilder();
                for (var p = 0; p < 3000; p++) big.Append(HugeText(120 + (p * 37) % 420)).Append('\n');
                var heavy = new BinderItem { Kind = ItemKind.Text, Title = "Long chapitre (sonde)", Document = TextDocument.FromPlainText(big.ToString().TrimEnd('\n')) };
                for (var n = 0; n < 80; n++)
                {
                    var footnote = new Footnote { Text = "Note " + (n + 1) + " : " + HugeText(140) };
                    heavy.Document.Footnotes.Add(footnote);
                    PivotEdit.InsertElement(heavy.Document.Paragraphs[5 + n * 30], 30, new TextRun { FootnoteId = footnote.Id });
                }
                heavy.Parent = writings;
                writings.Children.Add(heavy);
                added.Add(heavy);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(heavy.Id);
                for (var i = 0; i < 10; i++) await Settle();
                for (var a = 0; a < 40; a++)
                {
                    composed.SelectRange(10 + a * 60, 5, 30);
                    var remark = new Annotation { Text = "Remarque " + a };
                    if (composed.AnnotateSelection(remark.Id)) heavy.Document.Annotations.Add(remark);
                }
                shell.Editor.RebuildAnnotationsPanel();
                for (var i = 0; i < 6; i++) await Settle();
                var pages = composed.CurrentComposition.Pages.Count;
                var anchors = composed.AnnotationAnchorYs();
                var same = anchors.Count == 40;
                var watch = Stopwatch.StartNew();
                foreach (var remark in heavy.Document.Annotations)
                {
                    double y;
                    if (!anchors.TryGetValue(remark.Id, out y) || Math.Abs(y - composed.AnnotationAnchorY(remark.Id)) > 0.01) same = false;
                }
                var oneByOne = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                composed.AnnotationAnchorYs();
                var together = watch.Elapsed.TotalMilliseconds;
                Check(same, "les 40 bulles d'un écrit de " + pages + " pages sont posées en une traversée, aux mêmes hauteurs (" + together.ToString("0.0") + " ms au lieu de " + oneByOne.ToString("0.0") + " ms)");

                Perf.Enabled = true;
                Perf.Reset();
                shell.Editor.RunCheckForProbe();
                // Un vrai repos (lot S) : la passe entière et ses suites doivent avoir fini avant la molette qui suit,
                // chronométrée — sinon c'est elle que les crans mesurent (macOS arm64 : un cran à 781 ms).
                for (var i = 0; i < 3; i++) await Rest();
                Console.WriteLine("  mesure : une passe de correction entière sur cet écrit — " + Perf.Report());
                // La grammaire répond par lots pendant qu'on défile : aucune passe tant que la molette tourne.
                var passes = shell.Editor.DeferredPassesForProbe;
                composed.Offset = new Vector(0, 0);
                watch.Restart();
                var worst = 0.0;
                for (var i = 0; i < 60; i++)
                {
                    var step = Stopwatch.StartNew();
                    shell.Editor.DeferredArrivedForProbe();
                    composed.Offset = new Vector(0, composed.Offset.Y + 240);
                    await Task.Delay(20);
                    await Dispatcher.UIThread.InvokeAsync(delegate { }, DispatcherPriority.Background);
                    worst = Math.Max(worst, step.Elapsed.TotalMilliseconds - 20);
                }
                var during = shell.Editor.DeferredPassesForProbe - passes;
                Check(during == 0, "soixante lots de réponses de la grammaire pendant " + watch.ElapsedMilliseconds + " ms de défilement : aucune passe ne coupe la molette (" + during + " ; pire cran " + worst.ToString("0") + " ms)");
                await Task.Delay(900);
                await Settle();
                var after = shell.Editor.DeferredPassesForProbe - passes;
                Check(after == 1, "…la molette posée, UNE passe les prend tous (" + after + ")");
                Perf.Reset();
                var burst = Stopwatch.StartNew();
                for (var i = 0; i < 10; i++)
                {
                    shell.Editor.DeferredArrivedForProbe();
                    await Task.Delay(60);
                    await Dispatcher.UIThread.InvokeAsync(delegate { }, DispatcherPriority.Background);
                }
                burst.Stop();
                await Task.Delay(700);
                await Settle();
                var spaced = shell.Editor.DeferredPassesForProbe - passes - after;
                // Le plafond suit la durée réelle de la rafale (26/12) : une machine lente l'étire, et une passe de
                // plus y est normale tant qu'elles restent espacées d'un battement (3 pour les 600 ms prévues).
                var allowed = Math.Max(3, (int)(burst.ElapsedMilliseconds / EditorView.DeferredPassMsForProbe) + 2);
                Console.WriteLine("    (rafale : " + burst.ElapsedMilliseconds + " ms, " + allowed + " passes au plus)");
                Check(spaced >= 1 && spaced <= allowed && Perf.Milliseconds("annotations : bulles") == 0, "sans défiler, dix lots en 600 ms : " + spaced + " passe(s), espacées — et les bulles ne sont pas reposées pour une réponse qui ne déplace aucune ligne");
            }
            finally
            {
                Perf.Enabled = perfBefore;
                AppSettings.ShowRulers = rulersBefore;
                AppSettings.ShowAnnotations = annotationsBefore;
                composed.WindowActiveForProbe = null;
                var open = Ui.OpenMenuForProbe;
                if (open != null && open.IsOpen) open.Close();
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
