using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>Un écrit tel que la cohérence le lit : ses paragraphes, à plat.</summary>
    public sealed class CoherenceText
    {
        public string Id = "";
        public string Title = "";
        public IList<string> Paragraphs = new List<string>();
    }

    /// <summary>Un passage d'une graphie.</summary>
    public sealed class CoherencePassage
    {
        public string ItemId = "";
        public string ItemTitle = "";
        public int Paragraph, Start, Length;
        public string Text = "";
        public string Excerpt = "";
        public int ExcerptStart;
        /// <summary>Ce que devient CE passage quand il rejoint l'autre graphie ; null : la graphie de la paire.
        /// Une famille de mots (« entraîner », « entraînement ») a un but par passage.</summary>
        public string Target;
    }

    /// <summary>Une graphie d'une paire : sa forme, ses passages.</summary>
    public sealed class CoherenceForm
    {
        public string Form = "";
        public List<CoherencePassage> Passages = new List<CoherencePassage>();
        public int Count { get { return Passages.Count; } }
        /// <summary>Une fiche du projet porte ce nom : elle fait autorité.</summary>
        public bool HasSheet;
    }

    /// <summary>Deux graphies d'un même mot dans le livre.</summary>
    public sealed class CoherencePair
    {
        public string Family = "";
        public CoherenceForm A, B; // A : la graphie courante (ou celle de la fiche)
        /// <summary>Faux quand les deux graphies sont presque aussi fréquentes et qu'aucune fiche ne tranche :
        /// pas de sens imposé, « Voir les passages ».</summary>
        public bool Directed;
        public string Key = "";
    }

    /// <summary>LA COHÉRENCE DU LIVRE (2.2.0, lot 6) : le livre comparé à lui-même. Quatre familles —
    /// capitale (« la Capitainerie » / « la capitainerie »), trait d'union (« porte-clés » / « porte clés »),
    /// accent (« Almérine » / « Almerine »), nom voisin (« Tassegrain » / « Tasegrain »). Jamais d'ondulé
    /// dans le texte : des paires, leurs comptes, leurs passages.
    ///
    /// Ce qui n'est PAS une incohérence et ne se montre pas : les mots tout en capitales, les titres, les
    /// débuts de phrase, de réplique ou de citation ; les vraies paires de la langue (« sur » et « sûr ») ;
    /// le nom de peuple et son adjectif ; le singulier et le pluriel, le masculin et le féminin, les formes
    /// d'un même verbe ; deux vrais prénoms proches quand chacun est fréquent ou a sa fiche ; « Capitaine
    /// Marthe » (un titre devant un nom) à côté du « capitaine ».</summary>
    public static class Coherence
    {
        public const string FamilyCapital = "capitale", FamilyHyphen = "trait-union", FamilyAccent = "accent", FamilyName = "nom-voisin", FamilyReform = "orthographe-1990";

        public static string FamilyLabel(string family)
        {
            switch (family)
            {
                case FamilyCapital: return "Capitale";
                case FamilyHyphen: return "Trait d'union";
                case FamilyAccent: return "Accent";
                case FamilyName: return "Nom voisin";
                case FamilyReform: return "Orthographe de 1990";
                default: return family;
            }
        }

        /// <summary>Ce que le moteur demande au dictionnaire. Sans lui (null), il fait sans.</summary>
        public sealed class Knowledge
        {
            /// <summary>Le dictionnaire accepte-t-il cette forme ?</summary>
            public Func<string, bool> Known;
            /// <summary>Les noms des fiches du projet.</summary>
            public ICollection<string> Sheets;
            /// <summary>Les paires que l'auteur a choisi de garder (CoherencePair.Key).</summary>
            public ICollection<string> Kept;
            /// <summary>Le glossaire du livre : il tranche une paire avant la fiche et le nombre.</summary>
            public IList<GlossaryEntry> Glossary;
        }

        private sealed class Occurrence
        {
            public CoherenceText Text;
            public int Paragraph, Start, Length;
            public bool Head;       // début de phrase, de réplique, de citation
            public bool BeforeName; // suivi d'un mot à capitale : « Capitaine Marthe »
            public bool Determined; // après un déterminant ou une préposition : « la Capitainerie », « vers la Brume »
            public bool Title;      // dans un titre
            public bool People;     // « les Vanniers », « un Vannier » : des habitants, non le lieu
            public bool Adjective;  // après un nom ou un verbe : « un marchand vannier », « il parlait vannier »
            public string Phrase;   // tête d'un nom en plusieurs mots : « guerre des Brumes »
        }

        private sealed class Word
        {
            public string Form = "";
            public List<Occurrence> All = new List<Occurrence>();
            public int Inside; // hors début de phrase, hors titre
        }

        // Les vraies paires de la langue, aux accents près, quand le dictionnaire manque pour le dire.
        private static readonly HashSet<string> TruePairs = new HashSet<string>(StringComparer.Ordinal)
        {
            "sur", "fut", "a", "ou", "la", "du", "des", "cote", "tache", "mur", "pecheur", "peche", "pres", "mais", "ca", "eut", "cru", "du", "foret", "jeune", "matin",
            "boite", "sale", "roder", "haler", "colon", "notre", "votre", "chasse", "pate", "bailler", "tacher", "pecher", "marche", "passe", "arrive", "ferme", "porte",
            "reste", "entre", "donne", "parle", "regarde", "aime", "trouve", "pense", "leve", "eleve", "releve", "acheve", "creve", "mene", "pese", "seme", "gene"
        };

        // Les graphies que l'orthographe de 1990 a doublées : les deux sont au dictionnaire, et c'est bien
        // une incohérence d'en mêler deux dans un livre.
        private static readonly HashSet<string> Variants = new HashSet<string>(StringComparer.Ordinal)
        {
            "evenement", "evenements", "evenementiel", "reglementaire", "reglementaires", "reglementation", "allegement", "cremerie", "secheresse", "celeri",
            "allegrement", "empietement", "assechement", "abregement"
        };

        // Deux mots, non deux graphies (30/12) : la région et le point cardinal, le pays et la façon d'être…
        private static readonly HashSet<string> CapitalSenses = new HashSet<string>(StringComparer.Ordinal)
        {
            "est", "ouest", "nord", "sud", "état", "états", "église"
        };

        // …le manteau et la préposition, l'intervalle et « entre deux portes ».
        private static readonly HashSet<string> HyphenSenses = new HashSet<string>(StringComparer.Ordinal)
        {
            "par-dessus", "entre-deux", "déjà-vu", "sous-main", "contre-jour"
        };

        // Devant un nom propre, ils désignent des gens : « les Vanniers », « un Vannier ».
        private static readonly HashSet<string> PeopleDeterminers = new HashSet<string>(StringComparer.Ordinal)
        {
            "les", "des", "aux", "ces", "ses", "mes", "tes", "nos", "vos", "leurs", "un", "une", "quelques", "plusieurs", "deux", "trois", "quatre", "cinq", "dix", "cent", "mille"
        };

        // Ce qui relie les mots d'un nom : « guerre des Brumes », « conseil de Vannier », « pont aux Dames ».
        private static readonly string[] Linkers = { "de la ", "de l'", "des ", "du ", "de ", "d'", "aux ", "au " };

        // Le circonflexe que 1990 n'a PAS retiré, ou qui sépare deux mots : jamais une affaire de norme.
        private static readonly HashSet<string> ReformKept = new HashSet<string>(StringComparer.Ordinal)
        {
            "sur", "sure", "sures", "surs", "mur", "mure", "mures", "murs", "du", "jeune", "jeunes", "cru", "crue", "crus", "crois", "croit", "boite", "boites",
            "faite", "faites", "fut", "eut", "mu", "soul", "souls", "dime"
        };

        private static readonly HashSet<string> ReformNouns = new HashSet<string>(StringComparer.Ordinal)
        {
            "coût", "coûts", "surcoût", "surcoûts", "août", "goût", "goûts", "dégoût", "dégoûts", "ragoût", "ragoûts", "moût", "moûts", "affût", "affûts"
        };

        /// <summary>Deux graphies que seule l'orthographe de 1990 sépare : le circonflexe sur « i » ou « u »
        /// (« entraîner » / « entrainer »). a porte les circonflexes ; cut : la place du premier.</summary>
        private static bool ReformTwins(string a, string b, out int cut)
        {
            cut = -1;
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++)
            {
                if (a[i] == b[i]) continue;
                if (!((a[i] == 'î' && b[i] == 'i') || (a[i] == 'û' && b[i] == 'u'))) return false;
                if (cut < 0) cut = i;
            }
            if (cut < 0) return false;
            if (ReformKept.Contains(b) || TruePairs.Contains(b)) return false;
            // Le passé simple et le subjonctif imparfait : « il fit » et « qu'il fît » sont deux formes.
            if (a.EndsWith("înt", StringComparison.Ordinal) || a.EndsWith("îmes", StringComparison.Ordinal) || a.EndsWith("îtes", StringComparison.Ordinal)
                || a.EndsWith("ûmes", StringComparison.Ordinal) || a.EndsWith("ûtes", StringComparison.Ordinal)) return false;
            if (a.EndsWith("ût", StringComparison.Ordinal) && !ReformNouns.Contains(a)) return false;
            if (a.EndsWith("ît", StringComparison.Ordinal) && !a.EndsWith("aît", StringComparison.Ordinal) && !a.EndsWith("oît", StringComparison.Ordinal)) return false;
            return true;
        }

        /// <summary>Le mot juste avant, en minuscules, s'il n'en est séparé que par une espace ; sinon null.</summary>
        private static string WordBefore(string text, int start)
        {
            var end = start - 1;
            if (end < 1 || (text[end] != ' ' && text[end] != '\u00A0')) return null;
            var from = end;
            while (from > 0 && char.IsLetter(text[from - 1])) from--;
            return from < end ? text.Substring(from, end - from).ToLowerInvariant() : null;
        }

        /// <summary>« guerre des Brumes » : ce mot ouvre-t-il un nom en plusieurs mots ? Rend la fin du nom, ou -1.</summary>
        private static int PhraseEnd(string text, int end)
        {
            if (end >= text.Length || (text[end] != ' ' && text[end] != '\u00A0')) return -1;
            var rest = end + 1;
            foreach (var linker in Linkers)
            {
                if (rest + linker.Length >= text.Length) continue;
                var found = text.Substring(rest, linker.Length).Replace('\u2019', '\'').Replace('\u00A0', ' ');
                if (!string.Equals(found, linker, StringComparison.Ordinal)) continue;
                var at = rest + linker.Length;
                if (!char.IsUpper(text[at])) return -1;
                var stop = at;
                while (stop < text.Length && IsWordChar(text[stop])) stop++;
                while (stop > at && text[stop - 1] == '-') stop--;
                return stop - at >= 2 ? stop : -1;
            }
            return -1;
        }

        private static readonly HashSet<string> Enclitics = new HashSet<string>(StringComparer.Ordinal)
        {
            "il", "elle", "on", "je", "tu", "nous", "vous", "ils", "elles", "ce", "moi", "toi", "le", "la", "les", "lui", "leur", "y", "en", "t", "là", "ci", "même", "mêmes", "être"
        };

        private static readonly string[] Demonyms = { "ais", "aise", "aises", "ois", "oise", "oises", "ien", "iens", "ienne", "iennes", "éen", "éens", "éenne", "éennes", "and", "ands", "ande", "andes" };

        private static bool IsWordChar(char c) { return char.IsLetter(c) || c == '-'; }

        public static string Bare(string word)
        {
            var decomposed = word.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var bare = new StringBuilder();
            foreach (var c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) bare.Append(c);
            return bare.ToString();
        }

        private static bool AllCaps(string word)
        {
            var letters = 0;
            foreach (var c in word)
                if (char.IsLetter(c)) { letters++; if (!char.IsUpper(c)) return false; }
            return letters > 1;
        }

        private static bool Capitalized(string word)
        {
            if (word.Length < 2 || !char.IsUpper(word[0])) return false;
            for (var i = 1; i < word.Length; i++) if (char.IsUpper(word[i])) return false;
            return true;
        }

        /// <summary>Un paragraphe court et sans ponctuation de fin : un titre.</summary>
        private static bool LooksLikeTitle(string text)
        {
            var trimmed = text.TrimEnd();
            if (trimmed.Length == 0 || trimmed.Length > 70) return false;
            var last = trimmed[trimmed.Length - 1];
            return char.IsLetterOrDigit(last);
        }

        private static readonly HashSet<string> Determiners = new HashSet<string>(StringComparer.Ordinal)
        {
            "le", "la", "les", "un", "une", "des", "du", "de", "au", "aux", "ce", "cet", "cette", "ces", "mon", "ma", "mes", "ton", "ta", "tes", "son", "sa", "ses",
            "notre", "nos", "votre", "vos", "leur", "leurs", "à", "en", "chez", "vers", "par", "pour", "avec", "sur", "sous", "dans", "devant", "derrière", "contre", "sans"
        };

        /// <summary>Le mot vient-il après un déterminant, une préposition ou une élision (« l'Ordre ») ?</summary>
        private static bool AfterDeterminer(string text, int start)
        {
            if (start <= 0) return false;
            if (text[start - 1] == '\'' || text[start - 1] == '\u2019') return true;
            var end = start - 1;
            if (text[end] != ' ' && text[end] != '\u00A0') return false;
            var from = end;
            while (from > 0 && char.IsLetter(text[from - 1])) from--;
            return from < end && Determiners.Contains(text.Substring(from, end - from).ToLowerInvariant());
        }

        private static bool StartsHere(string text, int start)
        {
            var at = start - 1;
            while (at >= 0 && char.IsWhiteSpace(text[at])) at--;
            if (at < 0) return true;
            // Une réplique, une citation, une parenthèse s'ouvre ici : la capitale ne dit rien.
            if (text[at] == '«' || text[at] == '"' || text[at] == '“' || text[at] == '—' || text[at] == '–' || text[at] == '(') return true;
            if (text[at] == '-' && (at == 0 || char.IsWhiteSpace(text[at - 1]))) return true;
            var before = text[at];
            return before == '.' || before == '!' || before == '?' || before == '…' || before == ':' || before == '»' || before == '”';
        }

        /// <summary>Les paires du livre, les plus fréquentes d'abord.</summary>
        public static List<CoherencePair> Find(IList<CoherenceText> texts, Knowledge knowledge)
        {
            knowledge = knowledge ?? new Knowledge();
            var words = new Dictionary<string, Word>(StringComparer.Ordinal);
            var phrases = new Dictionary<string, Word>(StringComparer.Ordinal);
            foreach (var text in texts)
                for (var p = 0; p < text.Paragraphs.Count; p++)
                    Read(text, p, text.Paragraphs[p] ?? "", words, null, null, phrases);
            // Les suites de deux mots, pour le trait d'union (« porte clés ») : seules celles qu'un mot à
            // trait d'union du livre appelle sont relevées, en une seconde lecture.
            var wanted = new HashSet<string>(StringComparer.Ordinal);
            var byLower = new Dictionary<string, List<Word>>(StringComparer.Ordinal);
            foreach (var word in words.Values)
            {
                var cut = word.Form.IndexOf('-');
                if (cut > 0 && cut == word.Form.LastIndexOf('-'))
                    wanted.Add(word.Form.Substring(0, cut).ToLowerInvariant() + " " + word.Form.Substring(cut + 1).ToLowerInvariant());
                List<Word> same;
                var lowerForm = word.Form.ToLowerInvariant();
                if (!byLower.TryGetValue(lowerForm, out same)) byLower[lowerForm] = same = new List<Word>();
                same.Add(word);
            }
            var bigrams = new Dictionary<string, Word>(StringComparer.Ordinal);
            if (wanted.Count > 0)
                foreach (var text in texts)
                    for (var p = 0; p < text.Paragraphs.Count; p++)
                        Read(text, p, text.Paragraphs[p] ?? "", null, bigrams, wanted);

            var sheets = new HashSet<string>(StringComparer.Ordinal);
            if (knowledge.Sheets != null)
                foreach (var name in knowledge.Sheets)
                    if (!string.IsNullOrEmpty(name))
                    {
                        sheets.Add(name);
                        // « Almérine Vaubert » : chaque mot du nom compte.
                        foreach (var part in name.Split(' ', '\u00A0')) if (part.Length > 1) sheets.Add(part);
                    }
            var pairs = new List<CoherencePair>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            // ---- les noms en plusieurs mots (30/12) : « la guerre des Brumes » et « la Guerre des Brumes ».
            // Leurs passages sortent de la paire « Guerre » / « guerre » : un seul groupe, le nom entier.
            var paired = new HashSet<string>(StringComparer.Ordinal);
            foreach (var phrase in phrases.Values)
            {
                if (!char.IsLower(phrase.Form[0])) continue;
                Word capital;
                if (!phrases.TryGetValue(char.ToUpperInvariant(phrase.Form[0]) + phrase.Form.Substring(1), out capital)) continue;
                var uppers = new List<Occurrence>();
                foreach (var occurrence in capital.All) if (!occurrence.Head && !occurrence.Title && occurrence.Determined) uppers.Add(occurrence);
                var lowers = new List<Occurrence>();
                foreach (var occurrence in phrase.All) if (!occurrence.Title && occurrence.Determined) lowers.Add(occurrence);
                if (uppers.Count == 0 || lowers.Count == 0) continue;
                paired.Add(phrase.Form.ToLowerInvariant());
                AddPair(FamilyCapital, capital, phrase, uppers, lowers, sheets, pairs, seen);
            }

            // ---- l'orthographe de 1990 (30/12) : UN groupe par famille de mots (« entraîner », « entraînait »,
            // « entraînement »), que le dictionnaire accepte ou non les deux normes ; l'auteur choisit une fois.
            var reformed = new HashSet<string>(StringComparer.Ordinal);
            AddReform(byLower, knowledge, pairs, reformed);

            // ---- par forme nue : capitale et accent
            var byBare = new Dictionary<string, List<Word>>(StringComparer.Ordinal);
            foreach (var word in words.Values)
            {
                if (word.Form.Length < 3 || AllCaps(word.Form) || word.Form.IndexOf('-') >= 0) continue;
                var bare = Bare(word.Form);
                List<Word> list;
                if (!byBare.TryGetValue(bare, out list)) byBare[bare] = list = new List<Word>();
                list.Add(word);
            }
            foreach (var entry in byBare)
            {
                var forms = entry.Value;
                if (forms.Count < 2) continue;
                for (var i = 0; i < forms.Count; i++)
                    for (var j = i + 1; j < forms.Count; j++)
                    {
                        var x = forms[i];
                        var y = forms[j];
                        var sameLetters = string.Equals(x.Form, y.Form, StringComparison.OrdinalIgnoreCase);
                        if (sameLetters) AddCapital(x, y, knowledge, sheets, pairs, seen, paired, words);
                        else if (reformed.Contains(x.Form.ToLowerInvariant()) && reformed.Contains(y.Form.ToLowerInvariant())) continue;
                        // Aux accents près, à casse égale : la capitale est l'affaire de l'autre famille.
                        else if (char.IsUpper(x.Form[0]) == char.IsUpper(y.Form[0]))
                            AddAccent(entry.Key, x, y, words, knowledge, sheets, pairs, seen);
                    }
            }

            // ---- trait d'union : UNE paire par mot, quelle que soit sa capitale (30/12). « Porte-clés » en
            // tête de phrase et « porte-clés » ailleurs sont la même graphie ; avant, chacune faisait sa paire.
            var hyphenated = new Dictionary<string, List<Word>>(StringComparer.Ordinal);
            foreach (var word in words.Values)
            {
                var cut = word.Form.IndexOf('-');
                if (cut <= 0 || cut != word.Form.LastIndexOf('-') || AllCaps(word.Form)) continue;
                var left = word.Form.Substring(0, cut);
                var right = word.Form.Substring(cut + 1);
                if (left.Length < 2 || right.Length < 2) continue;
                if (Enclitics.Contains(right.ToLowerInvariant()) || Enclitics.Contains(left.ToLowerInvariant())) continue;
                if (word.Form.Equals("peut-être", StringComparison.OrdinalIgnoreCase)) continue;
                if (HyphenSenses.Contains(word.Form.ToLowerInvariant())) continue;
                List<Word> variants;
                if (!hyphenated.TryGetValue(word.Form.ToLowerInvariant(), out variants)) hyphenated[word.Form.ToLowerInvariant()] = variants = new List<Word>();
                variants.Add(word);
            }
            foreach (var entry in hyphenated)
            {
                var cut = entry.Key.IndexOf('-');
                var word = Merged(entry.Value, sheets);
                Word spaced;
                if (bigrams.TryGetValue(entry.Key.Substring(0, cut) + " " + entry.Key.Substring(cut + 1), out spaced)
                    && !KeptUnderAnyCapital(FamilyHyphen, entry.Value, new List<Word> { spaced }, knowledge))
                    AddPair(FamilyHyphen, word, spaced, word.All, spaced.All, sheets, pairs, seen);
                List<Word> joined;
                if (byLower.TryGetValue(entry.Key.Substring(0, cut) + entry.Key.Substring(cut + 1), out joined)
                    && !KeptUnderAnyCapital(FamilyHyphen, entry.Value, joined, knowledge))
                {
                    var other = Merged(joined, sheets);
                    AddPair(FamilyHyphen, word, other, word.All, other.All, sheets, pairs, seen);
                }
            }

            // ---- noms voisins
            var names = new List<Word>();
            foreach (var word in words.Values)
            {
                if (!Capitalized(word.Form) || word.Inside == 0 || word.Form.Length < 5 || word.Form.IndexOf('-') >= 0) continue;
                var known = knowledge.Known != null && (knowledge.Known(word.Form.ToLowerInvariant()));
                if (known && !sheets.Contains(word.Form)) continue; // un mot de la langue avec une capitale : pas un nom
                names.Add(word);
            }
            for (var i = 0; i < names.Count; i++)
                for (var j = i + 1; j < names.Count; j++)
                {
                    var x = names[i];
                    var y = names[j];
                    if (Bare(x.Form) == Bare(y.Form)) continue; // famille « accent »
                    if (!BookProof.Near(x.Form, y.Form)) continue;
                    if (Inflected(x.Form, y.Form)) continue;
                    var xSheet = sheets.Contains(x.Form);
                    var ySheet = sheets.Contains(y.Form);
                    if (xSheet && ySheet) continue; // deux fiches : deux personnes
                    var low = Math.Min(x.All.Count, y.All.Count);
                    var high = Math.Max(x.All.Count, y.All.Count);
                    // Deux vrais prénoms proches : chacun est fréquent.
                    if (!xSheet && !ySheet && low >= 3 && low * 3 > high) continue;
                    if ((xSheet || ySheet) && low >= 5) continue;
                    AddPair(FamilyName, x, y, x.All, y.All, sheets, pairs, seen);
                }

            // Le glossaire du livre l'emporte (30/12) : « détente, pas gâchette » donne son sens à la paire.
            if (knowledge.Glossary != null && knowledge.Glossary.Count > 0)
                foreach (var pair in pairs)
                {
                    if (pair.Family == FamilyReform) continue;
                    var choice = Glossary.Choice(knowledge.Glossary, pair.Family, pair.A.Form, pair.B.Form);
                    if (choice == 0) continue;
                    if (choice < 0) { var swap = pair.A; pair.A = pair.B; pair.B = swap; }
                    pair.Directed = true;
                }
            pairs.RemoveAll(delegate(CoherencePair pair) { return knowledge.Kept != null && knowledge.Kept.Contains(pair.Key); });
            pairs.Sort(delegate(CoherencePair a, CoherencePair b)
            {
                var x = a.A.Count + a.B.Count;
                var y = b.A.Count + b.B.Count;
                if (x != y) return y.CompareTo(x);
                return string.Compare(a.A.Form, b.A.Form, StringComparison.CurrentCultureIgnoreCase);
            });
            return pairs;
        }

        private static void Read(CoherenceText text, int paragraph, string flat, Dictionary<string, Word> words, Dictionary<string, Word> bigrams, HashSet<string> wanted, Dictionary<string, Word> phrases = null)
        {
            var title = LooksLikeTitle(flat);
            Occurrence previous = null;
            string previousForm = null;
            var previousEnd = -1;
            var at = 0;
            while (at < flat.Length)
            {
                if (!char.IsLetter(flat[at])) { at++; continue; }
                var end = at;
                while (end < flat.Length && IsWordChar(flat[end])) end++;
                while (end > at && flat[end - 1] == '-') end--;
                // L'élision ne fait pas partie du mot : « d'Almérine », « l'île ».
                var start = at;
                if (end < flat.Length && (flat[end] == '\'' || flat[end] == '\u2019') && end - at <= 2 && end + 1 < flat.Length && char.IsLetter(flat[end + 1]))
                {
                    at = end + 1;
                    previous = null;
                    continue;
                }
                var form = flat.Substring(start, end - start);
                var occurrence = new Occurrence { Text = text, Paragraph = paragraph, Start = start, Length = form.Length, Title = title, Head = StartsHere(flat, start), Determined = AfterDeterminer(flat, start) };
                // Suivi d'un mot à capitale, après une seule espace : un titre devant un nom.
                var next = end;
                if (next < flat.Length && (flat[next] == ' ' || flat[next] == '\u00A0') && next + 1 < flat.Length && char.IsUpper(flat[next + 1])) occurrence.BeforeName = true;
                if (words != null)
                {
                    var before = WordBefore(flat, start);
                    if (before != null)
                    {
                        if (PeopleDeterminers.Contains(before)) occurrence.People = true;
                        else if (!Determiners.Contains(before) && !occurrence.Head) occurrence.Adjective = true;
                    }
                    var phraseEnd = phrases != null && form.Length >= 4 && form.IndexOf('-') < 0 && !Determiners.Contains(form.ToLowerInvariant()) ? PhraseEnd(flat, end) : -1;
                    if (phraseEnd > 0)
                    {
                        var whole = flat.Substring(start, phraseEnd - start).Replace('\u2019', '\'').Replace('\u00A0', ' ');
                        occurrence.Phrase = whole.ToLowerInvariant();
                        Word phrase;
                        if (!phrases.TryGetValue(whole, out phrase)) phrases[whole] = phrase = new Word { Form = whole };
                        phrase.All.Add(new Occurrence { Text = text, Paragraph = paragraph, Start = start, Length = phraseEnd - start, Title = title, Head = occurrence.Head, Determined = occurrence.Determined });
                        if (!occurrence.Head && !title) phrase.Inside++;
                    }
                    Word word;
                    if (!words.TryGetValue(form, out word)) words[form] = word = new Word { Form = form };
                    word.All.Add(occurrence);
                    if (!occurrence.Head && !title) word.Inside++;
                }
                // La suite de deux mots séparés par une seule espace.
                if (bigrams != null && previous != null && previousEnd + 1 == start && (flat[previousEnd] == ' ' || flat[previousEnd] == '\u00A0')
                    && previousForm.IndexOf('-') < 0 && form.IndexOf('-') < 0)
                {
                    var key = previousForm.ToLowerInvariant() + " " + form.ToLowerInvariant();
                    if (wanted.Contains(key))
                    {
                        Word pair;
                        if (!bigrams.TryGetValue(key, out pair)) bigrams[key] = pair = new Word { Form = previousForm + " " + form };
                        pair.All.Add(new Occurrence { Text = text, Paragraph = paragraph, Start = previous.Start, Length = end - previous.Start, Title = title, Head = previous.Head });
                        if (!previous.Head && !title) pair.Inside++;
                    }
                }
                previous = occurrence;
                previousForm = form;
                previousEnd = end;
                at = end;
            }
        }

        /// <summary>« la Capitainerie » / « la capitainerie » : la même forme, avec et sans capitale, toutes
        /// deux vues à l'intérieur d'une phrase.</summary>
        private static void AddCapital(Word x, Word y, Knowledge knowledge, HashSet<string> sheets, List<CoherencePair> pairs, HashSet<string> seen, HashSet<string> paired, Dictionary<string, Word> words)
        {
            var upper = char.IsUpper(x.Form[0]) ? x : y;
            var lower = char.IsUpper(x.Form[0]) ? y : x;
            if (!Capitalized(upper.Form) || char.IsUpper(lower.Form[0])) return;
            if (CapitalSenses.Contains(lower.Form)) return;
            // Le nom de peuple et son adjectif.
            foreach (var suffix in Demonyms)
                if (lower.Form.EndsWith(suffix, StringComparison.Ordinal)) return;
            var capitals = new List<Occurrence>();
            foreach (var occurrence in upper.All)
                // Dans une phrase et dans un groupe nominal : « la Capitainerie ». Une apostrophe au personnage
                // (« Oui, Capitaine. ») ou un titre devant un nom (« Capitaine Marthe ») ne compte pas.
                if (!occurrence.Head && !occurrence.Title && !occurrence.BeforeName && occurrence.Determined
                    && (occurrence.Phrase == null || !paired.Contains(occurrence.Phrase))) capitals.Add(occurrence);
            var smalls = new List<Occurrence>();
            foreach (var occurrence in lower.All)
                if (!occurrence.Title && occurrence.Determined && (occurrence.Phrase == null || !paired.Contains(occurrence.Phrase))) smalls.Add(occurrence);
            if (capitals.Count == 0 || smalls.Count == 0) return;
            // Un nom à la fois lieu et peuple (30/12) : « Vannier » la ville, « les Vanniers », « un marchand
            // vannier ». La capitale de la fiche vaut pour le lieu, jamais pour l'adjectif ni les habitants :
            // dès que le livre montre un de ces emplois, la paire n'a plus de sens imposé.
            var shared = false;
            if (sheets.Contains(upper.Form))
            {
                foreach (var occurrence in upper.All) if (occurrence.People && !occurrence.Title) { shared = true; break; }
                // « les Vanniers » : le pluriel du nom, ce sont ses habitants.
                Word plural;
                if (!shared && (words.TryGetValue(upper.Form + "s", out plural) || words.TryGetValue(lower.Form + "s", out plural)))
                    foreach (var occurrence in plural.All) if (occurrence.People && !occurrence.Title) { shared = true; break; }
                if (!shared) foreach (var occurrence in lower.All) if ((occurrence.People || occurrence.Adjective) && !occurrence.Title) { shared = true; break; }
            }
            AddPair(FamilyCapital, upper, lower, capitals, smalls, sheets, pairs, seen, shared);
        }

        private static void AddAccent(string bare, Word x, Word y, Dictionary<string, Word> words, Knowledge knowledge, HashSet<string> sheets, List<CoherencePair> pairs, HashSet<string> seen)
        {
            if (!string.Equals(Bare(x.Form), Bare(y.Form), StringComparison.Ordinal)) return;
            if (!Variants.Contains(bare))
            {
                if (TruePairs.Contains(bare)) return;
                var xKnown = knowledge.Known != null && knowledge.Known(x.Form.ToLowerInvariant());
                var yKnown = knowledge.Known != null && knowledge.Known(y.Form.ToLowerInvariant());
                // Deux mots de la langue : « sur » et « sûr », « fut » et « fût ».
                if (xKnown && yKnown) return;
                if (knowledge.Known == null && x.Form.Length < 5) return;
            }
            var xs = Inside(x);
            var ys = Inside(y);
            if (xs.Count == 0 || ys.Count == 0) return;
            // Un mot sans capitale emmène ses débuts de phrase (« Évènement rare ! ») : ils s'unifient avec lui.
            Heads(x, words, xs);
            Heads(y, words, ys);
            AddPair(FamilyAccent, x, y, xs, ys, sheets, pairs, seen);
        }

        private static void Heads(Word word, Dictionary<string, Word> words, List<Occurrence> into)
        {
            if (!char.IsLower(word.Form[0])) return;
            Word capital;
            if (!words.TryGetValue(char.ToUpperInvariant(word.Form[0]) + word.Form.Substring(1), out capital)) return;
            foreach (var occurrence in capital.All)
                if (occurrence.Head && !occurrence.Title) into.Add(occurrence);
        }

        private static List<Occurrence> Inside(Word word)
        {
            var list = new List<Occurrence>();
            foreach (var occurrence in word.All)
                if (!occurrence.Title && (!occurrence.Head || char.IsUpper(word.Form[0]) == false || word.Inside > 0)) list.Add(occurrence);
            return list;
        }

        /// <summary>Singulier et pluriel, masculin et féminin : la même fin à un « s », un « e », un « x » près.</summary>
        private static bool Inflected(string a, string b)
        {
            var x = a.ToLowerInvariant();
            var y = b.ToLowerInvariant();
            if (x.Length > y.Length) { var swap = x; x = y; y = swap; }
            if (!y.StartsWith(x, StringComparison.Ordinal)) return false;
            var tail = y.Substring(x.Length);
            return tail == "s" || tail == "e" || tail == "es" || tail == "x";
        }

        private static void AddPair(string family, Word x, Word y, List<Occurrence> xs, List<Occurrence> ys, HashSet<string> sheets, List<CoherencePair> pairs, HashSet<string> seen, bool shared = false)
        {
            if (xs.Count == 0 || ys.Count == 0) return;
            var key = KeyOf(family, x.Form, y.Form);
            if (!seen.Add(key)) return;
            var a = new CoherenceForm { Form = x.Form, HasSheet = sheets.Contains(x.Form) };
            var b = new CoherenceForm { Form = y.Form, HasSheet = sheets.Contains(y.Form) };
            foreach (var occurrence in xs) a.Passages.Add(PassageOf(occurrence));
            foreach (var occurrence in ys) b.Passages.Add(PassageOf(occurrence));
            // La graphie d'une fiche l'emporte sur le nombre.
            var first = a.HasSheet != b.HasSheet ? (a.HasSheet ? a : b) : (a.Count >= b.Count ? a : b);
            var second = ReferenceEquals(first, a) ? b : a;
            var directed = first.HasSheet != second.HasSheet || second.Count * 2 <= first.Count;
            // Un mot courant écrit une fois avec sa capitale (« la Raison », « le Savoir ») l'a souvent exprès :
            // la minuscule plus fréquente ne prouve rien, l'auteur choisit (30/12).
            if (family == FamilyCapital && !first.HasSheet && char.IsLower(first.Form[0])) directed = false;
            if (shared) directed = false;
            pairs.Add(new CoherencePair { Family = family, A = first, B = second, Directed = directed, Key = key });
        }

        /// <summary>L'orthographe de 1990 : les mots du livre écrits des deux façons, réunis par famille (ce qui
        /// précède le premier circonflexe : « entraî- »). Chaque passage sait ce qu'il devient dans l'autre norme.</summary>
        private static void AddReform(Dictionary<string, List<Word>> byLower, Knowledge knowledge, List<CoherencePair> pairs, HashSet<string> reformed)
        {
            // La famille : le mot jusqu'à la lettre qui suit son premier circonflexe (« entraîn- », « maît- »).
            var families = new SortedDictionary<string, List<string[]>>(StringComparer.Ordinal);
            foreach (var entry in byLower)
            {
                var old = entry.Key;
                if (old.IndexOf('î') < 0 && old.IndexOf('û') < 0) continue;
                var modern = old.Replace('î', 'i').Replace('û', 'u');
                int cut;
                if (!byLower.ContainsKey(modern) || !ReformTwins(old, modern, out cut)) continue;
                // Un nom propre (« Benoît » / « Benoit ») n'est pas une affaire de norme : l'autre famille le dit.
                if (knowledge.Known != null ? !knowledge.Known(old) : !HasLower(entry.Value)) continue;
                var stem = old.Substring(0, Math.Min(old.Length, cut + 2));
                List<string[]> list;
                if (!families.TryGetValue(stem, out list)) families[stem] = list = new List<string[]>();
                list.Add(new[] { old, modern });
            }
            // Toute la famille suit : « entraînait », que le livre n'écrit que d'une façon, changera de norme
            // avec « entraîner ». Côté 1990, le dictionnaire dit si le mot est de la famille (« entrain » non).
            foreach (var family in families)
            {
                var stem = family.Key;
                var plain = stem.Replace('î', 'i').Replace('û', 'u');
                var has = new HashSet<string>(StringComparer.Ordinal);
                foreach (var twin in family.Value) has.Add(twin[0]);
                foreach (var key in byLower.Keys)
                {
                    int cut;
                    if (key.StartsWith(stem, StringComparison.Ordinal))
                    {
                        var modern = key.Replace('î', 'i').Replace('û', 'u');
                        if (has.Contains(key) || !ReformTwins(key, modern, out cut)) continue;
                        if (knowledge.Known != null ? !knowledge.Known(key) : !HasLower(byLower[key])) continue;
                        has.Add(key);
                        family.Value.Add(new[] { key, modern });
                    }
                    else if (knowledge.Known != null && key.StartsWith(plain, StringComparison.Ordinal))
                    {
                        var old = stem + key.Substring(stem.Length);
                        if (has.Contains(old) || !ReformTwins(old, key, out cut) || !knowledge.Known(old)) continue;
                        has.Add(old);
                        family.Value.Add(new[] { old, key });
                    }
                }
            }
            foreach (var family in families)
            {
                var classic = new CoherenceForm();
                var modern = new CoherenceForm();
                var classicNames = new List<KeyValuePair<string, int>>();
                var modernNames = new List<KeyValuePair<string, int>>();
                foreach (var twin in family.Value)
                {
                    var before = classic.Count;
                    Fill(classic, byLower, twin[0], twin[1]);
                    classicNames.Add(new KeyValuePair<string, int>(twin[0], classic.Count - before));
                    before = modern.Count;
                    Fill(modern, byLower, twin[1], twin[0]);
                    modernNames.Add(new KeyValuePair<string, int>(twin[1], modern.Count - before));
                }
                if (classic.Count == 0 || modern.Count == 0) continue;
                foreach (var twin in family.Value) { reformed.Add(twin[0]); reformed.Add(twin[1]); }
                classic.Form = Names(classicNames);
                modern.Form = Names(modernNames);
                var first = classic.Count >= modern.Count ? classic : modern;
                var second = ReferenceEquals(first, classic) ? modern : classic;
                pairs.Add(new CoherencePair { Family = FamilyReform, A = first, B = second, Directed = second.Count * 2 <= first.Count, Key = FamilyReform + ":" + Bare(family.Key) });
            }
        }

        private static bool HasLower(List<Word> words)
        {
            foreach (var word in words) if (char.IsLower(word.Form[0])) return true;
            return false;
        }

        private static void Fill(CoherenceForm form, Dictionary<string, List<Word>> byLower, string key, string target)
        {
            List<Word> words;
            if (!byLower.TryGetValue(key, out words)) return;
            foreach (var word in words)
                foreach (var occurrence in word.All)
                {
                    if (occurrence.Title) continue;
                    var passage = PassageOf(occurrence);
                    passage.Target = target;
                    form.Passages.Add(passage);
                }
        }

        /// <summary>Le nom d'une famille : ses mots, du plus fréquent au plus rare, trois au plus.</summary>
        private static string Names(List<KeyValuePair<string, int>> names)
        {
            names.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y)
            {
                return x.Value != y.Value ? y.Value.CompareTo(x.Value) : string.CompareOrdinal(x.Key, y.Key);
            });
            var shown = new List<string>();
            foreach (var name in names) { if (name.Value > 0 && shown.Count < 3) shown.Add(name.Key); }
            var more = 0;
            foreach (var name in names) if (name.Value > 0) more++;
            return string.Join(", ", shown.ToArray()) + (more > shown.Count ? "…" : "");
        }

        /// <summary>Les graphies d'un même mot qui ne diffèrent que par la capitale, réunies en une seule : celle
        /// d'une fiche, sinon la minuscule, sinon la plus fréquente ; tous leurs passages.</summary>
        private static Word Merged(List<Word> variants, HashSet<string> sheets)
        {
            if (variants.Count == 1) return variants[0];
            Word best = null;
            var rank = -1;
            var merged = new Word();
            foreach (var variant in variants)
            {
                var score = (sheets.Contains(variant.Form) ? 2000000 : 0) + (char.IsLower(variant.Form[0]) ? 1000000 : 0) + variant.All.Count;
                if (score > rank) { rank = score; best = variant; }
                merged.All.AddRange(variant.All);
                merged.Inside += variant.Inside;
            }
            merged.Form = best.Form;
            return merged;
        }

        /// <summary>L'auteur a-t-il gardé cette paire sous l'une de ses capitales ? Une paire gardée avant le
        /// 30/12 porte la clé de la graphie d'alors : elle reste gardée.</summary>
        private static bool KeptUnderAnyCapital(string family, List<Word> xs, List<Word> ys, Knowledge knowledge)
        {
            if (knowledge.Kept == null) return false;
            foreach (var x in xs)
                foreach (var y in ys)
                    if (knowledge.Kept.Contains(KeyOf(family, x.Form, y.Form))) return true;
            return false;
        }

        /// <summary>La clé d'une paire, stable d'une analyse à l'autre : c'est elle que « Garder les deux »
        /// enregistre dans le projet.</summary>
        public static string KeyOf(string family, string a, string b)
        {
            return string.CompareOrdinal(a, b) <= 0 ? family + ":" + a + "|" + b : family + ":" + b + "|" + a;
        }

        private static CoherencePassage PassageOf(Occurrence occurrence)
        {
            var flat = occurrence.Text.Paragraphs[occurrence.Paragraph] ?? "";
            int at;
            var excerpt = BookProof.Sentence(flat, occurrence.Start, occurrence.Length, out at);
            return new CoherencePassage
            {
                ItemId = occurrence.Text.Id, ItemTitle = occurrence.Text.Title, Paragraph = occurrence.Paragraph, Start = occurrence.Start, Length = occurrence.Length,
                Text = flat.Substring(occurrence.Start, occurrence.Length), Excerpt = excerpt, ExcerptStart = at
            };
        }

        /// <summary>Ce que devient un passage de la graphie à remplacer : la graphie courante, la capitale de
        /// début de phrase gardée.</summary>
        public static string Unified(CoherencePair pair, CoherencePassage passage)
        {
            var target = passage.Target ?? pair.A.Form;
            // Un nom en plusieurs mots : seule la première lettre change, l'apostrophe et l'espace de l'auteur restent.
            if (pair.Family == FamilyCapital && target.IndexOf(' ') > 0 && passage.Text.Length == target.Length) return target[0] + passage.Text.Substring(1);
            if (pair.Family == FamilyCapital) return target;
            if (passage.Target != null && passage.Text.Length > 1 && passage.Text.ToUpperInvariant() == passage.Text) return target.ToUpperInvariant();
            if (passage.Text.Length > 0 && char.IsUpper(passage.Text[0]) && char.IsLower(target[0])) return char.ToUpperInvariant(target[0]) + target.Substring(1);
            return target;
        }
    }
}
