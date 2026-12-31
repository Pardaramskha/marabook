using System;
using System.Collections.Generic;
using System.Threading;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C119 — l'analyse du livre (2.2.0, lot 5) : le cache par écrit, l'annulation, les noms
    /// inconnus et leurs voisins, les groupes du livre, « corriger dans tout le livre ». Textes inventés.</summary>
    public static class BookProofTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C119 — analyse du livre : cache, annulation, noms inconnus, voisins, groupes (2.2.0)");
            Cache(t);
            Cancel(t);
            Ignored(t);
            Names(t);
            Near(t);
            Groups(t);
            Replace(t);
            Excerpts(t);
        }

        /// <summary>Un vérificateur d'orthographe de poche : ces mots-là sont inconnus.</summary>
        private sealed class Pocket : IChecker
        {
            private readonly HashSet<string> _unknown;
            public int Calls;
            public Pocket(params string[] unknown) { _unknown = new HashSet<string>(unknown, StringComparer.OrdinalIgnoreCase); }
            public string Id { get { return "spelling"; } }
            public string Label { get { return "Orthographe de poche"; } }
            public FindingCategory Category { get { return FindingCategory.Spelling; } }
            public CheckerScope Scope { get { return CheckerScope.ParagraphLocal; } }
            public List<Finding> Check(TextDocument document, StyleSheet styles) { throw new NotSupportedException(); }
            public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
            {
                Calls++;
                var findings = new List<Finding>();
                var text = PivotEdit.FlatText(paragraph);
                var at = 0;
                while (at < text.Length)
                {
                    if (!char.IsLetter(text[at])) { at++; continue; }
                    var end = at;
                    while (end < text.Length && char.IsLetter(text[end])) end++;
                    var word = text.Substring(at, end - at);
                    if (_unknown.Contains(word))
                        findings.Add(new Finding { Start = at, Length = word.Length, Word = word, Category = FindingCategory.Spelling, CheckerId = Id, Message = "Mot inconnu" });
                    at = end;
                }
                return findings;
            }
        }

        private static TextDocument Document(params string[] paragraphs)
        {
            var document = new TextDocument();
            document.Paragraphs.Clear();
            foreach (var text in paragraphs)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = text });
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }

        private static BookText Text(string id, string title, params string[] paragraphs)
        {
            var document = Document(paragraphs);
            return new BookText { Id = id, Title = title, Document = document, Stamp = BookProof.StampOf(document, null, null) };
        }

        private static CheckerHost Host(IChecker checker)
        {
            var host = new CheckerHost();
            host.Add(checker);
            return host;
        }

        private static void Cache(Harness t)
        {
            var pocket = new Pocket("Almérine", "Orvelin");
            var host = Host(pocket);
            var book = new BookProof();
            var texts = new List<BookText>
            {
                Text("a", "Le port", "Almérine referma la grille.", "Le vent tournait."),
                Text("b", "La lettre", "Orvelin compta les lampes. Almérine attendait."),
                Text("c", "Le phare", "Rien à signaler ici.")
            };
            var steps = new List<string>();
            var first = book.Run(texts, host, null, delegate(int done, int total) { steps.Add(done + "/" + total); }, CancellationToken.None);
            t.Check(first.Alerts.Count == 3 && first.Texts == 3 && first.Reused == 0 && !first.Cancelled, "première analyse : trois écrits lus, trois alertes");
            t.Equal("1/3 2/3 3/3", string.Join(" ", steps.ToArray()), "la progression, écrit par écrit");
            t.Check(first.Alerts[0].ItemId == "a" && first.Alerts[0].ItemTitle == "Le port" && first.Alerts[0].Text == "Almérine"
                && first.Alerts[0].Excerpt == "Almérine referma la grille.", "une alerte dit son écrit, son texte et sa phrase");

            // Sans changement : rien n'est relu, les copies ne sont même pas demandées.
            var calls = pocket.Calls;
            foreach (var text in texts) text.Document = null;
            var second = book.Run(texts, host, null, null, CancellationToken.None);
            t.Check(second.Alerts.Count == 3 && second.Reused == 3 && pocket.Calls == calls, "seconde analyse sans changement : tout vient du cache, aucun écrit relu");

            // Un écrit modifié : lui seul est relu.
            texts[1] = Text("b", "La lettre", "Orvelin compta les lampes.");
            var third = book.Run(texts, host, null, null, CancellationToken.None);
            t.Check(third.Alerts.Count == 2 && third.Reused == 2 && pocket.Calls == calls + 1, "un écrit modifié : lui seul est relu");

            // Renommé : le résultat reste, le titre suit.
            texts[0].Title = "Le vieux port";
            var renamed = book.Run(texts, host, null, null, CancellationToken.None);
            t.Check(renamed.Reused == 3 && renamed.Alerts[0].ItemTitle == "Le vieux port", "un écrit renommé garde son résultat et prend son nouveau titre");

            // Supprimé : il quitte le cache.
            texts.RemoveAt(0);
            var removed = book.Run(texts, host, null, null, CancellationToken.None);
            t.Check(removed.Alerts.Count == 1 && !book.Has("a", "x") && book.Has("b", texts[0].Stamp), "un écrit supprimé quitte le livre et le cache");

            // Tout invalider.
            book.Invalidate();
            t.Check(!book.Has("b", texts[0].Stamp), "« tout relire » vide le cache");
            foreach (var text in texts) text.Document = null;
            var blind = book.Run(texts, host, null, null, CancellationToken.None);
            t.Check(blind.Alerts.Count == 0 && blind.Texts == 2, "un écrit sans copie et hors cache est sauté, sans plantage");

            var empty = book.Run(new List<BookText>(), host, null, null, CancellationToken.None);
            t.Check(empty.Alerts.Count == 0 && empty.Texts == 0, "un livre sans écrit");
            t.Check(BookProof.StampOf(Document("a"), null, null) != BookProof.StampOf(Document("b"), null, null)
                && BookProof.StampOf(Document("a"), new[] { "mot" }, null) != BookProof.StampOf(Document("a"), null, null),
                "l'empreinte change avec le texte et avec ce qui est écarté dans l'écrit");
        }

        private static void Cancel(Harness t)
        {
            var book = new BookProof();
            var host = Host(new Pocket("Orvelin"));
            var texts = new List<BookText> { Text("a", "Un", "Orvelin."), Text("b", "Deux", "Orvelin."), Text("c", "Trois", "Orvelin.") };
            var source = new CancellationTokenSource();
            var result = book.Run(texts, host, null, delegate(int done, int total) { if (done == 1) source.Cancel(); }, source.Token);
            t.Check(result.Cancelled && result.Texts == 1 && result.Alerts.Count == 1, "annulée après le premier écrit : elle s'arrête là");
            t.Check(book.Has("a", texts[0].Stamp) && !book.Has("b", texts[1].Stamp), "ce qui est lu reste en cache pour la reprise");
            var resumed = book.Run(texts, host, null, null, CancellationToken.None);
            t.Check(!resumed.Cancelled && resumed.Reused == 1 && resumed.Alerts.Count == 3, "la reprise ne relit que le reste");
        }

        private static void Ignored(Harness t)
        {
            var book = new BookProof();
            var host = Host(new Pocket("Orvelin"));
            var kept = Text("a", "Un", "Orvelin dort.");
            var silenced = Text("b", "Deux", "Orvelin veille.");
            silenced.ItemIgnored = new List<string> { "Orvelin" };
            silenced.Stamp = BookProof.StampOf(silenced.Document, silenced.ItemIgnored, null);
            var result = book.Run(new List<BookText> { kept, silenced }, host, null, null, CancellationToken.None);
            t.Check(result.Alerts.Count == 1 && result.Alerts[0].ItemId == "a", "un mot écarté dans UN écrit se tait là, pas ailleurs");
            host.ProjectIgnored.Add("Orvelin");
            book.Invalidate();
            t.Equal(0, book.Run(new List<BookText> { kept, silenced }, host, null, null, CancellationToken.None).Alerts.Count, "écarté dans le projet : nulle part");
        }

        private static List<BookAlert> Alerts(params string[] paragraphs)
        {
            var words = new List<string>();
            foreach (var paragraph in paragraphs)
                foreach (var word in paragraph.Split(' ', '.', ',', '\''))
                    if (word.Length > 0 && (word.IndexOf('é') >= 0 || word.StartsWith("Alm", StringComparison.Ordinal) || word.StartsWith("Orv", StringComparison.Ordinal)
                        || word == "ensoufré" || word == "Ensoufré" || word == "maisno" || word == "Tassegrain")) words.Add(word);
            var book = new BookProof();
            return book.Run(new List<BookText> { Text("a", "Le port", paragraphs) }, Host(new Pocket(words.ToArray())), null, null, CancellationToken.None).Alerts;
        }

        private static void Names(Harness t)
        {
            var alerts = Alerts(
                "Le vieux Tassegrain salua Almérine. Almérine sourit.",
                "Orvelin compta les lampes, puis Almérine partit avec Orvelin.",
                "Un vent ensoufré montait. Le ciel ensoufré pesait. Ensoufré, le port dormait.",
                "La maisno brûlait.",
                "La lettre portait le nom d'Almerine.");
            var names = BookProof.Names(alerts, null, null);
            var words = new List<string>();
            foreach (var name in names) words.Add(name.Word + " " + name.Count);
            t.Equal("Almérine 3, ensoufré 3, Orvelin 2, Almerine 1, Tassegrain 1", string.Join(", ", words.ToArray()),
                "les noms (capitale hors tête de phrase) et les mots répétés trois fois, par nombre ; une coquille isolée n'y est pas");
            var almerine = names.Find(delegate(UnknownName n) { return n.Word == "Almerine"; });
            t.Check(almerine.Neighbour == "Almérine" && !almerine.Suggested, "« Almerine » montre son voisin « Almérine » et n'est jamais coché d'office");
            t.Check(names[0].Neighbour == null && names[0].Suggested, "le nom fréquent est coché d'office, sans voisin");
            t.Check(!names.Find(delegate(UnknownName n) { return n.Word == "Tassegrain"; }).Suggested, "un nom vu une seule fois n'est pas coché d'office");
            t.Equal("Orvelin compta les lampes, puis Almérine partit avec Orvelin.", names.Find(delegate(UnknownName n) { return n.Word == "Orvelin"; }).First.Excerpt,
                "le premier passage");
            t.Equal("ensoufré", names[1].Word, "la graphie hors tête de phrase l'emporte sur la capitale de début de phrase");

            var rest = BookProof.Findings(alerts, names);
            t.Check(rest.Count == 1 && rest[0].Text == "maisno", "les relevés gardent le reste : la coquille");

            var fixing = BookProof.Names(alerts, new HashSet<string> { BookProof.NameKey("Almerine") }, null);
            t.Check(fixing.Count == 4 && BookProof.Findings(alerts, fixing).Count == 2, "« à corriger » : le mot quitte les noms et rejoint les relevés");

            // Le voisin déjà enseigné : il n'a plus d'alerte, mais il reste un voisin.
            var later = Alerts("La lettre portait le nom d'Almerine.");
            var taught = BookProof.Names(later, null, new[] { "Almérine" });
            t.Check(taught.Count == 1 && taught[0].Neighbour == "Almérine" && !taught[0].Suggested, "un mot déjà enseigné reste le voisin d'une faute");
            t.Equal(0, BookProof.Names(new List<BookAlert>(), null, null).Count, "un livre sans nom inconnu");
        }

        private static void Near(Harness t)
        {
            t.Check(BookProof.Near("Almerine", "Almérine"), "aux accents près");
            t.Check(BookProof.Near("almérine", "Almérine"), "à la capitale près");
            t.Check(BookProof.Near("Tassegrain", "Tasegrain"), "une lettre ôtée");
            t.Check(BookProof.Near("Tassegrain", "Tassegrian"), "deux lettres échangées");
            t.Check(BookProof.Near("Orvelin", "Orvelan"), "une lettre changée");
            t.Check(!BookProof.Near("Orvelin", "Orvanel"), "deux lettres changées : un autre nom");
            t.Check(!BookProof.Near("Lia", "Lio"), "un nom court à une lettre près : un autre nom");
            t.Check(!BookProof.Near("", "Orvelin") && !BookProof.Near("Orvelin", "Capitainerie"), "rien de commun");
        }

        private static void Groups(Harness t)
        {
            var book = new BookProof();
            var texts = new List<BookText> { Text("a", "Un", "La maisno brûle.", "Le jradin dort."), Text("b", "Deux", "Une maisno vide.") };
            var alerts = book.Run(texts, Host(new Pocket("maisno", "jradin")), null, null, CancellationToken.None).Alerts;
            foreach (var alert in alerts) alert.Finding.Level = ProofLevel.Fault;
            var groups = BookProof.Groups(alerts, ProofLevel.Fault, null);
            t.Check(groups.Count == 2 && groups[0].Title == "maisno" && groups[0].Alerts.Count == 2 && groups[0].Alerts[1].ItemId == "b",
                "le même mot dans deux écrits : un seul groupe, les plus nombreux d'abord");
            t.Equal(0, BookProof.Groups(alerts, ProofLevel.Verify, null).Count, "un niveau sans alerte : aucun groupe");
            var rule = new List<BookAlert>
            {
                new BookAlert { ItemId = "a", Text = "de la tête", Finding = new Finding { RuleId = "locution-la-tete", Level = ProofLevel.Fault, Category = FindingCategory.Grammar, Message = "x" } },
                new BookAlert { ItemId = "b", Text = "de la tête", Finding = new Finding { RuleId = "locution-la-tete", Level = ProofLevel.Fault, Category = FindingCategory.Grammar, Message = "x" } }
            };
            var named = BookProof.Groups(rule, ProofLevel.Fault, delegate(Finding f) { return "Locution"; });
            t.Check(named.Count == 1 && named[0].Title == "Locution", "une règle prend le nom que le panneau lui donne");
        }

        private static void Replace(Harness t)
        {
            var document = Document("La lettre d'Almerine. Almerine dort.", "Les Almerines, non. Almerinette non plus.", "Rien.");
            t.Equal(2, BookProof.ReplaceWord(document, "Almerine", "Almérine"), "deux passages remplacés");
            t.Equal("La lettre d'Almérine. Almérine dort.", PivotEdit.FlatText(document.Paragraphs[0]), "mot entier, élision comprise");
            t.Equal("Les Almerines, non. Almerinette non plus.", PivotEdit.FlatText(document.Paragraphs[1]), "jamais au milieu d'un autre mot");
            t.Equal(0, BookProof.ReplaceWord(document, "Almerine", "Almérine"), "une seconde fois : plus rien");
            t.Equal(0, BookProof.ReplaceWord(null, "a", "b") + BookProof.ReplaceWord(document, "", "b"), "sans document ou sans mot : rien");
            var styled = new TextDocument();
            styled.Paragraphs.Clear();
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = "Voici Alme" });
            paragraph.Runs.Add(new TextRun { Text = "rine", Bold = true });
            paragraph.Runs.Add(new TextRun { Text = " enfin." });
            styled.Paragraphs.Add(paragraph);
            t.Check(BookProof.ReplaceWord(styled, "Almerine", "Almérine") == 1 && PivotEdit.FlatText(paragraph) == "Voici Almérine enfin.", "un mot coupé par un changement de style");
        }

        private static void Excerpts(Harness t)
        {
            int at;
            var text = "Le vent tournait. Orvelin compta les lampes. La nuit vint.";
            t.Equal("Orvelin compta les lampes.", BookProof.Sentence(text, 18, 7, out at), "la phrase du passage");
            t.Equal(0, at, "et la place du passage dans l'extrait");
            var longText = new string('a', 200) + " Orvelin " + new string('b', 200);
            var cut = BookProof.Sentence(longText, 201, 7, out at);
            t.Check(cut.StartsWith("…", StringComparison.Ordinal) && cut.EndsWith("…", StringComparison.Ordinal) && cut.Length < 160 && cut.Substring(at, 7) == "Orvelin",
                "une phrase interminable est coupée des deux côtés, le passage reste à sa place");
            t.Equal("Seul.", BookProof.Sentence("Seul.", 0, 4, out at), "un écrit d'une phrase");
        }
    }
}
