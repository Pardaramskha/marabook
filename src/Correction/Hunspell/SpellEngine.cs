using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Marabook.Correction.Hunspell
{
    /// <summary>Le moteur Hunspell maison (batch 27, lot C) — JAMAIS
    /// d'expansion du lexique : les 87 105 radicaux sont indexés tels quels
    /// et les affixes se retirent À LA VOLÉE à la recherche (essai des
    /// suffixes/préfixes applicables, radical vérifié, drapeaux contrôlés).
    /// Gère FLAG long, NEEDAFFIX, FORBIDDENWORD, KEEPCASE, NOSUGGEST,
    /// CIRCUMFIX (déclaré mais inerte dans le .aff 7.7), FULLSTRIP, ICONV,
    /// les règles de casse (initiale capitale acceptée si la minuscule
    /// l'est ; l'inverse jamais pour un nom propre). Ni COMPOUND ni PHONE
    /// (doctrine). Aucune dépendance WPF.</summary>
    public sealed class SpellEngine
    {
        private readonly AffixFile _affix;
        // radical → jeux de drapeaux (une liste : les homonymes existent).
        private readonly Dictionary<string, List<string[]>> _stems;
        // index des entrées d'affixes par APPEND (la clé de la désaffixation).
        private readonly Dictionary<string, List<AffixHit>> _suffixByAppend
            = new Dictionary<string, List<AffixHit>>();
        private readonly Dictionary<string, List<AffixHit>> _prefixByAppend
            = new Dictionary<string, List<AffixHit>>();
        private readonly List<int> _suffixLengths = new List<int>();
        private readonly List<int> _prefixLengths = new List<int>();

        private sealed class AffixHit
        {
            public AffixRule Rule;
            public AffixEntry Entry;
        }

        public int StemCount { get { return _stems.Count; } }
        public AffixFile Affix { get { return _affix; } }

        // Voisinage clavier (KEY, batch 29 0.6) : deux caractères adjacents
        // sur une même rangée déclarée valent une substitution privilégiée —
        // « parlee » tapé « parlwe » vient d'un doigt qui a glissé.
        private readonly Dictionary<char, string> _keyNeighbors
            = new Dictionary<char, string>();

        private SpellEngine(AffixFile affix, Dictionary<string, List<string[]>> stems)
        {
            _affix = affix;
            _stems = stems;
            IndexAffixes(_affix.Suffixes, _suffixByAppend, _suffixLengths);
            IndexAffixes(_affix.Prefixes, _prefixByAppend, _prefixLengths);
            foreach (var row in _affix.KeyRows.Split('|'))
                for (var i = 0; i < row.Length; i++)
                {
                    if (i > 0) AddKeyNeighbor(row[i], row[i - 1]);
                    if (i < row.Length - 1) AddKeyNeighbor(row[i], row[i + 1]);
                }
        }

        private void AddKeyNeighbor(char key, char neighbor)
        {
            string current;
            if (!_keyNeighbors.TryGetValue(key, out current))
                _keyNeighbors[key] = neighbor.ToString();
            else if (current.IndexOf(neighbor) < 0)
                _keyNeighbors[key] = current + neighbor;
        }

        public static SpellEngine Load(string affPath, string dicPath)
        {
            return Load(affPath, dicPath, null);
        }

        /// <summary>Le dictionnaire principal, puis les COMPLÉMENTS (1.0.5 :
        /// dict/fr-complement.dic — les mots que Grammalecte n'a pas, mêmes
        /// drapeaux, même .aff) : un radical présent dans deux fichiers
        /// cumule ses jeux de drapeaux. Un complément absent est ignoré.</summary>
        public static SpellEngine Load(string affPath, string dicPath, IEnumerable<string> extraDicPaths)
        {
            var affix = AffixFile.Load(affPath);
            var stems = new Dictionary<string, List<string[]>>(
                100000, StringComparer.Ordinal);
            ReadDic(dicPath, affix, stems);
            if (extraDicPaths != null)
                foreach (var extra in extraDicPaths)
                    if (extra != null && File.Exists(extra)) ReadDic(extra, affix, stems);
            return new SpellEngine(affix, stems);
        }

        private static void ReadDic(string dicPath, AffixFile affix, Dictionary<string, List<string[]>> stems)
        {
            var lines = File.ReadAllLines(dicPath, Encoding.UTF8);
            // Première ligne = compte annoncé ; on la lit sans s'y fier.
            for (var i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Length == 0 || line[0] == '#') continue; // un commentaire dans un complément
                // Champs morphologiques éventuels après tab/espace : ignorés.
                var cut = line.IndexOf('\t');
                if (cut >= 0) line = line.Substring(0, cut);
                var slash = line.IndexOf('/');
                string word;
                string[] flags;
                if (slash >= 0)
                {
                    word = line.Substring(0, slash).Replace("\\/", "/");
                    flags = affix.ParseFlags(line.Substring(slash + 1));
                }
                else
                {
                    word = line.Replace("\\/", "/");
                    flags = AffixEntry.None;
                }
                if (word.Length == 0) continue;
                List<string[]> sets;
                if (!stems.TryGetValue(word, out sets))
                {
                    sets = new List<string[]>(1);
                    stems[word] = sets;
                }
                sets.Add(flags);
            }
        }

        private static void IndexAffixes(Dictionary<string, AffixRule> rules,
            Dictionary<string, List<AffixHit>> byAppend, List<int> lengths)
        {
            var seen = new HashSet<int>();
            foreach (var rule in rules.Values)
                foreach (var entry in rule.Entries)
                {
                    List<AffixHit> list;
                    if (!byAppend.TryGetValue(entry.Append, out list))
                    {
                        list = new List<AffixHit>();
                        byAppend[entry.Append] = list;
                    }
                    list.Add(new AffixHit { Rule = rule, Entry = entry });
                    seen.Add(entry.Append.Length);
                }
            foreach (var length in seen) lengths.Add(length);
            lengths.Sort();
        }

        // ============================================================ recherche

        private enum Verdict { None, Accept, Forbidden }

        /// <summary>Le mot est-il correct ? Applique ICONV puis les règles de
        /// casse : la forme exacte d'abord, puis la minuscule pour une
        /// initiale capitale (début de phrase), puis minuscule ET Capitalisée
        /// pour un tout-capitales — jamais l'inverse (un nom propre en
        /// minuscules reste faux).</summary>
        public bool Accepts(string word)
        {
            bool noSuggest;
            return AcceptsDetail(word, out noSuggest);
        }

        /// <summary>Comme Accepts, en disant AUSSI si toutes les voies
        /// passent par NOSUGGEST (formes valides jamais proposées).</summary>
        public bool AcceptsDetail(string word, out bool noSuggestOnly)
        {
            noSuggestOnly = false;
            if (string.IsNullOrEmpty(word)) return false;
            var w = ApplyIconv(word);
            bool ns;
            var exact = CheckForm(w, false, out ns);
            if (exact == Verdict.Forbidden) return false;
            if (exact == Verdict.Accept) { noSuggestOnly = ns; return true; }

            var shape = ShapeOf(w);
            if (shape == Shape.Capitalized)
            {
                var lower = Lower(w);
                var folded = CheckForm(lower, true, out ns);
                if (folded == Verdict.Forbidden) return false;
                if (folded == Verdict.Accept) { noSuggestOnly = ns; return true; }
            }
            else if (shape == Shape.AllCaps)
            {
                // batch 29, 0.7 : Forbidden se teste ici aussi — un mot
                // interdit tapé en capitales était accepté (la branche
                // Capitalized, elle, le refusait déjà).
                var lower = Lower(w);
                var folded = CheckForm(lower, true, out ns);
                if (folded == Verdict.Forbidden) return false;
                if (folded == Verdict.Accept) { noSuggestOnly = ns; return true; }
                var capital = Capitalize(lower);
                folded = CheckForm(capital, true, out ns);
                if (folded == Verdict.Forbidden) return false;
                if (folded == Verdict.Accept) { noSuggestOnly = ns; return true; }
            }
            return false;
        }

        // ---- le début d'un mot connu (24/12)

        private string[] _sortedStems;
        private int _longestStrip;
        private readonly object _startsGate = new object();
        // Les réponses déjà données : le correcteur repasse sur le même paragraphe à chaque frappe.
        private readonly Dictionary<string, bool> _startsMemo = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>Ce fragment est-il le DÉBUT d'un mot connu (24/12, revue 2.0.0) — un radical du
        /// dictionnaire, ou une forme qu'un suffixe tire d'un radical (« mangeaie » : manger +
        /// « aient ») ? C'est ce qui distingue une parole coupée (« vraim… ») d'une faute collée à des
        /// points de suspension (« hesita… »). Accents compris : « hesita » n'ouvre pas « hésitation ».
        /// Un préfixe du dictionnaire (« centi » + mètre) peut précéder le tout.
        /// N'est appelé que pour un mot INCONNU suivi de « … » : rien ne s'ajoute au chemin des
        /// autres mots, et les radicaux ne sont triés qu'au premier appel.</summary>
        public bool StartsKnown(string fragment)
        {
            if (string.IsNullOrEmpty(fragment)) return false;
            var w = ApplyIconv(fragment);
            lock (_startsGate)
            {
                if (_sortedStems == null)
                {
                    var sorted = new string[_stems.Count];
                    _stems.Keys.CopyTo(sorted, 0);
                    Array.Sort(sorted, StringComparer.Ordinal);
                    foreach (var rule in _affix.Suffixes.Values)
                        foreach (var entry in rule.Entries)
                            if (entry.Strip.Length > _longestStrip) _longestStrip = entry.Strip.Length;
                    _sortedStems = sorted;
                }
                bool known;
                if (_startsMemo.TryGetValue(w, out known)) return known;
                var lower = Lower(w);
                known = StartsAffixed(w) || (lower != w && StartsAffixed(lower));
                if (_startsMemo.Count >= 4096) _startsMemo.Clear();
                _startsMemo[w] = known;
                return known;
            }
        }

        private bool StartsAffixed(string fragment)
        {
            if (StartsForm(fragment)) return true;
            foreach (var rule in _affix.Prefixes.Values)
                foreach (var entry in rule.Entries)
                {
                    if (entry.Append.Length == 0 || fragment.Length < entry.Append.Length + 2 || !fragment.StartsWith(entry.Append, StringComparison.Ordinal)) continue;
                    if (StartsForm(entry.Strip + fragment.Substring(entry.Append.Length))) return true;
                }
            return false;
        }

        private int FirstStemFrom(string prefix)
        {
            int low = 0, high = _sortedStems.Length;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (string.CompareOrdinal(_sortedStems[middle], prefix) < 0) low = middle + 1;
                else high = middle;
            }
            return low;
        }

        private bool StartsForm(string fragment)
        {
            // Un radical commence ainsi.
            var at = FirstStemFrom(fragment);
            if (at < _sortedStems.Length && _sortedStems[at].StartsWith(fragment, StringComparison.Ordinal)) return true;
            // Une forme fléchie : le fragment = la base d'un radical (le radical moins ce que le suffixe
            // retire) + le début de ce que le suffixe ajoute.
            for (var cut = fragment.Length - 1; cut >= 1; cut--)
            {
                var stemPart = fragment.Substring(0, cut);
                var added = fragment.Substring(cut);
                for (var i = FirstStemFrom(stemPart); i < _sortedStems.Length && _sortedStems[i].StartsWith(stemPart, StringComparison.Ordinal); i++)
                {
                    var stem = _sortedStems[i];
                    var strip = stem.Length - cut;
                    if (strip > _longestStrip) continue;
                    foreach (var flags in _stems[stem])
                        foreach (var flag in flags)
                        {
                            AffixRule rule;
                            if (!_affix.Suffixes.TryGetValue(flag, out rule)) continue;
                            foreach (var entry in rule.Entries)
                                if (entry.Strip.Length == strip && entry.Append.StartsWith(added, StringComparison.Ordinal)
                                    && stem.EndsWith(entry.Strip, StringComparison.Ordinal) && MatchesEnd(stem, entry.Condition)) return true;
                        }
                }
            }
            return false;
        }

        /// <summary>Les RACINES qui acceptent ce mot (b45) : l'entrée exacte du
        /// dictionnaire, et les radicaux atteints par un SUFFIXE (pluriel,
        /// féminin, conjugaison : chevaux → cheval, répondit → répondre) —
        /// jamais par un préfixe (« refaire » n'est pas « faire »). Vide si
        /// le mot est inconnu. En minuscules, sans doublon, la plus courte
        /// d'abord — c'est la clé des répétitions et des verbes de dialogue.</summary>
        public List<string> Stems(string word)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(word)) return result;
            var w = ApplyIconv(word);
            var shape = ShapeOf(w);
            CollectStems(w, false, result);
            if (shape == Shape.Capitalized || shape == Shape.AllCaps)
                CollectStems(Lower(w), true, result);
            if (shape == Shape.AllCaps)
                CollectStems(Capitalize(Lower(w)), true, result);
            result.Sort(delegate(string a, string b)
            {
                return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
            });
            return result;
        }

        /// <summary>Ce mot peut-il être un VERBE (30/11) — un infinitif du
        /// dictionnaire, ou une forme qu'un modèle de conjugaison tire d'un
        /// infinitif (« répondant » : le nom, et aussi « répondre ») ? Le
        /// dictionnaire range les modèles de conjugaison sous des drapeaux à
        /// initiale minuscule (a0, tA, p+…), tout le reste (pluriels, féminins,
        /// élisions) sous une majuscule ou avec une apostrophe. Le clic droit
        /// s'en sert pour ne proposer « Conjuguer » que sur un verbe.</summary>
        public bool IsVerbForm(string word)
        {
            if (string.IsNullOrEmpty(word)) return false;
            var w = ApplyIconv(word);
            if (VerbIn(w, false)) return true;
            var shape = ShapeOf(w);
            return (shape == Shape.Capitalized || shape == Shape.AllCaps) && VerbIn(Lower(w), true);
        }

        private static bool IsVerbFlag(string flag)
        {
            return flag != null && flag.Length == 2 && flag[0] >= 'a' && flag[0] <= 'z' && flag[1] != (char)39;
        }

        private bool VerbIn(string form, bool caseChanged)
        {
            List<string[]> sets;
            if (_stems.TryGetValue(form, out sets))
                foreach (var flags in sets)
                {
                    if (Has(flags, _affix.ForbiddenFlag) || Has(flags, _affix.NeedAffixFlag)) continue;
                    if (caseChanged && Has(flags, _affix.KeepCaseFlag)) continue;
                    foreach (var flag in flags) if (IsVerbFlag(flag)) return true;
                }
            foreach (var length in _suffixLengths)
            {
                if (length > form.Length) break;
                List<AffixHit> hits;
                if (!_suffixByAppend.TryGetValue(form.Substring(form.Length - length), out hits)) continue;
                foreach (var hit in hits)
                {
                    if (!IsVerbFlag(hit.Rule.Flag)) continue;
                    var stem = form.Substring(0, form.Length - length) + hit.Entry.Strip;
                    if (stem.Length == 0 && !_affix.FullStrip) continue;
                    if (!MatchesEnd(stem, hit.Entry.Condition)) continue;
                    if (RequiresCircumfixPartner(hit.Entry)) continue;
                    List<string[]> stemSets;
                    if (!_stems.TryGetValue(stem, out stemSets)) continue;
                    foreach (var flags in stemSets)
                    {
                        if (!Has(flags, hit.Rule.Flag) || Has(flags, _affix.ForbiddenFlag)) continue;
                        if (caseChanged && Has(flags, _affix.KeepCaseFlag)) continue;
                        return true;
                    }
                }
            }
            return false;
        }

        private void CollectStems(string form, bool caseChanged, List<string> into)
        {
            List<string[]> sets;
            if (_stems.TryGetValue(form, out sets))
                foreach (var flags in sets)
                {
                    if (Has(flags, _affix.ForbiddenFlag)) return;
                    if (Has(flags, _affix.NeedAffixFlag)) continue;
                    if (caseChanged && Has(flags, _affix.KeepCaseFlag)) continue;
                    AddStem(into, form);
                    break;
                }
            foreach (var length in _suffixLengths)
            {
                if (length > form.Length) break;
                List<AffixHit> hits;
                if (!_suffixByAppend.TryGetValue(form.Substring(form.Length - length), out hits)) continue;
                foreach (var hit in hits)
                {
                    var stem = form.Substring(0, form.Length - length) + hit.Entry.Strip;
                    if (stem.Length == 0 && !_affix.FullStrip) continue;
                    if (!MatchesEnd(stem, hit.Entry.Condition)) continue;
                    if (RequiresCircumfixPartner(hit.Entry)) continue;
                    List<string[]> stemSets;
                    if (!_stems.TryGetValue(stem, out stemSets)) continue;
                    foreach (var flags in stemSets)
                    {
                        if (!Has(flags, hit.Rule.Flag)) continue;
                        if (Has(flags, _affix.ForbiddenFlag)) continue;
                        if (caseChanged && Has(flags, _affix.KeepCaseFlag)) continue;
                        AddStem(into, stem);
                        break;
                    }
                }
            }
        }

        private static void AddStem(List<string> into, string stem)
        {
            var lower = stem.ToLowerInvariant();
            if (!into.Contains(lower)) into.Add(lower);
        }

        /// <summary>Une forme donnée, dans une casse donnée. caseChanged :
        /// la forme diffère de la surface tapée — les entrées KEEPCASE ne
        /// comptent plus (Po/|| n'autorise ni PO ni po).</summary>
        private Verdict CheckForm(string form, bool caseChanged, out bool noSuggestOnly)
        {
            noSuggestOnly = false;
            var sawNoSuggest = false;
            var sawPlain = false;
            var verdict = Verdict.None;

            List<string[]> sets;
            if (_stems.TryGetValue(form, out sets))
                foreach (var flags in sets)
                {
                    if (Has(flags, _affix.ForbiddenFlag)) return Verdict.Forbidden;
                    if (Has(flags, _affix.NeedAffixFlag)) continue;
                    if (caseChanged && Has(flags, _affix.KeepCaseFlag)) continue;
                    verdict = Verdict.Accept;
                    if (Has(flags, _affix.NoSuggestFlag)) sawNoSuggest = true;
                    else sawPlain = true;
                }
            if (verdict == Verdict.Accept)
            {
                noSuggestOnly = sawNoSuggest && !sawPlain;
                return verdict;
            }

            // — Suffixe seul, puis préfixe seul, puis préfixe + suffixe.
            if (TrySuffixes(form, caseChanged, null, null)) return Accept(out noSuggestOnly);
            foreach (var length in _prefixLengths)
            {
                if (length > form.Length) break;
                List<AffixHit> hits;
                if (!_prefixByAppend.TryGetValue(form.Substring(0, length), out hits))
                    continue;
                foreach (var hit in hits)
                {
                    var rest = hit.Entry.Strip
                        + form.Substring(length, form.Length - length);
                    if (rest.Length == 0 && !_affix.FullStrip) continue;
                    if (!MatchesStart(rest, hit.Entry.Condition)) continue;
                    // préfixe direct sur le radical
                    if (StemHasFlag(rest, hit.Rule.Flag, caseChanged,
                        RequiresCircumfixPartner(hit.Entry) ? _affix.CircumfixFlag : null))
                        return Accept(out noSuggestOnly);
                    // croisé : préfixe + suffixe
                    if (hit.Rule.CrossProduct
                        && TrySuffixes(rest, caseChanged, hit.Rule.Flag, hit.Entry))
                        return Accept(out noSuggestOnly);
                }
            }
            return Verdict.None;
        }

        private static Verdict Accept(out bool noSuggestOnly)
        {
            noSuggestOnly = false; // une voie affixée est toujours suggérable
            return Verdict.Accept;
        }

        /// <summary>Les voies suffixées d'une forme. prefixFlag/prefixEntry :
        /// non nuls en croisement — le préfixe déjà retiré doit être autorisé
        /// par le radical OU par la continuation du suffixe, et les deux
        /// moitiés d'un circonfixe se réclament l'une l'autre.</summary>
        private bool TrySuffixes(string form, bool caseChanged,
            string prefixFlag, AffixEntry prefixEntry)
        {
            foreach (var length in _suffixLengths)
            {
                if (length > form.Length) break;
                List<AffixHit> hits;
                if (!_suffixByAppend.TryGetValue(
                    form.Substring(form.Length - length), out hits)) continue;
                foreach (var hit in hits)
                {
                    if (prefixFlag != null && !hit.Rule.CrossProduct) continue;
                    var stem = form.Substring(0, form.Length - length)
                        + hit.Entry.Strip;
                    if (stem.Length == 0 && !_affix.FullStrip) continue;
                    if (!MatchesEnd(stem, hit.Entry.Condition)) continue;
                    // Circonfixe : un suffixe marqué seul est invalide, et en
                    // croisement les deux côtés doivent l'être (inerte en 7.7).
                    var suffixCircum = RequiresCircumfixPartner(hit.Entry);
                    if (prefixFlag == null && suffixCircum) continue;
                    if (prefixFlag != null)
                    {
                        var prefixCircum = RequiresCircumfixPartner(prefixEntry);
                        if (suffixCircum != prefixCircum) continue;
                    }
                    List<string[]> sets;
                    if (!_stems.TryGetValue(stem, out sets)) continue;
                    foreach (var flags in sets)
                    {
                        // Le drapeau du suffixe : porté par le radical, OU — en
                        // croisement, règle Hunspell — par la continuation du
                        // préfixe déjà retiré (1.0.5 : « PFX Um centi/S. » +
                        // « mètre/Um » → « centimètres » ; le radical n'a pas S.,
                        // le préfixe l'apporte — les unités au pluriel rougissaient).
                        if (!Has(flags, hit.Rule.Flag)
                            && !(prefixEntry != null && prefixEntry.ContinuationHas(hit.Rule.Flag))) continue;
                        if (Has(flags, _affix.ForbiddenFlag)) continue;
                        if (caseChanged && Has(flags, _affix.KeepCaseFlag)) continue;
                        if (prefixFlag != null && !Has(flags, prefixFlag)
                            && !hit.Entry.ContinuationHas(prefixFlag)) continue;
                        return true;
                    }
                }
            }
            return false;
        }

        private bool StemHasFlag(string stem, string flag, bool caseChanged,
            string forbiddenAlone)
        {
            if (forbiddenAlone != null) return false; // circonfixe seul : non
            List<string[]> sets;
            if (!_stems.TryGetValue(stem, out sets)) return false;
            foreach (var flags in sets)
            {
                if (!Has(flags, flag)) continue;
                if (Has(flags, _affix.ForbiddenFlag)) continue;
                if (caseChanged && Has(flags, _affix.KeepCaseFlag)) continue;
                return true;
            }
            return false;
        }

        private bool RequiresCircumfixPartner(AffixEntry entry)
        {
            return _affix.CircumfixFlag != null
                && entry.ContinuationHas(_affix.CircumfixFlag);
        }

        private static bool Has(string[] flags, string flag)
        {
            if (flag == null) return false;
            foreach (var f in flags) if (f == flag) return true;
            return false;
        }

        private static bool MatchesEnd(string stem, ConditionItem[] condition)
        {
            if (condition == null) return true;
            if (stem.Length < condition.Length) return false;
            var offset = stem.Length - condition.Length;
            for (var i = 0; i < condition.Length; i++)
                if (!condition[i].Matches(stem[offset + i])) return false;
            return true;
        }

        private static bool MatchesStart(string stem, ConditionItem[] condition)
        {
            if (condition == null) return true;
            if (stem.Length < condition.Length) return false;
            for (var i = 0; i < condition.Length; i++)
                if (!condition[i].Matches(stem[i])) return false;
            return true;
        }

        private string ApplyIconv(string word)
        {
            var touched = false;
            foreach (var pair in _affix.InputConversions)
                if (word.IndexOf(pair[0], StringComparison.Ordinal) >= 0)
                { touched = true; break; }
            if (!touched) return word;
            foreach (var pair in _affix.InputConversions)
                word = word.Replace(pair[0], pair[1]);
            return word;
        }

        // ================================================================ casse

        private enum Shape { Lower, Capitalized, AllCaps, Mixed }

        private static Shape ShapeOf(string word)
        {
            var letters = 0;
            var upper = 0;
            var firstUpper = false;
            foreach (var c in word)
            {
                if (!char.IsLetter(c)) continue;
                if (letters == 0) firstUpper = char.IsUpper(c);
                letters++;
                if (char.IsUpper(c)) upper++;
            }
            if (upper == 0) return Shape.Lower;
            if (upper == letters && letters > 1) return Shape.AllCaps;
            if (upper == 1 && firstUpper) return Shape.Capitalized;
            if (upper == letters) return Shape.AllCaps;
            return Shape.Mixed;
        }

        private static string Lower(string word)
        {
            return word.ToLowerInvariant();
        }

        private static string Capitalize(string lower)
        {
            if (lower.Length == 0) return lower;
            return char.ToUpperInvariant(lower[0]) + lower.Substring(1);
        }

        // ========================================================== suggestions

        // Mémo des suggestions (batch 30) : Suggest est LE coût dominant de
        // la correction (dizaines de ms par mot inconnu — mesuré 6,5 s pour
        // un panneau de 150 signalements à froid). Le moteur est immuable et
        // partagé ; le mémo est sous verrou pour que le préchauffage
        // d'arrière-plan et le fil UI cohabitent. Les listes rendues sont des
        // COPIES : l'appelant peut les remanier (insertion des mots appris)
        // sans corrompre le mémo.
        private readonly Dictionary<string, List<string>> _suggestMemo
            = new Dictionary<string, List<string>>();
        private readonly object _suggestGate = new object();

        /// <summary>Suggestions plafonnées à 10, dans l'ordre de confiance :
        /// REP (les confusions typiques du français), MAP (les variantes
        /// accentuées), Damerau-Levenshtein 1 sur l'alphabet TRY, puis une
        /// distance 2 bornée si la moisson est maigre. La casse du mot
        /// d'origine est rétablie. PAS de n-grammes (doctrine : backlog).
        /// Mémoïsé et sûr entre fils (batch 30).</summary>
        public List<string> Suggest(string word)
        {
            if (string.IsNullOrEmpty(word)) return new List<string>();
            lock (_suggestGate)
            {
                List<string> memo;
                if (_suggestMemo.TryGetValue(word, out memo))
                    return new List<string>(memo);
            }
            // Calcul HORS verrou (pur, sur structures immuables) : deux fils
            // peuvent calculer le même mot en même temps, le second dépôt
            // gagne — même résultat, aucune corruption.
            var computed = SuggestUncached(word);
            lock (_suggestGate) _suggestMemo[word] = computed;
            return new List<string>(computed);
        }

        /// <summary>Vrai si le mot est déjà au mémo — le panneau Correction
        /// n'affiche au clic que ce qui est prêt, le reste arrive par la file
        /// d'arrière-plan (batch 30).</summary>
        public bool HasSuggestMemo(string word)
        {
            lock (_suggestGate) return _suggestMemo.ContainsKey(word);
        }

        private List<string> SuggestUncached(string word)
        {
            var results = new List<string>();
            if (string.IsNullOrEmpty(word)) return results;
            var w = ApplyIconv(word);
            var shape = ShapeOf(w);
            var work = shape == Shape.Capitalized || shape == Shape.AllCaps
                ? Lower(w) : w;
            var seen = new HashSet<string> { work };
            var repCandidates = new List<string>();

            // 1. REP — avec ancres ^ et $.
            foreach (var pair in _affix.Replacements)
            {
                var from = pair[0];
                var to = pair[1].Replace("_", " ");
                if (from.StartsWith("^", StringComparison.Ordinal))
                {
                    var body = from.Substring(1);
                    var anchoredEnd = body.EndsWith("$", StringComparison.Ordinal);
                    if (anchoredEnd) body = body.Substring(0, body.Length - 1);
                    // batch 29, 0.4 : la branche non ancrée passait un
                    // exactOverride égal au candidat, ce qui court-circuitait
                    // Restore — « Ecole » corrigé par REP ^e é sortait
                    // « école » au lieu d'« École ». Seule la branche
                    // pleine-correspondance garde le remplacement verbatim.
                    if (anchoredEnd
                        ? work == body
                        : work.StartsWith(body, StringComparison.Ordinal))
                        Offer(results, seen, to + work.Substring(body.Length), shape,
                            anchoredEnd ? to : null);
                    continue;
                }
                if (from.EndsWith("$", StringComparison.Ordinal))
                {
                    var body = from.Substring(0, from.Length - 1);
                    if (work.EndsWith(body, StringComparison.Ordinal))
                        Offer(results, seen,
                            work.Substring(0, work.Length - body.Length) + to, shape, null);
                    continue;
                }
                var index = 0;
                while ((index = work.IndexOf(from, index, StringComparison.Ordinal)) >= 0)
                {
                    var candidate = work.Substring(0, index) + to
                        + work.Substring(index + from.Length);
                    repCandidates.Add(candidate);
                    Offer(results, seen, candidate, shape, null);
                    index++;
                }
            }

            // 2. MAP — un caractère remplacé par un autre de sa classe, puis
            // DEUX (theatre → théâtre, epee → épée : les accents vont par
            // paires en français), puis MAP après UNE délétion/transposition
            // (rivierre → riviere → rivière). Bon marché : les classes sont
            // petites, tout passe par le cache d'unicité.
            var mapOnce = new List<string>();
            CollectMapEdits(work, mapOnce);
            foreach (var candidate in mapOnce)
                Offer(results, seen, candidate, shape, null);
            if (results.Count < 10)
                foreach (var first in mapOnce)
                {
                    var mapTwice = new List<string>();
                    CollectMapEdits(first, mapTwice);
                    foreach (var candidate in mapTwice)
                        Offer(results, seen, candidate, shape, null);
                    if (results.Count >= 10) break;
                }
            if (results.Count < 10)
            {
                var slides = new List<string>();
                for (var i = 0; i < work.Length; i++)
                    slides.Add(work.Substring(0, i) + work.Substring(i + 1));
                for (var i = 0; i < work.Length - 1; i++)
                    slides.Add(work.Substring(0, i) + work[i + 1] + work[i]
                        + work.Substring(i + 2));
                foreach (var slide in slides)
                {
                    Offer(results, seen, slide, shape, null);
                    var chained = new List<string>();
                    CollectMapEdits(slide, chained);
                    foreach (var candidate in chained)
                        Offer(results, seen, candidate, shape, null);
                    if (results.Count >= 10) break;
                }
            }

            // 2 ter. Voisinage clavier (KEY, batch 29 0.6) : la touche d'à
            // côté sur la même rangée, essayée AVANT l'alphabet TRY entier —
            // c'est la coquille physique la plus probable après la confusion
            // orthographique (REP) et l'accent (MAP).
            for (var i = 0; i < work.Length; i++)
            {
                string near;
                if (!_keyNeighbors.TryGetValue(work[i], out near)) continue;
                foreach (var c in near)
                    Offer(results, seen, work.Substring(0, i) + c
                        + work.Substring(i + 1), shape, null);
            }

            // 3. Damerau-Levenshtein 1 sur TRY.
            var alphabet = _affix.TryChars.Length > 0
                ? _affix.TryChars : "esntiarulodcpm";
            EditsInto(work, alphabet, shape, results, seen);

            // 4. REP enchaîné d'une édition : la confusion typique PUIS la
            // coquille (developement → REP e→é → + p → développement).
            if (results.Count < 5)
            {
                var narrow = alphabet.Length > 30
                    ? alphabet.Substring(0, 30) : alphabet;
                foreach (var rep in repCandidates)
                {
                    var chained = new List<string>();
                    CollectEdits(rep, narrow, chained);
                    foreach (var candidate in chained)
                        Offer(results, seen, candidate, shape, null);
                    if (results.Count >= 10) break;
                }
            }

            // 5. Distance 2, bornée : alphabet réduit aux 30 lettres les plus
            // fréquentes du TRY (accents è/ê/à compris), expansion plafonnée
            // — un secours pour les mots massacrés, jamais une seconde.
            if (results.Count < 3)
            {
                var narrow = alphabet.Length > 30
                    ? alphabet.Substring(0, 30) : alphabet;
                var firstPass = new List<string>();
                CollectEdits(work, narrow, firstPass);
                var budget = 0;
                foreach (var candidate in firstPass)
                {
                    if (results.Count >= 10 || budget > 120000) break;
                    var secondPass = new List<string>();
                    CollectEdits(candidate, narrow, secondPass);
                    foreach (var second in secondPass)
                    {
                        budget++;
                        Offer(results, seen, second, shape, null);
                        if (results.Count >= 10 || budget > 120000) break;
                    }
                }
            }
            return results;
        }

        private void EditsInto(string work, string alphabet, Shape shape,
            List<string> results, HashSet<string> seen)
        {
            var edits = new List<string>();
            CollectEdits(work, alphabet, edits);
            foreach (var candidate in edits)
            {
                if (results.Count >= 10) return;
                Offer(results, seen, candidate, shape, null);
            }
        }

        private void CollectMapEdits(string work, List<string> into)
        {
            for (var i = 0; i < work.Length; i++)
                foreach (var cls in _affix.MapClasses)
                {
                    if (cls.IndexOf(work[i]) < 0) continue;
                    foreach (var other in cls)
                        if (other != work[i])
                            into.Add(work.Substring(0, i) + other
                                + work.Substring(i + 1));
                }
        }

        /// <summary>Éditions à distance 1, du plus probable au moins probable
        /// pour une coquille : délétions, transpositions, INSERTIONS (lettre
        /// doublée oubliée), remplacements — l'ordre compte, la distance 2
        /// expanse les premières d'abord.</summary>
        private static void CollectEdits(string work, string alphabet,
            List<string> into)
        {
            for (var i = 0; i < work.Length; i++)
                into.Add(work.Substring(0, i) + work.Substring(i + 1)); // délétion
            for (var i = 0; i < work.Length - 1; i++)
                into.Add(work.Substring(0, i) + work[i + 1] + work[i]
                    + work.Substring(i + 2)); // transposition
            for (var i = 0; i <= work.Length; i++)
                foreach (var c in alphabet)
                    into.Add(work.Substring(0, i) + c + work.Substring(i));
            for (var i = 0; i < work.Length; i++)
                foreach (var c in alphabet)
                    if (c != work[i])
                        into.Add(work.Substring(0, i) + c + work.Substring(i + 1));
        }

        private void Offer(List<string> results, HashSet<string> seen,
            string candidate, Shape shape, string exactOverride)
        {
            if (results.Count >= 10) return;
            if (candidate.Length == 0 || !seen.Add(candidate)) return;
            bool noSuggest;
            string restored;
            if (AcceptsDetail(candidate, out noSuggest) && !noSuggest)
                restored = exactOverride ?? Restore(candidate, shape);
            else
            {
                // batch 29, 0.5 : le travail se fait en minuscules, donc un
                // nom propre du dictionnaire (Paris, Kevlar) était
                // structurellement insuggérable. La forme Capitalisée du
                // candidat se défend elle-même — au prix d'une seconde
                // recherche sur les seuls candidats rejetés.
                var capital = Capitalize(candidate);
                if (capital == candidate) return;
                if (!AcceptsDetail(capital, out noSuggest) || noSuggest) return;
                restored = shape == Shape.AllCaps
                    ? capital.ToUpperInvariant() : capital;
            }
            restored = ApplyOconv(restored);
            if (!results.Contains(restored)) results.Add(restored);
        }

        private string ApplyOconv(string word)
        {
            foreach (var pair in _affix.OutputConversions)
                word = word.Replace(pair[0], pair[1]);
            return word;
        }

        private static string Restore(string candidate, Shape shape)
        {
            if (shape == Shape.Capitalized) return Capitalize(candidate);
            if (shape == Shape.AllCaps) return candidate.ToUpperInvariant();
            return candidate;
        }
    }
}
