using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Marabook.Correction;
using Marabook.Correction.Grammalecte;

namespace Marabook.Tests
{
    /// <summary>C122 — la grammaire en contexte (2.2.0, lot 8, grammalecte/marabook_context.py) : des accords
    /// que Grammalecte laisse passer, relevés avec prudence par le vrai pont ; ce qu'il relevait déjà ne
    /// l'est qu'une fois ; module abîmé, la grammaire d'origine répond. Sautée sans python/ ou grammalecte/.
    /// Phrases inventées.</summary>
    public static class GrammarContextTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C122 — grammaire en contexte, par le vrai pont (2.2.0)");
            if (!File.Exists(GrammalecteBridge.PythonPath) || !File.Exists(GrammalecteBridge.ScriptPath))
            {
                t.Info("pont Grammalecte absent : vérification sautée");
                return;
            }
            Calibration(t);
            var bridge = new GrammalecteBridge();
            try
            {
                Expect(t, bridge, "Les lampes du vieux port s'allumait une à une.", "sujet et verbe séparés par un complément", "contexte-sujet-verbe:allumait");
                Expect(t, bridge, "Le bruit des vagues couvraient sa voix.", "…dans l'autre sens", "contexte-sujet-verbe:couvraient");
                Expect(t, bridge, "Il vit la barque d'où dépassait deux avirons.", "sujet placé après le verbe", "contexte-sujet-inverse:dépassait");
                Expect(t, bridge, "Sans que personne le voit, il sortit.", "le mode après « sans que »", "contexte-mode:voit");
                Expect(t, bridge, "La lettre que tu m'as envoyé est arrivée.", "le participe et « que », un pronom entre les deux", "contexte-participe-que:envoyé");
                Expect(t, bridge, "La salle, longue et voûtée, était éclairé.", "l'attribut détaché par une incise", "contexte-attribut:éclairé");
                Expect(t, bridge, "Ils sont sensés le savoir.", "« sensé » devant un infinitif", "contexte-sense-cense:sensés");
                Expect(t, bridge, "Là ou il allait, on le suivait.", "« ou » pour « où »", "contexte-ou:ou");
                Expect(t, bridge, "La lettre que personne n'a encore ouvert attendait.", "…sans pronom entre les deux (30/12)", "contexte-participe-que:ouvert");
                Expect(t, bridge, "Il fallait parler de la lettre que personne n'a encore ouvert.", "…l'antécédent complète un infinitif", "contexte-participe-que:ouvert");
                Expect(t, bridge, "Il fallait parler de la lettre que personne n'a encore ouverte.", "…et accordé, rien");
                Expect(t, bridge, "Une quinzaine de marins avaient pris le large.", "« une quinzaine de » : les deux accords existent");
                Expect(t, bridge, "Depuis huit jours qu'il avait résolu de partir, il ne dormait plus.", "…un « que » de temps n'a pas d'antécédent");
                // Deux sujets reliés par « et », et le groupe sans déterminant (30/12).
                Expect(t, bridge, "La patience et le calme lui donnait du courage.", "deux sujets, verbe au singulier", "contexte-sujets-coordonnes:donnait");
                Expect(t, bridge, "Marthe et Odalric s'en souviendrait-il ?", "…le verbe et son pronom inversé", "contexte-sujets-coordonnes:souviendrait-il");
                Expect(t, bridge, "La patience et le calme lui donnaient du courage.", "…au pluriel, rien");
                Expect(t, bridge, "Un mot et la foule se taisait.", "…« un mot et » n'est pas un sujet");
                Expect(t, bridge, "Le Rouge et le Noir reste un grand roman.", "…un titre garde son singulier");
                Expect(t, bridge, "Il attendait, paupières fermés.", "un nom sans déterminant et son adjectif", "contexte-groupe-nu:fermés");
                Expect(t, bridge, "Il attendait, paupières fermées.", "…accordé, rien");
                Expect(t, bridge, "La maison, du haut en bas, est placardée d'affiches.", "…« est » n'est pas un nom");
                // Les verbes (30/12).
                Expect(t, bridge, "J'aurai dû te prévenir.", "le futur pour le conditionnel", "contexte-futur-conditionnel:aurai");
                Expect(t, bridge, "Quand j'aurai dû payer, je te le dirai.", "…après « quand », un vrai futur");
                Expect(t, bridge, "Bien que ce fut difficile, il partit.", "le subjonctif imparfait sans accent", "contexte-subjonctif-imparfait:fut");
                Expect(t, bridge, "Ce fut un long hiver.", "…le passé simple, rien");
                Expect(t, bridge, "Fut-ce pour une heure, il viendrait.", "« fut-ce » concessif", "contexte-subjonctif-imparfait:Fut-ce");
                Expect(t, bridge, "— Écoutes, Marthe, je pars.", "l'impératif en -es devant une apostrophe", "contexte-imperatif:Écoutes");
                Expect(t, bridge, "— Portes, fenêtres, tout était clos.", "…un nom, rien");
                Expect(t, bridge, "Elle mourrait de faim et tremblait.", "le conditionnel dans un récit à l'imparfait", "contexte-courrait:mourrait");
                Expect(t, bridge, "Il savait qu'il mourrait bientôt.", "…le futur dans le passé, rien");
                Expect(t, bridge, "Il l'enjoignit de se taire.", "enjoindre à quelqu'un", "contexte-construction:l'enjoignit");
                Expect(t, bridge, "Il lui répugnait de mentir.", "…« il lui répugne de » est juste");
                Expect(t, bridge, "La lettre, écrite la veille, dans lequel il avouait tout, brûla.", "« lequel » sans nom masculin devant lui", "contexte-lequel:lequel");
                Expect(t, bridge, "La maison de mon père, dans laquelle j'ai grandi, est vendue.", "…un nom plus loin s'accorde : rien");
                // Le dernier lot avant gel (30/12).
                Expect(t, bridge, "Il avait l'air d'un enfant prit en flagrant délit.", "« prit » pour le participe", "contexte-pris:prit");
                Expect(t, bridge, "Le garde le prit en flagrant délit.", "…le passé simple et son complément : rien");
                Expect(t, bridge, "Il avait neuf-cent ans.", "« cent » multiplié devant un nom", "contexte-cents:neuf-cent");
                Expect(t, bridge, "Il ouvrit le livre à la page deux cent.", "…un rang : rien");
                Expect(t, bridge, "Il mourrait d'envie de la revoir.", "« mourrait d'envie », seul dans sa phrase", "contexte-courrait:mourrait");
                Expect(t, bridge, "Sans elle, il mourrait de faim.", "…un vrai conditionnel : rien");
                Expect(t, bridge, "— Écoutes, après tout, ce n'est pas si grave.", "« Écoutes » sans nom propre derrière", "contexte-imperatif:Écoutes");
                Expect(t, bridge, "— J'aurai jamais cru ça de lui.", "le futur avec une négation sans « ne »", "contexte-futur-conditionnel:aurai");
                Expect(t, bridge, "J'aurai pas fini avant demain.", "…un vrai futur : rien");
                Expect(t, bridge, "Il l'intima au silence.", "intimer quelque chose à quelqu'un", "contexte-construction:l'intima au");
                Expect(t, bridge, "Il l'enjoignit à se taire.", "enjoindre à quelqu'un de", "contexte-construction:l'enjoignit à");
                Expect(t, bridge, "Il la réduisit au silence.", "…« réduire au silence » : rien");
                // Les deux accords existent, le sujet est ailleurs : rien.
                Expect(t, bridge, "La plupart des lampes s'allumaient.", "« la plupart des » : les deux accords existent");
                Expect(t, bridge, "Une foule de gens attendait.", "« une foule de gens attendait »");
                Expect(t, bridge, "Une foule de gens attendaient.", "« une foule de gens attendaient »");
                Expect(t, bridge, "Le soir des noces arrivèrent les invités.", "un sujet après le verbe n'est pas une faute du nom de tête");
                Expect(t, bridge, "Je sais bien qu'il le voit.", "« je sais bien que » n'est pas « bien que »");
                Expect(t, bridge, "La preuve qu'il m'a vu est là.", "« la preuve que » ne reprend pas « preuve »");
                // Ce que Grammalecte relevait déjà ne l'est qu'une fois, sous son nom.
                var once = Rules(bridge, "Les lampes de l'estuaire s'allumait une à une.");
                t.Check(once.Count == 1 && !GrammarChecker.IsContext(once[0].RuleId), "ce que Grammalecte relevait déjà ne l'est qu'une fois (" + once.Count + ")");
                // Le niveau : À vérifier, jamais Faute ; « après que » en dialogue : Style.
                var text = "Les lampes du vieux port s'allumait une à une.";
                var findings = GrammarChecker.ToFindings(Rules(bridge, text), OffsetMapper.Build(text));
                var roman = ProofProfile.Roman();
                roman.SetLevel(ProofFamily.Grammar, ProofLevel.Fault);
                t.Check(findings.Count == 1 && findings[0].Doubtful && findings[0].Suggestions.Count == 1 && findings[0].Suggestions[0] == "allumaient"
                    && roman.LevelOf(findings[0]) == ProofLevel.Verify, "une règle de contexte : une seule proposition (« allumaient »), niveau « À vérifier » même quand la grammaire est en Faute");
                t.Check(findings[0].Message.Contains("les lampes") || findings[0].Message.Contains("Les lampes"), "le message nomme le sujet supposé : " + findings[0].Message);
                var group = new ProofGroup { Level = roman.LevelOf(findings[0]) };
                group.Findings.Add(findings[0]);
                group.Findings.Add(findings[0]);
                t.Check(!ProofGroups.CanFixAll(group, null), "jamais de correction en lot");
                t.Equal("Verbe et sujet séparés par un complément", ProofGroups.RuleTitle("contexte-sujet-verbe"), "la règle a son nom pour l'auteur");
                const string spoken = "— Après qu'il soit parti, j'ai fermé.";
                var inDialogue = GrammarChecker.ToFindings(Rules(bridge, spoken), OffsetMapper.Build(spoken));
                t.Check(inDialogue.Count == 1 && inDialogue[0].Category == FindingCategory.Style, "« après que » suivi du subjonctif dans un dialogue : un relevé de style");
                const string told = "Après qu'il soit parti, elle ferma.";
                var inNarration = GrammarChecker.ToFindings(Rules(bridge, told), OffsetMapper.Build(told));
                t.Check(inNarration.Count == 1 && inNarration[0].Category == FindingCategory.Grammar, "…et de grammaire dans le récit");
                // La grammaire éteinte : les règles de contexte se taisent aussi.
                var off = bridge.CheckAsync(text, GrammalecteOptions.Effective(null, false, true), CancellationToken.None);
                t.Check(bridge.ContextIssue.Length == 0, "module en état : aucune panne annoncée");
                t.Check(off.Wait(60000) && !off.Result.Exists(delegate(BridgeError e) { return GrammarChecker.IsContext(e.RuleId); }), "grammaire éteinte, typographie allumée : aucune règle de contexte");
            }
            finally
            {
                bridge.Dispose();
            }
            Broken(t);
        }

        private static List<BridgeError> Rules(GrammalecteBridge bridge, string text)
        {
            var task = bridge.CheckAsync(text, GrammalecteOptions.Effective(null, true, false), CancellationToken.None);
            return task.Wait(60000) ? task.Result : new List<BridgeError>();
        }

        private static void Expect(Harness t, GrammalecteBridge bridge, string text, string label, params string[] expected)
        {
            var got = new List<string>();
            foreach (var error in Rules(bridge, text))
                if (error.Start >= 0 && error.End <= text.Length && error.End > error.Start)
                    got.Add((GrammarChecker.IsContext(error.RuleId) ? error.RuleId : "grammalecte") + ":" + text.Substring(error.Start, error.End - error.Start));
            t.Equal(string.Join("|", expected), string.Join("|", got.ToArray()), label);
        }

        private static string Python(string arguments, string input, out string errors, out int code)
        {
            var start = new ProcessStartInfo(GrammalecteBridge.PythonPath, arguments)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = Process.Start(start))
            {
                var error = new StringBuilder();
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) error.AppendLine(e.Data); };
                process.BeginErrorReadLine();
                if (input != null)
                {
                    var bytes = new UTF8Encoding(false).GetBytes(input);
                    process.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                }
                process.StandardInput.Close();
                var output = process.StandardOutput.ReadToEnd();
                if (!process.WaitForExit(120000)) { try { process.Kill(); } catch (Exception) { } }
                else process.WaitForExit(); // laisse arriver la fin de la sortie d'erreur
                code = process.HasExited ? process.ExitCode : -1;
                errors = error.ToString();
                return output;
            }
        }

        /// <summary>Le calibrage du module : vingt phrases justes par règle, aucune relevée ; les fautives
        /// relevées ; la durée proportionnelle.</summary>
        private static void Calibration(Harness t)
        {
            var script = Path.Combine(Path.GetDirectoryName(GrammalecteBridge.ScriptPath), "marabook_context.py");
            string errors;
            int code;
            var output = Python("-I \"" + script + "\"", null, out errors, out code);
            var last = "";
            var duration = "";
            foreach (var line in output.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("durée", StringComparison.Ordinal)) duration = trimmed;
                if (trimmed.Length > 0) last = trimmed;
            }
            t.Check(code == 0 && last == "OK", "le calibrage du module : phrases justes tues, phrases fautives relevées (" + last + ")");
            // « durée : 560 mots 4 ms, 5600 mots 41 ms » : dix fois plus de mots, pas plus de trente fois le temps.
            var numbers = new List<double>();
            foreach (var part in duration.Split(' ', ','))
            {
                double value;
                if (double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)) numbers.Add(value);
            }
            t.Check(numbers.Count == 4 && numbers[3] <= Math.Max(30, numbers[1]) * 30, "un paragraphe de 5 000 mots : la durée reste proportionnelle (" + duration + ")");
        }

        /// <summary>Module abîmé : la grammaire d'origine répond toujours.</summary>
        private static void Broken(Harness t)
        {
            var real = Path.GetDirectoryName(GrammalecteBridge.ScriptPath);
            var folder = Path.Combine(Path.GetTempPath(), "marabook-test-contexte-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                foreach (var name in new[] { "marabook_grammar.py", "marabook_filters.py", "marabook_style.py" })
                    File.Copy(Path.Combine(real, name), Path.Combine(folder, name));
                File.WriteAllText(Path.Combine(folder, "marabook_context.py"), "def find(:\n    ceci n'est pas du Python\n", new UTF8Encoding(false));
                var launch = "import sys; sys.path.insert(0, r'" + folder + "'); sys.path.append(r'" + real + "'); import marabook_grammar; marabook_grammar.main()";
                string errors;
                int code;
                var output = Python("-I -c \"" + launch + "\"", "{\"id\": 7, \"text\": \"Les chat mange. Les lampes du vieux port s'allumait.\"}\n{\"quit\": true}\n", out errors, out code);
                t.Check(output.Contains("\"context\": false") && output.Contains("\"contextError\""), "module abîmé : la ligne « ready » le dit, avec la raison");
                // Par le vrai pont : Grammalecte prêt, la panne lisible.
                // Le Python embarqué fixe ses chemins : un lanceur met le dossier abîmé devant le vrai.
                File.WriteAllText(Path.Combine(folder, "pont.py"), launch.Replace("; ", "\n") + "\n", new UTF8Encoding(false));
                var broken = new GrammalecteBridge { ScriptFile = Path.Combine(folder, "pont.py") };
                try
                {
                    var task = broken.CheckAsync("Les chat mange.", GrammalecteOptions.Effective(null, true, false), CancellationToken.None);
                    t.Check(task.Wait(60000) && task.Result.Count == 1 && broken.State == BridgeState.Ready, "le pont d'un module abîmé répond : Grammalecte relève l'accord");
                    t.Check(broken.ContextIssue.Length > 0 && broken.ContextIssue.Contains("SyntaxError"), "…et dit que les règles de contexte ne répondent pas, avec la raison (" + broken.ContextIssue + ")");
                }
                finally { broken.Dispose(); }
                t.Check(output.Contains("\"ready\": true") && output.Contains("\"id\": 7") && output.Contains("\"errors\"") && output.Contains("g3__") && !output.Contains("contexte-"),
                    "module de contexte abîmé : Grammalecte répond comme avant, sans les règles de contexte");
                t.Check(errors.Contains("grammaire en contexte ignor"), "…et le pont le dit une fois sur sa sortie d'erreur");
            }
            finally { try { Directory.Delete(folder, true); } catch (Exception) { } }
        }
    }
}
