using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Cible « releve » (2.2.0, 30/12) : le relevé DÉTAILLÉ de ce que Marabook signale sur un livre
    /// d'un vrai projet, écrit dans un dossier — pour le comparer à une relecture faite ailleurs. Elle ne
    /// joue que si on lui désigne un projet : MARABOOK_RELEVE_PLOT (une COPIE du .plot : la sonde ouvre le
    /// fichier dans la fenêtre), MARABOOK_RELEVE_LIVRE (le titre du livre), MARABOOK_RELEVE_SORTIE (le
    /// dossier). Rien n'est enregistré dans le projet. Les fichiers portent le texte de l'auteur : ils
    /// vont dans le dossier désigné, jamais dans le dépôt.</summary>
    public static partial class Probes
    {
        private static string Cell(string text)
        {
            return (text ?? "").Replace('\t', ' ').Replace("\r", " ").Replace("\n", " ⏎ ");
        }

        private static async Task ProbeReleve(MainWindow shell)
        {
            var plot = Environment.GetEnvironmentVariable("MARABOOK_RELEVE_PLOT");
            var wanted = Environment.GetEnvironmentVariable("MARABOOK_RELEVE_LIVRE") ?? "";
            var folder = Environment.GetEnvironmentVariable("MARABOOK_RELEVE_SORTIE");
            Console.WriteLine("-- relevé détaillé d'un livre (2.2.0)");
            if (string.IsNullOrEmpty(plot) || string.IsNullOrEmpty(folder)) { Console.WriteLine("   aucun projet désigné : rien à faire"); return; }
            Directory.CreateDirectory(folder);
            var utf8 = new UTF8Encoding(true);
            var missing = new List<string>();
            shell.OpenFile(plot);
            for (var i = 0; i < 6; i++) await Settle();
            var project = shell.Project;
            var books = project.AllItems().Where(delegate(BinderItem b) { return b.Kind == ItemKind.Book && !b.IsDescendantOf(project.Trash); }).ToList();
            var book = books.FirstOrDefault(delegate(BinderItem b) { return string.Equals((b.Title ?? "").Trim(), wanted.Trim(), StringComparison.OrdinalIgnoreCase); })
                ?? books.FirstOrDefault(delegate(BinderItem b) { return (b.Title ?? "").IndexOf(wanted.Trim(), StringComparison.OrdinalIgnoreCase) >= 0; });
            Check(book != null, "le livre « " + wanted + " » est dans le projet (" + books.Count + " livre(s) : " + string.Join(" | ", books.Select(delegate(BinderItem b) { return b.Title; })) + ")");
            if (book == null) return;
            var texts = new List<BinderItem>();
            BookFlow.Texts(book, texts);
            var words = 0;
            var paragraphs = 0;
            foreach (var text in texts)
                foreach (var paragraph in text.Document.Paragraphs)
                {
                    paragraphs++;
                    words += TextStats.Compute(paragraph.ToPlainText() ?? "").Words;
                }

            // ---- l'analyse du livre, par la page Correction : la chaîne même de l'application
            var editor = shell.Editor;
            editor.BookBridgeAllowed = true;
            AppSettings.ProofEnabled = true;
            project.ActiveScopeId = book.Id;
            shell.Binder.Rebuild();
            var page = shell.CorrectionPageForProbe;
            shell.ShowCorrection(CorrectionPage.TabFindings);
            var settled = await BookSettled(page, 1800000);
            Check(settled, "l'analyse du livre s'achève (" + page.LastMsForProbe + " ms, " + page.LastTextsForProbe + " écrits)");
            var alerts = page.AlertsForProbe ?? new List<BookAlert>();
            var profile = AppSettings.EffectiveCorrection;
            var grammar = alerts.Count(delegate(BookAlert a) { return a.Finding.CheckerId == "grammar"; });
            if (grammar == 0) missing.Add("Grammalecte n'a rien rendu : la grammaire, la typographie fine et les règles de contexte manquent au relevé.");

            var order = texts.Select(delegate(BinderItem t, int i) { return new { t.Id, i }; }).ToDictionary(delegate(dynamic x) { return (string)x.Id; }, delegate(dynamic x) { return (int)x.i; });
            var lines = new StringBuilder();
            lines.Append("ecrit\tparagraphe\tniveau\tfamille\tcategorie\tregle\tnom_regle\ttexte_vise\textrait\tsuggestions\tmessage\tverificateur\n");
            var byRule = new Dictionary<string, int[]>();
            var byLevel = new Dictionary<string, int>();
            foreach (var alert in alerts.OrderBy(delegate(BookAlert a) { int r; return order.TryGetValue(a.ItemId, out r) ? r : 9999; }).ThenBy(delegate(BookAlert a) { return a.Finding.ParagraphIndex; }).ThenBy(delegate(BookAlert a) { return a.Finding.Start; }))
            {
                var f = alert.Finding;
                var level = ProofProfile.LevelLabel(profile.LevelOf(f));
                var family = ProofProfile.FamilyLabel(ProofProfile.FamilyOf(f));
                var rule = f.Category == FindingCategory.Spelling ? "spelling" : ProofGroups.RuleName(f.RuleId);
                lines.Append(Cell(alert.ItemTitle)).Append('\t').Append(f.ParagraphIndex + 1).Append('\t').Append(level).Append('\t').Append(family).Append('\t')
                    .Append(f.Category).Append('\t').Append(Cell(rule)).Append('\t').Append(Cell(ProofGroups.RuleTitle(f.RuleId) ?? "")).Append('\t')
                    .Append(Cell(alert.Text)).Append('\t').Append(Cell(alert.Excerpt)).Append('\t')
                    .Append(Cell(string.Join(" | ", (f.Suggestions ?? new List<string>()).Take(5)))).Append('\t').Append(Cell(f.Message)).Append('\t').Append(Cell(f.CheckerId)).Append('\n');
                var key = family + "\t" + rule + "\t" + (ProofGroups.RuleTitle(f.RuleId) ?? "");
                int[] n;
                if (!byRule.TryGetValue(key, out n)) byRule[key] = n = new int[3];
                n[level == "Faute" ? 0 : level == "À vérifier" ? 1 : 2]++;
                int c;
                byLevel.TryGetValue(level, out c);
                byLevel[level] = c + 1;
            }
            File.WriteAllText(Path.Combine(folder, "alertes.tsv"), lines.ToString(), utf8);

            var rules = new StringBuilder("famille\tregle\tnom_regle\tfautes\ta_verifier\tautres\n");
            foreach (var pair in byRule.OrderByDescending(delegate(KeyValuePair<string, int[]> p) { return p.Value[0] + p.Value[1] + p.Value[2]; }))
                rules.Append(pair.Key).Append('\t').Append(pair.Value[0]).Append('\t').Append(pair.Value[1]).Append('\t').Append(pair.Value[2]).Append('\n');
            File.WriteAllText(Path.Combine(folder, "regles.tsv"), rules.ToString(), utf8);

            // ---- les noms inconnus
            var names = page.NamesForProbe ?? new List<UnknownName>();
            var namesText = new StringBuilder("mot\tpassages\tvoisin_plus_frequent\tcoche_d_office\tpremier_ecrit\tpremier_extrait\n");
            foreach (var name in names.OrderByDescending(delegate(UnknownName u) { return u.Count; }))
                namesText.Append(Cell(name.Word)).Append('\t').Append(name.Count).Append('\t').Append(Cell(name.Neighbour)).Append('\t').Append(name.Suggested ? "oui" : "non").Append('\t')
                    .Append(Cell(name.First == null ? "" : name.First.ItemTitle)).Append('\t').Append(Cell(name.First == null ? "" : name.First.Excerpt)).Append('\n');
            File.WriteAllText(Path.Combine(folder, "noms-inconnus.tsv"), namesText.ToString(), utf8);

            // ---- la cohérence du livre
            var pairs = page.PairsForProbe ?? new List<CoherencePair>();
            var coherence = new StringBuilder("famille\tgraphie_A\tpassages_A\tfiche_A\tgraphie_B\tpassages_B\tsens_propose\tecrit\textrait\n");
            foreach (var pair in pairs)
                foreach (var form in new[] { pair.A, pair.B })
                    foreach (var passage in form.Passages.Take(12))
                        coherence.Append(Cell(Coherence.FamilyLabel(pair.Family))).Append('\t').Append(Cell(pair.A.Form)).Append('\t').Append(pair.A.Count).Append('\t').Append(pair.A.HasSheet ? "oui" : "non").Append('\t')
                            .Append(Cell(pair.B.Form)).Append('\t').Append(pair.B.Count).Append('\t').Append(pair.Directed ? "B vers A" : "aucun").Append('\t')
                            .Append(Cell(passage.ItemTitle)).Append('\t').Append(Cell(passage.Excerpt)).Append('\n');
            File.WriteAllText(Path.Combine(folder, "coherence.tsv"), coherence.ToString(), utf8);

            // ---- le contrôle avant impression
            var points = new List<PrintPoint>();
            try
            {
                shell.Binder.SelectItem(book.Id, true);
                for (var i = 0; i < 3; i++) await Settle();
                var compose = shell.BookViewForProbe.ComposeText;
                var pageCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var text in texts) { points.AddRange(PrintCheck.RunText(text, project, compose, pageCounts)); await Settle(); }
                points.AddRange(PrintCheck.ScanLegal(book, texts));
                points.AddRange(PrintCheck.ScanBook(book, project, texts, pageCounts));
            }
            catch (Exception error) { missing.Add("Le contrôle avant impression a échoué : " + error.GetType().Name + "."); }
            var print = new StringBuilder("niveau\tcontrole\tecrit\tpage_dans_l_ecrit\tconstat\tconseil\tdeja_ecarte\n");
            foreach (var point in points.OrderByDescending(delegate(PrintPoint p) { return p.Level; }))
                print.Append(PrintCheck.LevelLabel(point.Level)).Append('\t').Append(point.Kind).Append('\t').Append(Cell(point.Item == null ? "" : point.Item.Title)).Append('\t')
                    .Append(point.Page).Append('\t').Append(Cell(point.Text)).Append('\t').Append(Cell(point.Advice)).Append('\t').Append(PrintCheck.IsDismissed(book, point) ? "oui" : "non").Append('\n');
            File.WriteAllText(Path.Combine(folder, "controle-impression.tsv"), print.ToString(), utf8);

            // ---- le résumé
            var here = 0;
            foreach (var text in texts) here += text.ProofHere.Count + text.ProofIgnored.Count;
            var summary = new StringBuilder();
            summary.Append("livre\t").Append(Cell(book.Title)).Append('\n');
            summary.Append("ecrits\t").Append(texts.Count).Append('\n');
            summary.Append("paragraphes\t").Append(paragraphs).Append('\n');
            summary.Append("mots\t").Append(words).Append('\n');
            summary.Append("duree_analyse_ms\t").Append(page.LastMsForProbe).Append('\n');
            summary.Append("alertes\t").Append(alerts.Count).Append('\n');
            foreach (var pair in byLevel) summary.Append("alertes_" + pair.Key + "\t").Append(pair.Value).Append('\n');
            summary.Append("alertes_de_grammalecte\t").Append(grammar).Append('\n');
            summary.Append("noms_inconnus\t").Append(names.Count).Append('\n');
            summary.Append("paires_de_coherence\t").Append(pairs.Count).Append('\n');
            summary.Append("points_avant_impression\t").Append(points.Count).Append('\n');
            summary.Append("profil_de_correction\t").Append(Cell(profile.Name)).Append(project.ProofProfile != null ? " (du projet)" : " (de l'application)").Append('\n');
            foreach (ProofFamily family in Enum.GetValues(typeof(ProofFamily)))
                summary.Append("niveau_" + ProofProfile.FamilyLabel(family) + "\t").Append(ProofProfile.LevelLabel(profile.Level(family))).Append('\n');
            summary.Append("norme_dialogue\t").Append(profile.Quote).Append('\n');
            summary.Append("orthographe\t").Append(AppSettings.SpellEnabled).Append('\n');
            summary.Append("grammaire\t").Append(AppSettings.GrammarEnabled).Append('\n');
            summary.Append("typographie\t").Append(AppSettings.TypographyEnabled).Append('\n');
            summary.Append("style\t").Append(AppSettings.StyleEnabled).Append(" (répétitions ").Append(AppSettings.StyleRepetitions).Append(", adverbes ").Append(AppSettings.StyleAdverbs).Append(", verbes ternes ").Append(AppSettings.StyleDullVerbs).Append(", dialogue ").Append(AppSettings.StyleDialogue).Append(")\n");
            summary.Append("familier\t").Append(AppSettings.FamiliarEnabled).Append('\n');
            summary.Append("neologismes\t").Append(AppSettings.NeologismsEnabled).Append('\n');
            summary.Append("dictionnaire_du_projet\t").Append(project.Lexicon.Count).Append('\n');
            summary.Append("dictionnaire_de_l_application\t").Append(AppSettings.Lexicon.Count).Append('\n');
            summary.Append("mots_ecartes_projet\t").Append(project.ProofIgnored.Count).Append('\n');
            summary.Append("regles_tues_projet\t").Append(project.IgnoredRules.Count).Append(project.IgnoredRules.Count > 0 ? " : " + Cell(string.Join(", ", project.IgnoredRules)) : "").Append('\n');
            summary.Append("ecartes_dans_les_ecrits\t").Append(here).Append('\n');
            summary.Append("paires_gardees\t").Append(project.CoherenceKept.Count).Append('\n');
            summary.Append("lignes_du_carnet\t").Append(project.Notebook.Count).Append('\n');
            foreach (var line in missing) summary.Append("NON_FAIT\t").Append(Cell(line)).Append('\n');
            File.WriteAllText(Path.Combine(folder, "resume.tsv"), summary.ToString(), utf8);
            Console.WriteLine("   relevé : " + alerts.Count + " alertes (" + grammar + " de Grammalecte), " + names.Count + " noms inconnus, " + pairs.Count + " paires, " + points.Count + " points avant impression, "
                + texts.Count + " écrits, " + words + " mots, " + page.LastMsForProbe + " ms");
            page.CancelForProbe();
        }
    }
}
