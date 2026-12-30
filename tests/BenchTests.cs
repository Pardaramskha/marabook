using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C114 — le banc d'essai du correcteur (2.2.0, lot 0). Le banc PUBLIC (tests/banc/phrases.tsv)
    /// se joue en entier. Le banc PRIVÉ ne se teste que sur de faux bancs fabriqués ici, hors du dépôt, dans
    /// le dossier temporaire : refus des dossiers mal placés, fautes.tsv abîmé, et la preuve que la console
    /// ne reçoit jamais un mot du texte. Toutes les phrases sont inventées.</summary>
    public static class BenchTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C114 — banc d'essai du correcteur : banc public, banc privé en nombres (2.2.0)");
            Rules(t);
            PublicBench(t);
            Refusals(t);
            PrivateBenchSaysNumbersOnly(t);
        }

        // ------------------------------------------------------------ les règles de compte

        private static void Rules(Harness t)
        {
            var fault = new BenchFault { Line = 1, Start = 20, End = 25, Category = "h" };
            Func<int, int, string, string, bool> hit = delegate(int start, int length, string rule, string word)
            {
                return Bench.Hits(new Finding { Start = start, Length = length, RuleId = rule, Word = word }, fault);
            };
            t.Check(hit(21, 3, "g3__gn_les_1m__b1_a1_1", ""), "une alerte sur la faute la relève");
            t.Check(hit(10, 8, "x", ""), "une alerte qui finit deux caractères avant la relève encore");
            t.Check(!hit(10, 7, "x", ""), "trois caractères avant : non");
            t.Check(hit(27, 4, "x", ""), "une alerte qui commence deux caractères après la relève encore");
            t.Check(!hit(28, 4, "x", ""), "trois caractères après : non");
            t.Check(!hit(20, 5, "spelling", "Vernoux"), "l'orthographe sur un nom propre ne relève pas une faute d'une autre nature");
            t.Check(hit(20, 5, "spelling", "vernoux"), "sur un mot sans majuscule, si");
            fault.Category = "o";
            t.Check(hit(20, 5, "spelling", "Vernoux"), "et elle relève une faute d'orthographe");

            t.Equal("g3__gn_les_1m", Bench.RuleName("g3__gn_les_1m__b3_a1_1"), "le nom d'une règle de Grammalecte, sans la place de l'action");
            t.Equal("gv1__ppas_avoir", Bench.RuleName("gv1__ppas_avoir__b12_a2_1"), "à deux chiffres aussi");
            t.Equal("spelling", Bench.RuleName("spelling"), "une règle maison garde son nom");
            t.Equal("g2__bidule", Bench.RuleName("g2__bidule"), "un nom en « __b » qui n'est pas un suffixe reste entier");
            t.Equal("(illisible)", Bench.SafeId("deux mots"), "un identifiant ne contient pas d'espace");
            t.Equal("(illisible)", Bench.SafeId("virgule,"), "ni de ponctuation de phrase");
            t.Equal("g2__conf_a_à_verbe", Bench.SafeId("g2__conf_a_à_verbe"), "les lettres accentuées des règles de Grammalecte passent");
            t.Equal("(vide)", Bench.SafeId(""), "un identifiant vide se dit");
        }

        // ------------------------------------------------------------ le banc public

        private static void PublicBench(Harness t)
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.Combine("banc", "phrases.tsv"));
            t.Check(File.Exists(path), "tests/banc/phrases.tsv est livré à côté des tests");
            if (!File.Exists(path)) return;
            var sentences = new List<string[]>();
            // « @norme » (lot 3) : la norme de la dernière réplique change pour les phrases qui suivent. Chaque
            // tranche se joue à part, dans sa norme.
            var norms = new List<DialogueQuote>();
            var norm = ProofProfile.Roman().Quote;
            foreach (var line in Bench.ReadLines(path))
            {
                if (line.Trim().Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                if (line.StartsWith("@norme", StringComparison.Ordinal))
                {
                    var value = line.Substring("@norme".Length).Trim();
                    t.Check(value == "avant" || value == "après" || value == "aucune", "banc public : « @norme » vaut avant, après ou aucune (« " + value + " »)");
                    norm = value == "après" ? DialogueQuote.After : value == "aucune" ? DialogueQuote.None : DialogueQuote.Before;
                    continue;
                }
                norms.Add(norm);
                var cells = line.Split('\t');
                t.Check(cells.Length >= 2 && cells[0].Trim().Length > 0 && cells[1].Trim().Length > 0,
                    "banc public, ligne « " + cells[0] + " » : une phrase, une tabulation, la règle attendue ou « rien »");
                if (cells.Length >= 2) sentences.Add(cells);
            }
            t.Check(sentences.Count >= 30, "le banc public compte au moins trente phrases (" + sentences.Count + ")");
            int right = 0, wrong = 0;
            foreach (var cells in sentences)
                if (cells[1].Trim() == "rien") right++;
                else wrong++;
            t.Check(right >= sentences.Count / 3 && wrong >= sentences.Count / 3, "à peu près à moitié justes (" + right + " justes, " + wrong + " fautives)");

            using (var chain = new BenchChain(1, null))
            {
                t.Check(chain.Spelling, "le dictionnaire est là : l'orthographe du banc tourne");
                if (!chain.Grammar) t.Info("pont Grammalecte absent : les phrases qui attendent une règle de grammaire sont sautées");
                // Une tranche par norme : ses phrases forment un texte, un paragraphe par phrase.
                var seenAt = new List<string>[sentences.Count];
                var from = 0;
                while (from < sentences.Count)
                {
                    var to = from;
                    while (to < sentences.Count && norms[to] == norms[from]) to++;
                    var lines = new List<string>();
                    for (var i = from; i < to; i++) lines.Add(sentences[i][0]);
                    chain.DialogueNorm = norms[from];
                    foreach (var finding in chain.Analyze(lines))
                    {
                        var at = from + finding.ParagraphIndex;
                        if (seenAt[at] == null) seenAt[at] = new List<string>();
                        seenAt[at].Add(Bench.RuleName(finding.RuleId));
                    }
                    from = to;
                }
                var errors = chain.TakeErrors();
                t.Equal(0, errors.Count, "aucune exception sur le banc public");
                for (var i = 0; i < sentences.Count; i++)
                {
                    var expected = sentences[i][1].Trim();
                    var seen = seenAt[i] ?? new List<string>();
                    var label = "banc public : « " + sentences[i][0] + " » → " + expected + " (relevé : " + (seen.Count == 0 ? "rien" : string.Join(", ", seen)) + ")";
                    if (expected == "rien") t.Check(seen.Count == 0, label);
                    else if (!chain.Grammar && expected != "spelling" && expected != "familiar" && expected != "neologism" && !expected.StartsWith("dialogue-", StringComparison.Ordinal)
                        && !expected.StartsWith("locution-", StringComparison.Ordinal) && !expected.StartsWith("signe-", StringComparison.Ordinal)) continue;
                    else t.Check(seen.Contains(expected), label);
                }
            }
        }

        // ------------------------------------------------------------ les refus

        private static string NewRoot(string name)
        {
            var root = Path.Combine(Path.GetTempPath(), "marabook-banc-" + name + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void Remove(string root)
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }

        private static void Refusals(Harness t)
        {
            t.Check(Bench.Refusal(null) != null && Bench.Refusal("") != null, "sans dossier : refus");
            t.Check(Bench.Refusal("banc") != null && Bench.Refusal(Path.Combine("..", "banc")) != null, "un chemin relatif : refus");
            var output = new StringWriter();
            t.Equal(2, Bench.Run(new Bench.Options { Folder = Path.Combine("tests", "banc") }, output), "et la commande rend le code 2");
            t.Check(output.ToString().IndexOf("banc refusé", StringComparison.Ordinal) >= 0, "en le disant");

            var here = AppDomain.CurrentDomain.BaseDirectory;
            var inRepository = false;
            for (var folder = here.TrimEnd(Path.DirectorySeparatorChar); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
                if (Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git"))) inRepository = true;
            if (inRepository) t.Check(Bench.Refusal(Path.Combine(here, "banc")) != null, "un dossier du dépôt de Marabook : refus");
            else t.Info("les tests ne tournent pas depuis un dépôt : le refus du dépôt de Marabook n'est pas joué");

            var root = NewRoot("refus");
            try
            {
                t.Check(Bench.Refusal(root) == null, "un dossier ordinaire hors de tout dépôt est accepté");
                t.Check(Bench.Refusal(Path.Combine(root, "absent")) != null, "un dossier qui n'existe pas : refus");
                // Un dépôt quelconque : le banc sous un dossier .git, à n'importe quelle profondeur.
                var repository = Path.Combine(root, "depot");
                var nested = Path.Combine(repository, Path.Combine("a", "banc"));
                Directory.CreateDirectory(Path.Combine(repository, ".git"));
                Directory.CreateDirectory(nested);
                t.Check(Bench.Refusal(nested) != null && Bench.Refusal(repository) != null, "un dossier dans un dépôt quelconque : refus");

                // Un lien vers un vrai banc, et un lien vers un dossier du dépôt.
                var real = Path.Combine(root, "vrai");
                Directory.CreateDirectory(Path.Combine(real, "essai"));
                var link = Path.Combine(root, "lien");
                if (MakeLink(link, real))
                {
                    t.Check(Bench.Refusal(link) != null, "un lien symbolique vers un banc : refus");
                    var hidden = Path.Combine(root, "cache");
                    if (MakeLink(hidden, repository))
                    {
                        t.Check(Bench.Refusal(Path.Combine(hidden, Path.Combine("a", "banc"))) != null,
                            "un dossier atteint À TRAVERS un lien qui mène dans un dépôt : refus");
                        Unlink(hidden);
                    }
                    var inside = Path.Combine(real, "lien-dedans");
                    if (MakeLink(inside, repository))
                    {
                        t.Check(Bench.Refusal(real) != null, "un lien posé DANS le banc : refus");
                        Unlink(inside);
                    }
                    Unlink(link);
                }
                else t.Info("ce système refuse de créer un lien ici : le refus des liens n'est pas joué");
            }
            finally { Remove(root); }
        }

        /// <summary>Un lien de dossier : symbolique si le système le permet, sinon une jonction (Windows
        /// sans le mode développeur). Faux si rien n'a pu être créé.</summary>
        private static bool MakeLink(string link, string target)
        {
            try
            {
                Directory.CreateSymbolicLink(link, target);
                return Directory.Exists(link);
            }
            catch { }
            if (Path.DirectorySeparatorChar != '\\') return false;
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    Arguments = "/c mklink /J \"" + link + "\" \"" + target + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var process = System.Diagnostics.Process.Start(start))
                {
                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    process.WaitForExit(10000);
                }
                return Directory.Exists(link) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
            }
            catch { return false; }
        }

        private static void Unlink(string link)
        {
            // Sans récursion : on retire le lien, jamais ce qu'il montre.
            try { Directory.Delete(link, false); } catch { }
        }

        // ------------------------------------------------------------ le banc privé : des nombres seulement

        /// <summary>Plante sur le paragraphe témoin, avec un message qui le cite — ce qu'une vraie
        /// exception de vérificateur peut faire.</summary>
        private sealed class ThrowingChecker : IChecker
        {
            public string Witness = "";
            public string Id { get { return "essai-qui-plante"; } }
            public string Label { get { return "Essai"; } }
            public FindingCategory Category { get { return FindingCategory.Style; } }
            public CheckerScope Scope { get { return CheckerScope.ParagraphLocal; } }
            public List<Finding> Check(TextDocument document, StyleSheet styles) { throw new NotSupportedException(); }

            public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
            {
                var text = PivotEdit.FlatText(paragraph);
                if (text.IndexOf(Witness, StringComparison.Ordinal) >= 0)
                    throw new InvalidOperationException("paragraphe refusé : " + text);
                return new List<Finding>();
            }
        }

        /// <summary>Un vérificateur fautif, qui range le texte là où un identifiant est attendu.</summary>
        private sealed class LeakyChecker : IChecker
        {
            public string Id { get { return "essai-bavard"; } }
            public string Label { get { return "Essai"; } }
            public FindingCategory Category { get { return FindingCategory.Style; } }
            public CheckerScope Scope { get { return CheckerScope.ParagraphLocal; } }
            public List<Finding> Check(TextDocument document, StyleSheet styles) { throw new NotSupportedException(); }

            public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
            {
                var text = PivotEdit.FlatText(paragraph);
                var findings = new List<Finding>();
                if (text.Length < 12) return findings;
                findings.Add(new Finding { Start = 0, Length = 6, RuleId = text, Message = text, Word = text.Substring(0, 6), Category = FindingCategory.Style });
                findings.Add(new Finding { Start = 3, Length = 4, RuleId = text.Substring(3, 9).Trim(), Message = text, Category = FindingCategory.Style });
                return findings;
            }
        }

        private static void PrivateBenchSaysNumbersOnly(Harness t)
        {
            const string witness = "zorglimuche";
            var lines = new[]
            {
                "Trois lanternes vertes clignotaient derrière la palissade.",
                "La " + witness + " traversa le hangar sans bruit.",
                "Le facteur a oublié son parapluit contre la grille.",
                "",
                "Personne ne songea à refermer le portail avant minuit."
            };
            var root = NewRoot("essai");
            var consoleOut = Console.Out;
            var consoleError = Console.Error;
            var strayOut = new StringWriter();
            var strayError = new StringWriter();
            try
            {
                var folder = Path.Combine(root, "essai");
                Directory.CreateDirectory(folder);
                // Fins de ligne Windows et marque d'ordre d'octets : le texte se lit quand même ligne à ligne.
                File.WriteAllText(Path.Combine(folder, "texte.txt"), "\uFEFF" + string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
                var at = lines[2].IndexOf("parapluit", StringComparison.Ordinal);
                var faults = new StringBuilder("id\tversion\tligne\tdebut\tfin\tfamille\tcategorie\textrait_fautif\textrait_corrige\r\n");
                faults.Append("f1\ttexte\t3\t" + at + "\t" + (at + 9) + "\tregle\to\tson parapluit contre\tson parapluie contre\r\n");
                var gate = lines[4].IndexOf("portail", StringComparison.Ordinal);
                faults.Append("f2\ttexte\t5\t" + gate + "\t" + (gate + 7) + "\tsens\td\tle portail avant\tle portillon avant\r\n");
                var fence = lines[0].IndexOf("palissade", StringComparison.Ordinal);
                faults.Append("f6\ttexte\t1\t" + fence + "\t" + (fence + 9) + "\tpalissade\tderrière\tderrière la palissade\tsans objet\r\n"); // colonnes décalées : un mot à la place d'une famille
                faults.Append("f3\ttexte\t99\t0\t4\tregle\to\thors du recueil\tsans objet\r\n");      // une ligne hors du texte
                faults.Append("f4\ttexte\t3\t900\t905\tregle\to\tau-delà de la ligne\tsans objet\r\n"); // une position hors de la ligne
                faults.Append("f5\ttexte\ttrois\t0\t4\tregle\to\tligne illisible\tsans objet\r\n");
                faults.Append("\r\n");
                File.WriteAllText(Path.Combine(folder, "fautes.tsv"), faults.ToString(), new UTF8Encoding(false));
                // Un second dossier : un texte, et un fautes.tsv VIDE.
                var empty = Path.Combine(root, "vide");
                Directory.CreateDirectory(empty);
                File.WriteAllText(Path.Combine(empty, "V1.txt"), lines[0] + "\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(empty, "fautes.tsv"), "", new UTF8Encoding(false));
                // Un troisième, sans texte : il est passé.
                Directory.CreateDirectory(Path.Combine(root, "sans-texte"));

                var options = new Bench.Options
                {
                    Folder = root,
                    Processes = 1,
                    Judge = "spelling",
                    Extra = new List<IChecker> { new ThrowingChecker { Witness = witness }, new LeakyChecker() }
                };
                var output = new StringWriter();
                Console.SetOut(strayOut);
                Console.SetError(strayError);
                int code;
                try { code = Bench.Run(options, output); }
                finally
                {
                    Console.SetOut(consoleOut);
                    Console.SetError(consoleError);
                }
                var said = output.ToString();
                t.Equal(0, code, "le banc privé d'essai se joue jusqu'au bout malgré l'exception");

                // — LA preuve : aucun mot du texte, des extraits ni des messages dans ce que la console reçoit.
                var leaked = new List<string>();
                var everything = said + "\n" + strayOut + "\n" + strayError;
                var sources = new List<string>(lines);
                sources.Add("hors du recueil portillon au-delà de la ligne sans objet illisible rouges parapluie refusé");
                foreach (var source in sources)
                    foreach (var word in source.Split(new[] { ' ', '.', ',', '\'', '-' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (word.Length < 5 || word == "ligne" || word == "illisible") continue;
                        if (everything.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 && !leaked.Contains(word)) leaked.Add(word);
                    }
                t.Check(leaked.Count == 0, "la console du banc ne contient aucun mot du texte ni des extraits (fuites : " + string.Join(", ", leaked) + ")");
                if (Environment.GetEnvironmentVariable("MARABOOK_BANC_ESSAI") == "1") t.Info(said);
                t.Check(everything.IndexOf(witness, StringComparison.OrdinalIgnoreCase) < 0, "le mot témoin du paragraphe qui fait planter n'y paraît nulle part");
                t.Check(strayOut.ToString().Length == 0 && strayError.ToString().Length == 0, "rien ne s'écrit à côté, ni sur la sortie ni sur la sortie d'erreur du processus");
                t.Check(said.IndexOf("exception : InvalidOperationException, règle essai-qui-plante, ligne 2", StringComparison.Ordinal) >= 0,
                    "l'exception se réduit à son type, sa règle et son numéro de ligne");
                t.Check(said.IndexOf("(illisible)", StringComparison.Ordinal) >= 0, "un identifiant de règle qui n'en est pas un devient « (illisible) »");

                // — Les nombres.
                t.Check(said.IndexOf("texte.txt : 5 paragraphes, 32 mots", StringComparison.Ordinal) >= 0, "paragraphes et mots comptés, ligne vide comprise");
                t.Check(said.IndexOf("fautes relevées : 1 sur 3", StringComparison.Ordinal) >= 0, "une faute relevée sur les trois qui tombent dans le texte");
                t.Check(said.IndexOf("fautes hors du texte : 2 · lignes illisibles : 1 · positions confirmées par l'extrait : 3 sur 3", StringComparison.Ordinal) >= 0,
                    "une ligne hors du fichier, une position hors de la ligne, une ligne illisible : comptées, sans plantage");
                t.Check(said.IndexOf("regle       1 sur 1", StringComparison.Ordinal) >= 0 && said.IndexOf("sens        0 sur 1", StringComparison.Ordinal) >= 0, "par famille");
                t.Check(said.IndexOf("(autre)", StringComparison.Ordinal) >= 0, "une famille ou une catégorie qui n'en est pas une (colonnes décalées) se dit « (autre) », jamais telle quelle");
                t.Check(said.IndexOf("-- vide", StringComparison.Ordinal) >= 0 && said.IndexOf("fautes relevées : 0 sur 0", StringComparison.Ordinal) >= 0,
                    "un fautes.tsv vide : zéro sur zéro");
                t.Check(said.IndexOf("sans-texte", StringComparison.Ordinal) < 0, "un sous-dossier sans texte est passé");
                t.Check(said.IndexOf("spelling", StringComparison.Ordinal) >= 0 && said.IndexOf("Spelling, Error", StringComparison.Ordinal) >= 0, "alertes par règle et par niveau");
                t.Check(said.IndexOf("(avant :", StringComparison.Ordinal) < 0, "premier tour : pas d'écart à dire");

                // — Le détail, pour qui possède les textes : à côté d'eux, et là les extraits sont permis.
                var alerts = Path.Combine(folder, "banc-alertes.tsv");
                var report = Path.Combine(folder, "banc-fautes.tsv");
                var judging = Path.Combine(folder, "banc-a-juger-spelling.md");
                t.Check(File.Exists(alerts) && File.ReadAllText(alerts).IndexOf("⟦parapluit⟧", StringComparison.Ordinal) >= 0, "banc-alertes.tsv montre l'extrait, la faute entre crochets");
                t.Check(File.Exists(report) && File.ReadAllText(report).IndexOf("f1\ttexte\t3\tregle\to\toui\tspelling", StringComparison.Ordinal) >= 0
                    && File.ReadAllText(report).IndexOf("f3\ttexte\t99\tregle\to\thors du texte", StringComparison.Ordinal) >= 0, "banc-fautes.tsv dit quelle règle a relevé quelle faute");
                t.Check(File.Exists(judging), "« à juger » : le tirage s'écrit à côté des textes");
                var drawn = File.Exists(judging) ? File.ReadAllText(judging) : "";
                t.Check(drawn.IndexOf("graine " + Bench.JudgeSeed, StringComparison.Ordinal) >= 0 && drawn.IndexOf("Verdict", StringComparison.Ordinal) >= 0, "avec sa graine et une place pour le verdict");
                t.Check(File.Exists(Path.Combine(root, Bench.NumbersFile)), "les nombres du tour sont gardés à côté du banc");

                // — Second tour : mêmes nombres, écart nul ; même tirage.
                var again = new StringWriter();
                t.Equal(0, Bench.Run(options, again), "second tour");
                var second = again.ToString();
                t.Check(second.IndexOf("fautes relevées : 1 sur 3 (avant : 1, écart 0)", StringComparison.Ordinal) >= 0, "la comparaison affiche l'écart avec le tour d'avant");
                t.Equal(drawn, File.Exists(judging) ? File.ReadAllText(judging) : "", "graine fixe : le second tirage est le même");

                // — Un texte changé : l'écart se lit, la règle disparue aussi.
                File.WriteAllText(Path.Combine(folder, "texte.txt"), string.Join("\n", lines).Replace("parapluit", "parapluie") + "\n", new UTF8Encoding(false));
                var third = new StringWriter();
                Bench.Run(new Bench.Options { Folder = root, Processes = 1, Remember = false }, third);
                var changed = third.ToString();
                t.Check(changed.IndexOf("fautes relevées : 0 sur 3 (avant : 1, écart -1)", StringComparison.Ordinal) >= 0, "une faute qui n'est plus relevée : écart -1");
                t.Check(changed.IndexOf(witness, StringComparison.OrdinalIgnoreCase) < 0, "toujours sans le mot témoin");
            }
            finally
            {
                Console.SetOut(consoleOut);
                Console.SetError(consoleError);
                Remove(root);
            }
        }
    }
}
