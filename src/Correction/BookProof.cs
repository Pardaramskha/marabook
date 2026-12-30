using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>Un écrit tel que l'analyse du livre le lit : une COPIE de son texte, prise sur le fil de
    /// l'interface, et ce que l'auteur y a écarté. L'analyse ne touche jamais au projet.</summary>
    public sealed class BookText
    {
        public string Id = "";
        public string Title = "";
        /// <summary>Null quand l'empreinte suffit : l'écrit n'a pas changé, son résultat est en cache.</summary>
        public TextDocument Document;
        public List<string> ItemIgnored = new List<string>();
        public List<ProofSpot> ItemHere = new List<ProofSpot>();
        public string Stamp = "";
    }

    /// <summary>Une alerte du livre : où, quoi, et le passage.</summary>
    public sealed class BookAlert
    {
        public string ItemId = "";
        public string ItemTitle = "";
        public Finding Finding;
        public string Text = "";     // le texte visé
        public string Excerpt = "";  // la phrase autour
        public int ExcerptStart;     // où le texte visé commence dans l'extrait
    }

    public sealed class BookProofResult
    {
        public List<BookAlert> Alerts = new List<BookAlert>();
        public int Texts;      // écrits lus
        public int Reused;     // dont repris du cache
        public bool Cancelled;
    }

    /// <summary>Un mot que le dictionnaire ne connaît pas, vu sur tout le livre.</summary>
    public sealed class UnknownName
    {
        public string Word = "";
        public int Count;
        public BookAlert First;
        public List<BookAlert> Alerts = new List<BookAlert>();
        /// <summary>Un mot presque identique et plus fréquent (« Almérine » pour « Almerine ») : celui-ci est
        /// sans doute une faute. Null sinon.</summary>
        public string Neighbour;
        /// <summary>Coché d'office : jamais avec un voisin.</summary>
        public bool Suggested;
    }

    /// <summary>L'ANALYSE DU LIVRE (2.2.0, lot 5) : la chaîne de correction passée sur tous les écrits, hors
    /// du fil de l'interface. Elle garde le résultat de chaque écrit sous son empreinte : une seconde
    /// analyse ne relit que les écrits modifiés. Elle s'annule, et dit où elle en est.</summary>
    public sealed class BookProof
    {
        private sealed class Entry
        {
            public string Stamp = "";
            public List<BookAlert> Alerts = new List<BookAlert>();
        }

        private readonly Dictionary<string, Entry> _cache = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly object _gate = new object();

        /// <summary>Les réglages, le dictionnaire ou les écartés du projet ont changé : tout est à relire.</summary>
        public void Invalidate()
        {
            lock (_gate) _cache.Clear();
        }

        /// <summary>Cet écrit seul est à relire (une alerte écartée ou remise dans cet écrit).</summary>
        public void Invalidate(string itemId)
        {
            lock (_gate) _cache.Remove(itemId ?? "");
        }

        /// <summary>Des alertes n'ont plus lieu d'être (leurs mots viennent d'être enseignés) : le cache les
        /// oublie, sans relire le livre.</summary>
        public void Forget(Predicate<BookAlert> gone)
        {
            lock (_gate)
                foreach (var entry in _cache.Values) entry.Alerts.RemoveAll(gone);
        }

        /// <summary>L'écrit est-il déjà lu sous cette empreinte ?</summary>
        public bool Has(string itemId, string stamp)
        {
            lock (_gate)
            {
                Entry entry;
                return _cache.TryGetValue(itemId ?? "", out entry) && entry.Stamp == stamp;
            }
        }

        /// <summary>L'empreinte d'un écrit : son texte, et ce qui y est écarté.</summary>
        public static string StampOf(TextDocument document, ICollection<string> itemIgnored, ICollection<ProofSpot> itemHere)
        {
            unchecked
            {
                var hash = (ulong)1469598103934665603;
                if (document != null)
                    foreach (var paragraph in document.Paragraphs)
                    {
                        foreach (var run in paragraph.Runs)
                            foreach (var c in run.Text ?? "")
                            {
                                hash ^= c;
                                hash *= 1099511628211;
                            }
                        hash ^= '\n';
                        hash *= 1099511628211;
                    }
                if (itemIgnored != null)
                    foreach (var key in itemIgnored)
                        foreach (var c in key ?? "")
                        {
                            hash ^= c;
                            hash *= 1099511628211;
                        }
                if (itemHere != null)
                    foreach (var spot in itemHere)
                        foreach (var c in (spot.Rule ?? "") + "|" + (spot.Anchor ?? "") + "|" + spot.Start)
                        {
                            hash ^= c;
                            hash *= 1099511628211;
                        }
                return hash.ToString("x16", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Lit les écrits, dans l'ordre. host : la chaîne, bâtie par l'appelant pour CE fil (jamais
        /// celle de l'éditeur). progress(lus, total). Un écrit sans copie (Document null) doit être en
        /// cache ; sinon il est sauté.</summary>
        public BookProofResult Run(IList<BookText> texts, CheckerHost host, StyleSheet styles, Action<int, int> progress, CancellationToken token)
        {
            var result = new BookProofResult();
            for (var i = 0; i < texts.Count; i++)
            {
                if (token.IsCancellationRequested) { result.Cancelled = true; break; }
                var text = texts[i];
                Entry entry;
                bool known;
                lock (_gate) known = _cache.TryGetValue(text.Id, out entry) && entry.Stamp == text.Stamp;
                if (known) result.Reused++;
                else if (text.Document != null)
                {
                    var alerts = Read(text, host, styles, token);
                    if (alerts == null) { result.Cancelled = true; break; }
                    entry = new Entry { Stamp = text.Stamp, Alerts = alerts };
                    lock (_gate) _cache[text.Id] = entry;
                }
                else entry = null;
                if (entry != null)
                    foreach (var alert in entry.Alerts)
                    {
                        alert.ItemTitle = text.Title; // un écrit renommé garde son résultat
                        result.Alerts.Add(alert);
                    }
                result.Texts++;
                if (progress != null) progress(i + 1, texts.Count);
            }
            // Les écrits disparus du livre quittent le cache.
            if (!result.Cancelled)
            {
                var alive = new HashSet<string>(StringComparer.Ordinal);
                foreach (var text in texts) alive.Add(text.Id);
                lock (_gate)
                {
                    var gone = new List<string>();
                    foreach (var id in _cache.Keys) if (!alive.Contains(id)) gone.Add(id);
                    foreach (var id in gone) _cache.Remove(id);
                }
            }
            return result;
        }

        /// <summary>Un écrit : la passe, puis l'attente des vérificateurs différés (Grammalecte), puis la
        /// passe qui les recueille. Null si l'analyse est annulée en route.</summary>
        private static List<BookAlert> Read(BookText text, CheckerHost host, StyleSheet styles, CancellationToken token)
        {
            host.Owner = text;
            host.ItemIgnored = text.ItemIgnored ?? new List<string>();
            host.ItemHere = text.ItemHere ?? new List<ProofSpot>();
            // Le cache du pilote va par CONTENU de paragraphe : il sert d'un écrit à l'autre (les écartés se
            // filtrent après lui). Chaque passe recueille ce qui est arrivé et relance ce qui manque.
            var findings = host.Run(text.Document, styles);
            var waited = 0;
            // Cinq minutes au plus par écrit : un pont muet ne bloque pas le livre.
            while (host.PendingDeferred > 0 && waited < 300000)
            {
                while (host.PendingDeferred > 0 && waited < 300000)
                {
                    if (token.IsCancellationRequested) { host.CancelDeferred(); return null; }
                    Thread.Sleep(10);
                    waited += 10;
                }
                findings = host.Run(text.Document, styles);
            }
            if (host.PendingDeferred > 0) host.CancelDeferred();
            var alerts = new List<BookAlert>();
            var flats = new Dictionary<int, string>();
            foreach (var finding in findings)
            {
                if (finding.Level == ProofLevel.None) continue;
                if (finding.ParagraphIndex < 0 || finding.ParagraphIndex >= text.Document.Paragraphs.Count) continue;
                string flat;
                if (!flats.TryGetValue(finding.ParagraphIndex, out flat))
                {
                    flat = PivotEdit.FlatText(text.Document.Paragraphs[finding.ParagraphIndex]);
                    flats[finding.ParagraphIndex] = flat;
                }
                var alert = new BookAlert { ItemId = text.Id, ItemTitle = text.Title, Finding = finding };
                var start = Math.Min(Math.Max(0, finding.Start), flat.Length);
                var length = Math.Min(Math.Max(0, finding.Length), flat.Length - start);
                alert.Text = flat.Substring(start, length);
                int at;
                alert.Excerpt = Sentence(flat, start, length, out at);
                alert.ExcerptStart = at;
                alerts.Add(alert);
            }
            return alerts;
        }

        /// <summary>La phrase autour d'un passage, bornée à cent quarante signes.</summary>
        public static string Sentence(string text, int start, int length, out int at)
        {
            var from = start;
            while (from > 0 && text[from - 1] != '.' && text[from - 1] != '!' && text[from - 1] != '?' && text[from - 1] != '…' && start - from < 90) from--;
            while (from < start && char.IsWhiteSpace(text[from])) from++;
            var to = start + length;
            while (to < text.Length && text[to] != '.' && text[to] != '!' && text[to] != '?' && text[to] != '…' && to - start - length < 50) to++;
            if (to < text.Length && (text[to] == '.' || text[to] == '!' || text[to] == '?' || text[to] == '…')) to++;
            var cutBefore = from > 0 && start - from >= 90;
            var cutAfter = to < text.Length && to - start - length >= 50;
            var excerpt = new StringBuilder();
            if (cutBefore) excerpt.Append('…');
            at = excerpt.Length + (start - from);
            excerpt.Append(text, from, to - from);
            if (cutAfter) excerpt.Append('…');
            return excerpt.ToString();
        }

        // ------------------------------------------------------------ les noms inconnus

        private static bool IsSpelling(Finding finding)
        {
            return finding.Category == FindingCategory.Spelling && !string.IsNullOrEmpty(finding.Word);
        }

        private static bool StartsSentence(BookAlert alert)
        {
            var at = alert.ExcerptStart - 1;
            var text = alert.Excerpt;
            while (at >= 0 && (char.IsWhiteSpace(text[at]) || text[at] == '«' || text[at] == '"' || text[at] == '“' || text[at] == '—' || text[at] == '–' || text[at] == '-')) at--;
            if (at < 0) return true;
            var before = text[at];
            return before == '.' || before == '!' || before == '?' || before == '…' || before == ':' || before == '»';
        }

        /// <summary>Les mots inconnus du livre qui ont l'air VOULUS : un nom (une capitale vue ailleurs
        /// qu'en tête de phrase), ou un mot écrit de la même façon au moins trois fois. Triés par nombre.
        /// toFix : les mots que l'auteur a rangés « à corriger » (NameKey) — ils n'y sont plus.
        /// taught : les mots déjà enseignés, voisins possibles d'une faute.</summary>
        public static List<UnknownName> Names(IList<BookAlert> alerts, ICollection<string> toFix, IEnumerable<string> taught)
        {
            var byKey = new Dictionary<string, UnknownName>(StringComparer.Ordinal);
            var named = new HashSet<string>(StringComparer.Ordinal);
            foreach (var alert in alerts)
            {
                if (!IsSpelling(alert.Finding)) continue;
                var word = alert.Finding.Word;
                var key = NameKey(word);
                UnknownName name;
                if (!byKey.TryGetValue(key, out name))
                {
                    name = new UnknownName { Word = word, First = alert };
                    byKey[key] = name;
                }
                name.Count++;
                name.Alerts.Add(alert);
                // La graphie hors tête de phrase l'emporte : c'est celle que l'auteur a voulue.
                if (!StartsSentence(alert))
                {
                    if (StartsSentence(name.First)) { name.Word = word; name.First = alert; }
                    if (char.IsUpper(word[0]) && word.Length > 1 && HasLower(word)) named.Add(key);
                }
            }
            var list = new List<UnknownName>();
            foreach (var pair in byKey)
            {
                if (toFix != null && toFix.Contains(pair.Key)) continue;
                if (named.Contains(pair.Key) || pair.Value.Count >= 3) list.Add(pair.Value);
            }
            // Les voisins : un mot presque identique, plus fréquent ou déjà enseigné.
            var known = new List<KeyValuePair<string, int>>();
            foreach (var name in list) known.Add(new KeyValuePair<string, int>(name.Word, name.Count));
            if (taught != null)
                foreach (var word in taught)
                    if (!string.IsNullOrEmpty(word)) known.Add(new KeyValuePair<string, int>(word, int.MaxValue));
            foreach (var name in list)
            {
                var best = 0;
                foreach (var other in known)
                {
                    if (other.Value <= name.Count || other.Value <= best) continue;
                    if (string.Equals(other.Key, name.Word, StringComparison.Ordinal)) continue;
                    if (!Near(name.Word, other.Key)) continue;
                    name.Neighbour = other.Key;
                    best = other.Value;
                }
                name.Suggested = name.Neighbour == null && name.Count >= 2;
            }
            list.Sort(delegate(UnknownName a, UnknownName b)
            {
                if (a.Count != b.Count) return b.Count.CompareTo(a.Count);
                return string.Compare(a.Word, b.Word, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        /// <summary>La clé d'un mot inconnu : en minuscules, ACCENTS GARDÉS — « Almerine » n'est pas
        /// « Almérine », c'est tout l'objet des voisins.</summary>
        public static string NameKey(string word) { return (word ?? "").ToLowerInvariant(); }

        private static bool HasLower(string word)
        {
            for (var i = 1; i < word.Length; i++) if (char.IsLower(word[i])) return true;
            return false;
        }

        private static string Bare(string word)
        {
            var decomposed = word.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var bare = new StringBuilder();
            foreach (var c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) bare.Append(c);
            return bare.ToString();
        }

        /// <summary>Presque le même mot : aux accents et à la capitale près, ou à UNE lettre près (changée,
        /// ajoutée, ôtée, ou deux voisines échangées) pour un mot d'au moins cinq lettres.</summary>
        public static bool Near(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            var x = Bare(a);
            var y = Bare(b);
            if (x == y) return true;
            if (Math.Min(x.Length, y.Length) < 5 || Math.Abs(x.Length - y.Length) > 1) return false;
            if (x.Length == y.Length)
            {
                var first = -1;
                var differences = 0;
                for (var i = 0; i < x.Length; i++)
                    if (x[i] != y[i]) { if (first < 0) first = i; differences++; }
                if (differences == 1) return true;
                return differences == 2 && first + 1 < x.Length && x[first] == y[first + 1] && x[first + 1] == y[first];
            }
            var longer = x.Length > y.Length ? x : y;
            var shorter = x.Length > y.Length ? y : x;
            var skip = 0;
            for (int i = 0, j = 0; i < longer.Length; i++)
            {
                if (j < shorter.Length && longer[i] == shorter[j]) { j++; continue; }
                if (++skip > 1) return false;
            }
            return true;
        }

        /// <summary>Les relevés du livre : toutes les alertes, moins celles des noms inconnus de la liste.</summary>
        public static List<BookAlert> Findings(IList<BookAlert> alerts, IList<UnknownName> names)
        {
            var aside = new HashSet<BookAlert>();
            if (names != null)
                foreach (var name in names)
                    foreach (var alert in name.Alerts) aside.Add(alert);
            var kept = new List<BookAlert>();
            foreach (var alert in alerts)
                if (!aside.Contains(alert)) kept.Add(alert);
            return kept;
        }

        // ------------------------------------------------------------ les groupes du livre

        /// <summary>Un groupe du livre : la même faute, dans tous les écrits.</summary>
        public sealed class Group
        {
            public string Key = "";
            public string Title = "";
            public ProofLevel Level;
            public List<BookAlert> Alerts = new List<BookAlert>();
        }

        /// <summary>Les mêmes groupes que le panneau (ProofGroups.KeyOf), sur tout le livre : les plus
        /// nombreux d'abord. titleOf : le nom d'une règle pour l'auteur (celui du panneau).</summary>
        public static List<Group> Groups(IList<BookAlert> alerts, ProofLevel level, Func<Finding, string> titleOf)
        {
            var byKey = new Dictionary<string, Group>(StringComparer.Ordinal);
            var groups = new List<Group>();
            foreach (var alert in alerts)
            {
                if (alert.Finding.Level != level) continue;
                var key = ProofGroups.KeyOf(alert.Finding);
                Group group;
                if (!byKey.TryGetValue(key, out group))
                {
                    group = new Group { Key = key, Level = level };
                    byKey[key] = group;
                    groups.Add(group);
                }
                group.Alerts.Add(alert);
            }
            foreach (var group in groups)
            {
                var first = group.Alerts[0];
                var same = true;
                foreach (var alert in group.Alerts)
                    if (!string.Equals(alert.Text, first.Text, StringComparison.OrdinalIgnoreCase)) { same = false; break; }
                var named = titleOf != null ? titleOf(first.Finding) : ProofGroups.RuleTitle(first.Finding.RuleId);
                if (first.Finding.Category == FindingCategory.Spelling && first.Text.Length > 0) group.Title = first.Text;
                else if (!string.IsNullOrEmpty(named)) group.Title = named;
                else if (same && first.Text.Length > 0 && first.Text.Length <= 40) group.Title = first.Text;
                else group.Title = ProofGroups.ShortMessage(first.Finding.Message);
            }
            groups.Sort(delegate(Group a, Group b)
            {
                if (a.Alerts.Count != b.Alerts.Count) return b.Alerts.Count.CompareTo(a.Alerts.Count);
                return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });
            return groups;
        }

        // ------------------------------------------------------------ corriger dans tout le livre

        /// <summary>Remplace un mot par un autre dans un écrit, mot entier, capitale initiale gardée.
        /// Rend le nombre de remplacements. Un écrit verrouillé est l'affaire de l'appelant.</summary>
        public static int ReplaceWord(TextDocument document, string word, string by)
        {
            if (document == null || string.IsNullOrEmpty(word) || by == null) return 0;
            var count = 0;
            for (var p = 0; p < document.Paragraphs.Count; p++)
            {
                var flat = PivotEdit.FlatText(document.Paragraphs[p]);
                var spots = new List<int>();
                var at = 0;
                while ((at = flat.IndexOf(word, at, StringComparison.Ordinal)) >= 0)
                {
                    var before = at == 0 || !(char.IsLetterOrDigit(flat[at - 1]));
                    var end = at + word.Length;
                    var after = end >= flat.Length || !(char.IsLetterOrDigit(flat[end]));
                    if (before && after) spots.Add(at);
                    at = end;
                }
                if (spots.Count == 0) continue;
                var replacements = new List<ProofGroups.Replacement>();
                foreach (var spot in spots)
                    replacements.Add(new ProofGroups.Replacement { ParagraphIndex = p, Start = spot, Length = word.Length, Expected = word, Text = by });
                count += ProofGroups.Apply(document, replacements, null);
            }
            return count;
        }
    }
}
