using System;
using System.Collections.Generic;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C116 — le regroupement du panneau de correction (2.2.0, lot 2), sans fenêtre.</summary>
    public static class ProofGroupsTests
    {
        private static TextDocument Doc(params string[] lines)
        {
            var document = new TextDocument();
            foreach (var line in lines)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = line });
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }

        private static Finding At(TextDocument document, int paragraph, string passage, FindingCategory category, string rule, ProofLevel level, params string[] suggestions)
        {
            var text = PivotEdit.FlatText(document.Paragraphs[paragraph]);
            var start = text.IndexOf(passage, StringComparison.Ordinal);
            var finding = new Finding
            {
                ParagraphIndex = paragraph, Start = start, Length = passage.Length, Category = category, RuleId = rule, Level = level,
                Word = category == FindingCategory.Spelling ? passage : "", Message = "Le verbe ne s'accorde pas avec son sujet. Vérifiez la phrase entière."
            };
            finding.Suggestions.AddRange(suggestions);
            return finding;
        }

        /// <summary>Les règles à correction exacte (lot 3) : chacune la sienne, sans capitale rendue.</summary>
        private static void ExactFixes(Harness t)
        {
            var document = TextDocument.FromPlainText("— Jamais ! Ricana-t-il.\n— Assez ! Souffla-t-elle.\n— Bien.");
            var checker = new DialogueProofChecker();
            var findings = checker.Check(document, null);
            foreach (var finding in findings) finding.Level = ProofLevel.Fault;
            var grouping = ProofGroups.Build(findings, document);
            t.Equal(1, grouping.Groups.Count, "deux capitales d'incise : un groupe");
            if (grouping.Groups.Count != 1) return;
            var group = grouping.Groups[0];
            t.Equal("Capitale en tête d'incise", group.Title, "…qui porte le nom de la règle");
            t.Check(ProofGroups.CommonFix(group, null) == null && ProofGroups.CanFixAll(group, null), "pas de correction commune, mais « Corriger les 2 » s'offre : chacune porte la sienne");
            var touched = new List<int>();
            t.Equal(2, ProofGroups.Apply(document, ProofGroups.Replacements(group, document, null), touched), "les deux passages sont corrigés");
            t.Equal("— Jamais ! ricana-t-il.\n— Assez ! souffla-t-elle.\n— Bien.", document.ToPlainText(), "…sans que la capitale du passage soit rendue à la correction");
        }

        public static void Run(Harness t)
        {
            t.Suite("C116 — panneau de correction : groupes, noms inconnus, corriger les N (2.2.0)");
            ExactFixes(t);
            var document = Doc(
                "Le jardinnier salua Orvelin devant la grille. Jardinnier depuis vingt ans, il connaissait Orvelin.",
                "Demanda-telle un jour à Orvelin ? Les lampe du quai brillaient.",
                "Le jardinnier demanda-telle heure il était, et Vernoux répondit lentement.");
            var findings = new List<Finding>
            {
                At(document, 0, "jardinnier", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(document, 0, "Orvelin", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(document, 0, "Jardinnier", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(document, 1, "Demanda-telle", FindingCategory.Grammar, "locution-t-inversion", ProofLevel.Fault, "Demanda-t-elle"),
                At(document, 1, "Orvelin", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(document, 1, "lampe", FindingCategory.Grammar, "g2__gn_les_1m__b1_a1_1", ProofLevel.Verify, "lampes", "la lampe"),
                At(document, 2, "jardinnier", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(document, 2, "demanda-telle", FindingCategory.Grammar, "locution-t-inversion", ProofLevel.Fault, "demanda-t-elle"),
                At(document, 2, "Vernoux", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(document, 2, "lentement", FindingCategory.Style, "style-adverb", ProofLevel.Style),
            };
            // La seconde occurrence d'« Orvelin » du premier paragraphe.
            var second = At(document, 0, "Orvelin", FindingCategory.Spelling, "spelling", ProofLevel.Fault);
            second.Start = PivotEdit.FlatText(document.Paragraphs[0]).LastIndexOf("Orvelin", StringComparison.Ordinal);
            findings.Insert(3, second);

            var grouping = ProofGroups.Build(findings, document);
            t.Equal(2, grouping.Names, "deux noms inconnus : Orvelin et Vernoux (une capitale, ailleurs qu'en tête de phrase)");
            t.Equal(4, grouping.NameFindings.Count, "leurs quatre alertes sont mises de côté");
            t.Equal(5, grouping.CountAt(ProofLevel.Fault), "…et ne comptent pas dans les Fautes : 3 « jardinnier » + 2 « -telle »");
            t.Equal(1, grouping.CountAt(ProofLevel.Verify), "une alerte à vérifier");
            t.Equal(1, grouping.CountAt(ProofLevel.Style), "une remarque de style");
            var faults = grouping.At(ProofLevel.Fault);
            t.Check(faults.Count == 2 && faults[0].Title == "jardinnier" && faults[0].Count == 3 && faults[1].Count == 2,
                "par mot pour l'orthographe (capitale pliée), par règle pour le reste, dans l'ordre du texte");
            t.Equal("Demanda-telle", faults[1].Title, "une règle dont le passage est partout le même prend ce passage pour titre");
            t.Check(grouping.At(ProofLevel.Verify)[0].Title == "lampe" && grouping.At(ProofLevel.Style)[0].Title == "Adverbe en -ment : lentement",
                "titres lisibles : le passage, ou le nom de la remarque");
            foreach (var group in grouping.Groups)
                t.Check(group.Title.IndexOf("__", StringComparison.Ordinal) < 0 && group.Title.IndexOf("locution-", StringComparison.Ordinal) < 0 && group.Title.Length > 0,
                    "le titre « " + group.Title + " » n'est pas un identifiant de règle");
            // Ordre stable : deux constructions rendent la même liste.
            var again = ProofGroups.Build(findings, document);
            var same = again.Groups.Count == grouping.Groups.Count;
            for (var i = 0; same && i < again.Groups.Count; i++) same = again.Groups[i].Key == grouping.Groups[i].Key;
            t.Check(same, "l'ordre est stable d'une passe à l'autre");
            t.Equal(11, ProofGroups.Build(findings, document, false).CountAt(ProofLevel.Fault) + 2, "sans mise de côté, les noms restent des fautes");

            // Un mot écrit aussi sans capitale n'est pas un nom.
            var mixed = Doc("Elle vit Tomatte au marché. La tomatte était mûre.");
            var mixedFindings = new List<Finding>
            {
                At(mixed, 0, "Tomatte", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(mixed, 0, "tomatte", FindingCategory.Spelling, "spelling", ProofLevel.Fault)
            };
            t.Equal(0, ProofGroups.Build(mixedFindings, mixed).Names, "un mot vu aussi sans capitale n'est pas un nom : c'est une faute");
            var head = Doc("Zorvelle sonna deux fois. « Zorvelle ? » demanda la gardienne. SNCFX fermait.");
            var headFindings = new List<Finding>
            {
                At(head, 0, "Zorvelle", FindingCategory.Spelling, "spelling", ProofLevel.Fault),
                At(head, 0, "SNCFX", FindingCategory.Spelling, "spelling", ProofLevel.Fault)
            };
            t.Equal(0, ProofGroups.Build(headFindings, head).Names, "en tête de phrase seulement, ou tout en capitales : la capitale ne dit rien");

            // La même règle à deux niveaux : deux groupes.
            var two = Doc("Les lampe brillaient. Les barque dormaient.");
            var twoFindings = new List<Finding>
            {
                At(two, 0, "lampe", FindingCategory.Grammar, "g2__gn_les_1m__b1_a1_1", ProofLevel.Fault, "lampes"),
                At(two, 0, "barque", FindingCategory.Grammar, "g2__gn_les_1m__b2_a1_1", ProofLevel.Verify, "barques", "la barque")
            };
            var twoGroups = ProofGroups.Build(twoFindings, two);
            t.Check(twoGroups.Groups.Count == 2 && twoGroups.CountAt(ProofLevel.Fault) == 1 && twoGroups.CountAt(ProofLevel.Verify) == 1,
                "une règle qui donne une faute ici et un doute là fait deux groupes, un par niveau");
            t.Equal("Le verbe ne s'accorde pas avec son sujet", ProofGroups.ShortMessage("Le verbe ne s'accorde pas avec son sujet. Vérifiez."), "le début d'un message : sa première phrase");
            t.Check(ProofGroups.ShortMessage("Une explication fort longue qui ne s'arrête jamais et court sur trois lignes entières sans le moindre point").Length <= 50, "…coupée court si elle est longue");
            t.Equal("g2__gn_les_1m", ProofGroups.RuleName("g2__gn_les_1m__b1_a1_1"), "le nom d'une règle perd son suffixe de position");
            t.Equal("locution-t-inversion", ProofGroups.RuleName("locution-t-inversion"), "…une règle maison garde le sien");

            // ---- corriger les N
            var tGroup = faults[1];
            t.Equal("demanda-t-elle", ProofGroups.CommonFix(tGroup, null), "« Corriger les 2 » : la même correction partout, à la capitale près");
            t.Check(ProofGroups.CommonFix(grouping.At(ProofLevel.Verify)[0], null) == null, "jamais au niveau « À vérifier »");
            t.Check(ProofGroups.CommonFix(faults[0], delegate(Finding f) { return f.ParagraphIndex == 0 ? "jardinier" : "jardinière"; }) == null,
                "pas de « Corriger les N » quand les corrections diffèrent");
            t.Check(ProofGroups.CommonFix(faults[0], delegate(Finding f) { return null; }) == null, "…ni quand une suggestion manque");
            var replacements = ProofGroups.Replacements(tGroup, document, null);
            t.Check(replacements.Count == 2 && replacements[0].ParagraphIndex == 2 && replacements[1].ParagraphIndex == 1, "les remplacements vont de la fin vers le début");
            t.Check(replacements[0].Text == "demanda-t-elle" && replacements[1].Text == "Demanda-t-elle", "la capitale initiale se conserve");
            var spell = ProofGroups.Replacements(faults[0], document, delegate(Finding f) { return "jardinier"; });
            // Le texte bouge avant l'application : le paragraphe 2 est récrit, son occurrence est sautée.
            document.Paragraphs[2].Runs[0].Text = "Le vieux gardien demanda l'heure.";
            var touched = new List<int>();
            t.Equal(2, ProofGroups.Apply(document, spell, touched), "une occurrence dont le texte a changé n'est pas corrigée à l'aveugle");
            t.Equal("Le jardinier salua Orvelin devant la grille. Jardinier depuis vingt ans, il connaissait Orvelin.", PivotEdit.FlatText(document.Paragraphs[0]),
                "les deux autres le sont, capitale gardée");
            t.Check(touched.Count == 1 && touched[0] == 0, "seuls les paragraphes touchés sont annoncés");
            t.Equal("QUATRE À QUATRE", ProofGroups.KeepInitial("QUATRE PAR QUATRE", "quatre à quatre"), "un passage tout en capitales le reste");
            t.Equal("d'Orvelin", ProofGroups.KeepInitial("d'orvelin", "d'Orvelin"), "une correction qui porte sa propre capitale la garde");

            // ---- le parcours
            var ordered = twoGroups.FindingsAt(ProofLevel.Fault);
            t.Check(ProofGroups.Next(ordered, 0, 99, 1) == ordered[0] && ProofGroups.Next(ordered, 0, 0, -1) == ordered[0], "le parcours boucle au bout, dans les deux sens");
            t.Check(ProofGroups.Next(new List<Finding>(), 0, 0, 1) == null && ProofGroups.Build(null, null).Groups.Count == 0, "rien à parcourir, rien à grouper : pas d'erreur");
            // 2 500 alertes : le regroupement reste instantané.
            var big = new TextDocument();
            var bigFindings = new List<Finding>();
            for (var i = 0; i < 3000; i++)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = "Un paragraphe inventé numéro " + i + " avec un motfaux" + (i % 500) + " dedans." });
                big.Paragraphs.Add(paragraph);
                if (i < 2500) bigFindings.Add(At(big, i, "motfaux" + (i % 500), FindingCategory.Spelling, "spelling", ProofLevel.Fault));
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var bigGroups = ProofGroups.Build(bigFindings, big);
            watch.Stop();
            t.Check(bigGroups.Groups.Count == 500 && bigGroups.CountAt(ProofLevel.Fault) == 2500, "2 500 alertes dans 3 000 paragraphes : 500 groupes, tout y est");
            t.Check(watch.ElapsedMilliseconds < 200, "…regroupées en moins de 200 ms (" + watch.ElapsedMilliseconds + " ms)");
        }
    }
}
