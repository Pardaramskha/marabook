using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « correction-livre » (2.2.0, lot 5) : la page Correction sur tout le livre — l'analyse
    /// en fond et son cache, les noms inconnus enseignés d'un coup, le voisin corrigé dans tout le livre et
    /// l'annulation, « à corriger », un passage ouvert dans son écrit, l'annulation de l'analyse.
    /// MARABOOK_LIVRE_GRAND=1 : la mesure sur 40 écrits et 150 000 mots, Grammalecte compris (hors des 30 s).</summary>
    public static partial class Probes
    {
        private static readonly string[] BookSentences =
        {
            "Almérine referma la grille et compta les lampes du quai.",
            "Le vieux Tassegrain n'en savait rien, et le vent tournait déjà.",
            "On conduisit Orvelin jusqu'à la Capitainerie, sous la pluie.",
            "Un vent glaumeux montait du port vers les entrepôts.",
            "La barque attendait, amarrée au ponton de bois gris.",
            "Personne ne parla pendant que la marée descendait.",
            "Orvelin salua Almérine d'un signe, puis repartit vers la digue.",
            "Les mouettes tournaient au-dessus des toits d'ardoise."
        };

        // Le grand livre : des phrases toutes différentes, tirées de quatre listes (160 000 combinaisons).
        private static readonly string[] BookSubjects = { "Almérine", "Orvelin", "Le vieux Tassegrain", "La passeuse", "Un marin", "Le gardien du phare", "La boulangère", "Un enfant", "Le notaire", "Une voisine",
            "Le vent glaumeux", "La marée", "Un chien roux", "Le facteur", "La pluie", "Un pêcheur", "La veuve", "Le forgeron", "Une mouette", "Le médecin" };
        private static readonly string[] BookVerbs = { "traversa", "regarda longtemps", "quitta sans bruit", "retrouva", "contourna", "longea", "évita de justesse", "reconnut", "oublia", "chercha partout",
            "montra du doigt", "désigna", "aperçut", "rejoignit", "dépassa", "observa", "abandonna", "atteignit", "délaissa", "surveilla" };
        private static readonly string[] BookObjects = { "la grille du jardin", "le quai désert", "les entrepôts du port", "la Capitainerie", "le ponton de bois gris", "la digue", "le marché couvert", "la vieille écluse",
            "le chemin des douaniers", "la place de l'église", "le pont de pierre", "la maison du passeur", "les barques amarrées", "le hangar aux filets", "la ruelle des tanneurs", "le lavoir", "la jetée",
            "le cimetière marin", "la halle aux grains", "le moulin" };
        private static readonly string[] BookTails = { "avant la nuit", "sous la pluie", "sans dire un mot", "en comptant les lampes", "pendant que la marée descendait", "avec une lenteur prudente",
            "comme chaque matin", "malgré le froid", "au son des cloches", "en retenant son souffle", "dès les premières lueurs", "à la surprise générale", "sans se retourner", "tandis que le vent tournait",
            "pour la dernière fois", "contre toute attente", "d'un pas tranquille", "en fredonnant un vieil air", "au milieu des mouettes", "après un long silence" };

        private static string BookSentence(ref uint seed)
        {
            seed = seed * 1664525u + 1013904223u;
            var a = (int)((seed >> 8) % 20);
            seed = seed * 1664525u + 1013904223u;
            var b = (int)((seed >> 8) % 20);
            seed = seed * 1664525u + 1013904223u;
            var c = (int)((seed >> 8) % 20);
            seed = seed * 1664525u + 1013904223u;
            var d = (int)((seed >> 8) % 20);
            return BookSubjects[a] + " " + BookVerbs[b] + " " + BookObjects[c] + " " + BookTails[d] + ".";
        }

        private static BinderItem BookProbeText(int index, int sentences, bool varied)
        {
            var lines = new List<string>();
            var line = new System.Text.StringBuilder();
            var seed = (uint)(index * 7919 + 17);
            for (var i = 0; i < sentences; i++)
            {
                line.Append(varied ? BookSentence(ref seed) : BookSentences[(i + index) % BookSentences.Length]).Append(' ');
                if (i % 6 == 5) { lines.Add(line.ToString().TrimEnd()); line.Clear(); }
            }
            if (line.Length > 0) lines.Add(line.ToString().TrimEnd());
            // La cohérence (lot 6) : dix écrits écrivent une fois « la capitainerie », le livre dit « la Capitainerie ».
            if (index < 10) lines.Add("Il repassa devant la capitainerie avant la nuit.");
            if (index == 0)
            {
                lines.Add("La lettre portait le nom d'Almerine, et Almerine ne répondit pas.");
                lines.Add("Elle hocha de la tête devant la maisno vide.");
                lines.Add("Les enfants jouait dans la cour de l'école.");
            }
            return SceneText("Écrit du livre " + (index + 1) + " (sonde)", lines.ToArray());
        }

        private static TextParagraph ProbeLine(string text)
        {
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = text });
            return paragraph;
        }

        private static async Task<bool> BookSettled(CorrectionPage page, int timeout)
        {
            await ProbeUntil(delegate { return !page.RunningForProbe && page.AlertsForProbe != null; }, timeout);
            await Settle();
            return !page.RunningForProbe && page.AlertsForProbe != null;
        }

        private static async Task ProbeCorrectionLivre(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- page Correction : tout le livre — analyse, noms inconnus, écartés (2.2.0, lot 5)");
            var editor = shell.Editor;
            var composed = shell.Composed;
            var page = shell.CorrectionPageForProbe;
            var big = Environment.GetEnvironmentVariable("MARABOOK_LIVRE_GRAND") == "1";
            var writings = project.Category(Project.KeyWritings);
            var appBefore = AppSettings.AppCorrection;
            var projectProfile = project.ProofProfile;
            var railBefore = AppSettings.RightPanel;
            var proofBefore = AppSettings.ProofEnabled;
            var scopeBefore = project.ActiveScopeId;
            var lexiconBefore = new List<LexiconEntry>(project.Lexicon);
            var bridgeBefore = editor.BookBridgeAllowed;
            var keptBefore = new List<string>(project.CoherenceKept);
            var added = new List<BinderItem>();
            BinderItem folder = null;
            try
            {
                project.ProofProfile = null;
                AppSettings.ProjectCorrection = null;
                var profile = big ? ProofProfile.Roman() : ProofProfile.SpellingOnly();
                profile.SetLevel(ProofFamily.Locutions, ProofLevel.Fault);
                profile.SetLevel(ProofFamily.Coherence, ProofLevel.Verify);
                AppSettings.AppCorrection = profile;
                AppSettings.ProofEnabled = true;
                editor.BookBridgeAllowed = big;
                // Le livre d'essai : un dossier à lui, pris pour projet actif — la page ne lit que lui.
                folder = new BinderItem { Kind = ItemKind.Folder, Title = "Livre d'essai (sonde)", Parent = writings };
                writings.Children.Add(folder);
                var count = big ? 40 : 12;
                var sentences = big ? 400 : 30; // 400 phrases ≈ 3 800 mots
                var words = 0;
                for (var i = 0; i < count; i++)
                {
                    var text = BookProbeText(i, sentences, big);
                    text.Parent = folder;
                    folder.Children.Add(text);
                    added.Add(text);
                    foreach (var paragraph in text.Document.Paragraphs) words += PivotEdit.FlatText(paragraph).Split(' ').Length;
                }
                project.ActiveScopeId = folder.Id;
                shell.Binder.Rebuild();
                editor.RefreshProofing();
                await Settle();

                // ---- la première analyse
                var watch = Stopwatch.StartNew();
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await Settle();
                Check(page.IsVisible && page.TabForProbe == CorrectionPage.TabFindings, "« Tout le livre » ouvre la page Correction sur ses Relevés");
                var done = await BookSettled(page, big ? 600000 : 25000);
                watch.Stop();
                Check(done && page.LastTextsForProbe == count, "la première analyse lit les " + count + " écrits (" + words + " mots, " + watch.ElapsedMilliseconds + " ms)");
                if (!done) return;
                {
                    var byChecker = new Dictionary<string, int>();
                    foreach (var alert in page.AlertsForProbe)
                    {
                        int n;
                        byChecker.TryGetValue(alert.Finding.CheckerId ?? "", out n);
                        byChecker[alert.Finding.CheckerId ?? ""] = n + 1;
                    }
                    Console.WriteLine("  [correction-livre] alertes par vérificateur : " + string.Join(", ", byChecker.Select(delegate(KeyValuePair<string, int> p) { return p.Key + " " + p.Value; }).ToArray()));
                    Console.WriteLine("  [correction-livre] chaîne de l'analyse : " + string.Join(", ", editor.BuildBookHost().Checkers.Select(delegate(IChecker c) { return c.Id; }).ToArray())
                        + " ; grammaire " + AppSettings.GrammarEnabled + ", pont " + editor.BookBridgeStateForProbe);
                    if (big) Check(byChecker.ContainsKey("grammar") || !System.IO.File.Exists(Marabook.Correction.Grammalecte.GrammalecteBridge.PythonPath),
                        "grand livre : Grammalecte a bien pris part à l'analyse");
                }
                var names = page.NamesForProbe;
                Func<string, UnknownName> named = delegate(string word) { return page.NamesForProbe.FirstOrDefault(delegate(UnknownName n) { return n.Word == word; }); };
                Check(named("Almérine") != null && named("Orvelin") != null && named("Tassegrain") != null && named("glaumeux") != null && named("Almerine") != null,
                    "les noms inconnus du livre : " + string.Join(", ", names.Select(delegate(UnknownName n) { return n.Word + " × " + n.Count; }).ToArray()));
                Check(names.Count > 0 && names[0].Count >= names[names.Count - 1].Count && page.NavCountForProbe(CorrectionPage.TabNames) == names.Count.ToString(), "classés par nombre, comptés dans la colonne");
                var almerine = named("Almerine");
                Check(almerine != null && almerine.Neighbour == "Almérine" && !page.IsCheckedForProbe(almerine) && page.IsCheckedForProbe(named("Almérine")),
                    "« Almerine » montre son voisin et n'est pas coché d'office ; « Almérine » l'est");
                var findings = page.FindingsForProbe;
                Check(findings.Any(delegate(BookAlert a) { return a.Finding.RuleId == "locution-la-tete"; }) && findings.Any(delegate(BookAlert a) { return a.Text == "maisno"; })
                    && !findings.Any(delegate(BookAlert a) { return a.Text == "Orvelin" && a.Finding.Category == FindingCategory.Spelling; }),
                    "les Relevés gardent la locution et la coquille, pas les noms (" + findings.Count + " alertes)");
                shell.ShowCorrection(CorrectionPage.TabNames);
                await Settle();
                Check(page.RowsForProbe >= names.Count && page.LeadForProbe.Contains("mots que le dictionnaire ne connaît pas"), "l'onglet « Noms inconnus » montre la table (" + page.LeadForProbe + ")");
                Shot(shell, "correction-livre-noms.png");

                // ---- la seconde analyse, sans changement
                page.Analyze();
                await BookSettled(page, 20000);
                Check(page.LastReusedForProbe == count && page.LastMsForProbe < 2000,
                    "une seconde analyse sans changement ne relit rien : " + page.LastReusedForProbe + " écrits repris du cache, " + page.LastMsForProbe + " ms");

                // ---- un passage s'ouvre dans son écrit
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await Settle();
                Shot(shell, "correction-livre-releves.png");
                // Les règles de contexte en panne (30/12) : la page le dit, au-dessus des relevés.
                var issueBefore = page.EngineIssue;
                Check(!page.LeadForProbe.Contains("règles de contexte"), "moteur en état : la page ne parle pas de panne");
                page.EngineIssue = delegate { return "SyntaxError : essai de la sonde"; };
                shell.ShowCorrection(CorrectionPage.TabNames);
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await Settle();
                Check(page.LeadForProbe.Contains("les règles de contexte de Marabook ne répondent pas") && page.LeadForProbe.Contains("essai de la sonde"),
                    "règles de contexte en panne : la page le dit, avec la raison");
                page.EngineIssue = issueBefore;
                shell.ShowCorrection(CorrectionPage.TabNames);
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await Settle();
                var target = page.FindingsForProbe[0];
                shell.CorrectionSplitForced = false; // ici, l'écrit prend la place ; la vue scindée a sa cible (refonte3112)
                page.OpenFirstForProbe();
                await ProbeUntil(delegate { return shell.CurrentForProbe != null && shell.CurrentForProbe.Id == target.ItemId && editor.PanelOpenKeyForProbe != null; }, 8000);
                Check(shell.CurrentForProbe != null && shell.CurrentForProbe.Id == target.ItemId && composed.SelectedPlainText() == target.Text,
                    "un passage des Relevés s'ouvre dans son écrit, le passage sélectionné (« " + composed.SelectedPlainText() + " »)");
                Check(editor.PanelOpenKeyForProbe != null, "…sa fiche déjà ouverte au panneau");

                // ---- la frappe pendant l'analyse
                var typed = shell.CurrentForProbe;
                composed.PlaceCaretForProbe(0, 3);
                var restCost = await RestCost(); // le repos réel de cette machine, retranché plus bas
                watch.Restart();
                for (var i = 0; i < 10; i++) { composed.TypeText("a"); await Rest(); }
                watch.Stop();
                var quiet = Math.Max(0, (watch.ElapsedMilliseconds - 10 * restCost) / 10.0);
                for (var i = 0; i < 10; i++) composed.Undo();
                await Settle();
                // Tout relire : un réglage change, le cache tombe.
                var again = AppSettings.AppCorrection.Clone();
                again.SetLevel(ProofFamily.Locutions, ProofLevel.Verify);
                AppSettings.AppCorrection = again;
                editor.RefreshProofing();
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await Settle();
                var running = page.RunningForProbe;
                shell.Binder.SelectItem(typed.Id);
                await Settle();
                composed.PlaceCaretForProbe(0, 3);
                restCost = await RestCost();
                watch.Restart();
                var during = 0;
                for (var i = 0; i < 10; i++) { composed.TypeText("a"); if (page.RunningForProbe) during++; await Rest(); }
                watch.Stop();
                var busy = Math.Max(0, (watch.ElapsedMilliseconds - 10 * restCost) / 10.0);
                for (var i = 0; i < 10; i++) composed.Undo();
                Console.WriteLine("  [correction-livre] frappe : " + quiet.ToString("0") + " ms par touche au repos, " + busy.ToString("0") + " ms pendant l'analyse (" + during + " touches sur 10 frappées analyse en cours)");
                // Le seuil de 60 ms vaut sur une machine qui frappe sous 60 ms au repos. Sur une machine plus lente
                // (macOS Intel de la CI : 74 ms au repos), ce qui se juge est que l'analyse ne ralentit pas la frappe :
                // pas plus de 10 % au-dessus du repos.
                Check(busy < (SharedSlowRunner ? 120 : 60) || (quiet >= 60 && busy <= quiet * 1.10), "la frappe reste fluide pendant l'analyse : " + busy.ToString("0") + " ms par touche (au repos : " + quiet.ToString("0") + " ms)");
                if (big) Check(running && during > 0, "…et l'analyse tournait bien pendant la frappe (" + during + " touches sur 10)");
                await BookSettled(page, big ? 600000 : 25000);
                Check(page.LastReusedForProbe == 0, "un réglage changé : tout le livre est relu (" + page.LastMsForProbe + " ms)");
                if (big) Console.WriteLine("  [correction-livre] grand livre : " + count + " écrits, " + words + " mots, analyse complète " + page.LastMsForProbe + " ms, mémoire "
                    + (Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024)) + " Mo");
                Check(page.FindingsForProbe.Any(delegate(BookAlert a) { return a.Finding.RuleId == "locution-la-tete" && a.Finding.Level == ProofLevel.Verify; }),
                    "…et la locution a suivi le niveau de sa famille");

                // ---- l'analyse s'annule
                again = AppSettings.AppCorrection.Clone();
                again.SetLevel(ProofFamily.Locutions, ProofLevel.Fault);
                AppSettings.AppCorrection = again;
                editor.RefreshProofing();
                shell.ShowCorrection(CorrectionPage.TabFindings);
                await Settle();
                page.Analyze();
                page.CancelForProbe();
                await Settle();
                Check(!page.RunningForProbe, "« Annuler » arrête l'analyse");
                page.Analyze();
                await BookSettled(page, big ? 600000 : 25000);
                Check(page.AlertsForProbe != null && page.LastTextsForProbe == count, "relancée, elle va au bout");

                // ---- « à corriger »
                var tassegrain = named("Tassegrain");
                var before = page.FindingsForProbe.Count;
                page.ToFixForProbe(tassegrain);
                await Settle();
                Check(named("Tassegrain") == null && page.FindingsForProbe.Count == before + tassegrain.Count
                    && page.FindingsForProbe.Where(delegate(BookAlert a) { return a.Text == "Tassegrain" && a.Finding.Category == FindingCategory.Spelling; }).All(delegate(BookAlert a) { return a.Finding.Level == ProofLevel.Fault; }),
                    "« À corriger » range le mot dans les Relevés, au niveau « Faute » (" + tassegrain.Count + " passages)");

                // ---- corriger le voisin dans tout le livre, puis annuler
                almerine = named("Almerine");
                var first = added[0];
                var lineAt = first.Document.Paragraphs.Count - 3; // la ligne de la lettre
                var replaced = page.ReplaceForProbe(almerine);
                await BookSettled(page, 25000);
                Check(replaced == 2 && PivotEdit.FlatText(first.Document.Paragraphs[lineAt]) == "La lettre portait le nom d'Almérine, et Almérine ne répondit pas." && named("Almerine") == null,
                    "« Corriger » remplace le mot par son voisin dans tout le livre, élision comprise (" + replaced + " passages) : " + page.StatusForProbe);
                Check(page.UndoReplaceForProbe(), "« Annuler ce remplacement »");
                await BookSettled(page, 25000);
                Check(PivotEdit.FlatText(first.Document.Paragraphs[lineAt]).Contains("d'Almerine") && named("Almerine") != null, "…rend le texte d'avant, et le mot revient : " + page.StatusForProbe);

                // ---- enseigner d'un coup
                shell.ShowCorrection(CorrectionPage.TabNames);
                await Settle();
                var taught = page.NamesForProbe.Where(delegate(UnknownName n) { return page.IsCheckedForProbe(n); }).Select(delegate(UnknownName n) { return n.Word; }).ToList();
                var reusedBefore = page.LastTextsForProbe;
                page.TeachCheckedForProbe();
                await Settle();
                Check(taught.Count >= 3 && taught.All(delegate(string w) { return named(w) == null && LexiconEntry.Find(project.Lexicon, w) != null; }) && !page.RunningForProbe,
                    "« Enseigner les mots cochés » : " + taught.Count + " mots rejoignent le dictionnaire du projet et quittent la page, sans relire le livre");
                Check(named("Almerine") != null && named("Almerine").Neighbour == "Almérine", "le voisin d'un mot enseigné reste proposé à la correction");
                Check(!page.AlertsForProbe.Any(delegate(BookAlert a) { return a.Finding.Category == FindingCategory.Spelling && taught.Contains(a.Text); }), "plus aucune alerte de ces mots dans la page");
                shell.Binder.SelectItem(added[1].Id);
                await Settle();
                editor.RefreshProofing();
                await ProbeUntil(delegate { return editor.FindingsForProbe != null; }, 4000);
                await Settle();
                Check(!editor.FindingsForProbe.Any(delegate(Finding f) { return f.Category == FindingCategory.Spelling && taught.Contains(f.Word); }), "…ni dans le panneau de l'écrit, sans relancer Marabook");
                shell.ShowCorrection(CorrectionPage.TabNames);
                await BookSettled(page, 25000);
                Check(page.LastReusedForProbe == count, "revenir à la page ne relit rien : l'enseignement est déjà pris en compte (" + page.LastReusedForProbe + " écrits repris)");

                // ---- la cohérence du livre (lot 6) : unifier dans dix écrits, annuler, rétablir, garder les deux
                shell.ShowCorrection(CorrectionPage.TabCoherence);
                await BookSettled(page, 25000);
                Func<string, CoherencePair> pairOf = delegate(string form)
                {
                    return page.PairsForProbe.FirstOrDefault(delegate(CoherencePair p) { return p.A.Form == form || p.B.Form == form; });
                };
                var capital = pairOf("capitainerie");
                Check(page.TabForProbe == CorrectionPage.TabCoherence && capital != null && capital.Family == Coherence.FamilyCapital && capital.A.Form == "Capitainerie" && capital.B.Count == 10 && capital.Directed,
                    "l'onglet « Cohérence » : « Capitainerie » × " + (capital == null ? 0 : capital.A.Count) + " contre « capitainerie » × " + (capital == null ? 0 : capital.B.Count) + " — " + page.LeadForProbe);
                var accent = pairOf("Almerine");
                Check(accent != null && accent.Family == Coherence.FamilyAccent && accent.A.Form == "Almérine", "…et « Almérine » contre « Almerine », famille « accent »");
                Check(!editor.FindingsForProbe.Any(delegate(Finding f) { return f.RuleId != null && f.RuleId.StartsWith("coherence", StringComparison.Ordinal); }), "jamais d'ondulé de cohérence dans le texte");
                page.OpenPairForProbe(capital);
                await Settle();
                Check(page.TaggedForProbe("coherence-check") == 10 && page.TaggedForProbe("coherence-unify") == 1,
                    "« Unifier les 10… » montre d'abord les dix passages, une case chacun");
                Shot(shell, "correction-coherence");
                Func<int, bool> small = delegate(int i) { return added[i].Document.Paragraphs.Any(delegate(TextParagraph p) { return PivotEdit.FlatText(p).Contains("la capitainerie"); }); };
                var skip = new HashSet<CoherencePassage> { capital.B.Passages.First(delegate(CoherencePassage p) { return p.ItemId == added[9].Id; }) };
                var unified = page.UnifyForProbe(capital, skip);
                await BookSettled(page, 25000);
                Check(unified == 9 && Enumerable.Range(0, 9).All(delegate(int i) { return !small(i); }) && small(9), "unifier : neuf écrits récrits, le passage décoché garde sa graphie — " + page.StatusForProbe);
                capital = pairOf("capitainerie");
                Check(capital != null && capital.B.Count == 1, "la paire reste, avec le seul passage décoché");
                Check(page.UndoLabelForProbe != null && page.UndoLabelForProbe.StartsWith("Annuler", StringComparison.Ordinal) && page.UndoOrRedoForProbe(), "« Annuler »");
                await BookSettled(page, 25000);
                Check(Enumerable.Range(0, 10).All(small) && pairOf("capitainerie").B.Count == 10, "…rend les dix « capitainerie » : " + page.StatusForProbe);
                Check(page.UndoLabelForProbe != null && page.UndoLabelForProbe.StartsWith("Rétablir", StringComparison.Ordinal) && page.UndoOrRedoForProbe(), "« Rétablir »");
                await BookSettled(page, 25000);
                Check(Enumerable.Range(0, 9).All(delegate(int i) { return !small(i); }) && small(9), "…refait l'unification : " + page.StatusForProbe);
                // Un écrit modifié entre-temps est laissé tel quel.
                added[2].Document.Paragraphs.Add(ProbeLine("Une ligne ajoutée après coup."));
                page.UndoOrRedoForProbe();
                await BookSettled(page, 25000);
                Check(!small(2) && small(0) && page.StatusForProbe.Contains("laissé tel quel"), "annuler après une retouche : l'écrit modifié est laissé tel quel, et la page le dit — " + page.StatusForProbe);
                // Garder les deux : la paire s'enregistre dans le projet et ne revient plus.
                accent = pairOf("Almerine");
                page.KeepBothForProbe(accent);
                await Settle();
                Check(project.CoherenceKept.Contains(accent.Key) && pairOf("Almerine") == null, "« Garder les deux » enregistre la paire dans le projet");
                var extra = BookProbeText(11, 12, false);
                extra.Document.Paragraphs.Add(ProbeLine("On revit Almerine au port, puis Almérine encore."));
                extra.Parent = folder;
                folder.Children.Add(extra);
                added.Add(extra);
                shell.ShowCorrection(CorrectionPage.TabCoherence);
                await BookSettled(page, 25000);
                Check(pairOf("Almerine") == null && page.LastTextsForProbe == count + 1, "la paire gardée ne revient pas après l'ajout d'un écrit");
                var plot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-coherence-" + Guid.NewGuid().ToString("N") + ".plot");
                try
                {
                    Marabook.Persistence.PlotFile.Save(project, plot);
                    var reread = Marabook.Persistence.PlotFile.Load(plot);
                    Check(reread.CoherenceKept.Count == project.CoherenceKept.Count && reread.CoherenceKept.Contains(accent.Key), "…ni après fermeture : le .plot la garde");
                }
                finally { try { System.IO.File.Delete(plot); } catch (Exception) { } }
                Check(page.Dismissed().Any(delegate(DismissedEntry e) { return e.Label.Contains("Almerine") && e.Scope == DismissedEntry.ScopeProject; }), "la paire gardée se retrouve dans les Écartés, d'où elle se rétablit");

                // ---- le glossaire du livre (30/12) : « soir, pas nuit » relève le mot écarté dans tout le livre
                shell.ShowCorrection(CorrectionPage.TabCoherence);
                await BookSettled(page, 25000);
                Check(!page.AddGlossary("soir") && page.StatusForProbe.Contains("pas"), "glossaire : une ligne illisible est refusée, et la page dit comment l'écrire");
                Check(page.AddGlossary("soir, pas nuit") && project.Glossary.Count == 1, "glossaire : « soir, pas nuit » entre au projet");
                await BookSettled(page, 25000);
                var glossed = page.AlertsForProbe == null ? 0 : page.AlertsForProbe.Count(delegate(BookAlert a) { return a.Finding.RuleId == Glossary.Rule; });
                Check(glossed >= 10, "…et « nuit » est relevé dans tout le livre (" + glossed + " passages), sous la règle du glossaire");
                Check(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(page).OfType<Avalonia.Controls.Control>().Any(delegate(Avalonia.Controls.Control c) { return "glossary-row".Equals(c.Tag); })
                    && Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(page).OfType<Avalonia.Controls.TextBox>().Any(delegate(Avalonia.Controls.TextBox b) { return "glossary-input".Equals(b.Tag); }), "…l'onglet « Cohérence » montre l'entrée et la ligne d'ajout");
                Shot(shell, "correction-glossaire");
                Check(!page.AddGlossary("matin, pas nuit") && project.Glossary.Count == 1, "…un mot déjà écarté ne s'écarte pas deux fois");
                page.RemoveGlossary(project.Glossary[0]);
                await BookSettled(page, 25000);
                glossed = page.AlertsForProbe == null ? 0 : page.AlertsForProbe.Count(delegate(BookAlert a) { return a.Finding.RuleId == Glossary.Rule; });
                Check(project.Glossary.Count == 0 && glossed == 0, "…retirée, plus rien n'est relevé");

                // ---- les écartés, et un livre sans rien
                shell.ShowCorrection(CorrectionPage.TabDismissed);
                await Settle();
                Check(page.TabForProbe == CorrectionPage.TabDismissed && page.LeadForProbe.Length > 0, "l'onglet « Écartés » : " + page.LeadForProbe);
                shell.ShowCorrection();
                await Settle();
                Check(page.TabForProbe == CorrectionPage.TabSettings && shell.CorrectionForProbe.IsVisible, "« Réglages de correction » : le même endroit, un onglet de la page");
            }
            finally
            {
                page.CancelForProbe();
                shell.CorrectionSplitForced = null;
                editor.BookBridgeAllowed = bridgeBefore;
                AppSettings.AppCorrection = appBefore;
                project.ProofProfile = projectProfile;
                AppSettings.ProjectCorrection = projectProfile;
                AppSettings.ProofEnabled = proofBefore;
                project.ActiveScopeId = scopeBefore;
                project.Lexicon.Clear();
                project.Lexicon.AddRange(lexiconBefore);
                project.CoherenceKept.Clear();
                project.CoherenceKept.AddRange(keptBefore);
                project.Glossary.Clear();
                if (folder != null) writings.Children.Remove(folder);
                shell.Binder.Rebuild();
                shell.SetRightPanelForProbe(railBefore);
                editor.RefreshProofing();
                await Settle();
            }
        }
    }
}
