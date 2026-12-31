using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Marabook.Model
{
    /// <summary>UNE LIGNE DU CARNET DE CORRECTIONS (2.2.0, lot 7) : un relevé — d'un relecteur, ou du
    /// correcteur quand l'auteur l'a traité — et ce qu'il est devenu. Le relevé est ancré à son TEXTE et à
    /// ce qui l'entoure, pas à une position : il suit son passage quand le texte bouge, et se dit « passage
    /// disparu » plutôt que de viser un autre mot. Champ facultatif « notebook » du .plot, sans changement
    /// de version : un ancien Marabook l'ignore.
    ///
    /// Le carnet ne double pas les relectures : une remarque de relecteur reste une ReviewNote dans son
    /// retour et une annotation dans le texte ; le carnet en garde l'identifiant (NoteId) et l'état.</summary>
    public sealed class NotebookEntry
    {
        public const string Todo = "todo", Done = "done", Dismissed = "dismissed", Gone = "gone";
        public static readonly string[] States = { Todo, Done, Dismissed, Gone };

        public string Id = Guid.NewGuid().ToString("N");
        public string ItemId = "";
        public string ItemTitle = "";  // le titre au moment du relevé, pour un écrit supprimé depuis
        public string Passage = "";    // le texte visé
        public string Before = "";     // ce qui le précède dans son paragraphe (30 signes au plus)
        public string After = "";      // ce qui le suit
        public int Rank;               // son rang parmi ses jumeaux (mêmes passage et entourage)
        public int Twins = 1;          // combien de jumeaux au moment du relevé
        public string Proposal = "";   // la correction proposée, "" = une remarque sans proposition
        public string Note = "";
        public string Author = "";     // l'auteur ou l'autrice de l'écrit
        public string Origin = "";     // "" = le correcteur ; sinon le nom d'une relecture
        public string Rule = "";       // la règle du correcteur, s'il y en a une
        public string NoteId = "";     // la remarque de relecture d'où vient la ligne
        public string State = Todo;
        public bool Manual;            // « fait » dit par l'auteur, sans que le texte le prouve
        public string Created = "";    // "yyyy-MM-dd HH:mm"

        public string OriginLabel { get { return string.IsNullOrEmpty(Origin) ? "Correcteur" : Origin; } }

        public static string StateLabel(string state)
        {
            switch (state)
            {
                case Done: return "Fait";
                case Dismissed: return "Écarté";
                case Gone: return "Passage disparu";
                default: return "À faire";
            }
        }

        public NotebookEntry Clone() { return (NotebookEntry)MemberwiseClone(); }
    }

    /// <summary>Ce que la dernière analyse d'un écrit a vu : les empreintes de ses paragraphes et de ses
    /// alertes. Sert à dire d'une alerte, à l'analyse suivante, si elle est nouvelle, déjà signalée ou
    /// manquée. Champ facultatif « proofSeen » du .plot.</summary>
    public sealed class ProofSeen
    {
        public HashSet<string> Paragraphs = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> Alerts = new HashSet<string>(StringComparer.Ordinal);
    }

    public enum AlertAge { New, Known, Missed }

    /// <summary>Le bilan d'un import, montré AVANT d'écrire.</summary>
    public sealed class NotebookImport
    {
        public string Separator = ";";
        public List<NotebookEntry> Added = new List<NotebookEntry>();
        public List<KeyValuePair<NotebookEntry, NotebookEntry>> Updated = new List<KeyValuePair<NotebookEntry, NotebookEntry>>(); // la ligne du carnet, la ligne lue
        public int Unchanged;
        public List<string> Rejected = new List<string>();
        public string Error; // le tableau entier est illisible

        public string Describe()
        {
            if (Error != null) return Error;
            var parts = new List<string>();
            parts.Add(Added.Count + (Added.Count > 1 ? " lignes nouvelles" : " ligne nouvelle"));
            parts.Add(Updated.Count + (Updated.Count > 1 ? " lignes mises à jour" : " ligne mise à jour"));
            parts.Add(Unchanged + (Unchanged > 1 ? " lignes déjà au carnet" : " ligne déjà au carnet"));
            if (Rejected.Count > 0) parts.Add(Rejected.Count + (Rejected.Count > 1 ? " lignes écartées" : " ligne écartée"));
            return string.Join(", ", parts.ToArray()) + ".";
        }
    }

    public static class ProofNotebook
    {
        public const int Context = 30;

        public static string Now() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------ l'ancrage

        private struct Candidate { public int Paragraph, Start, Score; }

        private static bool Boundary(string text, int start, int length, string needle)
        {
            if (char.IsLetterOrDigit(needle[0]) && start > 0 && char.IsLetterOrDigit(text[start - 1])) return false;
            var end = start + length;
            if (char.IsLetterOrDigit(needle[needle.Length - 1]) && end < text.Length && char.IsLetterOrDigit(text[end])) return false;
            return true;
        }

        private static int Score(string text, int start, int length, string before, string after)
        {
            var score = 0;
            for (var i = 1; i <= before.Length && start - i >= 0; i++)
            {
                if (text[start - i] != before[before.Length - i]) break;
                score++;
            }
            var end = start + length;
            for (var i = 0; i < after.Length && end + i < text.Length; i++)
            {
                if (text[end + i] != after[i]) break;
                score++;
            }
            return score;
        }

        private static List<Candidate> Candidates(IList<string> paragraphs, string needle, string before, string after)
        {
            var list = new List<Candidate>();
            if (string.IsNullOrEmpty(needle) || paragraphs == null) return list;
            for (var p = 0; p < paragraphs.Count; p++)
            {
                var text = paragraphs[p] ?? "";
                var at = text.IndexOf(needle, StringComparison.Ordinal);
                while (at >= 0)
                {
                    if (Boundary(text, at, needle.Length, needle))
                        list.Add(new Candidate { Paragraph = p, Start = at, Score = Score(text, at, needle.Length, before ?? "", after ?? "") });
                    at = text.IndexOf(needle, at + 1, StringComparison.Ordinal);
                }
            }
            return list;
        }

        /// <summary>Où est ce texte, avec cet entourage, dans ces paragraphes ? Faux dès que le doute existe :
        /// viser le mauvais mot est pire que dire « passage disparu ». strict : pour chercher dans un AUTRE
        /// écrit, où l'on exige un entourage long.</summary>
        public static bool Locate(IList<string> paragraphs, string needle, string before, string after, int rank, int twins, bool strict, out int paragraph, out int start)
        {
            paragraph = -1;
            start = -1;
            var candidates = Candidates(paragraphs, needle, before, after);
            if (candidates.Count == 0) return false;
            var best = -1;
            foreach (var candidate in candidates) if (candidate.Score > best) best = candidate.Score;
            var tied = candidates.FindAll(delegate(Candidate c) { return c.Score == best; });
            var full = (before ?? "").Length + (after ?? "").Length;
            Candidate chosen;
            // Le relevé avait des jumeaux et leur nombre a changé : on ne sait plus lequel c'était.
            if (!strict && twins > 1 && tied.Count != twins) return false;
            if (tied.Count > 1)
            {
                // Des jumeaux : le rang ne vaut que si leur nombre n'a pas bougé.
                if (strict || tied.Count != twins || rank < 0 || rank >= tied.Count) return false;
                chosen = tied[rank];
            }
            else chosen = tied[0];
            if (strict)
            {
                if (!(best >= 12 || needle.Length >= 20 && candidates.Count == 1)) return false;
            }
            else
            {
                // Un tiers de l'entourage au moins doit tenir (un côté entier suffit donc) : six signes communs
                // se trouvent par hasard — « , la » devant un autre « cote ».
                var needed = Math.Min(full, Math.Max(6, full / 3));
                if (!(best >= needed && (full > 0 || candidates.Count == 1) || candidates.Count == 1 && needle.Length >= 12)) return false;
            }
            paragraph = chosen.Paragraph;
            start = chosen.Start;
            return true;
        }

        /// <summary>Ancre une ligne à un passage : son texte, son entourage, son rang parmi ses jumeaux.</summary>
        public static void Anchor(NotebookEntry entry, IList<string> paragraphs, int paragraph, int start, int length)
        {
            var text = paragraphs[paragraph] ?? "";
            start = Math.Max(0, Math.Min(start, text.Length));
            length = Math.Max(0, Math.Min(length, text.Length - start));
            entry.Passage = text.Substring(start, length);
            var from = Math.Max(0, start - Context);
            entry.Before = text.Substring(from, start - from);
            var end = start + length;
            entry.After = text.Substring(end, Math.Min(Context, text.Length - end));
            var candidates = Candidates(paragraphs, entry.Passage, entry.Before, entry.After);
            var full = entry.Before.Length + entry.After.Length;
            var twins = candidates.FindAll(delegate(Candidate c) { return c.Score == full; });
            entry.Twins = Math.Max(1, twins.Count);
            entry.Rank = Math.Max(0, twins.FindIndex(delegate(Candidate c) { return c.Paragraph == paragraph && c.Start == start; }));
        }

        public static List<string> Flat(TextDocument document)
        {
            var list = new List<string>();
            if (document != null)
                foreach (var paragraph in document.Paragraphs) list.Add(PivotEdit.FlatText(paragraph));
            return list;
        }

        /// <summary>Où est le passage d'une ligne dans son écrit ? (paragraphe, début) ou faux.</summary>
        public static bool Find(NotebookEntry entry, IList<string> paragraphs, out int paragraph, out int start)
        {
            return Locate(paragraphs, entry.Passage, entry.Before, entry.After, entry.Rank, entry.Twins, false, out paragraph, out start);
        }

        /// <summary>Remet chaque ligne à jour d'après le texte courant : elle suit son passage, devient
        /// « fait » quand le passage porte la correction proposée — même tapée à la main —, « passage
        /// disparu » quand rien ne le retrouve, et change d'écrit quand son passage a été déplacé. Rend le
        /// nombre de lignes dont l'état a changé. texts : chaque écrit du livre, à plat.</summary>
        public static int Refresh(IList<NotebookEntry> entries, IDictionary<string, IList<string>> texts, Func<string, string> titleOf, Func<string, string> authorOf)
        {
            var changed = 0;
            if (entries == null) return 0;
            foreach (var entry in entries)
            {
                var before = entry.State;
                IList<string> paragraphs;
                texts.TryGetValue(entry.ItemId ?? "", out paragraphs);
                int p, s;
                // « quatre » → « quatre à quatre » : la proposition contient le passage ; elle se cherche d'abord.
                var proposalFirst = paragraphs != null && entry.Proposal.Length > entry.Passage.Length && entry.Proposal.Contains(entry.Passage)
                    && Locate(paragraphs, entry.Proposal, entry.Before, entry.After, entry.Rank, entry.Twins, false, out p, out s);
                if (proposalFirst)
                {
                    if (entry.State != NotebookEntry.Dismissed) { entry.State = NotebookEntry.Done; entry.Manual = false; }
                }
                else if (paragraphs != null && Find(entry, paragraphs, out p, out s))
                {
                    Anchor(entry, paragraphs, p, s, entry.Passage.Length);
                    if (entry.State == NotebookEntry.Gone || entry.State == NotebookEntry.Done && !entry.Manual) entry.State = NotebookEntry.Todo;
                }
                else if (paragraphs != null && entry.Proposal.Length > 0
                    && Locate(paragraphs, entry.Proposal, entry.Before, entry.After, entry.Rank, entry.Twins, false, out p, out s))
                {
                    if (entry.State != NotebookEntry.Dismissed) { entry.State = NotebookEntry.Done; entry.Manual = false; }
                }
                else
                {
                    // Déplacé dans un autre écrit ? Un seul candidat, à l'entourage long.
                    string movedTo = null;
                    var several = false;
                    foreach (var other in texts)
                    {
                        if (other.Key == entry.ItemId) continue;
                        if (!Locate(other.Value, entry.Passage, entry.Before, entry.After, 0, 1, true, out p, out s)) continue;
                        if (movedTo != null) { several = true; break; }
                        movedTo = other.Key;
                    }
                    if (movedTo != null && !several)
                    {
                        entry.ItemId = movedTo;
                        Locate(texts[movedTo], entry.Passage, entry.Before, entry.After, 0, 1, true, out p, out s);
                        Anchor(entry, texts[movedTo], p, s, entry.Passage.Length);
                        if (entry.State == NotebookEntry.Gone || entry.State == NotebookEntry.Done && !entry.Manual) entry.State = NotebookEntry.Todo;
                    }
                    else if (entry.State == NotebookEntry.Todo) entry.State = NotebookEntry.Gone;
                }
                if (texts.ContainsKey(entry.ItemId ?? ""))
                {
                    if (titleOf != null) entry.ItemTitle = titleOf(entry.ItemId) ?? entry.ItemTitle;
                    if (authorOf != null) entry.Author = authorOf(entry.ItemId) ?? entry.Author;
                }
                if (entry.State != before) changed++;
            }
            return changed;
        }

        // ------------------------------------------------------------ ce qui entre au carnet

        /// <summary>Une alerte du correcteur que l'auteur vient de traiter : corrigée (proposal) ou écartée
        /// (proposal null). À appeler AVANT de toucher au texte. Une ligne identique n'entre pas deux fois.</summary>
        public static NotebookEntry Record(Project project, BinderItem item, IList<string> paragraphs, int paragraph, int start, int length, string proposal, string rule, string note)
        {
            if (project == null || item == null || paragraphs == null || paragraph < 0 || paragraph >= paragraphs.Count || length <= 0) return null;
            var entry = new NotebookEntry { ItemId = item.Id, ItemTitle = item.Title ?? "", Proposal = proposal ?? "", Rule = rule ?? "", Note = note ?? "", Created = Now() };
            Anchor(entry, paragraphs, paragraph, start, length);
            if (entry.Passage.Length == 0) return null;
            entry.State = proposal == null ? NotebookEntry.Dismissed : NotebookEntry.Done;
            var same = project.Notebook.Find(delegate(NotebookEntry known)
            {
                return known.ItemId == entry.ItemId && known.Origin == entry.Origin && known.Passage == entry.Passage && known.Proposal == entry.Proposal
                    && known.Before == entry.Before && known.After == entry.After && known.Rank == entry.Rank;
            });
            if (same != null)
            {
                same.State = entry.State;
                same.Manual = false;
                return same;
            }
            project.Notebook.Add(entry);
            return entry;
        }

        /// <summary>Un « ignoré ici » rétabli (31/12/2026) : la ligne « Écarté » que ce geste avait mise au carnet
        /// en sort — sinon le carnet dit écartée une alerte qui est de nouveau relevée. Seules les lignes du
        /// correcteur, écartées, sans proposition, de la même règle et encore au même endroit. Le nombre retiré.</summary>
        public static int ForgetDismissed(Project project, BinderItem item, ProofSpot spot)
        {
            if (project == null || item == null || spot == null || item.Document == null) return 0;
            var at = spot.ParagraphIn(item.Document);
            if (at < 0) return 0;
            var paragraphs = Flat(item.Document);
            return project.Notebook.RemoveAll(delegate(NotebookEntry entry)
            {
                if (entry.ItemId != item.Id || entry.State != NotebookEntry.Dismissed || entry.Origin.Length > 0 || entry.Proposal.Length > 0) return false;
                if (entry.Rule != (spot.Rule ?? "")) return false;
                int paragraph, start;
                return Find(entry, paragraphs, out paragraph, out start) && paragraph == at && start == spot.Start;
            });
        }

        /// <summary>La proposition qu'une remarque de relecteur porte en clair : une coquille dont la note
        /// tient en quelques mots sans ponctuation de phrase (« cotte »). Sinon "" — c'est une remarque.</summary>
        public static string ProposalOf(ReviewNote note)
        {
            if (note == null || note.Kind != ReviewKinds.Typo) return "";
            var text = (note.Text ?? "").Trim().Trim('«', '»', '"', '“', '”', ' ', '\u00A0');
            if (text.Length == 0 || text.Length > 60 || text == note.Quote) return "";
            if (text.IndexOfAny(new[] { '.', '?', '!', ':', '\n', '(' }) >= 0) return "";
            if (text.Split(' ').Length > 5) return "";
            return text;
        }

        /// <summary>Tout ce qui vient d'un relecteur entre au carnet : chaque remarque des retours du projet
        /// qui n'y est pas encore. La remarque est ancrée dans le texte ENVOYÉ, où sa place est exacte ;
        /// Refresh la suit ensuite dans le texte courant. Rend le nombre de lignes ajoutées.</summary>
        public static int SyncReviews(Project project)
        {
            if (project == null) return 0;
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in project.Notebook) if (entry.NoteId.Length > 0) known.Add(entry.NoteId);
            var added = 0;
            foreach (var r in project.ReviewReturns)
            {
                var sending = ReviewFlow.FindSending(project, r.SendingId);
                foreach (var note in r.Notes)
                {
                    if (known.Contains(note.Id) || string.IsNullOrEmpty(note.Quote)) continue;
                    var entry = new NotebookEntry
                    {
                        ItemId = note.ItemId, NoteId = note.Id, Note = note.Text ?? "", Proposal = ProposalOf(note), Created = string.IsNullOrEmpty(note.Created) ? Now() : note.Created,
                        Origin = "Relecture de " + r.DisplayReader, Passage = note.Quote
                    };
                    if (entry.Proposal.Length > 0) entry.Note = "";
                    // L'entourage se lit dans le texte tel qu'il est parti.
                    var sent = sending != null ? sending.Find(note.ItemId) : null;
                    var snapshot = sent != null ? ReviewFlow.SnapshotOf(project, sent) : null;
                    if (sent != null) entry.ItemTitle = sent.Title ?? "";
                    if (snapshot != null && snapshot.Document != null && note.Paragraph == note.EndParagraph)
                    {
                        var flat = Flat(snapshot.Document);
                        if (note.Paragraph >= 0 && note.Paragraph < flat.Count && note.Start >= 0 && note.End <= flat[note.Paragraph].Length && note.End > note.Start)
                            Anchor(entry, flat, note.Paragraph, note.Start, note.End - note.Start);
                    }
                    project.Notebook.Add(entry);
                    known.Add(note.Id);
                    added++;
                }
            }
            return added;
        }

        // ------------------------------------------------------------ nouvelle, déjà signalée, manquée

        public static string AlertKey(string paragraphText, string rule, int start, int length)
        {
            return ProofSpot.AnchorOf(ProofSpot.AnchorOf(paragraphText) + "|" + rule + "|" + start + "|" + length);
        }

        /// <summary>L'âge d'une alerte au regard de la dernière analyse : déjà signalée ; manquée — son
        /// paragraphe n'a pas changé, mais elle n'avait pas été vue ; nouvelle.</summary>
        public static AlertAge AgeOf(ProofSeen seen, string paragraphText, string rule, int start, int length)
        {
            if (seen == null) return AlertAge.New;
            if (seen.Alerts.Contains(AlertKey(paragraphText, rule, start, length))) return AlertAge.Known;
            return seen.Paragraphs.Contains(ProofSpot.AnchorOf(paragraphText)) ? AlertAge.Missed : AlertAge.New;
        }

        // ------------------------------------------------------------ le tableau

        public static readonly string[] Columns = { "Écrit", "Auteur", "Passage", "Proposition", "Note", "Origine", "État", "Texte avant", "Texte après", "Identifiant" };

        private static string Cell(string value)
        {
            value = value ?? "";
            // Un tableur prendrait « =… » pour une formule : l'apostrophe le garde en texte.
            if (value.Length > 0 && (value[0] == '=' || value[0] == '+' || value[0] == '-' || value[0] == '@' || value[0] == '\'')) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string Uncell(string value)
        {
            value = value ?? "";
            if (value.Length > 1 && value[0] == '\'' && (value[1] == '=' || value[1] == '+' || value[1] == '-' || value[1] == '@' || value[1] == '\'')) return value.Substring(1);
            return value;
        }

        /// <summary>Le carnet en tableau : point-virgule, guillemets, une ligne par relevé. À écrire en UTF-8
        /// avec marque pour qu'un tableur lise les accents.</summary>
        public static string ToCsv(IEnumerable<NotebookEntry> entries)
        {
            var text = new StringBuilder();
            text.Append(string.Join(";", Array.ConvertAll(Columns, Cell))).Append("\r\n");
            foreach (var entry in entries)
                text.Append(string.Join(";", new[]
                {
                    Cell(entry.ItemTitle), Cell(entry.Author), Cell(entry.Passage), Cell(entry.Proposal), Cell(entry.Note), Cell(entry.OriginLabel),
                    Cell(NotebookEntry.StateLabel(entry.State).ToLowerInvariant()), Cell(entry.Before), Cell(entry.After), Cell(entry.Id)
                })).Append("\r\n");
            return text.ToString();
        }

        /// <summary>Un exemple à remplir : l'en-tête et deux lignes inventées, que l'import écarte (leur écrit
        /// n'existe pas).</summary>
        public static string Template()
        {
            var text = new StringBuilder();
            text.Append(string.Join(";", Array.ConvertAll(Columns, Cell))).Append("\r\n");
            text.Append(string.Join(";", new[] { Cell("Exemple : le titre exact de l'écrit"), Cell(""), Cell("la cote de mailles"), Cell("la cotte de mailles"), Cell(""), Cell("Relecture de Jeanne"), Cell("à faire"), Cell(""), Cell(""), Cell("") })).Append("\r\n");
            text.Append(string.Join(";", new[] { Cell("Exemple : le titre exact de l'écrit"), Cell(""), Cell("Elle ouvrit la porte"), Cell(""), Cell("Qui parle ici ? Une remarque sans proposition va dans la colonne Note."), Cell("Relecture de Jeanne"), Cell("à faire"), Cell(""), Cell(""), Cell("") })).Append("\r\n");
            return text.ToString();
        }

        /// <summary>Lit un tableau : séparateur deviné (point-virgule, tabulation, virgule), guillemets
        /// doublés, sauts de ligne dans une cellule, marque UTF-8.</summary>
        public static List<string[]> ParseCsv(string text, out char separator)
        {
            separator = ';';
            var rows = new List<string[]>();
            if (string.IsNullOrEmpty(text)) return rows;
            if (text[0] == '\uFEFF') text = text.Substring(1);
            // Le séparateur : le plus fréquent hors guillemets dans la première ligne.
            int semi = 0, tab = 0, comma = 0;
            var quoted = false;
            foreach (var c in text)
            {
                if (c == '"') quoted = !quoted;
                else if (!quoted && (c == '\n' || c == '\r')) break;
                else if (!quoted && c == ';') semi++;
                else if (!quoted && c == '\t') tab++;
                else if (!quoted && c == ',') comma++;
            }
            separator = tab > semi && tab >= comma ? '\t' : comma > semi ? ',' : ';';
            var row = new List<string>();
            var cell = new StringBuilder();
            quoted = false;
            var any = false;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                        else quoted = false;
                    }
                    else if (c != '\r') cell.Append(c);
                    continue;
                }
                if (c == '"' && cell.Length == 0) { quoted = true; any = true; }
                else if (c == separator) { row.Add(cell.ToString()); cell.Clear(); any = true; }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    if (any || cell.Length > 0) { row.Add(cell.ToString()); rows.Add(row.ToArray()); }
                    row.Clear();
                    cell.Clear();
                    any = false;
                }
                else cell.Append(c);
            }
            if (any || cell.Length > 0) { row.Add(cell.ToString()); rows.Add(row.ToArray()); }
            return rows;
        }

        private static string Plain(string text)
        {
            var decomposed = (text ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var plain = new StringBuilder();
            foreach (var c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(c == '\u2019' ? '\'' : c);
            return plain.ToString();
        }

        private static string StateOf(string label)
        {
            var plain = Plain(label);
            if (plain == "fait" || plain == "faite" || plain == "done") return NotebookEntry.Done;
            if (plain.StartsWith("ecart", StringComparison.Ordinal)) return NotebookEntry.Dismissed;
            if (plain.Contains("disparu")) return NotebookEntry.Gone;
            return NotebookEntry.Todo;
        }

        /// <summary>Ce qu'un tableau ajouterait au carnet — sans rien écrire. Un écrit se retrouve par son
        /// titre exact ; un titre inconnu, ou porté par deux écrits, écarte la ligne.</summary>
        public static NotebookImport ReadImport(Project project, string text, IList<BinderItem> items)
        {
            var result = new NotebookImport();
            char separator;
            var rows = ParseCsv(text, out separator);
            result.Separator = separator == '\t' ? "tabulation" : separator.ToString();
            if (rows.Count == 0) { result.Error = "Le tableau est vide."; return result; }
            var header = rows[0];
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < header.Length; i++)
            {
                var name = Plain(header[i]);
                if (name == "ecrit" || name == "titre") columns["item"] = i;
                else if (name == "auteur" || name == "autrice" || name.StartsWith("auteur", StringComparison.Ordinal)) columns["author"] = i;
                else if (name == "passage" || name == "releve" || name == "texte") columns["passage"] = i;
                else if (name == "proposition" || name == "correction") columns["proposal"] = i;
                else if (name == "note" || name == "remarque" || name == "commentaire") columns["note"] = i;
                else if (name == "origine" || name == "relecteur" || name == "relectrice") columns["origin"] = i;
                else if (name == "etat") columns["state"] = i;
                else if (name == "texte avant" || name == "avant") columns["before"] = i;
                else if (name == "texte apres" || name == "apres") columns["after"] = i;
                else if (name == "identifiant" || name == "id") columns["id"] = i;
            }
            if (!columns.ContainsKey("item") || !columns.ContainsKey("passage"))
            {
                result.Error = "Le tableau n'a pas les colonnes « Écrit » et « Passage » : partez de l'exemple à remplir.";
                return result;
            }
            var byTitle = new Dictionary<string, List<BinderItem>>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                List<BinderItem> list;
                var key = (item.Title ?? "").Trim();
                if (!byTitle.TryGetValue(key, out list)) byTitle[key] = list = new List<BinderItem>();
                list.Add(item);
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var r = 1; r < rows.Count; r++)
            {
                var row = rows[r];
                Func<string, string> cell = delegate(string name)
                {
                    int at;
                    return columns.TryGetValue(name, out at) && at < row.Length ? Uncell(row[at]) : "";
                };
                var line = "Ligne " + (r + 1);
                var title = cell("item").Trim();
                var passage = cell("passage");
                if (title.Length == 0 && passage.Length == 0) continue;
                var id = cell("id").Trim();
                var existing = id.Length > 0 ? project.Notebook.Find(delegate(NotebookEntry e) { return e.Id == id; }) : null;
                List<BinderItem> found;
                BinderItem target = null;
                if (existing != null) target = null; // la ligne existe : son écrit est déjà connu
                else if (!byTitle.TryGetValue(title, out found)) { result.Rejected.Add(line + " : aucun écrit ne s'appelle « " + title + " »."); continue; }
                else if (found.Count > 1) { result.Rejected.Add(line + " : " + found.Count + " écrits s'appellent « " + title + " »."); continue; }
                else target = found[0];
                if (passage.Length == 0) { result.Rejected.Add(line + " : la colonne « Passage » est vide."); continue; }
                var origin = cell("origin").Trim();
                if (Plain(origin) == "correcteur") origin = "";
                var read = new NotebookEntry
                {
                    ItemId = existing != null ? existing.ItemId : target.Id, ItemTitle = existing != null ? existing.ItemTitle : target.Title ?? "",
                    Passage = passage, Proposal = cell("proposal"), Note = cell("note"), Origin = origin, Author = cell("author").Trim(),
                    State = StateOf(cell("state")), Before = cell("before"), After = cell("after"), Created = Now()
                };
                read.Manual = read.State == NotebookEntry.Done;
                if (existing == null)
                    existing = project.Notebook.Find(delegate(NotebookEntry e)
                    {
                        return e.ItemId == read.ItemId && e.Passage == read.Passage && e.Proposal == read.Proposal && e.Origin == read.Origin
                            && (read.Before.Length + read.After.Length == 0 || e.Before == read.Before && e.After == read.After);
                    });
                if (existing != null)
                {
                    if (existing.Proposal == read.Proposal && existing.Note == read.Note && existing.Origin == read.Origin
                        && (existing.State == read.State || read.State == NotebookEntry.Gone || existing.State == NotebookEntry.Gone)) result.Unchanged++;
                    else result.Updated.Add(new KeyValuePair<NotebookEntry, NotebookEntry>(existing, read));
                    continue;
                }
                // Deux fois la même ligne dans le tableau : une seule entre.
                var key = read.ItemId + "\u0001" + read.Passage + "\u0001" + read.Proposal + "\u0001" + read.Origin + "\u0001" + read.Before + "\u0001" + read.After + "\u0001" + read.Note;
                if (!seen.Add(key)) { result.Unchanged++; continue; }
                result.Added.Add(read);
            }
            return result;
        }

        /// <summary>Écrit ce que l'import a montré.</summary>
        public static void Apply(Project project, NotebookImport import)
        {
            if (project == null || import == null || import.Error != null) return;
            foreach (var entry in import.Added) project.Notebook.Add(entry);
            foreach (var pair in import.Updated)
            {
                pair.Key.Proposal = pair.Value.Proposal;
                pair.Key.Note = pair.Value.Note;
                pair.Key.Origin = pair.Value.Origin;
                if (pair.Value.State != NotebookEntry.Gone)
                {
                    pair.Key.State = pair.Value.State;
                    pair.Key.Manual = pair.Value.State == NotebookEntry.Done;
                }
            }
            import.Added = new List<NotebookEntry>();
            import.Updated = new List<KeyValuePair<NotebookEntry, NotebookEntry>>();
        }
    }
}
