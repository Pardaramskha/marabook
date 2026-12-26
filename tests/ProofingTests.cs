using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Marabook.Correction;
using Marabook.Correction.Grammalecte;
using Marabook.History;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C93 — 2.0.0 : la relecture (30/11). Ce qu'un cran d'annulation
    /// change (texte ou autre chose, et où), la plage sans texte qui ne
    /// bloque plus une bascule, le verbe reconnu au dictionnaire, les
    /// synonymes rangés par nature, les « ignorer » qui se défont.</summary>
    public static class ProofingTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C93 — relecture : nature d'un cran d'annulation, bascules, verbes, synonymes par nature, ignorer défait");
            Changes(t);
            Ranges(t);
            Verbs(t);
            Natures(t);
            Unignore(t);
            Order(t);
            NoBreakTyping(t);
            IgnoredHere(t);
        }

        /// <summary>La frappe d'une lettre, comme ComposedView la fait : insertion, passe en direct, corrections
        /// proches du curseur retenues. Rend le texte et déplace le curseur.</summary>
        internal static string LiveType(string flat, ref int caret, string typed, TypographyOptions options)
        {
            flat = flat.Substring(0, caret) + typed + flat.Substring(caret);
            caret += typed.Length;
            var cleaned = Typography.Clean(flat, options, null, 0, false);
            if (cleaned.Text == flat) return flat;
            var ops = CharDiff.Diff(flat, cleaned.Text);
            if (ops == null) return flat;
            int delta;
            bool changed;
            var kept = TypographyLive.Restrict(ops, caret, typed.Length, int.MaxValue, out delta, out changed);
            if (!changed) return flat;
            var sb = new System.Text.StringBuilder();
            foreach (var op in kept) if (op.Type != '-') sb.Append(op.Char);
            caret += delta;
            return sb.ToString();
        }

        private static int Count(string text)
        {
            var n = 0;
            foreach (var c in text) if (c == ' ' || c == ' ') n++;
            return n;
        }

        private static string Shown(string text)
        {
            return text.Replace(' ', '°').Replace(' ', '^');
        }

        internal static void NoBreakTyping(Harness t)
        {
            var options = new TypographyOptions();
            var liveOptions = new TypographyOptions { Spaces = false };
            var samples = new[]
            {
                "— Bonjour, dit-il.",
                "« Bonjour ! » dit-elle : « Non ! »",
                "« Bonjour ! » dit-elle : « Non ? » Puis rien.",
                "Il a 10 % de 12 kg ; oui ? Non ! Quoi : rien",
                "Elle dit : « Viens », puis : « Non ».",
                "Elle dit : « Viens », puis ; « Non »."
            };
            int cases = 0, faulty = 0;
            foreach (var o in new[] { options, liveOptions })
                foreach (var sample in samples)
                    for (var i = 0; i < sample.Length; i++)
                    {
                        if (sample[i] != ' ' && sample[i] != ' ') continue;
                        for (var mode = 0; mode < 3; mode++)
                        {
                            // 0 : le mot qui suit ; 1 : le caractère qui suit ; 2 : tout jusqu'à la fin
                            var end = i + 1;
                            if (mode == 0) while (end < sample.Length && char.IsLetterOrDigit(sample[end])) end++;
                            else if (mode == 1) end = Math.Min(sample.Length, i + 2);
                            else end = sample.Length;
                            if (end == i + 1) continue;
                            var flat = sample.Substring(0, i + 1) + sample.Substring(end);
                            var before = flat;
                            var caret = i + 1;
                            foreach (var c in "ab cd") flat = LiveType(flat, ref caret, c.ToString(), o);
                            var grew = Count(flat) - Count(before);
                            cases++;
                            if (grew >= 2) { faulty++; t.Info("FAUTIF mode " + mode + " [" + Shown(before) + "] @" + (i + 1) + " → [" + Shown(flat) + "]"); }
                        }
                    }
            // LE CAS FAUTIF (01/12/2026, Rémi) : le curseur COLLÉ au signe qui veut une insécable devant lui
            // (« », ! ? ; :) — le mot et son espace effacés d’un coup. La passe repose l’insécable devant le
            // signe, donc AU curseur : elle doit rester DEVANT lui, sinon chaque lettre tapée en reçoit une.
            foreach (var o in new[] { options, liveOptions })
                foreach (var stuck in new[] { "« |»", "Il dit : « |» et sort.", "Quoi| !", "Quoi |!", "Alors|?", "Oui, dit-il|; non.", "Elle|: rien" })
                {
                    var caret = stuck.IndexOf('|');
                    var flat = stuck.Remove(caret, 1);
                    var before = Count(flat);
                    foreach (var c in "abc") flat = LiveType(flat, ref caret, c.ToString(), o);
                    t.Check(Count(flat) <= before + 1 && flat.Contains("abc") && flat.Substring(0, caret).EndsWith("abc", StringComparison.Ordinal),
                        "taper contre un signe à insécable [" + Shown(stuck) + "] → [" + Shown(flat.Insert(caret, "|")) + "] : les lettres restent ensemble, le curseur derrière elles");
                }
            t.Check(cases > 100 && faulty == 0, "un mot ou un signe effacé après une insécable, puis du texte tapé : la passe en direct ne sème aucune insécable de plus (" + cases + " cas)");
            foreach (var start in new[] { "Elle dit : « ", "« ", "Quoi ", "Elle dit ", "— ", "Voilà ! " })
            {
                var caret = start.Length;
                var flat = start;
                foreach (var c in "Salut toi")
                    flat = LiveType(flat, ref caret, c.ToString(), options);
                t.Equal(start + "Salut toi", flat, "taper après [" + Shown(start) + "] : le texte tapé, rien d’autre");
            }
        }

        /// <summary>01/12/2026 : la « Liste des ignorés » — un « Ignorer ici » se retrouve, écrit par écrit.</summary>
        private static void IgnoredHere(Harness t)
        {
            var host = new CheckerHost();
            object first = new object(), second = new object();
            var late = new Finding { ParagraphIndex = 4, Start = 2, Length = 5, CheckerId = "spelling", RuleId = "spelling", Word = "Tezte" };
            var early = new Finding { ParagraphIndex = 1, Start = 9, Length = 3, CheckerId = "grammar", RuleId = "accord" };
            host.IgnoreHere(late, first, "Tezte");
            host.IgnoreHere(early, first, "les chat");
            host.IgnoreHere(new Finding { ParagraphIndex = 0, Start = 0, Length = 2, CheckerId = "spelling", RuleId = "spelling", Word = "Ca" }, second, "Ca");
            var mine = host.HereOf(first);
            t.Equal(2, mine.Count, "deux « Ignorer ici » dans cet écrit, un dans un autre");
            t.Check(ReferenceEquals(mine[0].Finding, early) && mine[0].Excerpt == "les chat", "…rendus dans l’ordre du texte, avec le passage visé");
            host.UnignoreHere(early);
            t.Equal(1, host.HereOf(first).Count, "réactiver l’un le retire de la liste");
            t.Equal(1, host.HereOf(second).Count, "…sans toucher à ceux de l’autre écrit");
            host.GlobalIgnored.Add("Kaladin");
            host.UnignoreEverywhere("kaladin");
            t.Equal(0, host.GlobalIgnored.Count, "un mot ignoré partout se réactive, casse pliée");
        }

        /// <summary>01/12/2026 : l'ordre et le tri des suggestions d'orthographe.</summary>
        private static void Order(Harness t)
        {
            var ca = SuggestionOrder.Arrange("Ca", new List<string> { "Cas", "ÇÀ", "Çà", "CA", "Ça", "Car" }, false);
            t.Equal("Ça", ca[0], "« Ca » : « Ça », au seul accent de l'initiale près, passe en tête");
            t.Check(!ca.Contains("ÇÀ") && !ca.Contains("CA"), "…et aucun mot tout en capitales");
            t.Equal(4, ca.Count, "…le reste garde son ordre");
            t.Equal("Cas", ca[1], "…« Cas » suit");
            t.Equal("État", SuggestionOrder.Arrange("Etat", new List<string> { "Étau", "État" }, true)[0], "« Etat » : « État » d'abord");
            t.Check(SuggestionOrder.Arrange("OTAN", new List<string> { "ÔTAN", "OTAN" }, true).Count == 2, "un mot écrit en capitales garde ses suggestions en capitales");
            var mid = SuggestionOrder.Arrange("consiente", new List<string> { "consciente", "Consciente", "consente", "Constante" }, true);
            t.Check(!mid.Contains("Consciente"), "au cœur d'une phrase : pas « Consciente » à côté de « consciente »");
            t.Check(mid.Contains("Constante"), "…mais une majuscule sans jumelle en minuscules reste (un nom propre)");
            t.Check(SuggestionOrder.Arrange("consiente", new List<string> { "consciente", "Consciente" }, false).Count == 2, "en tête de phrase, les deux restent");
            t.Check(SuggestionOrder.Arrange("Consiente", new List<string> { "Consciente" }, true).Count == 1, "un mot écrit avec sa majuscule garde la sienne");

            t.Check(SuggestionOrder.MidSentence("Elle était consiente du danger.", 11), "au milieu d'une phrase : au cœur");
            t.Check(!SuggestionOrder.MidSentence("consiente du danger.", 0), "en tête de paragraphe : pas au cœur");
            t.Check(!SuggestionOrder.MidSentence("Il part. consiente du danger.", 9), "après un point : pas au cœur");
            t.Check(!SuggestionOrder.MidSentence("— consiente du danger.", 2), "en tête de réplique : pas au cœur");
            t.Check(SuggestionOrder.MidSentence("Oui, dit-il — consiente du danger — et il sortit.", 14), "une incise entre tirets : au cœur");
            t.Check(SuggestionOrder.MidSentence("« Tu viens ? » demmanda-t-elle.", 15), "une incise après la réplique refermée : au cœur");
            t.Check(!SuggestionOrder.MidSentence("Tu viens ? demmanda-t-elle.", 11), "…sans guillemet fermant, c'est une nouvelle phrase");

            var engine = SpellDictionary.Default;
            if (engine == null) { t.Info("dictionnaire absent : suggestions réelles sautées"); return; }
            t.Equal("Ça", SuggestionOrder.Arrange("Ca", engine.Suggest("Ca"), false)[0], "le vrai dictionnaire : « Ca » propose « Ça » d'abord");
            var real = SuggestionOrder.Arrange("consiente", engine.Suggest("consiente"), true);
            t.Check(real.Contains("consciente") && !real.Contains("Consciente"), "le vrai dictionnaire : « consiente » propose « consciente », sans « Consciente »");
        }

        private static TextDocument Sample()
        {
            return TextDocument.FromPlainText("Premier paragraphe.\n\nTroisième paragraphe, plus long que les autres.\nDernier.");
        }

        private static void Changes(Harness t)
        {
            var before = Sample();
            var same = PivotEdit.Clone(before);
            var none = PivotEdit.Compare(before, same);
            t.Equal(DocumentChangeKind.None, none.Kind, "deux documents identiques : rien");
            t.Equal(-1, none.FirstParagraph, "…et aucun paragraphe");

            var typed = PivotEdit.Clone(before);
            PivotEdit.InsertText(typed.Paragraphs[2], 10, "X");
            var text = PivotEdit.Compare(before, typed);
            t.Equal(DocumentChangeKind.Text, text.Kind, "un caractère tapé : du texte");
            t.Equal(2, text.FirstParagraph, "…dans le troisième paragraphe");
            t.Equal(10, text.FirstOffset, "…au dixième caractère");

            var split = PivotEdit.Clone(before);
            split.Paragraphs.Insert(1, new TextParagraph());
            var structure = PivotEdit.Compare(before, split);
            t.Equal(DocumentChangeKind.Text, structure.Kind, "un paragraphe ajouté : du texte");
            t.Check(structure.FirstParagraph >= 0 && structure.FirstParagraph < split.Paragraphs.Count, "…et un paragraphe où ramener la vue");

            var bold = PivotEdit.Clone(before);
            PivotEdit.ApplyFormat(bold.Paragraphs[2], 0, 9, delegate(TextRun run) { run.Bold = true; });
            var format = PivotEdit.Compare(before, bold);
            t.Equal(DocumentChangeKind.Format, format.Kind, "un gras posé, le texte intact : de la mise en forme");
            t.Equal(2, format.FirstParagraph, "…dans le troisième paragraphe");

            var shell = PivotEdit.Clone(before);
            shell.Paragraphs[0].AlignOverride = "center";
            t.Equal(DocumentChangeKind.ParagraphFormat, PivotEdit.Compare(before, shell).Kind, "un alignement : la mise en forme du paragraphe");

            var annotated = PivotEdit.Clone(before);
            var annotation = new Annotation { Text = "À revoir" };
            annotated.Annotations.Add(annotation);
            PivotEdit.ApplyFormat(annotated.Paragraphs[0], 0, 7, delegate(TextRun run) { run.AnnotationId = annotation.Id; });
            t.Equal(DocumentChangeKind.Annotation, PivotEdit.Compare(before, annotated).Kind, "une annotation posée : une annotation, pas de la mise en forme");
            var resolved = PivotEdit.Clone(annotated);
            resolved.Annotations[0].Resolved = true;
            t.Equal(DocumentChangeKind.Annotation, PivotEdit.Compare(annotated, resolved).Kind, "une annotation résolue : une annotation");

            var noted = PivotEdit.Clone(before);
            var footnote = new Footnote { Text = "Une note." };
            noted.Footnotes.Add(footnote);
            PivotEdit.InsertElement(noted.Paragraphs[3], 3, new TextRun { FootnoteId = footnote.Id });
            t.Equal(DocumentChangeKind.Footnote, PivotEdit.Compare(before, noted).Kind, "un appel de note posé : une note de bas de page");
            var rewritten = PivotEdit.Clone(noted);
            rewritten.Footnotes[0].Text = "Une note réécrite.";
            var noteText = PivotEdit.Compare(noted, rewritten);
            t.Equal(DocumentChangeKind.Text, noteText.Kind, "le texte d'une note réécrit : du texte");
            t.Equal(3, noteText.FirstParagraph, "…ramené au paragraphe de son appel");

            var pictured = PivotEdit.Clone(before);
            PivotEdit.InsertElement(pictured.Paragraphs[1], 0, new TextRun { ImageId = "img-1" });
            t.Equal(DocumentChangeKind.Image, PivotEdit.Compare(before, pictured).Kind, "une image posée : une image");
        }

        private static void Ranges(Harness t)
        {
            var document = Sample();
            t.Check(PivotEdit.RangeHasText(document.Paragraphs[0], 0, 5), "une plage de lettres porte du texte");
            t.Check(!PivotEdit.RangeHasText(document.Paragraphs[1], 0, 0), "un paragraphe vide n'en porte pas");
            t.Check(!PivotEdit.RangeHasText(document.Paragraphs[2], 0, 0), "la tête du paragraphe suivant (0 à 0) non plus");
            var element = new TextParagraph();
            PivotEdit.InsertElement(element, 0, new TextRun { IsRule = true });
            t.Check(!PivotEdit.RangeHasText(element, 0, 1), "un filet seul n'est pas du texte");
        }

        private static void Verbs(Harness t)
        {
            var engine = SpellDictionary.Default;
            if (engine == null)
            {
                t.Info("dictionnaire absent : verbes sautés");
                return;
            }
            foreach (var verb in new[] { "répondre", "répondant", "répondit", "mangeaient", "avait", "suis", "Mangeait", "fini" })
                t.Check(engine.IsVerbForm(verb), "« " + verb + " » peut être un verbe");
            foreach (var other in new[] { "jardin", "marabout", "rapidement", "enfants", "cheval", "chevaux", "bleue", "xqzptl", "" })
                t.Check(!engine.IsVerbForm(other), "« " + other + " » n'est pas un verbe");
        }

        private static void Natures(Harness t)
        {
            var provider = new SynonymProvider(delegate(string word, CancellationToken token)
            {
                return Task.FromResult(new List<SynonymGroup>
                {
                    new SynonymGroup { Pos = "(Nom)", Words = new List<string> { "garant", "caution" } },
                    new SynonymGroup { Pos = "verbe", Words = new List<string> { "répliquant" } },
                    new SynonymGroup { Pos = "Nom", Words = new List<string> { "caution", "otage" } },
                    new SynonymGroup { Pos = "", Words = new List<string>() }
                });
            });
            provider.Request("répondant");
            var answer = provider.Answer("répondant", 30, false);
            t.Equal(2, answer.Groups.Count, "trois sens, deux natures : deux groupes (le groupe vide tombe)");
            t.Equal("Nom", answer.Groups[0].Pos, "« (Nom) » se lit « Nom »");
            t.Equal(3, answer.Groups[0].Words.Count, "les noms fondus, sans doublon");
            t.Equal("Verbe", answer.Groups[1].Pos, "« verbe » se lit « Verbe »");
            t.Equal("Autres sens", SynonymProvider.NatureLabel(""), "une nature absente se dit « Autres sens »");
            t.Equal(1, provider.ByNature("répondant", 1)[0].Words.Count, "chaque nature est plafonnée");
            t.Equal(4, answer.Words.Count, "la liste à plat reste là pour qui n'a qu'une nature à montrer");
        }

        private static void Unignore(Harness t)
        {
            var host = new CheckerHost();
            var spelling = new Finding { ParagraphIndex = 0, Start = 3, Length = 5, CheckerId = "spelling", RuleId = "spelling", Word = "Tezte" };
            var grammar = new Finding { ParagraphIndex = 1, Start = 0, Length = 4, CheckerId = "grammar", RuleId = "accord", Word = "" };

            host.IgnoreInProject("Tezte");
            host.UnignoreInProject("tezte");
            t.Equal(0, host.ProjectIgnored.Count, "un mot ignoré dans le projet se retire, sans égard à la casse");

            var key = host.IgnoreInItem(spelling);
            host.UnignoreInItem(key);
            t.Equal(0, host.ItemIgnored.Count, "un mot ignoré dans l'écrit se retire");
            key = host.IgnoreInItem(grammar);
            t.Check(key != null && key.StartsWith(CheckerHost.RulePrefix, StringComparison.Ordinal), "une règle ignorée dans l'écrit porte son préfixe");
            host.UnignoreInItem(key);
            t.Equal(0, host.ItemIgnored.Count, "…et se retire");

            host.IgnoreRule("accord");
            host.UnignoreRule("accord");
            t.Equal(0, host.IgnoredRules.Count, "une règle ignorée dans le projet se retire");

            var composite = new CompositeAction(new IUndoableAction[] { new DelegateAction(delegate { }, delegate { }), new DelegateAction(delegate { }, delegate { }) });
            t.Check(composite.First != null && composite.Count == 2, "un lot dit sa première action");
            var history = new HistoryManager();
            var action = new DelegateAction(delegate { }, delegate { });
            history.Run(action);
            t.Check(history.PeekRedo == null, "rien à refaire tant que rien n'est défait");
            history.Undo();
            t.Check(ReferenceEquals(history.PeekRedo, action), "l'action défaite est la prochaine à refaire");
        }
    }
}
