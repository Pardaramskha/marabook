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
    /// <summary>La sonde des RETOUCHES du 01/12/2026 (2.0.0, Rémi) : ce qu'on crée par clic droit naît à
    /// l'endroit du clic, les suggestions d'orthographe rangées, les natures de synonymes qui s'ouvrent,
    /// la frappe après une insécable, la liste des ignorés, le bandeau du livre au-dessus des onglets, le
    /// reflet des chapitres terminés. MARABOOK_PROBE_ONLY=retouches la joue seule.</summary>
    public static partial class Probes
    {
        private static string ShownSpaces(string text)
        {
            return text.Replace(' ', '°').Replace(' ', '^');
        }

        private static int NoBreakCount(string text)
        {
            var n = 0;
            foreach (var c in text) if (c == ' ' || c == ' ') n++;
            return n;
        }

        private static List<string> ButtonTexts(Control host)
        {
            var texts = new List<string>();
            if (host == null) return texts;
            foreach (var button in host.GetVisualDescendants().OfType<Button>())
            {
                if (!button.IsEffectivelyVisible) continue;
                var label = button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault();
                texts.Add(label == null ? "" : label.Text ?? "");
            }
            return texts;
        }

        private static async Task ProbeRetouches(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- les retouches du 01/12 (2.0.0)");
            var added = new List<BinderItem>();
            var composed = shell.Editor.Composed;
            var liveBefore = composed.LiveTypography;
            var synonymsBefore = composed.SynonymLookup;
            var rulesBefore = new List<string>(project.IgnoredRules);
            var ignoredBefore = new List<string>(project.ProofIgnored);
            var skinBefore = AppSettings.Skin;
            var darkBefore = AppSettings.DarkTheme;
            var accentBefore = AppSettings.AccentColor;
            try
            {
                shell.HideVeilForProbe();
                var writings = project.Category(Project.KeyWritings);
                var top = TopLevel.GetTopLevel(shell);

                // ================================================== le clic droit crée À L'ENDROIT du clic
                var folder = new BinderItem { Kind = ItemKind.Folder, Title = "Dossier (sonde des retouches)" };
                for (var i = 1; i <= 3; i++)
                {
                    var chapter = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre " + i, Document = TextDocument.FromPlainText("Texte " + i + ".") };
                    chapter.Parent = folder;
                    folder.Children.Add(chapter);
                }
                folder.Parent = writings;
                writings.Children.Add(folder);
                added.Add(folder);
                shell.Binder.ExpandForProbe(folder.Id);
                for (var i = 0; i < 4; i++) await Settle();
                var second = folder.Children[1];
                var rowTop = shell.Binder.RowTopForProbe(second.Id);
                Check(!double.IsNaN(rowTop) && rowTop > 0, "le dossier de la sonde est déplié dans la Pile (ligne du chapitre 2 à " + Math.Round(rowTop) + " px)");
                shell.Binder.MarkSpotForProbe(folder.Id, rowTop - 0.5);
                Check(shell.Binder.SpotIndexForProbe(folder.Id) == 1, "un clic droit sur l'interligne entre les chapitres 1 et 2 vise la place 2 du dossier (" + shell.Binder.SpotIndexForProbe(folder.Id) + ")");
                InputDialog.AnswerForProbe = delegate(string title) { return title == "Nouvel écrit" ? "Entre 1 et 2" : "Dossier entre 2 et 3"; };
                var create = MenuEntry(shell.Binder.NodeMenuForProbe(folder.Id), delegate(string t) { return t == "Nouvel écrit"; });
                if (create != null) create.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                for (var i = 0; i < 5; i++) await Settle();
                Check(folder.Children.Count == 4 && folder.Children[1].Title == "Entre 1 et 2" && folder.Children[0].Title == "Chapitre 1" && folder.Children[2].Title == "Chapitre 2",
                    "« Nouvel écrit » : l'écrit naît entre les chapitres 1 et 2 (" + string.Join(" · ", folder.Children.Select(delegate(BinderItem c) { return c.Title; }).ToArray()) + ")");

                // — Depuis la ligne d'un écrit : ce qu'on crée le suit.
                var onText = shell.Binder.NodeMenuForProbe(second.Id);
                var newFolder = MenuEntry(onText, delegate(string t) { return t == "Nouveau dossier"; });
                Check(MenuEntry(onText, delegate(string t) { return t == "Nouvel écrit"; }) != null && newFolder != null, "le clic droit sur un écrit propose « Nouvel écrit » et « Nouveau dossier »");
                if (newFolder != null) newFolder.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                for (var i = 0; i < 5; i++) await Settle();
                var afterSecond = folder.Children.IndexOf(second) + 1;
                Check(folder.Children.Count == 5 && afterSecond < folder.Children.Count && folder.Children[afterSecond].Title == "Dossier entre 2 et 3" && folder.Children[afterSecond].Kind == ItemKind.Folder,
                    "…et le dossier naît juste après lui (" + string.Join(" · ", folder.Children.Select(delegate(BinderItem c) { return c.Title; }).ToArray()) + ")");

                // — Sur la ligne du conteneur lui-même, ou depuis une tuile : en queue, comme avant.
                shell.Binder.MarkSpotForProbe(folder.Id, 100000);
                Check(shell.Binder.SpotIndexForProbe(folder.Id) == -1, "un clic sous le dernier enfant : en queue");
                var tileMenu = shell.Binder.BuildContextMenu(folder, true);
                shell.Binder.MarkSpotForProbe(folder.Id, rowTop - 0.5);
                var fromTile = MenuEntry(tileMenu, delegate(string t) { return t == "Nouvel écrit"; });
                InputDialog.AnswerForProbe = delegate(string title) { return "Depuis une tuile"; };
                if (fromTile != null) fromTile.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                for (var i = 0; i < 5; i++) await Settle();
                Check(folder.Children[folder.Children.Count - 1].Title == "Depuis une tuile", "le menu d'une tuile n'a pas d'endroit : l'écrit naît en queue");
                InputDialog.AnswerForProbe = null;

                // — Un vrai clic droit dans la Pile ne casse rien.
                var point = shell.Binder.TreePointForProbe(70, shell.Binder.RowTopForProbe(second.Id) + 4, top);
                if (point != null) { await ProbeClick(top, point.Value, MouseButton.Right); await Settle(); }
                var treeMenu = shell.Binder.NodeMenuForProbe(second.Id);
                Check(treeMenu != null, "un vrai clic droit sur la ligne d'un écrit ouvre son menu");
                if (treeMenu != null && treeMenu.IsOpen) treeMenu.Close();
                await Settle();

                // ================================================== l'écrit de la sonde
                var text = new BinderItem
                {
                    Kind = ItemKind.Text,
                    Title = "Retouches (sonde)",
                    Document = TextDocument.FromPlainText("Elle était consiente du danger.\nCa va bien.\n\n\n\n")
                };
                text.Parent = writings;
                writings.Children.Add(text);
                added.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                for (var i = 0; i < 5; i++) await Settle();
                Check(shell.VisibleView == "editor" && composed.HasItem, "l'écrit de la sonde est ouvert");

                // ================================================== les suggestions d'orthographe, rangées
                var provider = composed.SuggestionProvider;
                if (Correction.SpellDictionary.Default != null && provider != null)
                {
                    var mid = provider(new Correction.Finding { ParagraphIndex = 0, Start = 11, Length = 9, Word = "consiente", RuleId = "spelling", CheckerId = "spelling", Suggests = Correction.SuggestionSource.Spelling });
                    Check(mid.Contains("consciente") && !mid.Any(delegate(string s) { return s.Length > 0 && char.IsUpper(s[0]); }),
                        "« consiente » au cœur d'une phrase : « consciente », et aucune proposition à majuscule (" + string.Join(", ", mid.ToArray()) + ")");
                    var ca = provider(new Correction.Finding { ParagraphIndex = 1, Start = 0, Length = 2, Word = "Ca", RuleId = "spelling", CheckerId = "spelling", Suggests = Correction.SuggestionSource.Spelling });
                    Check(ca.Count > 0 && ca[0] == "Ça" && !ca.Any(delegate(string s) { return Correction.SuggestionOrder.IsAllCaps(s); }),
                        "« Ca » : « Ça » en tête, et aucun mot tout en capitales (" + string.Join(", ", ca.ToArray()) + ")");
                }
                else Console.WriteLine("   (dictionnaire absent : suggestions sautées)");

                // ================================================== les natures de synonymes s'ouvrent
                composed.SynonymLookup = delegate(string word)
                {
                    var answer = new Correction.Grammalecte.SynonymAnswer { Words = new List<string> { "péril", "risque", "menaçant", "périlleux" } };
                    answer.Groups.Add(new Correction.Grammalecte.SynonymGroup { Pos = "Nom", Words = new List<string> { "péril", "risque" } });
                    answer.Groups.Add(new Correction.Grammalecte.SynonymGroup { Pos = "Adjectif", Words = new List<string> { "menaçant", "périlleux" } });
                    return answer;
                };
                var first = PivotEdit.FlatText(text.Document.Paragraphs[0]);
                composed.PlaceCaretForProbe(0, first.IndexOf("danger", StringComparison.Ordinal) + 2);
                await Settle();
                var menu = await RightClickAtCaret(shell, top);
                var synonyms = MenuEntry(menu, delegate(string t) { return t == "Synonymes de « danger »"; });
                if (synonyms != null) { synonyms.IsSubMenuOpen = true; await Settle(); }
                var natures = synonyms == null ? new List<MenuItem>() : synonyms.Items.OfType<MenuItem>().ToList();
                Check(natures.Count == 2, "« danger » : deux natures dans le sous-menu des synonymes");
                if (natures.Count == 2)
                {
                    natures[0].IsSubMenuOpen = true; // le survol d'une nature
                    await Settle();
                    await Settle();
                    Check(synonyms.Items.Count == 2 && ReferenceEquals(synonyms.Items[0], natures[0]) && natures[0].Items.Count == 2,
                        "ouvrir une nature ne rebâtit plus la liste : la nature survolée reste en place, avec ses deux mots");
                    Check(natures[0].IsSubMenuOpen, "…et son sous-menu est ouvert");
                    natures[1].IsSubMenuOpen = true;
                    await Settle();
                    Check(ReferenceEquals(synonyms.Items[1], natures[1]) && natures[1].Items.Count == 2, "…la seconde aussi");
                    var pick = natures[1].Items[0] as MenuItem;
                    if (pick != null) pick.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await Settle();
                    Check(PivotEdit.FlatText(text.Document.Paragraphs[0]).Contains("consiente du menaçant"), "choisir un mot d'une nature le pose dans le texte");
                    composed.Undo();
                    await Settle();
                }
                if (menu != null && menu.IsOpen) menu.Close();
                await Settle();
                composed.SynonymLookup = synonymsBefore;

                // ================================================== la liste des ignorés
                var editor = shell.Editor;
                // 2.2.0, lot 2 : le bouton a quitté le panneau pour le ruban, sous « Réglages de correction ».
                var corrButtons = editor.GetLogicalDescendants().OfType<Button>().ToList();
                var optionsAt = corrButtons.FindIndex(delegate(Button b) { return "corr-ribbon-settings".Equals(b.Tag); });
                var ignoredAt = corrButtons.FindIndex(delegate(Button b) { return "corr-ignored".Equals(b.Tag); });
                Check(optionsAt >= 0 && ignoredAt >= 0 && ReferenceEquals(corrButtons[optionsAt].Parent, corrButtons[ignoredAt].Parent),
                    "ruban Correction : « Écartés » sous « Réglages de correction »");
                // 2.2.0, lot 5 : la « Liste des ignorés » est devenue l'onglet « Écartés » de la page Correction.
                var page = shell.CorrectionPageForProbe;
                Func<List<DismissedEntry>> dismissedNow = delegate { return page.Dismissed(project); };
                var before = dismissedNow().Count;
                var hereFinding = new Correction.Finding { ParagraphIndex = 0, Start = 11, Length = 9, Word = "consiente", RuleId = "spelling", CheckerId = "spelling", Message = "« consiente » est inconnu du dictionnaire" };
                editor.IgnoreHereForProbe(hereFinding);
                editor.IgnoreInItemForProbe(new Correction.Finding { ParagraphIndex = 0, Start = 24, Length = 6, Word = "danger", RuleId = "repetition", CheckerId = "style" });
                editor.IgnoreInProjectForProbe(new Correction.Finding { ParagraphIndex = 1, Start = 0, Length = 2, Word = "Ca", RuleId = "spelling", CheckerId = "spelling" });
                editor.IgnoreRuleForProbe(new Correction.Finding { ParagraphIndex = 1, Start = 0, Length = 2, RuleId = "sonde_retouches", CheckerId = "grammar", Message = "Une règle de la sonde." });
                await Settle();
                var entries = dismissedNow();
                Func<string, int> inScope = delegate(string scope) { return entries.Count(delegate(DismissedEntry e) { return e.Scope == scope; }); };
                Check(entries.Count == before + 4 && inScope(DismissedEntry.ScopeHere) == 1 && inScope(DismissedEntry.ScopeItem) == 1 && inScope(DismissedEntry.ScopeProject) >= 2,
                    "quatre gestes « ignorer » : un ici, un dans l'écrit, un mot et une règle dans le projet (" + entries.Count + " lignes)");
                Check(entries.Any(delegate(DismissedEntry e) { return e.Scope == DismissedEntry.ScopeHere && e.Label.Contains("consiente") && e.Label.Contains("paragraphe 1"); })
                    && entries.Any(delegate(DismissedEntry e) { return e.Scope == DismissedEntry.ScopeProject && e.Label.Contains("sonde_retouches"); }),
                    "…chaque ligne dit ce qu'elle tait (le mot et son paragraphe, la règle)");
                Check(text.ProofHere.Count == 1 && text.ProofHere[0].Word == "consiente" && text.ProofHere[0].ParagraphIn(text.Document) == 0,
                    "l'« ignoré ici » est ENREGISTRÉ dans l'écrit, ancré au texte de son paragraphe");
                shell.ShowCorrection(CorrectionPage.TabDismissed);
                for (var i = 0; i < 4; i++) await Settle();
                Check(page.IsVisible && page.DismissedRowsForProbe == entries.Count && page.GetVisualDescendants().OfType<TextBlock>().Count(delegate(TextBlock t) { return "dismissed-scope".Equals(t.Tag); }) >= 3,
                    "la page Correction, onglet « Écartés », montre ces lignes, rangées par portée (" + page.DismissedRowsForProbe + ")");
                Shot(shell, "retouches-ignores.png");
                Check(page.RestoreFirstForProbe(), "« Remettre » sur la première ligne (écarté dans un passage)");
                await Settle();
                Check(page.DismissedRowsForProbe == entries.Count - 1 && text.ProofHere.Count == 0 && dismissedNow().All(delegate(DismissedEntry e) { return e.Scope != DismissedEntry.ScopeHere; }),
                    "…la ligne s'en va, le signalement n'est plus ignoré ici");
                foreach (var entry in dismissedNow())
                    if (entry.Label.Contains("« danger »") || entry.Label.Contains("« Ca »") || entry.Label.Contains("sonde_retouches")) entry.Restore();
                await Settle();
                Check(!text.ProofIgnored.Contains("danger") && !project.ProofIgnored.Contains("Ca") && !project.IgnoredRules.Contains("sonde_retouches") && dismissedNow().Count == before,
                    "réactiver le mot de l'écrit, le mot et la règle du projet : les trois listes les ont rendus");
                shell.Binder.SelectItem(text.Id); // retour à l'écrit, pour la suite
                await Settle();

                // ================================================== la frappe après une insécable
                composed.LiveTypography = new Marabook.Correction.TypographyOptions { Spaces = false };
                composed.PlaceCaretForProbe(2, 0);
                foreach (var c in "Il a dit : \"Bonjour toi\" et") composed.TypeText(c.ToString());
                var third = PivotEdit.FlatText(text.Document.Paragraphs[2]);
                var at = third.IndexOf("Bonjour", StringComparison.Ordinal);
                var spaces = NoBreakCount(third);
                composed.SetSelectionForProbe(2, at, 2, at + 7);
                composed.BackspaceForProbe();
                foreach (var c in "Salut vous") composed.TypeText(c.ToString());
                third = PivotEdit.FlatText(text.Document.Paragraphs[2]);
                Check(spaces == 3 && NoBreakCount(third) == 3 && third.Contains("Salut vous toi"), "un mot effacé après une insécable puis retapé : aucune insécable de plus [" + ShownSpaces(third) + "]");
                // — LE CAS DE RÉMI : le mot ET l'insécable qui le suit effacés d'un coup, le curseur collé au « » ».
                at = third.IndexOf("Salut vous toi", StringComparison.Ordinal);
                composed.SetSelectionForProbe(2, at, 2, at + "Salut vous toi".Length + 1);
                composed.BackspaceForProbe();
                var stuck = PivotEdit.FlatText(text.Document.Paragraphs[2]);
                foreach (var c in "Viens") composed.TypeText(c.ToString());
                third = PivotEdit.FlatText(text.Document.Paragraphs[2]);
                Check(stuck.Contains("« »") && third.Contains("« Viens »") && NoBreakCount(third) == 3,
                    "le curseur collé au guillemet fermant [" + ShownSpaces(stuck) + "] : « Viens » se tape d'un bloc, l'insécable revient devant le guillemet [" + ShownSpaces(third) + "]");
                composed.TypeText("!");
                third = PivotEdit.FlatText(text.Document.Paragraphs[2]);
                Check(third.Contains("« Viens ! »"), "…et le curseur est resté derrière le mot : le « ! » tapé ensuite le suit [" + ShownSpaces(third) + "]");
                composed.PlaceCaretForProbe(3, 0);
                foreach (var c in "Quoi !") composed.TypeText(c.ToString());
                composed.BackspaceForProbe();
                foreach (var c in "abc def") composed.TypeText(c.ToString());
                var fourth = PivotEdit.FlatText(text.Document.Paragraphs[3]);
                Check(NoBreakCount(fourth) <= 1, "un signe précédé d'une insécable effacé, puis du texte tapé : aucune insécable de plus [" + ShownSpaces(fourth) + "]");
                composed.PlaceCaretForProbe(4, 0);
                foreach (var c in "- Bonjour") composed.TypeText(c.ToString());
                for (var i = 0; i < 7; i++) composed.BackspaceForProbe();
                foreach (var c in "Salut toi") composed.TypeText(c.ToString());
                var fifth = PivotEdit.FlatText(text.Document.Paragraphs[4]);
                Check(NoBreakCount(fifth) == 1 && fifth.EndsWith("Salut toi", StringComparison.Ordinal), "une réplique effacée après son tiret, puis retapée : une seule insécable [" + ShownSpaces(fifth) + "]");
                composed.LiveTypography = liveBefore;

                // ================================================== le bandeau du livre, au-dessus des onglets
                var book = project.AllItems().FirstOrDefault(delegate(BinderItem item) { return item.Kind == ItemKind.Book && item.RootCategory().CategoryKey != Project.KeyTrash; });
                if (book == null) Check(false, "un livre dans le projet d'exemple");
                else
                {
                    shell.Binder.SelectItem(book.Id);
                    for (var i = 0; i < 5; i++) await Settle();
                    var bookView = shell.BookViewForProbe;
                    double bannerTop = double.NaN;
                    var expected = new Dictionary<string, string[]>
                    {
                        { "Édition", new string[0] },
                        { "Gabarits & Format", new[] { "Importer…", "Nouveau gabarit…" } },
                        { "Styles", new string[0] },
                        { "Statistiques", new string[0] },
                        { "Publication", new[] { "Créer un EPUB…", "Publier…" } },
                        { "Textes", null }
                    };
                    foreach (var pair in expected)
                    {
                        if (!bookView.SelectTabForTutorial(pair.Key)) { Check(false, "l'onglet « " + pair.Key + " » se choisit"); continue; }
                        for (var i = 0; i < 4; i++) await Settle();
                        var banner = bookView.BannerForProbe;
                        var tabs = bookView.TabsForProbe;
                        var bannerAt = banner == null ? null : banner.TranslatePoint(new Point(0, 0), bookView);
                        var tabsAt = tabs.TranslatePoint(new Point(0, 0), bookView);
                        var actions = banner == null ? new List<string>() : ButtonTexts(banner.Actions);
                        var inside = tabs.GetVisualDescendants().OfType<ViewBanner>().Count(delegate(ViewBanner b) { return b.IsEffectivelyVisible; });
                        var steady = bannerAt != null && (double.IsNaN(bannerTop) || Math.Abs(bannerAt.Value.Y - bannerTop) < 0.5);
                        if (bannerAt != null && double.IsNaN(bannerTop)) bannerTop = bannerAt.Value.Y;
                        Check(banner != null && banner.Title == book.Title && bannerAt != null && tabsAt != null && bannerAt.Value.Y + banner.Bounds.Height <= tabsAt.Value.Y + 0.5 && inside == 0 && steady,
                            "onglet « " + pair.Key + " » : le bandeau « " + book.Title + " » est en haut, au-dessus des onglets, et nulle part dans l'onglet");
                        if (pair.Value != null)
                            Check(actions.Count == pair.Value.Length && pair.Value.All(delegate(string label) { return actions.Contains(label); }),
                                "…ses actions : " + (pair.Value.Length == 0 ? "aucune" : string.Join(", ", pair.Value)) + " (" + (actions.Count == 0 ? "aucune" : string.Join(", ", actions.ToArray())) + ")");
                        else
                            Check(actions.Count >= 1, "…ses actions : celles du tableau des textes, inchangées (" + string.Join(", ", actions.ToArray()) + ")");
                        Shot(bookView, "retouches-livre-" + pair.Key.Replace(" & ", "-").Replace("É", "E").ToLowerInvariant() + ".png");
                    }
                }

                // ================================================== le reflet des chapitres terminés
                AppSettings.Skin = Skins.MuseumFire;
                AppSettings.AccentColor = null;
                AppSettings.DarkTheme = Skins.DarkByDefault(Skins.MuseumFire);
                shell.ApplyAppearanceForProbe();
                for (var i = 0; i < 4; i++) await Settle();
                var bar = new BookProgressBar { Width = 260 };
                bar.ShowRatio("Objectif : 8 / 10 chapitres — 3 terminés", 0.8, 0.3);
                var meterHost = new Window { Width = 320, Height = 90, Background = Chrome.RaisedBg, Content = new Border { Padding = new Thickness(20), Child = bar } };
                meterHost.Show(shell);
                for (var i = 0; i < 3; i++) await Settle();
                var done = bar.DoneBarForProbe;
                Check(done != null && done.BoxShadow.Count == 2 && done.Bounds.Width > 40, "la part « terminés » a du relief : un liseré clair et une ombre portée (" + Math.Round(done.Bounds.Width) + " px)");
                Check(bar.ShineRunsForProbe && !bar.ShineForProbe.IsVisible, "son reflet attend son tour, minuteur armé");
                Shot(bar, "retouches-barre-repos.png");
                bar.PlaceShineForProbe(0.5);
                // Relevé AVANT de rendre la main (26/12) : sur une machine lente, le minuteur du reflet battait
                // pendant l'attente et le ramenait à son départ (−42 px sur le Mac Intel de GitHub).
                var shineShown = bar.ShineForProbe.IsVisible;
                var shineX = bar.ShineXForProbe;
                await Settle();
                Check(shineShown && shineX > 0 && shineX < done.Bounds.Width, "à mi-course, le reflet est au milieu de la part terminée (" + Math.Round(shineX) + " px)");
                Shot(bar, "retouches-barre-reflet.png");
                bar.PlaceShineForProbe(0);
                Check(bar.ShineXForProbe < 0, "il entre par le bord gauche, hors de vue");
                meterHost.Close();
                await Settle();
                Check(!bar.ShineRunsForProbe, "la barre retirée de l'écran, son minuteur s'arrête");
            }
            finally
            {
                InputDialog.AnswerForProbe = null;
                composed.LiveTypography = liveBefore;
                composed.SynonymLookup = synonymsBefore;
                project.IgnoredRules.Clear();
                project.IgnoredRules.AddRange(rulesBefore);
                project.ProofIgnored.Clear();
                project.ProofIgnored.AddRange(ignoredBefore);
                if (AppSettings.Skin != skinBefore || AppSettings.DarkTheme != darkBefore)
                {
                    AppSettings.Skin = skinBefore;
                    AppSettings.DarkTheme = darkBefore;
                    AppSettings.AccentColor = accentBefore;
                    shell.ApplyAppearanceForProbe();
                }
                var open = Ui.OpenMenuForProbe;
                if (open != null && open.IsOpen) open.Close();
                foreach (var item in added) if (item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
