using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Marabook.Correction
{
    /// <summary>Une incise reconnue : « dit-il », « répondit la jeune femme », « s'écria-t-elle »,
    /// « a-t-il dit ».</summary>
    public sealed class InciseMatch
    {
        public int Start;        // le premier caractère de l'incise (le « s' » de « s'écria » compris)
        public int VerbStart;    // le verbe conjugué (ou l'auxiliaire)
        public int VerbLength;
        public int End;          // après le sujet
        public string Verb = ""; // l'infinitif, tel que dans la liste
        public bool Inverted;    // sujet pronom inversé (« dit-il ») : la forme la plus sûre
        public bool Announces;   // le verbe appelle les deux-points devant une réplique
        public bool Sure;        // pronom inversé, ou forme qui ne peut pas être un impératif
    }

    /// <summary>LE RECONNAISSEUR D'INCISE (2.2.0, lot 3) — un seul pour tout Marabook : la passe des dialogues
    /// et le vérificateur s'en servent tous les deux. Une incise, c'est un verbe de parole conjugué puis son
    /// sujet : un pronom inversé (« dit-il », « lança-t-elle »), ou un nom (« dit Marc », « répondit la jeune
    /// femme »). La liste des verbes est une donnée (dict/verbes-parole-fr.tsv) ; les formes des verbes
    /// réguliers se fabriquent par règle. Aucun dictionnaire n'est nécessaire.
    ///
    /// Le piège de l'impératif : « Attends, demande la permission. » ressemble à « demande la jeune femme ».
    /// Une forme qui peut être un impératif (« demande », « dis ») ne fait une incise qu'avec un pronom
    /// inversé ou un nom propre ; « fais-moi » n'en est jamais une (« moi » n'est pas un sujet).</summary>
    public static class Incise
    {
        private sealed class Form
        {
            public string Verb;
            public bool Announces;
            public bool Imperative; // peut être un impératif ou une deuxième personne : « demande », « dis »
            public bool Participle;
            public bool First;      // première ou deuxième personne : jamais devant un nom sujet
        }

        private static Dictionary<string, List<Form>> _forms;
        private static readonly object Gate = new object();

        private static readonly string[] Pronouns = { "il", "elle", "ils", "elles", "on", "je", "tu" };

        private static readonly HashSet<string> Determiners = new HashSet<string>(StringComparer.Ordinal)
        {
            "le", "la", "les", "l", "un", "une", "son", "sa", "ses", "mon", "ma", "mes", "ton", "ta", "tes",
            "ce", "cet", "cette", "ces", "notre", "nos", "votre", "vos", "leur", "leurs", "quelqu"
        };

        // Les pronoms qui précèdent le verbe d'une incise : « lui dit-il », « s'en étonna-t-elle ».
        private static readonly HashSet<string> Clitics = new HashSet<string>(StringComparer.Ordinal)
        {
            "se", "s", "me", "m", "te", "t", "lui", "leur", "nous", "vous", "le", "la", "les", "l", "en", "y"
        };

        private static readonly HashSet<string> Auxiliaries = new HashSet<string>(StringComparer.Ordinal)
        {
            "a", "avait", "ont", "avaient", "eut", "eurent", "aurait", "ai", "avais"
        };

        /// <summary>Le fichier des verbes, à côté de l'exécutable (dict/). Pour les essais.</summary>
        public static string DataPath
        {
            get { return Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dict"), "verbes-parole-fr.tsv"); }
        }

        /// <summary>Combien de verbes sont chargés : 0 si le fichier manque (le reconnaisseur se tait).</summary>
        public static int VerbCount
        {
            get
            {
                var verbs = new HashSet<string>();
                foreach (var pair in Forms())
                    foreach (var form in pair.Value) verbs.Add(form.Verb);
                return verbs.Count;
            }
        }

        private static Dictionary<string, List<Form>> Forms()
        {
            lock (Gate)
            {
                if (_forms != null) return _forms;
                var forms = new Dictionary<string, List<Form>>(StringComparer.Ordinal);
                try
                {
                    if (File.Exists(DataPath))
                        foreach (var line in File.ReadAllLines(DataPath, Encoding.UTF8)) Load(forms, line);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                _forms = forms;
                return forms;
            }
        }

        /// <summary>Lit une ligne de la liste. Public pour les tests : la fabrication des formes se vérifie
        /// sans fichier.</summary>
        public static List<string> FormsOfLine(string line)
        {
            var forms = new Dictionary<string, List<Form>>(StringComparer.Ordinal);
            Load(forms, line);
            var list = new List<string>(forms.Keys);
            list.Sort(string.CompareOrdinal);
            return list;
        }

        private static void Load(Dictionary<string, List<Form>> forms, string line)
        {
            if (string.IsNullOrEmpty(line) || line[0] == '#') return;
            var cells = line.Split('\t');
            var verb = cells[0].Trim();
            if (verb.Length < 3) return;
            var announces = cells.Length > 1 && cells[1].Trim() == "annonce";
            var explicitForms = cells.Length > 2 ? cells[2].Trim() : "";
            var generate = explicitForms.Length == 0;
            foreach (var raw in explicitForms.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var form = raw;
                if (form[0] == '+') { generate = true; form = form.Substring(1); }
                var participle = form.EndsWith("°", StringComparison.Ordinal);
                if (participle) form = form.Substring(0, form.Length - 1);
                // Une forme écrite à la main : « dis », « réponds », « fis » sont des premières personnes (et
                // des impératifs) ; « grommelle » est un présent du premier groupe, donc un impératif possible.
                var first = form.EndsWith("s", StringComparison.Ordinal);
                var imperative = first || (verb.EndsWith("er", StringComparison.Ordinal) && form.EndsWith("e", StringComparison.Ordinal));
                Put(forms, form, verb, announces, imperative, participle, first);
            }
            if (!generate) return;
            if (verb.EndsWith("er", StringComparison.Ordinal))
            {
                var stem = verb.Substring(0, verb.Length - 2);
                // « lancer » → « lança », « songer » → « songea » : la consonne reste douce devant a.
                var soft = stem.EndsWith("c", StringComparison.Ordinal) ? stem.Substring(0, stem.Length - 1) + "ç"
                    : stem.EndsWith("g", StringComparison.Ordinal) ? stem + "e" : stem;
                // « répéter » → « répète », « suggérer » → « suggère » : é + consonne(s) + er.
                var present = GraveStem(stem);
                Put(forms, present + "e", verb, announces, true, false, false);
                Put(forms, present + "es", verb, announces, true, false, true);
                Put(forms, present + "ent", verb, announces, false, false, false);
                Put(forms, soft + "a", verb, announces, false, false, false);
                Put(forms, soft + "ai", verb, announces, false, false, true);
                Put(forms, stem + "èrent", verb, announces, false, false, false);
                Put(forms, soft + "ait", verb, announces, false, false, false);
                Put(forms, soft + "aient", verb, announces, false, false, false);
                Put(forms, soft + "ais", verb, announces, false, false, true);
                Put(forms, stem + "é", verb, announces, false, true, false);
            }
        }

        private static string GraveStem(string stem)
        {
            // Le dernier « é » du radical, suivi seulement de consonnes : il s'ouvre au présent.
            for (var i = stem.Length - 1; i >= 0; i--)
            {
                var c = stem[i];
                if (c == 'é') return i == stem.Length - 1 ? stem : stem.Substring(0, i) + "è" + stem.Substring(i + 1);
                if ("aeiouyàâèêëîïôûù".IndexOf(c) >= 0) return stem;
            }
            return stem;
        }

        private static void Put(Dictionary<string, List<Form>> forms, string form, string verb, bool announces, bool imperative, bool participle, bool first)
        {
            List<Form> list;
            if (!forms.TryGetValue(form, out list)) forms[form] = list = new List<Form>();
            foreach (var known in list)
                if (known.Verb == verb && known.Participle == participle) return;
            list.Add(new Form { Verb = verb, Announces = announces, Imperative = imperative, Participle = participle, First = first });
        }

        // ------------------------------------------------------------ la lecture

        private static bool IsSpace(char c)
        {
            return c == ' ' || c == '\u00A0' || c == '\u202F' || c == '\u2009' || c == '\t';
        }

        private static bool IsApostrophe(char c) { return c == '\'' || c == '\u2019'; }

        private static int SkipSpaces(string text, int index)
        {
            while (index < text.Length && IsSpace(text[index])) index++;
            return index;
        }

        /// <summary>Un mot à partir d'ici : des lettres. Rend sa fin (exclue), ou index s'il n'y en a pas.</summary>
        private static int WordEnd(string text, int index)
        {
            var i = index;
            while (i < text.Length && char.IsLetter(text[i])) i++;
            return i;
        }

        private static Form Find(string word, bool participle)
        {
            List<Form> list;
            if (!Forms().TryGetValue(word.ToLowerInvariant(), out list)) return null;
            foreach (var form in list)
                if (form.Participle == participle) return form;
            return null;
        }

        /// <summary>Ce mot est-il un pronom qui se place devant le verbe d'une incise (« se », « lui », « la »…) ?</summary>
        public static bool IsClitic(string word)
        {
            return !string.IsNullOrEmpty(word) && Clitics.Contains(word.ToLowerInvariant());
        }

        /// <summary>Ce mot est-il une forme conjuguée d'un verbe de parole ? Rend son infinitif, ou null.</summary>
        public static string VerbOf(string word)
        {
            if (string.IsNullOrEmpty(word)) return null;
            var form = Find(word, false);
            return form == null ? null : form.Verb;
        }

        /// <summary>Ce mot est-il une forme d'un verbe qui ANNONCE une réplique (dire, répondre, ajouter…) ?</summary>
        public static bool AnnouncesWith(string word)
        {
            if (string.IsNullOrEmpty(word)) return false;
            var form = Find(word, false);
            return form != null && form.Announces && !form.First;
        }

        /// <summary>Le pronom inversé après le verbe : « -il », « -t-elle ». Rend la fin, ou -1.</summary>
        private static int InvertedPronoun(string text, int index)
        {
            if (index >= text.Length || text[index] != '-') return -1;
            var i = index + 1;
            if (i + 1 < text.Length && (text[i] == 't' || text[i] == 'T') && text[i + 1] == '-') i += 2;
            var end = WordEnd(text, i);
            if (end == i) return -1;
            var word = text.Substring(i, end - i).ToLowerInvariant();
            if (Array.IndexOf(Pronouns, word) < 0) return -1;
            if (end < text.Length && (text[end] == '-' || char.IsLetter(text[end]))) return -1;
            return end;
        }

        /// <summary>Un nom sujet après le verbe : un nom propre (« Marc », « Mme Durel »), ou un déterminant et
        /// son nom (« la jeune femme », « l'homme »). Rend la fin du premier mot plein, ou -1. proper = c'est
        /// un nom propre.</summary>
        private static int NounSubject(string text, int index, out bool proper)
        {
            proper = false;
            var i = SkipSpaces(text, index);
            if (i == index) return -1;
            var end = WordEnd(text, i);
            if (end == i) return -1;
            var word = text.Substring(i, end - i);
            if (char.IsUpper(word[0])) { proper = true; return end; }
            if (!Determiners.Contains(word.ToLowerInvariant())) return -1;
            // « l'homme », « quelqu'un » : l'apostrophe colle le nom.
            var next = end < text.Length && IsApostrophe(text[end]) ? end + 1 : SkipSpaces(text, end);
            var nounEnd = WordEnd(text, next);
            if (nounEnd == next) return -1;
            return nounEnd;
        }

        /// <summary>Une incise qui commence ICI (après les blancs) ? Sinon null.</summary>
        public static InciseMatch At(string text, int index)
        {
            if (text == null) return null;
            var start = SkipSpaces(text, index);
            var i = start;
            // Jusqu'à deux pronoms devant le verbe : « lui dit-il », « s'en étonna-t-elle ».
            for (var clitic = 0; clitic < 2; clitic++)
            {
                var end = WordEnd(text, i);
                if (end == i) return null;
                var word = text.Substring(i, end - i).ToLowerInvariant();
                if (!Clitics.Contains(word)) break;
                if (end < text.Length && IsApostrophe(text[end])) { i = end + 1; continue; }
                if (word.Length == 1 && word != "y") break; // « s », « m », « l » sans apostrophe : pas un pronom
                if (end < text.Length && IsSpace(text[end]))
                {
                    // « le », « la », « les », « leur », « nous », « vous » ne sont des pronoms que devant un verbe.
                    var after = SkipSpaces(text, end);
                    var afterEnd = WordEnd(text, after);
                    if (afterEnd == after) return null;
                    var following = text.Substring(after, afterEnd - after).ToLowerInvariant();
                    if (Find(following, false) == null && !Clitics.Contains(following) && !Auxiliaries.Contains(following)) break;
                    i = after;
                    continue;
                }
                break;
            }
            var verbEnd = WordEnd(text, i);
            if (verbEnd == i) return null;
            var verbWord = text.Substring(i, verbEnd - i);
            var lower = verbWord.ToLowerInvariant();

            // Le temps composé : « a-t-il dit », « avait-elle répondu », « a dit Marc ».
            if (Auxiliaries.Contains(lower))
            {
                var pronounEnd = InvertedPronoun(text, verbEnd);
                var participleStart = SkipSpaces(text, pronounEnd >= 0 ? pronounEnd : verbEnd);
                var participleEnd = WordEnd(text, participleStart);
                if (participleEnd == participleStart) return null;
                var participle = Find(text.Substring(participleStart, participleEnd - participleStart), true);
                if (participle == null) return null;
                if (pronounEnd >= 0)
                    return new InciseMatch { Start = start, VerbStart = i, VerbLength = verbEnd - i, End = participleEnd, Verb = participle.Verb, Inverted = true, Sure = true, Announces = participle.Announces };
                bool properAfter;
                var subjectEnd = NounSubject(text, participleEnd, out properAfter);
                if (subjectEnd < 0) return null;
                return new InciseMatch { Start = start, VerbStart = i, VerbLength = verbEnd - i, End = subjectEnd, Verb = participle.Verb, Sure = true, Announces = participle.Announces };
            }

            var form = Find(lower, false);
            if (form == null) return null;
            var inverted = InvertedPronoun(text, verbEnd);
            if (inverted >= 0)
                return new InciseMatch { Start = start, VerbStart = i, VerbLength = verbEnd - i, End = inverted, Verb = form.Verb, Inverted = true, Sure = true, Announces = form.Announces };
            if (verbEnd < text.Length && text[verbEnd] == '-') return null; // « fais-moi », « dis-le » : un impératif
            if (form.First) return null; // « dis la vérité » : pas de nom sujet après une première personne
            bool proper;
            var nounEnd = NounSubject(text, verbEnd, out proper);
            if (nounEnd < 0) return null;
            if (form.Imperative && !proper) return null; // « demande la permission »
            return new InciseMatch { Start = start, VerbStart = i, VerbLength = verbEnd - i, End = nounEnd, Verb = form.Verb, Sure = !form.Imperative, Announces = form.Announces };
        }

        /// <summary>Pour les tests : repart d'une liste vide et relit le fichier.</summary>
        internal static void Reload()
        {
            lock (Gate) { _forms = null; }
        }
    }
}
