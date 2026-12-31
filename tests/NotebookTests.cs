using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C121 — le carnet de corrections (2.2.0, lot 7) : l'ancrage par le texte et son entourage, les
    /// états, vingt modifications sans jamais viser un mauvais passage, le tableau importé et exporté, le
    /// .plot, l'âge d'une alerte. Textes inventés.</summary>
    public static class NotebookTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C121 — carnet de corrections : ancrage, états, import et export (2.2.0)");
            Twenty(t);
            Csv(t);
            Import(t);
            Plot(t);
            Age(t);
            Reviews(t);
        }

        private static List<string> Book()
        {
            return new List<string>
            {
                "Orvelin portait la cote de mailles de son père.",
                "Au marché, la cote du jour montait encore.",
                "Almérine descendit quatre par quatre les marches du phare.",
                "Le vent tournait. Le vent tournait. Personne ne parlait.",
                "Elle attendit.",
                "Il pleuvait.",
                "Elle attendit."
            };
        }

        private static NotebookEntry Entry(List<string> text, int paragraph, string passage, int nth, string proposal)
        {
            var at = -1;
            for (var i = 0; i <= nth; i++) at = text[paragraph].IndexOf(passage, at + 1, StringComparison.Ordinal);
            var entry = new NotebookEntry { ItemId = "un", Proposal = proposal ?? "" };
            ProofNotebook.Anchor(entry, text, paragraph, at, passage.Length);
            return entry;
        }

        /// <summary>L'état d'une ligne, et ce qui suit le passage qu'elle vise — la vérité de terrain.</summary>
        private static string Where(NotebookEntry entry, Dictionary<string, IList<string>> texts)
        {
            int p, s;
            IList<string> text;
            if (!texts.TryGetValue(entry.ItemId, out text) || !ProofNotebook.Find(entry, text, out p, out s)) return entry.State;
            var rest = text[p].Substring(s + entry.Passage.Length);
            return entry.State + " " + entry.ItemId + " §" + p + " « " + entry.Passage + (rest.Length > 9 ? rest.Substring(0, 9) : rest) + " »";
        }

        private static void Twenty(Harness t)
        {
            var one = Book();
            var two = new List<string> { "Un autre écrit, sans rapport.", "Il parlait d'autre chose." };
            var texts = new Dictionary<string, IList<string>> { { "un", one }, { "deux", two } };
            var a = Entry(one, 0, "cote", 0, "cotte");
            var b = Entry(one, 2, "quatre par quatre", 0, "quatre à quatre");
            var c = Entry(one, 6, "attendit", 0, null);
            var d = Entry(one, 3, "tournait", 1, null);
            var all = new List<NotebookEntry> { a, b, c, d };
            t.Check(c.Twins == 2 && c.Rank == 1 && a.Twins == 1 && d.Twins == 1, "deux passages identiques : la ligne retient son rang parmi ses jumeaux");
            var step = 0;
            Action<string, string, string, string, string> expect = delegate(string label, string ea, string eb, string ec, string ed)
            {
                step++;
                ProofNotebook.Refresh(all, texts, null, null);
                var got = Where(a, texts) + " | " + Where(b, texts) + " | " + Where(c, texts) + " | " + Where(d, texts);
                t.Equal(ea + " | " + eb + " | " + ec + " | " + ed, got, step + ". " + label);
            };
            const string A = "« cote de maill »", B = "« quatre par quatre les marc »", D = "« tournait. Personn »";
            expect("rien n'a bougé", "todo un §0 " + A, "todo un §2 " + B, "todo un §6 « attendit. »", "todo un §3 " + D);
            one.Insert(0, "Un paragraphe de plus, tout en haut.");
            expect("un paragraphe avant", "todo un §1 " + A, "todo un §3 " + B, "todo un §7 « attendit. »", "todo un §4 " + D);
            one[1] = "Ce soir-là, " + one[1];
            expect("des mots avant, dans le paragraphe", "todo un §1 " + A, "todo un §3 " + B, "todo un §7 « attendit. »", "todo un §4 " + D);
            one[1] = one[1] + " Elle pesait lourd.";
            expect("des mots après", "todo un §1 " + A, "todo un §3 " + B, "todo un §7 « attendit. »", "todo un §4 " + D);
            one[2] = "Au marché, la cote officielle du jour montait encore.";
            expect("une retouche au milieu d'un paragraphe voisin, au même mot", "todo un §1 " + A, "todo un §3 " + B, "todo un §7 « attendit. »", "todo un §4 " + D);
            one[1] = "Ce soir-là, Orvelin portait";
            one.Insert(2, "la cote de mailles de son père. Elle pesait lourd.");
            expect("le paragraphe scindé juste avant le passage", "todo un §2 " + A, "todo un §4 " + B, "todo un §8 « attendit. »", "todo un §5 " + D);
            one[1] = one[1] + " " + one[2];
            one.RemoveAt(2);
            expect("les deux paragraphes fusionnés", "todo un §1 " + A, "todo un §3 " + B, "todo un §7 « attendit. »", "todo un §4 " + D);
            var moved = one[3];
            one.RemoveAt(3);
            one.Add(moved);
            expect("un paragraphe déplacé à la fin", "todo un §1 " + A, "todo un §7 " + B, "todo un §6 « attendit. »", "todo un §3 " + D);
            one.RemoveAt(4);
            expect("un jumeau supprimé : on ne sait plus lequel c'était", "todo un §1 " + A, "todo un §6 " + B, "gone", "todo un §3 " + D);
            one.Insert(4, "Elle attendit.");
            expect("le jumeau revenu : la ligne retrouve le sien", "todo un §1 " + A, "todo un §7 " + B, "todo un §6 « attendit. »", "todo un §3 " + D);
            one[1] = one[1].Replace("la cote de mailles", "la cotte de mailles");
            expect("la correction tapée à la main : fait", "done", "todo un §7 " + B, "todo un §6 « attendit. »", "todo un §3 " + D);
            one[1] = one[1].Replace("la cotte de mailles", "la cote de mailles");
            expect("l'ancienne version restaurée : à faire", "todo un §1 " + A, "todo un §7 " + B, "todo un §6 « attendit. »", "todo un §3 " + D);
            one[7] = one[7].Replace("quatre par quatre", "quatre à quatre");
            expect("une autre correction : fait", "todo un §1 " + A, "done", "todo un §6 « attendit. »", "todo un §3 " + D);
            one.RemoveAt(3);
            expect("un paragraphe supprimé : passage disparu", "todo un §1 " + A, "done", "todo un §5 « attendit. »", "gone");
            one[1] = one[1].Replace("la cote de mailles", "la veste de cuir");
            expect("le passage récrit autrement : passage disparu, pas l'autre « cote »", "gone", "done", "todo un §5 « attendit. »", "gone");
            one[1] = one[1].Replace("la veste de cuir", "la cote de mailles");
            expect("…et revenu", "todo un §1 " + A, "done", "todo un §5 « attendit. »", "gone");
            one[1] = one[1].Replace("la cote de mailles", "la cote, la cote de mailles");
            expect("le même mot ajouté juste avant", "todo un §1 " + A, "done", "todo un §5 « attendit. »", "gone");
            two.Add(one[1]);
            one.RemoveAt(1);
            expect("le paragraphe déplacé dans un autre écrit", "todo deux §2 " + A, "done", "todo un §4 « attendit. »", "gone");
            one.Insert(1, two[2]);
            two.RemoveAt(2);
            expect("…et ramené", "todo un §1 " + A, "done", "todo un §5 « attendit. »", "gone");
            one.Clear();
            one.Add("Tout a été récrit. La cote ne vaut plus rien, on attendit en vain.");
            expect("tout le texte récrit : rien n'est visé à tort", "gone", "done", "gone", "gone");

            // Un mot court, seul de son espèce, dont tout l'entourage a changé : le doute l'emporte.
            var text = new List<string> { "Le sel manquait au repas." };
            var lone = new NotebookEntry { ItemId = "x" };
            ProofNotebook.Anchor(lone, text, 0, 3, 3);
            text[0] = "Du sel, voilà tout.";
            int p, s;
            t.Check(!ProofNotebook.Find(lone, text, out p, out s), "un mot court dont tout l'entourage a changé : passage disparu");
            text[0] = "Hier, le sel manquait encore.";
            t.Check(ProofNotebook.Find(lone, text, out p, out s) && s == 9, "…mais retrouvé quand un côté tient");
            var inside = new NotebookEntry { ItemId = "x", Passage = "cote" };
            t.Check(!ProofNotebook.Find(inside, new List<string> { "Une cotelette et un accotement." }, out p, out s), "jamais à l'intérieur d'un autre mot");
            var manual = new NotebookEntry { ItemId = "x", State = NotebookEntry.Done, Manual = true };
            ProofNotebook.Anchor(manual, new List<string> { "Qui parle ici, au juste ?" }, 0, 0, 13);
            ProofNotebook.Refresh(new List<NotebookEntry> { manual }, new Dictionary<string, IList<string>> { { "x", new List<string> { "Qui parle ici, au juste ?" } } }, null, null);
            t.Equal(NotebookEntry.Done, manual.State, "« fait » dit par l'auteur tient, même si le passage est toujours là");
            var grown = new NotebookEntry { ItemId = "x", Proposal = "quatre à quatre" };
            var stairs = new List<string> { "Il monta quatre à la fois." };
            ProofNotebook.Anchor(grown, stairs, 0, 9, 6);
            stairs[0] = "Il monta quatre à quatre à la fois.";
            ProofNotebook.Refresh(new List<NotebookEntry> { grown }, new Dictionary<string, IList<string>> { { "x", stairs } }, null, null);
            t.Equal(NotebookEntry.Done, grown.State, "une proposition qui contient le passage : fait, pas « à faire »");
        }

        private static Project Sample(out BinderItem first, out BinderItem second)
        {
            var project = Project.CreateNew();
            project.Author = "Maud Ferrand";
            var writings = project.Category(Project.KeyWritings);
            first = new BinderItem { Kind = ItemKind.Text, Title = "Le phare", Parent = writings };
            second = new BinderItem { Kind = ItemKind.Text, Title = "La digue", Parent = writings, Author = "Loïc Brun" };
            foreach (var line in Book()) first.Document.Paragraphs.Add(Paragraph(line));
            second.Document.Paragraphs.Add(Paragraph("La digue tenait bon, malgrès la houle."));
            writings.Children.Add(first);
            writings.Children.Add(second);
            return project;
        }

        private static TextParagraph Paragraph(string text)
        {
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = text });
            return paragraph;
        }

        private static void Csv(Harness t)
        {
            BinderItem first, second;
            var project = Sample(out first, out second);
            t.Equal("Maud Ferrand", project.AuthorOf(first), "l'auteur d'un écrit : celui du projet…");
            t.Equal("Loïc Brun", project.AuthorOf(second), "…ou le sien");
            var flat = ProofNotebook.Flat(first.Document);
            var done = ProofNotebook.Record(project, first, flat, 0, 19, 4, "cotte", "spelling", "");
            var dismissed = ProofNotebook.Record(project, first, flat, 2, 19, 17, null, "locution-quatre-a-quatre", "");
            var other = ProofNotebook.Record(project, second, ProofNotebook.Flat(second.Document), 0, 20, 7, "malgré", "spelling", "= une note ; avec « guillemets », \"droits\"\net un saut de ligne");
            t.Check(done.State == NotebookEntry.Done && dismissed.State == NotebookEntry.Dismissed && project.Notebook.Count == 3, "corrigée : fait ; écartée : écarté");
            t.Check(ReferenceEquals(ProofNotebook.Record(project, first, flat, 0, 19, 4, "cotte", "spelling", ""), done) && project.Notebook.Count == 3, "la même alerte traitée deux fois : une seule ligne");
            var texts = new Dictionary<string, IList<string>> { { first.Id, flat }, { second.Id, ProofNotebook.Flat(second.Document) } };
            Func<string, string> authorOf = delegate(string id) { return project.AuthorOf(project.FindById(id)); };
            ProofNotebook.Refresh(project.Notebook, texts, null, authorOf);
            t.Check(done.State == NotebookEntry.Todo && other.Author == "Loïc Brun", "la correction pas encore dans le texte : à faire ; la ligne porte l'auteur de son écrit");
            var csv = ProofNotebook.ToCsv(project.Notebook);
            t.Check(csv.StartsWith("\"Écrit\";\"Auteur\";\"Passage\"", StringComparison.Ordinal) && csv.Contains("\"'= une note") && csv.Contains("\"\"droits\"\""),
                "le tableau : point-virgule, guillemets doublés, « = » neutralisé par une apostrophe");
            var before = project.Notebook.ConvertAll(delegate(NotebookEntry e) { return e.Id + e.State + e.Note + e.Proposal; });
            var import = ProofNotebook.ReadImport(project, "\uFEFF" + csv, new List<BinderItem> { first, second });
            t.Equal("0 ligne nouvelle, 0 ligne mise à jour, 3 lignes déjà au carnet.", import.Describe(), "exporter puis réimporter : rien ne change");
            ProofNotebook.Apply(project, import);
            t.Check(project.Notebook.Count == 3 && string.Join("|", before.ToArray()) == string.Join("|", project.Notebook.ConvertAll(delegate(NotebookEntry e) { return e.Id + e.State + e.Note + e.Proposal; }).ToArray()),
                "…aucun doublon, la note à saut de ligne et à « = » revient telle quelle");
            // Sans la colonne Identifiant : toujours aucun doublon.
            char separator;
            var rows = ProofNotebook.ParseCsv(csv, out separator);
            var noId = new System.Text.StringBuilder();
            foreach (var row in rows)
            {
                var cells = new List<string>();
                for (var i = 0; i < row.Length - 1; i++) cells.Add("\"" + row[i].Replace("\"", "\"\"") + "\"");
                noId.Append(string.Join("\t", cells.ToArray())).Append("\n");
            }
            import = ProofNotebook.ReadImport(project, noId.ToString(), new List<BinderItem> { first, second });
            t.Check(import.Separator == "tabulation" && import.Added.Count == 0 && import.Unchanged == 3, "le même tableau en tabulations, sans identifiant, sans marque : " + import.Describe());
            // Par auteur.
            var mine = project.Notebook.FindAll(delegate(NotebookEntry e) { return e.Author == "Loïc Brun"; });
            var export = ProofNotebook.ToCsv(mine);
            t.Check(mine.Count == 1 && export.Contains("La digue") && !export.Contains("Le phare") && !export.Contains("Maud Ferrand"), "l'export d'un auteur ne contient aucune ligne d'un autre");
        }

        private static void Import(Harness t)
        {
            BinderItem first, second;
            var project = Sample(out first, out second);
            var items = new List<BinderItem> { first, second };
            var table = "Écrit,Passage,Proposition,Note,Origine,État\n"
                + "Le phare,cote,cotte,,Relecture de Jeanne,à faire\n"
                + "Le phare,\"quatre par quatre\",quatre à quatre,\"Une note, avec virgule\",Relecture de Jeanne,fait\n"
                + "Le phare,cote,cotte,,Relecture de Jeanne,à faire\n"
                + "Le moulin,vent,,,Relecture de Jeanne,\n"
                + "La digue,,,,,\n"
                + "La digue,malgrès,malgré,,Correcteur,ÉCARTÉ\n";
            var import = ProofNotebook.ReadImport(project, table, items);
            t.Check(import.Separator == "," && import.Added.Count == 3 && import.Unchanged == 1 && import.Rejected.Count == 2, "un tableau à virgules : " + import.Describe());
            t.Check(import.Rejected[0].StartsWith("Ligne 5", StringComparison.Ordinal) && import.Rejected[0].Contains("Le moulin") && import.Rejected[1].Contains("Passage"), "les lignes écartées disent pourquoi");
            t.Equal(0, project.Notebook.Count, "l'import montre ce qu'il a compris avant d'écrire");
            ProofNotebook.Apply(project, import);
            var texts = new Dictionary<string, IList<string>> { { first.Id, ProofNotebook.Flat(first.Document) }, { second.Id, ProofNotebook.Flat(second.Document) } };
            ProofNotebook.Refresh(project.Notebook, texts, null, null);
            var cote = project.Notebook[0];
            t.Check(project.Notebook.Count == 3 && cote.State == NotebookEntry.Gone, "« cote » sans entourage, écrit deux fois dans l'écrit : passage disparu plutôt qu'un mot au hasard");
            t.Check(project.Notebook[1].State == NotebookEntry.Done && project.Notebook[1].Manual && project.Notebook[1].Note == "Une note, avec virgule", "« fait » importé tient ; la virgule entre guillemets reste dans la note");
            t.Check(project.Notebook[2].State == NotebookEntry.Dismissed && project.Notebook[2].Origin == "" && project.Notebook[2].Before == "La digue tenait bon, ", "seul de son espèce : ancré, écarté, origine Correcteur");
            t.Check(ProofNotebook.ReadImport(project, "Nom;Texte libre\nx;y\n", items).Error != null && ProofNotebook.ReadImport(project, "", items).Error != null, "un tableau sans les colonnes voulues, ou vide, est refusé en entier");
            second.Title = "Le phare";
            t.Check(ProofNotebook.ReadImport(project, "Écrit;Passage\nLe phare;vent\n", items).Rejected.Count == 1, "un titre porté par deux écrits : ligne écartée");
            var template = ProofNotebook.ReadImport(project, ProofNotebook.Template(), items);
            t.Check(template.Error == null && template.Added.Count == 0 && template.Rejected.Count == 2, "l'exemple à remplir se lit, et ses deux lignes d'exemple n'entrent pas");
            // 1 000 lignes.
            var big = new System.Text.StringBuilder("Écrit;Passage;Note\n");
            for (var i = 0; i < 1000; i++) big.Append("La digue;houle;remarque ").Append(i).Append("\n");
            second.Title = "La digue";
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var thousand = ProofNotebook.ReadImport(project, big.ToString(), items);
            ProofNotebook.Apply(project, thousand);
            ProofNotebook.Refresh(project.Notebook, texts, null, null);
            t.Check(project.Notebook.Count == 1003 && watch.ElapsedMilliseconds < 3000, "1 000 lignes lues, écrites et ancrées (" + watch.ElapsedMilliseconds + " ms)");
        }

        private static void Plot(Harness t)
        {
            BinderItem first, second;
            var project = Sample(out first, out second);
            var path = Path.Combine(Path.GetTempPath(), "marabook-test-carnet-" + Guid.NewGuid().ToString("N") + ".plot");
            try
            {
                PlotFile.Save(project, path);
                var bare = PlotFile.Load(path);
                t.Check(bare.Notebook.Count == 0 && bare.ProofSeen.Count == 0 && bare.FindById(second.Id).Author == "Loïc Brun", "un projet sans carnet : rien d'écrit, l'auteur d'un écrit est gardé");
                var flat = ProofNotebook.Flat(first.Document);
                var entry = ProofNotebook.Record(project, first, flat, 6, 5, 8, null, "repetition", "Une note.");
                entry.Origin = "Relecture de Jeanne";
                entry.NoteId = "n1";
                entry.Manual = true;
                var seen = new ProofSeen();
                seen.Paragraphs.Add(ProofSpot.AnchorOf(flat[0]));
                seen.Alerts.Add(ProofNotebook.AlertKey(flat[0], "spelling", 19, 4));
                project.ProofSeen[first.Id] = seen;
                PlotFile.Save(project, path);
                var loaded = PlotFile.Load(path);
                var back = loaded.Notebook.Count == 1 ? loaded.Notebook[0] : new NotebookEntry();
                t.Check(back.Id == entry.Id && back.ItemId == first.Id && back.Passage == "attendit" && back.Before == "Elle " && back.After == "." && back.Rank == 1 && back.Twins == 2
                    && back.Note == "Une note." && back.Origin == "Relecture de Jeanne" && back.NoteId == "n1" && back.State == NotebookEntry.Dismissed && back.Manual && back.Rule == "repetition",
                    "le .plot garde une ligne du carnet, champ pour champ");
                t.Check(loaded.ProofSeen.ContainsKey(first.Id) && loaded.ProofSeen[first.Id].Paragraphs.SetEquals(seen.Paragraphs) && loaded.ProofSeen[first.Id].Alerts.SetEquals(seen.Alerts), "…et ce que la dernière analyse a vu");

            }
            finally { try { File.Delete(path); } catch (Exception) { } }
        }

        private static void Age(Harness t)
        {
            var seen = new ProofSeen();
            const string text = "Les lampes s'allumait une à une.";
            t.Equal(AlertAge.New, ProofNotebook.AgeOf(null, text, "grammar", 11, 9), "sans analyse d'avant : nouvelle");
            t.Equal(AlertAge.New, ProofNotebook.AgeOf(seen, text, "grammar", 11, 9), "un paragraphe jamais lu : nouvelle");
            seen.Paragraphs.Add(ProofSpot.AnchorOf(text));
            t.Equal(AlertAge.Missed, ProofNotebook.AgeOf(seen, text, "grammar", 11, 9), "le paragraphe n'a pas changé, l'alerte n'avait pas été vue : manquée");
            seen.Alerts.Add(ProofNotebook.AlertKey(text, "grammar", 11, 9));
            t.Equal(AlertAge.Known, ProofNotebook.AgeOf(seen, text, "grammar", 11, 9), "déjà signalée");
            t.Equal(AlertAge.New, ProofNotebook.AgeOf(seen, text + " Puis plus rien.", "grammar", 11, 9), "le paragraphe a changé : nouvelle");
        }

        private static void Reviews(Harness t)
        {
            BinderItem first, second;
            var project = Sample(out first, out second);
            var sending = ReviewFlow.Send(project, new List<BinderItem> { first }, "Premier jet", null, "", "", false, null, null);
            var r = new ReviewReturn { SendingId = sending.Id, Reader = "Jeanne" };
            r.Notes.Add(new ReviewNote { ItemId = first.Id, Paragraph = 0, EndParagraph = 0, Start = 19, End = 23, Quote = "cote", Text = "cotte", Kind = ReviewKinds.Typo });
            r.Notes.Add(new ReviewNote { ItemId = first.Id, Paragraph = 6, EndParagraph = 6, Start = 5, End = 13, Quote = "attendit", Text = "Qui attend, ici ?", Kind = ReviewKinds.Question });
            project.ReviewReturns.Add(r);
            t.Equal(2, ProofNotebook.SyncReviews(project), "tout ce qui vient d'un relecteur entre au carnet");
            t.Equal(0, ProofNotebook.SyncReviews(project), "…une seule fois");
            var typo = project.Notebook[0];
            var question = project.Notebook[1];
            t.Check(typo.Origin == "Relecture de Jeanne" && typo.Proposal == "cotte" && typo.Note == "" && typo.After == " de mailles de son père." && typo.ItemTitle == "Le phare",
                "une coquille dont la note tient en un mot : c'est la proposition");
            t.Check(question.Proposal == "" && question.Note == "Qui attend, ici ?" && question.Rank == 1 && question.Twins == 2, "une question reste une note, ancrée à son jumeau");
            first.Document.Paragraphs.Insert(0, Paragraph("Un prologue ajouté depuis l'envoi."));
            first.Document.Paragraphs[1] = Paragraph("Orvelin portait la cotte de mailles de son père.");
            ProofNotebook.Refresh(project.Notebook, new Dictionary<string, IList<string>> { { first.Id, ProofNotebook.Flat(first.Document) } }, null, null);
            t.Check(typo.State == NotebookEntry.Done && question.State == NotebookEntry.Todo, "dans le texte courant, qui a bougé : la coquille est faite, la question reste à faire");
        }
    }
}
