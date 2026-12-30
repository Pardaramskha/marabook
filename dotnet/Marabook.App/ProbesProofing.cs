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
    /// <summary>La sonde de la RELECTURE (2.0.0, 30/11/2026, Rémi qui relit) : le clic droit trié (rien
    /// qui ne vaille pour un seul mot quand on en a sélectionné plusieurs, « Conjuguer » sur un verbe
    /// seulement, la voix haute éteinte d'office, les synonymes par nature), la coche d'une correction
    /// qui ne se voit pas, les « ignorer » qui s'annulent, Ctrl+Z qui dit ce qu'il rend quand ce n'est
    /// pas du texte et ramène la vue quand c'en est, l'italique qui se retire d'une sélection à ligne
    /// vide, la vue qui ne saute plus quand on supprime une annotation, les marques d'impression posées
    /// sur la ligne, « Appliquer » à droite. MARABOOK_PROBE_ONLY=relecture la joue seule.</summary>
    public static partial class Probes
    {
        /// <summary>Une entrée du sous-menu « Écarter » du clic droit (2.2.0) : les mêmes mots que le panneau.</summary>
        private static MenuItem DismissEntry(ContextMenu menu, string label)
        {
            var dismiss = MenuEntry(menu, delegate(string t) { return t == "Écarter"; });
            if (dismiss == null) return null;
            foreach (var entry in dismiss.Items)
            {
                var item = entry as MenuItem;
                if (item != null && label.Equals(item.Header as string)) return item;
            }
            return null;
        }

        private static MenuItem MenuEntry(ContextMenu menu, Func<string, bool> match)
        {
            if (menu == null) return null;
            foreach (var entry in menu.Items)
            {
                var item = entry as MenuItem;
                var text = item == null ? null : Ui.MenuText(item);
                if (text != null && match(text)) return item;
            }
            return null;
        }

        private static async Task<ContextMenu> RightClickAtCaret(MainWindow shell, TopLevel top)
        {
            var open = Ui.OpenMenuForProbe;
            if (open != null && open.IsOpen) { open.Close(); await Settle(); }
            var point = shell.Editor.Composed.CaretPointForProbe();
            if (point == null) return null;
            await ProbeClick(top, point.Value, MouseButton.Right);
            await ProbeUntil(delegate { var now = Ui.OpenMenuForProbe; return now != null && now.IsOpen; }, 1200);
            return Ui.OpenMenuForProbe;
        }

        private static async Task<ContextMenu> RightClickAt(TopLevel top, Point? point)
        {
            var open = Ui.OpenMenuForProbe;
            if (open != null && open.IsOpen) { open.Close(); await Settle(); }
            if (point == null) return null;
            await ProbeClick(top, point.Value, MouseButton.Right);
            await ProbeUntil(delegate { var now = Ui.OpenMenuForProbe; return now != null && now.IsOpen; }, 1200);
            return Ui.OpenMenuForProbe;
        }

        private static async Task ProbeProofing(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- la relecture (2.0.0, 30/11)");
            var added = new List<BinderItem>();
            var composed = shell.Editor.Composed;
            var readAloudBefore = AppSettings.ReadAloudInMenu;
            var annotationsBefore = AppSettings.ShowAnnotations;
            var synonymsBefore = composed.SynonymLookup;
            var providerBefore = composed.SuggestionProvider;
            var rulesBefore = new List<string>(project.IgnoredRules);
            var ignoredBefore = new List<string>(project.ProofIgnored);
            try
            {
                shell.HideVeilForProbe();
                AppSettings.ShowAnnotations = true;
                AppSettings.ReadAloudInMenu = false;
                var writings = project.Category(Project.KeyWritings);
                var top = TopLevel.GetTopLevel(shell);

                // ================================================== le dictionnaire reconnaît un verbe
                var engine = Correction.SpellDictionary.Default;
                Check(engine != null, "le dictionnaire est chargé");
                if (engine != null)
                {
                    Check(engine.IsVerbForm("répondre") && engine.IsVerbForm("répondant") && engine.IsVerbForm("mangeaient") && engine.IsVerbForm("avait") && engine.IsVerbForm("Mange"),
                        "un infinitif, un participe, une forme conjuguée — même en tête de phrase — sont des verbes");
                    Check(!engine.IsVerbForm("jardin") && !engine.IsVerbForm("marabout") && !engine.IsVerbForm("rapidement") && !engine.IsVerbForm("enfants") && !engine.IsVerbForm("Keira") && !engine.IsVerbForm("tezte"),
                        "un nom, un adverbe, un prénom, un mot inconnu n'en sont pas");
                }

                var text = new BinderItem
                {
                    Kind = ItemKind.Text,
                    Title = "Relecture (sonde)",
                    Document = TextDocument.FromPlainText(
                        "Les enfants mangeaient dans le jardin du marabout.\n"
                        + "Un arc-en-ciel se levait , le répondant aussi.\n"
                        + "\n"
                        + "Une dernière ligne à mettre en italique.")
                };
                text.Parent = writings;
                writings.Children.Add(text);
                added.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                for (var i = 0; i < 5; i++) await Settle();
                Check(shell.VisibleView == "editor" && composed.HasItem, "l'écrit de la sonde est ouvert");
                var first = PivotEdit.FlatText(text.Document.Paragraphs[0]);
                var second = PivotEdit.FlatText(text.Document.Paragraphs[1]);

                // ================================================== le clic droit, trié
                composed.PlaceCaretForProbe(0, first.IndexOf("jardin", StringComparison.Ordinal) + 2);
                await Settle();
                var menu = await RightClickAtCaret(shell, top);
                var texts = MenuTexts(menu);
                Check(menu != null && texts.Contains("Couper") && texts.Any(delegate(string t) { return t.StartsWith("Chercher « jardin »"); }) && texts.Any(delegate(string t) { return t.StartsWith("Ne plus couper « jardin »"); }),
                    "sur un nom : l'édition, le Wiktionnaire, la césure (" + (menu == null ? "pas de menu" : string.Join(" | ", texts.Take(14).ToArray())) + ")");
                Check(!texts.Any(delegate(string t) { return t.StartsWith("Conjuguer"); }), "…mais pas « Conjuguer » : « jardin » n'est pas un verbe");
                Check(!texts.Any(delegate(string t) { return t.Contains("voix haute"); }), "…ni « Lire à voix haute », éteinte d'office");
                Check(texts.Count > 0 && texts[texts.Count - 1] != "—", "…et le menu ne finit pas sur un filet");

                composed.PlaceCaretForProbe(0, first.IndexOf("mangeaient", StringComparison.Ordinal) + 3);
                await Settle();
                menu = await RightClickAtCaret(shell, top);
                texts = MenuTexts(menu);
                Check(texts.Contains("Conjuguer « mangeaient »…"), "sur un verbe conjugué : « Conjuguer « mangeaient »… »");

                AppSettings.ReadAloudInMenu = true;
                menu = await RightClickAtCaret(shell, top);
                texts = MenuTexts(menu);
                Check(texts.Contains("Lire à voix haute à partir d'ici"), "Préférences › Accessibilité rallume « Lire à voix haute » dans le clic droit");
                AppSettings.ReadAloudInMenu = false;

                // — Plusieurs mots sélectionnés : plus rien qui ne vaille pour un seul.
                var from = first.IndexOf("enfants", StringComparison.Ordinal);
                var to = first.IndexOf("mangeaient", StringComparison.Ordinal) + 10;
                composed.PlaceCaretForProbe(0, from + 3);
                await Settle();
                var inside = composed.CaretPointForProbe();
                composed.SelectRange(0, from, to);
                await Settle();
                menu = await RightClickAt(top, inside);
                texts = MenuTexts(menu);
                Check(composed.SelectedPlainText() == "enfants mangeaient", "le clic droit dans une sélection la garde (« " + composed.SelectedPlainText() + " »)");
                Check(menu != null && texts.Contains("Couper") && !texts.Any(delegate(string t)
                    { return t.StartsWith("Synonymes de") || t.StartsWith("Conjuguer") || t.Contains("Wiktionnaire") || t.StartsWith("Ne plus couper") || t.StartsWith("Choisir où couper"); }),
                    "deux mots sélectionnés : ni synonymes, ni conjugueur, ni Wiktionnaire, ni césure (" + string.Join(" · ", texts.ToArray()) + ")");

                // — Un mot composé reste un mot.
                from = second.IndexOf("arc-en-ciel", StringComparison.Ordinal);
                composed.PlaceCaretForProbe(1, from + 5);
                await Settle();
                inside = composed.CaretPointForProbe();
                composed.SelectRange(1, from, from + 11);
                await Settle();
                menu = await RightClickAt(top, inside);
                texts = MenuTexts(menu);
                Check(texts.Contains("Chercher « arc-en-ciel » sur le Wiktionnaire") && texts.Any(delegate(string t) { return t.StartsWith("Synonymes de"); }) && texts.Any(delegate(string t) { return t.StartsWith("Choisir où couper"); }),
                    "un mot composé sélectionné garde ses outils, et le Wiktionnaire le cherche entier");

                // ================================================== les synonymes par nature
                composed.SynonymLookup = delegate(string word)
                {
                    var answer = new Correction.Grammalecte.SynonymAnswer { Words = new List<string> { "garant", "caution", "répliquant", "rétorquant" } };
                    if (word == "répondant")
                    {
                        answer.Groups.Add(new Correction.Grammalecte.SynonymGroup { Pos = "Nom", Words = new List<string> { "garant", "caution" } });
                        answer.Groups.Add(new Correction.Grammalecte.SynonymGroup { Pos = "Verbe", Words = new List<string> { "répliquant", "rétorquant" } });
                    }
                    else answer.Groups.Add(new Correction.Grammalecte.SynonymGroup { Pos = "Nom", Words = new List<string>(answer.Words) });
                    return answer;
                };
                var respondent = second.IndexOf("répondant", StringComparison.Ordinal);
                composed.PlaceCaretForProbe(1, respondent + 3);
                await Settle();
                menu = await RightClickAtCaret(shell, top);
                var synonyms = MenuEntry(menu, delegate(string t) { return t == "Synonymes de « répondant »"; });
                if (synonyms != null) { synonyms.IsSubMenuOpen = true; await Settle(); }
                var natures = synonyms == null ? new List<MenuItem>() : synonyms.Items.OfType<MenuItem>().ToList();
                Check(natures.Count == 2 && "Nom".Equals(natures[0].Header) && "Verbe".Equals(natures[1].Header) && natures[0].Items.Count == 2 && natures[1].Items.Count == 2,
                    "« répondant », nom et verbe : un sous-menu par nature (" + string.Join(", ", natures.Select(delegate(MenuItem n) { return n.Header + " " + n.Items.Count; }).ToArray()) + ")");
                Check(MenuTexts(menu).Contains("Conjuguer « répondant »…"), "…et « Conjuguer » y est : c'est aussi une forme de « répondre »");
                var pick = natures.Count == 2 ? natures[1].Items[0] as MenuItem : null;
                if (pick != null) pick.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Settle();
                Check(PivotEdit.FlatText(text.Document.Paragraphs[1]).Contains("le répliquant aussi"), "choisir un synonyme du verbe le pose dans le texte");
                composed.Undo();
                await Settle();
                second = PivotEdit.FlatText(text.Document.Paragraphs[1]);
                composed.PlaceCaretForProbe(0, first.IndexOf("jardin", StringComparison.Ordinal) + 2);
                await Settle();
                menu = await RightClickAtCaret(shell, top);
                synonyms = MenuEntry(menu, delegate(string t) { return t == "Synonymes de « jardin »"; });
                if (synonyms != null) { synonyms.IsSubMenuOpen = true; await Settle(); }
                Check(synonyms != null && synonyms.Items.Count == 4 && synonyms.Items.OfType<MenuItem>().All(delegate(MenuItem m) { return m.Items.Count == 0; }),
                    "une seule nature : la liste simple, comme avant");
                if (menu != null) menu.Close();
                await Settle();
                composed.SynonymLookup = synonymsBefore;
                var merged = new Correction.Grammalecte.SynonymProvider(delegate(string word, System.Threading.CancellationToken token)
                {
                    return Task.FromResult(new List<Correction.Grammalecte.SynonymGroup>
                    {
                        new Correction.Grammalecte.SynonymGroup { Pos = "(Nom)", Words = new List<string> { "garant" } },
                        new Correction.Grammalecte.SynonymGroup { Pos = "verbe", Words = new List<string> { "répliquant" } },
                        new Correction.Grammalecte.SynonymGroup { Pos = "Nom", Words = new List<string> { "caution", "garant" } }
                    });
                });
                merged.Request("répondant");
                await Settle();
                var byNature = merged.Answer("répondant", 30, false).Groups;
                Check(byNature.Count == 2 && byNature[0].Pos == "Nom" && byNature[0].Words.Count == 2 && byNature[1].Pos == "Verbe",
                    "le thésaurus rend ses sens un à un : ceux de même nature sont fondus, sans doublon");

                // ================================================== la correction qui ne se voit pas
                var comma = second.IndexOf(" ,", StringComparison.Ordinal);
                var typo = new Correction.Finding
                {
                    ParagraphIndex = 1, Start = comma, Length = 1, Category = Correction.FindingCategory.Typography,
                    Message = "Pas d'espace avant une virgule.", CheckerId = "grammar", RuleId = "sonde_virgule", Word = "", Suggestions = new List<string> { "" }
                };
                Check(Ui.UnseenSuggestion("") == "supprimer" && Ui.UnseenSuggestion(" ") == "une espace insécable" && Ui.UnseenSuggestion(" ?") == null && Ui.UnseenSuggestion("texte") == null,
                    "une proposition vide ou faite d'espaces se dit en mots ; une proposition lisible reste telle quelle");
                composed.SuggestionProvider = null;
                composed.SetFindings(new List<Correction.Finding> { typo });
                composed.PlaceCaretForProbe(1, comma);
                await Settle();
                var row = shell.Editor.FindingRowForProbe(typo);
                var fix = row.GetLogicalDescendants().OfType<Button>().FirstOrDefault(delegate(Button b) { return "corr-fix".Equals(b.Tag); });
                // 2.2.0, lot 2 : la fiche du panneau porte un bouton « Corriger » ; ce qu'il fait se lit dans son infobulle et dans le passage.
                var passage = row.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(delegate(TextBlock b) { return "corr-passage".Equals(b.Tag); });
                Check(fix != null && "Corriger".Equals(Buttons.NameOf(fix)) && "Corriger : supprimer".Equals(ToolTip.GetTip(fix) as string)
                    && passage != null && (passage.Inlines.Text ?? "").Contains("(supprimer)"),
                    "dans la fiche du panneau, une faute de typographie porte « Corriger » et dit « supprimer », pas un bouton vide");
                menu = await RightClickAtCaret(shell, top);
                var fixEntry = MenuEntry(menu, delegate(string t) { return t == "Corriger : supprimer"; });
                Check(fixEntry != null && fixEntry.Icon != null, "…et dans le clic droit, une coche et « Corriger : supprimer », pas une ligne vide");
                if (menu != null) menu.Close();
                await Settle();
                if (fix != null) fix.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Settle();
                Check(PivotEdit.FlatText(text.Document.Paragraphs[1]).Contains("se levait, le"), "la coche corrige sur-le-champ (« " + PivotEdit.FlatText(text.Document.Paragraphs[1]) + " »)");
                composed.Undo();
                await Settle();

                // ================================================== les « ignorer » s'annulent
                var mange = first.IndexOf("mangeaient", StringComparison.Ordinal);
                var grammar = new Correction.Finding
                {
                    ParagraphIndex = 0, Start = mange, Length = 10, Category = Correction.FindingCategory.Grammar,
                    Message = "Accord à vérifier.", CheckerId = "grammar", RuleId = "sonde_accord", Word = "", Suggestions = new List<string> { "mangeait" }
                };
                var spelling = new Correction.Finding
                {
                    ParagraphIndex = 0, Start = first.IndexOf("marabout", StringComparison.Ordinal), Length = 8, Category = Correction.FindingCategory.Spelling,
                    Message = "Mot inconnu : « marabout »", CheckerId = "spelling", RuleId = "spelling", Word = "marabout", Suggestions = new List<string>()
                };
                composed.SetFindings(new List<Correction.Finding> { grammar, spelling });
                composed.PlaceCaretForProbe(0, mange + 2);
                await Settle();
                var depth = composed.UndoDepthForProbe;
                var notices = composed.HistoryNoticesForProbe;
                menu = await RightClickAtCaret(shell, top);
                var ignoreRule = DismissEntry(menu, "Ne plus relever cette règle");
                if (ignoreRule != null) ignoreRule.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if (menu != null) menu.Close();
                await Settle();
                Check(ignoreRule != null && project.IgnoredRules.Contains("sonde_accord") && composed.UndoDepthForProbe == depth + 1, "« Ignorer cette règle » inscrit la règle au projet — et prend un cran d'annulation");
                composed.Undo();
                await Settle();
                Check(!project.IgnoredRules.Contains("sonde_accord"), "Ctrl+Z la retire : la règle est de nouveau signalée");
                Check(composed.LastHistoryLabelForProbe == "Annulé : Règle ignorée" && shell.LastHistoryNoticeForProbe == "Annulé : Règle ignorée" && shell.HistoryToastsForProbe == 1,
                    "…et une notification le dit (« " + shell.LastHistoryNoticeForProbe + " »)");
                composed.Redo();
                await Settle();
                Check(project.IgnoredRules.Contains("sonde_accord") && shell.LastHistoryNoticeForProbe == "Rétabli : Règle ignorée" && shell.HistoryToastsForProbe == 1,
                    "Ctrl+Y l'ignore de nouveau ; une seule notification à la fois (" + shell.HistoryToastsForProbe + ")");
                composed.Undo();
                await Settle();

                var everywhere = shell.Editor.DismissChoicesForProbe(spelling).FirstOrDefault(delegate(DismissChoice c) { return c.Label == "Dans cet écrit"; });
                if (everywhere != null) everywhere.Run();
                await Settle();
                Check(everywhere != null && text.ProofIgnored.Contains("marabout"), "« Écarter ▾ › Dans cet écrit » inscrit le mot dans la liste de l'écrit");
                composed.Undo();
                await Settle();
                Check(!text.ProofIgnored.Contains("marabout") && shell.LastHistoryNoticeForProbe == "Annulé : Mot ignoré dans cet écrit", "Ctrl+Z l'en retire (« " + shell.LastHistoryNoticeForProbe + " »)");

                composed.SetFindings(new List<Correction.Finding> { grammar, spelling });
                await Settle();
                composed.PlaceCaretForProbe(0, spelling.Start + 2);
                await Settle();
                menu = await RightClickAtCaret(shell, top);
                var inProject = DismissEntry(menu, "Dans tout le projet");
                if (inProject != null) inProject.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if (menu != null) menu.Close();
                await Settle();
                var wasIgnored = project.ProofIgnored.Contains("marabout");
                composed.Undo();
                await Settle();
                Check(inProject != null && wasIgnored && !project.ProofIgnored.Contains("marabout") && shell.LastHistoryNoticeForProbe == "Annulé : Mot ignoré dans le projet",
                    "« Ignorer … dans ce projet » se défait de même");

                var here = shell.Editor.DismissChoicesForProbe(spelling).FirstOrDefault(delegate(DismissChoice c) { return c.Label == "Ici seulement"; });
                depth = composed.UndoDepthForProbe;
                if (here != null) here.Run();
                await Settle();
                var pushed = composed.UndoDepthForProbe == depth + 1;
                composed.Undo();
                await Settle();
                Check(here != null && pushed && shell.LastHistoryNoticeForProbe == "Annulé : Signalement ignoré", "« Ignorer » (ici seulement) aussi (« " + shell.LastHistoryNoticeForProbe + " »)");
                composed.SetFindings(null);
                composed.SuggestionProvider = providerBefore;

                // ================================================== Ctrl+Z dit ce qu'il rend
                notices = composed.HistoryNoticesForProbe;
                composed.PlaceCaretForProbe(0, 0);
                composed.TypeText("Hier, ");
                await Settle();
                composed.Undo();
                await Settle();
                Check(PivotEdit.FlatText(text.Document.Paragraphs[0]) == first && composed.HistoryNoticesForProbe == notices, "défaire une frappe ne notifie rien : c'est le texte qu'on a sous les yeux");
                composed.SelectRange(0, 4, 11);
                composed.ToggleBold();
                await Settle();
                composed.Undo();
                await Settle();
                Check(composed.HistoryNoticesForProbe == notices + 1 && shell.LastHistoryNoticeForProbe == "Annulé : Mise en forme du texte", "défaire un gras le dit (« " + shell.LastHistoryNoticeForProbe + " »)");
                composed.Redo();
                await Settle();
                Check(shell.LastHistoryNoticeForProbe == "Rétabli : Mise en forme du texte", "…le refaire aussi (« " + shell.LastHistoryNoticeForProbe + " »)");
                composed.Undo();
                await Settle();
                Check(UndoNature.Of(new History.DeleteToTrashAction(project.Category(Project.KeyTrash), text)) == "Suppression (mise à la corbeille)"
                    && UndoNature.Of(new History.RenameItemAction(text, "Autre titre")) == "Renommage"
                    && UndoNature.Of(new History.CompositeAction(new History.IUndoableAction[] { new History.PinItemAction(text), new History.PinItemAction(text) })) == "Épingle (2 éléments)",
                    "l'historique du projet se nomme aussi : suppression, renommage, lot");

                // ================================================== l'italique se retire d'une sélection à ligne vide
                composed.SelectRange(1, 0, 5);
                Func<int, bool?> italicOf = delegate(int p) { var runs = text.Document.Paragraphs[p].Runs; return runs.Count == 0 ? null : runs[0].Italic; };
                composed.SetSelectionForProbe(1, 0, 3, PivotEdit.FlatLength(text.Document.Paragraphs[3]));
                await Settle();
                composed.ToggleItalic();
                await Settle();
                var set = italicOf(1) == true && italicOf(3) == true;
                composed.SetSelectionForProbe(1, 0, 3, PivotEdit.FlatLength(text.Document.Paragraphs[3]));
                composed.ToggleItalic();
                await Settle();
                Check(set && italicOf(1) != true && italicOf(3) != true, "italique sur trois paragraphes dont un vide, puis italique de nouveau : il saute (avant, la ligne vide l'en empêchait)");
                composed.SetSelectionForProbe(3, 0, 3, PivotEdit.FlatLength(text.Document.Paragraphs[3]));
                composed.ToggleItalic();
                composed.SetSelectionForProbe(3, 0, 3, PivotEdit.FlatLength(text.Document.Paragraphs[3]));
                composed.ToggleItalic();
                await Settle();
                Check(italicOf(3) != true, "…et sur un seul paragraphe, comme toujours");

                // ================================================== les marques d'impression, sur la ligne
                composed.ClearSelectionForProbe();
                composed.SetFormattingMarks(true);
                await Settle();
                Shot(composed, "relecture-marques.png");
                composed.SetFormattingMarks(false);

                // ================================================== un long écrit : la vue
                var big = new StringBuilder();
                for (var p = 0; p < 400; p++) big.Append(HugeText(160 + (p * 37) % 300)).Append('\n');
                var heavy = new BinderItem { Kind = ItemKind.Text, Title = "Long chapitre (relecture)", Document = TextDocument.FromPlainText(big.ToString().TrimEnd('\n')) };
                heavy.Parent = writings;
                writings.Children.Add(heavy);
                added.Add(heavy);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(heavy.Id);
                for (var i = 0; i < 8; i++) await Settle();

                // — Supprimer une annotation loin du curseur : la vue ne bouge pas.
                composed.SelectRange(300, 5, 30);
                var remark = new Annotation { Text = "À revoir" };
                if (composed.AnnotateSelection(remark.Id)) heavy.Document.Annotations.Add(remark);
                shell.Editor.RebuildAnnotationsPanel();
                await Settle();
                composed.PlaceCaretForProbe(2, 4);
                await Settle();
                var topY = composed.Offset.Y;
                composed.SelectRange(300, 5, 5);
                await Settle();
                var farY = composed.Offset.Y;
                composed.PlaceCaretForProbe(2, 4);
                await Settle();
                composed.Offset = new Vector(0, farY);
                await Settle();
                shell.Editor.DeleteAnnotationForProbe(remark);
                for (var i = 0; i < 4; i++) await Settle();
                Check(farY > topY + 2000 && heavy.Document.Annotations.Count == 0 && Math.Abs(composed.Offset.Y - farY) < 2,
                    "supprimer une annotation loin du curseur : la page ne saute plus au curseur (vue à " + Math.Round(composed.Offset.Y) + " px, le curseur à " + Math.Round(topY) + ")");
                notices = composed.HistoryNoticesForProbe;
                composed.Undo();
                await Settle();
                Check(heavy.Document.Annotations.Count == 1 && shell.LastHistoryNoticeForProbe == "Annulé : Annotation" && composed.HistoryNoticesForProbe == notices + 1, "Ctrl+Z la rend, et le dit (« " + shell.LastHistoryNoticeForProbe + " »)");

                // — Défaire un changement de texte hors de l'écran : la vue y revient.
                composed.PlaceCaretForProbe(2, 4);
                await Settle();
                var word = PivotEdit.FlatText(heavy.Document.Paragraphs[350]).Substring(0, 5);
                composed.ReplaceAll(new List<PivotSearch.Match> { new PivotSearch.Match { ParagraphIndex = 350, Start = 0, Length = 5 } }, "REMPLACÉ");
                await Settle();
                composed.Offset = new Vector(0, topY);
                await Settle();
                notices = composed.HistoryNoticesForProbe;
                composed.Undo();
                for (var i = 0; i < 3; i++) await Settle();
                Check(PivotEdit.FlatText(heavy.Document.Paragraphs[350]).StartsWith(word, StringComparison.Ordinal) && composed.Offset.Y > farY && composed.HistoryNoticesForProbe == notices,
                    "défaire un remplacement fait 350 paragraphes plus bas : la vue descend au passage rendu (" + Math.Round(composed.Offset.Y) + " px), sans notification — c'est du texte");

                // ================================================== la fenêtre comparative
                var result = Marabook.Correction.DialoguePass.Run(TextDocument.FromPlainText("- Bonjour, dit-elle.\n- Bonsoir."), new Marabook.Correction.TypographyOptions());
                var compare = TypographyCompareWindow.BuildForProbe(shell, result, "Sonde", "Dialogues");
                var buttons = compare.GetLogicalDescendants().OfType<Button>().Where(delegate(Button b) { return "typo-apply".Equals(b.Tag) || "typo-cancel".Equals(b.Tag); }).ToList();
                var panel = buttons.Count == 2 ? buttons[0].Parent as Panel : null;
                Check(panel != null && "typo-cancel".Equals(panel.Children[0].Tag) && "typo-apply".Equals(panel.Children[panel.Children.Count - 1].Tag) && buttons.First(delegate(Button b) { return "typo-apply".Equals(b.Tag); }).IsDefault,
                    "fenêtre comparative : « Annuler » à gauche, « Appliquer » à droite, en bouton principal");
                compare.Close();
            }
            finally
            {
                AppSettings.ReadAloudInMenu = readAloudBefore;
                AppSettings.ShowAnnotations = annotationsBefore;
                composed.SynonymLookup = synonymsBefore;
                composed.SuggestionProvider = providerBefore;
                composed.SetFormattingMarks(false);
                project.IgnoredRules.Clear();
                project.IgnoredRules.AddRange(rulesBefore);
                project.ProofIgnored.Clear();
                project.ProofIgnored.AddRange(ignoredBefore);
                var open = Ui.OpenMenuForProbe;
                if (open != null && open.IsOpen) open.Close();
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
