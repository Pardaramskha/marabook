using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>La sonde du LOT DU 02/12/2026 (2.0.0, Rémi) : le bouton flottant « Annoter » et son
    /// raccourci, les raccourcis changés qui prennent vraiment, la recherche sur un livre ou un écrit
    /// désigné, « Retour en haut », la place retrouvée en rouvrant un écrit.
    /// MARABOOK_PROBE_ONLY=lot0212 la joue seule.</summary>
    public static partial class Probes
    {
        /// <summary>Le « Ctrl » des réglages tel que le clavier de ce système l'envoie (03/12) : ⌘ sur
        /// macOS, où un raccourci « Ctrl+Alt+M » se frappe ⌥⌘M — une frappe brute en Contrôle n'y
        /// déclenche rien, et l'infobulle écrit le geste à la manière du système (Ui.Keys).</summary>
        private static readonly RawInputModifiers ProbeCommand = AppPlatform.IsMac ? RawInputModifiers.Meta : RawInputModifiers.Control;

        private static void ProbeKeyPress(TopLevel top, Key key, RawInputModifiers modifiers)
        {
            ProbeInput.Press(top, key, modifiers); // sûr en fenêtre visible comme sans écran (25/12)
        }

        private static string _lastHit = "";

        private static bool HitsInside(TopLevel top, Control control, out Point center)
        {
            center = new Point();
            var translated = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top);
            if (translated == null) return false;
            center = translated.Value;
            var hit = top.InputHitTest(center) as Visual;
            // Ce qui a répondu à la place : dit dans le libellé d'un contrôle qui échoue (lot S, 30/12).
            _lastHit = hit == null ? "rien" : hit.GetType().Name + ((hit as Control) != null && (hit as Control).Tag != null ? " « " + (hit as Control).Tag + " »" : "");
            return hit != null && (ReferenceEquals(hit, control) || control.IsVisualAncestorOf(hit));
        }

        private static async Task ProbeBatch0212(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- le lot du 02/12 : annotations contextuelles, raccourcis, recherche désignée, retour en haut (2.0.0)");
            var added = new List<BinderItem>();
            var composed = shell.Editor.Composed;
            var shortcutsBefore = new Dictionary<string, string>(AppSettings.Shortcuts);
            var annotationsBefore = AppSettings.ShowAnnotations;
            var draftBefore = shell.Editor.DraftForProbe;
            var animationsBefore = AppSettings.Animations;
            var binderBefore = AppSettings.BinderVisible;
            var panel = shell.SearchPanelForProbe;
            try
            {
                shell.HideVeilForProbe();
                AppSettings.ShowAnnotations = true;
                AppSettings.Animations = true;
                if (draftBefore) shell.Editor.SetDraftForProbe(false);
                var writings = project.Category(Project.KeyWritings);
                var top = TopLevel.GetTopLevel(shell);

                var body = new StringBuilder();
                for (var i = 1; i <= 240; i++)
                    body.Append("Paragraphe ").Append(i).Append(" : le marabout traverse la cour sans se presser, et personne ne songe à le déranger.\n");
                var folder = new BinderItem { Kind = ItemKind.Folder, Title = "Dossier (sonde du 02/12)" };
                var longText = new BinderItem { Kind = ItemKind.Text, Title = "Long (sonde du 02/12)", Document = TextDocument.FromPlainText(body.ToString()) };
                var shortText = new BinderItem { Kind = ItemKind.Text, Title = "Court (sonde du 02/12)", Document = TextDocument.FromPlainText("Un zanzibar ici.\nUn second zanzibar là.") };
                var doomed = new BinderItem { Kind = ItemKind.Text, Title = "À jeter (sonde du 02/12)", Document = TextDocument.FromPlainText("Rien.") };
                foreach (var child in new[] { longText, shortText, doomed }) { child.Parent = folder; folder.Children.Add(child); }
                folder.Parent = writings;
                writings.Children.Add(folder);
                added.Add(folder);
                shell.Binder.Rebuild();
                shell.Binder.ExpandForProbe(folder.Id);
                shell.Binder.SelectItem(longText.Id);
                for (var i = 0; i < 6; i++) await Settle();
                Check(shell.Editor.IsVisible && composed.HasItem, "l'écrit long de la sonde est ouvert (" + longText.Document.Paragraphs.Count + " paragraphes)");

                // ================================================== le bouton flottant « Annoter »
                var floating = shell.Editor.AnnotateFloatForProbe;
                var layer = composed.AnnotationBubbleLayer;
                Check(floating != null && floating.Parent == null, "sans sélection, pas de bouton « Annoter » au bord de la page");
                composed.SelectRange(2, 0, 10);
                for (var i = 0; i < 3; i++) await Settle();
                Check(ReferenceEquals(floating.Parent, layer) && floating.IsEffectivelyVisible, "un mot sélectionné : le bouton paraît dans la colonne de la page");
                var left = Canvas.GetLeft(floating);
                Check(Math.Abs(left + floating.Bounds.Width / 2 - composed.PagesRightX()) < 3, "…à cheval sur le bord droit de la page (" + Math.Round(left) + " px, page à " + Math.Round(composed.PagesRightX()) + ")");
                Check("Annoter la sélection".Equals(ToolTip.GetTip(floating) as string), "son infobulle : « Annoter la sélection » (" + (ToolTip.GetTip(floating) as string) + ")");
                // La fenêtre de la sonde est plus étroite que la page : on amène son bord droit à l'écran.
                composed.Offset = new Vector(Math.Max(0, composed.Extent.Width - composed.Viewport.Width), composed.Offset.Y);
                for (var i = 0; i < 2; i++) await Settle();
                // Un toast laissé par la cible d'avant (un export réussi) se pose sur ce bord : la sonde l'écarte.
                // Avant le lot S, les 120 ms de chaque attente lui laissaient le temps de s'effacer tout seul.
                shell.ClearToastsForProbe();
                await Settle();
                Point center;
                Check(HitsInside(top, floating, out center), "le bouton est entier et reçoit la souris (la colonne lui garde sa place ; touché : " + _lastHit + ")");
                Shot(shell.Editor, "lot0212-annoter-flottant.png");
                var before = longText.Document.Annotations.Count;
                await ProbeClick(top, center, MouseButton.Left);
                for (var i = 0; i < 4; i++) await Settle();
                Check(longText.Document.Annotations.Count == before + 1, "un vrai clic dessus annote la sélection (" + longText.Document.Annotations.Count + " annotation)");
                var made = longText.Document.Annotations.Count > 0 ? longText.Document.Annotations[longText.Document.Annotations.Count - 1] : null;
                Check(made != null && longText.Document.AnnotatedText(made.Id) == "Paragraphe", "…le passage sélectionné, pas un autre (« " + (made == null ? "" : longText.Document.AnnotatedText(made.Id)) + " »)");
                Shot(shell.Editor, "lot0212-annotation-creee.png");
                composed.FocusSurface();
                composed.PlaceCaret(5, 0, false);
                for (var i = 0; i < 3; i++) await Settle();
                Check(floating.Parent == null, "la sélection lâchée, le bouton s'efface");

                // — Brouillon : il y est aussi ; mode calme : jamais.
                shell.Editor.SetDraftForProbe(true);
                for (var i = 0; i < 4; i++) await Settle();
                composed.SelectRange(3, 0, 10);
                for (var i = 0; i < 3; i++) await Settle();
                Check(shell.Editor.DraftForProbe && ReferenceEquals(floating.Parent, layer), "en Brouillon, le bouton paraît de même");
                shell.Editor.SetDraftForProbe(false);
                for (var i = 0; i < 4; i++) await Settle();
                shell.SetCalmForProbe(true);
                for (var i = 0; i < 4; i++) await Settle();
                composed.SelectRange(3, 0, 10);
                for (var i = 0; i < 3; i++) await Settle();
                Check(floating.Parent == null, "en mode calme, ni bouton « Annoter »…");
                Check(!shell.Editor.TopFloatForProbe.IsVisible, "…ni « Retour en haut »");
                shell.SetCalmForProbe(false);
                for (var i = 0; i < 5; i++) await Settle();

                // ================================================== le raccourci « Annoter la sélection »
                Check(string.IsNullOrEmpty(AppSettings.Gesture("add-annotation")), "« Annoter la sélection » n'a pas de raccourci d'office");
                AppSettings.Shortcuts["add-annotation"] = "Ctrl+Alt+M";
                shell.RefreshShortcutsForProbe();
                composed.FocusSurface();
                composed.SelectRange(8, 0, 10);
                for (var i = 0; i < 3; i++) await Settle();
                before = longText.Document.Annotations.Count;
                ProbeKeyPress(top, Key.M, ProbeCommand | RawInputModifiers.Alt);
                for (var i = 0; i < 4; i++) await Settle();
                Check(longText.Document.Annotations.Count == before + 1, "un raccourci posé dans les Préférences (Ctrl+Alt+M) annote la sélection, frappe réelle");
                composed.FocusSurface();
                composed.SelectRange(8, 0, 10);
                await Settle();
                Check(((ToolTip.GetTip(floating) as string) ?? "").Contains(Ui.Keys("Ctrl+Alt+M")), "l'infobulle du bouton flottant porte alors le raccourci (" + (ToolTip.GetTip(floating) as string) + ")");

                // ================================================== changer un raccourci prend vraiment
                // — Annuler : l'éditeur gardait Ctrl+Z en dur.
                composed.FocusSurface();
                composed.PlaceCaret(12, 0, false);
                await Settle();
                var original = PivotEdit.FlatText(longText.Document.Paragraphs[12]);
                composed.TypeText("ZZ");
                await Settle();
                Check(PivotEdit.FlatText(longText.Document.Paragraphs[12]).StartsWith("ZZ"), "une frappe dans l'écrit");
                ProbeKeyPress(top, Key.Z, ProbeCommand);
                for (var i = 0; i < 3; i++) await Settle();
                Check(PivotEdit.FlatText(longText.Document.Paragraphs[12]) == original, "Ctrl+Z, raccourci d'origine, l'annule");
                AppSettings.Shortcuts["undo"] = "Ctrl+Alt+U";
                shell.RefreshShortcutsForProbe();
                composed.FocusSurface();
                composed.PlaceCaret(12, 0, false);
                composed.TypeText("YY");
                await Settle();
                ProbeKeyPress(top, Key.Z, ProbeCommand);
                for (var i = 0; i < 3; i++) await Settle();
                Check(PivotEdit.FlatText(longText.Document.Paragraphs[12]).StartsWith("YY"), "« Annuler » passé sur Ctrl+Alt+U : Ctrl+Z n'annule plus dans l'éditeur");
                ProbeKeyPress(top, Key.U, ProbeCommand | RawInputModifiers.Alt);
                for (var i = 0; i < 3; i++) await Settle();
                Check(PivotEdit.FlatText(longText.Document.Paragraphs[12]) == original, "…et Ctrl+Alt+U annule");
                AppSettings.Shortcuts.Remove("undo");

                // — Une action de la fenêtre : afficher la Pile.
                AppSettings.Shortcuts["toggle-binder"] = "Ctrl+Alt+B";
                shell.RefreshShortcutsForProbe();
                composed.FocusSurface();
                await Settle();
                var binderWas = AppSettings.BinderVisible;
                ProbeKeyPress(top, Key.D1, ProbeCommand);
                for (var i = 0; i < 2; i++) await Settle();
                Check(AppSettings.BinderVisible == binderWas, "« Afficher la Pile » passé sur Ctrl+Alt+B : l'ancien Ctrl+1 ne fait plus rien");
                ProbeKeyPress(top, Key.B, ProbeCommand | RawInputModifiers.Alt);
                for (var i = 0; i < 2; i++) await Settle();
                Check(AppSettings.BinderVisible != binderWas, "…le nouveau bascule la Pile");
                ProbeKeyPress(top, Key.B, ProbeCommand | RawInputModifiers.Alt);
                for (var i = 0; i < 2; i++) await Settle();
                AppSettings.Shortcuts.Remove("toggle-binder");

                // — Supprimer vers la corbeille : la Pile gardait « Suppr » en dur.
                AppSettings.Shortcuts["delete"] = "Ctrl+Alt+D";
                shell.RefreshShortcutsForProbe();
                shell.Binder.SelectItem(doomed.Id);
                for (var i = 0; i < 4; i++) await Settle();
                var tree = shell.Binder.GetVisualDescendants().OfType<TreeView>().FirstOrDefault();
                if (tree != null) tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete, Source = tree });
                for (var i = 0; i < 3; i++) await Settle();
                Check(doomed.Parent == folder, "« Supprimer » passé sur Ctrl+Alt+D : Suppr ne jette plus l'écrit choisi dans la Pile");
                if (tree != null) tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.D, KeyModifiers = Ui.Command | Avalonia.Input.KeyModifiers.Alt, Source = tree });
                for (var i = 0; i < 4; i++) await Settle();
                Check(doomed.Parent != folder && doomed.RootCategory().CategoryKey == Project.KeyTrash, "…et Ctrl+Alt+D l'envoie à la corbeille");
                if (doomed.Parent != null && doomed.Parent != folder) { doomed.Parent.Children.Remove(doomed); doomed.Parent = null; }
                AppSettings.Shortcuts.Remove("delete");
                shell.RefreshShortcutsForProbe();

                // — Ce qu'on ne peut pas prendre comme raccourci.
                Check(ShortcutConflicts.TextKeyRefusal("A") != null && ShortcutConflicts.TextKeyRefusal("Shift+A") != null && ShortcutConflicts.TextKeyRefusal("Space") != null
                    && ShortcutConflicts.TextKeyRefusal("OemComma") != null && ShortcutConflicts.TextKeyRefusal("D4") != null,
                    "une touche qui écrit, seule ou avec Maj, est refusée comme raccourci (« " + ShortcutConflicts.TextKeyRefusal("A") + " »)");
                Check(ShortcutConflicts.TextKeyRefusal("Left") != null && ShortcutConflicts.TextKeyRefusal("Return") != null, "…une flèche ou Entrée seules aussi");
                Check(ShortcutConflicts.TextKeyRefusal("Ctrl+C") != null && ShortcutConflicts.TextKeyRefusal("Ctrl+V") != null, "…et Ctrl+C / Ctrl+V, que tout champ de texte doit garder (« " + ShortcutConflicts.TextKeyRefusal("Ctrl+C") + " »)");
                Check(ShortcutConflicts.TextKeyRefusal("F3") == null && ShortcutConflicts.TextKeyRefusal("Delete") == null && ShortcutConflicts.TextKeyRefusal("Tab") == null
                    && ShortcutConflicts.TextKeyRefusal("Shift+F3") == null && ShortcutConflicts.TextKeyRefusal("Ctrl+Alt+M") == null && ShortcutConflicts.TextKeyRefusal("Ctrl+OemComma") == null,
                    "les raccourcis d'origine à touche seule (F3, Suppr, Tab) et toute combinaison à Ctrl ou Alt restent permis");
                var refused = 0;
                foreach (var action in AppSettings.Actions)
                    if (!string.IsNullOrEmpty(action.DefaultGesture) && ShortcutConflicts.TextKeyRefusal(action.DefaultGesture) != null) refused++;
                Check(refused == 0, "aucun raccourci d'origine ne tombe sous ce refus (" + refused + ")");

                // ================================================== la recherche sur un livre ou un écrit désigné
                shell.Binder.SelectItem(longText.Id);
                for (var i = 0; i < 5; i++) await Settle();
                var targetCombo = panel.GetLogicalDescendants().OfType<ComboBox>().FirstOrDefault(delegate(ComboBox c) { return "search-target".Equals(c.Tag); });
                Check(targetCombo != null && !targetCombo.IsVisible, "portée « Projet entier » : pas de sélecteur d'élément");
                panel.QueryText = "zanzibar";
                panel.Scope = SearchScope.Chosen;
                await Settle();
                Check(targetCombo != null && targetCombo.IsVisible && targetCombo.Items.Count >= 4, "portée « Un livre ou un écrit… » : le sélecteur paraît, rempli (" + (targetCombo == null ? 0 : targetCombo.Items.Count) + " éléments)");
                Check(ReferenceEquals(panel.ChosenItem, longText), "il propose d'abord l'écrit ouvert (« " + (panel.ChosenItem == null ? "rien" : panel.ChosenItem.Title) + " »)");
                panel.RunNow();
                Check(panel.Result != null && panel.Result.Total == 0, "dans l'écrit long : aucun « zanzibar »");
                panel.ChosenItem = shortText;
                panel.RunNow();
                Check(ReferenceEquals(panel.ChosenItem, shortText) && panel.Result != null && panel.Result.Total == 2
                    && panel.Result.Hits.All(delegate(SearchHit hit) { return ReferenceEquals(hit.Item, shortText); }),
                    "un AUTRE écrit désigné, sans l'ouvrir : ses deux occurrences (" + (panel.Result == null ? -1 : panel.Result.Total) + ")");
                Check(ReferenceEquals(shell.Editor.ItemForProbe, longText), "…l'écrit ouvert n'a pas changé");
                panel.QueryText = "marabout";
                panel.ChosenItem = folder;
                panel.RunNow();
                Check(panel.Result != null && panel.Result.Total == 240, "un dossier désigné : tout ce qu'il contient (" + (panel.Result == null ? -1 : panel.Result.Total) + " « marabout »)");
                Check(panel.CollectTargets().All(delegate(SearchTarget t) { return t.Item == folder || t.Item.IsDescendantOf(folder); }), "« Tout remplacer » reçoit la même portée");
                panel.Scope = SearchScope.Project;
                panel.QueryText = "";
                await Settle();
                Check(targetCombo != null && !targetCombo.IsVisible, "retour à « Projet entier » : le sélecteur s'efface");

                // ================================================== « Retour en haut »
                var topFloat = shell.Editor.TopFloatForProbe;
                composed.FocusSurface();
                composed.PlaceCaret(0, 0, false);
                composed.Offset = new Vector(composed.Offset.X, 0);
                for (var i = 0; i < 3; i++) await Settle();
                Check(topFloat != null && !topFloat.IsVisible, "en haut de l'écrit, pas de bouton « Retour en haut »");
                composed.Offset = new Vector(composed.Offset.X, 600);
                for (var i = 0; i < 2; i++) await Settle();
                Check(!topFloat.IsVisible, "encore dans la première page (600 px) : toujours pas");
                composed.Offset = new Vector(composed.Offset.X, 5200);
                // Le bouton MONTE du bord du bas : on attend qu'il soit arrivé, pas une durée (lot S, 30/12).
                await ProbeUntil(delegate { return shell.Editor.TopFloatRestingForProbe; }, 3000);
                Check(composed.Offset.Y > 5000 && topFloat.IsVisible, "plus bas que la première page : le bouton paraît");
                Check("Retour en haut".Equals(ToolTip.GetTip(topFloat) as string) && ToolTip.GetPlacement(topFloat) == PlacementMode.Right, "infobulle « Retour en haut », posée à droite");
                // Correctif du 02/12 : il MONTE du bord du bas, et son bouton remplit le cadre (survol entier).
                Check(shell.Editor.TopFloatRestingForProbe, "monté du bord du bas, il est arrivé à sa place");
                var topSlot = topFloat.Parent as Panel;
                Check(topSlot != null && topSlot.ClipToBounds && topFloat.RenderTransform is Avalonia.Media.TranslateTransform, "il glisse dans une fenêtre qui le rogne, collée au bas de l'écrit");
                var topButton = topFloat.Child as Button;
                Check(topButton != null && Math.Abs(topButton.Bounds.Width - (topFloat.Bounds.Width - 2)) < 0.5 && Math.Abs(topButton.Bounds.Height - (topFloat.Bounds.Height - 2)) < 0.5 && topFloat.Padding == new Thickness(0),
                    "le bouton remplit son cadre : le survol le couvre en entier (" + (topButton == null ? "-" : Math.Round(topButton.Bounds.Width) + " dans " + Math.Round(topFloat.Bounds.Width)) + ")");
                Check(topButton != null && topButton.CornerRadius.TopLeft > 0 && Math.Abs(topButton.CornerRadius.TopLeft - (topFloat.CornerRadius.TopLeft - 1)) < 0.5, "…à l'arrondi du cadre, moins son filet");
                // Un toast (succès, annulation) se pose au même coin le temps de son message : la sonde l'écarte.
                Console.WriteLine("  (toasts à l'écran avant le clic : " + shell.ToastsForProbe + ")");
                shell.ClearToastsForProbe();
                await Settle();
                Check(HitsInside(top, topFloat, out center), "il reçoit la souris");
                var editorLeft = shell.Editor.TranslatePoint(new Point(0, 0), top);
                Check(editorLeft != null && center.X - editorLeft.Value.X < 80 && center.Y > editorLeft.Value.Y + shell.Editor.Bounds.Height - 80, "…en bas à GAUCHE de l'écrit (" + Math.Round(center.X - (editorLeft == null ? 0 : editorLeft.Value.X)) + " px du bord)");
                Shot(shell.Editor, "lot0212-retour-en-haut.png");
                ProbeInput.MoveTo(top, center);
                await Settle();
                Check(topButton != null && topButton.IsPointerOver, "survolé, c'est le bouton entier qui s'éclaire");
                Shot(shell.Editor, "lot0212-retour-en-haut-survol.png");
                ToolTip.SetIsOpen(topFloat, true);
                for (var i = 0; i < 2; i++) await Settle();
                Shot(top as Control, "lot0212-retour-en-haut-infobulle.png");
                ToolTip.SetIsOpen(topFloat, false);
                await Settle();
                ProbeInput.Button(top, center, MouseButton.Left, true);
                ProbeInput.Button(top, center, MouseButton.Left, false);
                await Task.Delay(160);
                await Dispatcher.UIThread.InvokeAsync(delegate { }, DispatcherPriority.Background);
                var midway = composed.Offset.Y;
                Check(midway < 5200 && (midway > 0 || !composed.ScrollingToTop), "le clic lance une remontée en douceur (à 160 ms : " + Math.Round(midway) + " px)");
                // La remontée est une animation, et le bouton redescend sous le bord avant de s'effacer.
                await ProbeUntil(delegate { return composed.Offset.Y < 1 && !composed.ScrollingToTop && !topFloat.IsVisible; }, 5000);
                int caretParagraph, caretOffset;
                composed.GetCaret(out caretParagraph, out caretOffset);
                Check(composed.Offset.Y < 1 && !composed.ScrollingToTop, "elle finit tout en haut de la première page");
                Check(caretParagraph == 0 && caretOffset == 0, "le caret y est reposé (" + caretParagraph + ", " + caretOffset + ")");
                Check(!topFloat.IsVisible, "et le bouton s'efface");
                Check(composed.IsFocused || Ui.FocusWithin(composed), "le clavier est à l'écrit");

                // ================================================== la place retrouvée
                composed.PlaceCaret(150, 14, false);
                for (var i = 0; i < 3; i++) await Settle();
                composed.Offset = new Vector(composed.Offset.X, composed.Offset.Y + 137);
                for (var i = 0; i < 2; i++) await Settle();
                var leftAt = composed.Offset.Y;
                Check(leftAt > 3000, "l'écrit long est laissé loin dans le texte (" + Math.Round(leftAt) + " px, caret au paragraphe 151)");
                shell.Binder.SelectItem(shortText.Id);
                for (var i = 0; i < 6; i++) await Settle();
                await ProbeUntil(delegate { return !topFloat.IsVisible; }, 3000); // il redescend, puis s'efface
                Check(ReferenceEquals(shell.Editor.ItemForProbe, shortText) && composed.Offset.Y < 1, "un écrit jamais quitté s'ouvre en haut");
                Check(longText.View != null && longText.View.Length == 5 && longText.View[0] == 150 && longText.View[1] == 14, "en le quittant, l'écrit long a retenu sa place"
                    + (longText.View == null ? "" : " (caret " + longText.View[0] + ":" + longText.View[1] + ", haut " + longText.View[2] + ":" + longText.View[3] + ", " + longText.View[4] + " px)"));
                Check(!topFloat.IsVisible, "« Retour en haut » ne traîne pas sur l'écrit court");
                shell.Binder.SelectItem(longText.Id);
                for (var i = 0; i < 7; i++) await Settle();
                composed.GetCaret(out caretParagraph, out caretOffset);
                Check(Math.Abs(composed.Offset.Y - leftAt) < 2, "rouvert, il revient au même endroit (" + Math.Round(composed.Offset.Y) + " px pour " + Math.Round(leftAt) + ")");
                Check(caretParagraph == 150 && caretOffset == 14, "…le caret aussi (" + caretParagraph + ", " + caretOffset + ")");
                Check(topFloat.IsVisible, "…et « Retour en haut » est là, puisqu'on est loin du début");

                // — La place survit au passage Pages → Brouillon (un paragraphe, pas des pixels).
                shell.Editor.SetDraftForProbe(true);
                for (var i = 0; i < 7; i++) await Settle();
                composed.GetCaret(out caretParagraph, out caretOffset);
                Check(caretParagraph == 150 && composed.Offset.Y > 1000, "en passant en Brouillon, on reste au même passage (caret " + caretParagraph + ", " + Math.Round(composed.Offset.Y) + " px)");
                shell.Editor.SetDraftForProbe(false);
                for (var i = 0; i < 7; i++) await Settle();
                Check(Math.Abs(composed.Offset.Y - leftAt) < 400 && caretParagraph == 150, "…et en revenant aux Pages, à un saut de page près (" + Math.Round(composed.Offset.Y) + " px)");

                // — Un résultat de recherche prime sur la place retenue.
                shell.Binder.SelectItem(shortText.Id);
                for (var i = 0; i < 5; i++) await Settle();
                shell.Binder.SelectItem(longText.Id);
                composed.SelectRange(20, 0, 10); // ce que fait la navigation vers une occurrence, juste après l'ouverture
                for (var i = 0; i < 7; i++) await Settle();
                composed.GetCaret(out caretParagraph, out caretOffset);
                Check(caretParagraph == 20 && composed.Offset.Y < leftAt - 1000, "mené ailleurs dès l'ouverture (une occurrence), l'écrit ne revient pas à l'ancienne place (caret " + caretParagraph + ", " + Math.Round(composed.Offset.Y) + " px)");

                // — Remonté tout en haut, il ne retient plus rien.
                composed.ScrollToTop(false);
                for (var i = 0; i < 2; i++) await Settle();
                shell.Binder.SelectItem(shortText.Id);
                for (var i = 0; i < 5; i++) await Settle();
                Check(longText.View == null, "quitté tout en haut, l'écrit n'enregistre aucune place");
            }
            finally
            {
                AppSettings.Shortcuts.Clear();
                foreach (var pair in shortcutsBefore) AppSettings.Shortcuts[pair.Key] = pair.Value;
                shell.RefreshShortcutsForProbe();
                AppSettings.ShowAnnotations = annotationsBefore;
                AppSettings.Animations = animationsBefore;
                if (AppSettings.BinderVisible != binderBefore) AppSettings.BinderVisible = binderBefore;
                if (shell.Editor.DraftForProbe != draftBefore) shell.Editor.SetDraftForProbe(draftBefore);
                panel.Scope = SearchScope.Project;
                panel.QueryText = "";
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
