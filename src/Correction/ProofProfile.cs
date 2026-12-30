using System;
using System.Collections.Generic;

namespace Marabook.Correction
{
    /// <summary>Le niveau d'un signalement, tel que l'auteur le lit (2.2.0, lot 1) : une faute à corriger,
    /// un passage à vérifier, une remarque de style — ou rien, quand le profil de correction coupe la famille.</summary>
    public enum ProofLevel { Fault, Verify, Style, None }

    /// <summary>Les familles de la page « Réglages de correction », dans l'ordre de la page.</summary>
    public enum ProofFamily
    {
        Spelling,    // Orthographe
        Locutions,   // Locutions et petits signes (lot 4)
        Dialogue,    // Dialogues (lot 3)
        Grammar,     // Grammaire
        Coherence,   // Cohérence du livre (lot 6)
        Typography,  // Typographie
        StyleMarks,  // Répétitions, adverbes, verbes ternes
        Familiar     // Familier et néologismes
    }

    /// <summary>Où se ferme le guillemet de la dernière réplique quand une incise la suit.</summary>
    public enum DialogueQuote { Before, After, None }

    public enum InclusiveWriting { MiddleDot, Dot, Absent }

    public enum Accents1990 { Traditional, Rectified, Both }

    /// <summary>Le PROFIL DE CORRECTION (2.2.0, lot 1) : ce que Marabook relève, et à quel niveau. Un seul objet
    /// porte tout ce que réglaient « Options du correcteur » et l'onglet Correction des Préférences. Il vit dans
    /// les réglages de l'application, et — en champ facultatif du .plot — dans le projet qui a le sien.
    ///
    /// Un profil ne touche jamais à ce que l'auteur a TU (règles ignorées, mots ignorés, dictionnaire) : ces
    /// listes restent à part, dans le projet, et survivent à tout changement de profil.</summary>
    public sealed class ProofProfile
    {
        public const string RomanId = "roman";
        public const string HouseId = "maison";
        public const string SpellingOnlyId = "orthographe";
        public const string LegacyId = "mes-reglages";

        /// <summary>Les sous-réglages d'une famille, coupés un à un (liste Off).</summary>
        public const string SubNeologisms = "neologism";
        public const string SubFamiliar = "familiar";
        public const string SubRepetitions = "repetition";
        public const string SubAdverbs = "adverb";
        public const string SubDullVerbs = "dull-verb";
        public const string SubDialogueVerbs = "dialogue-verb";

        public string Id = "";
        public string Name = "";
        public Dictionary<ProofFamily, ProofLevel> Levels = new Dictionary<ProofFamily, ProofLevel>();
        public DialogueQuote Quote = DialogueQuote.Before;
        public InclusiveWriting Inclusive = InclusiveWriting.MiddleDot;
        public Accents1990 Accents = Accents1990.Both;
        public List<string> Off = new List<string>();
        /// <summary>Le rayon des répétitions, en mots du texte TOUS comptés (30/12/2026). Avant, il se comptait
        /// en mots retenus (un sur deux environ) et valait 100 d'office : voir ConvertRadius.</summary>
        public const int DefaultRadius = 40;
        public int RepetitionRadius = DefaultRadius;

        /// <summary>Les mots très courants que les répétitions ne signalent pas d'office. L'auteur modifie la
        /// liste, ou la vide pour tout signaler.</summary>
        public static readonly string[] DefaultCommonWords =
        {
            "plus", "tout", "tous", "toute", "toutes", "bien", "fait", "même", "mêmes", "alors", "très", "encore", "autre", "autres",
            "chose", "choses", "peu", "puis", "moins", "aussi", "trop", "ici", "tant", "autant", "jamais", "deux", "fois"
        };
        public List<string> CommonWords = new List<string>(DefaultCommonWords);

        /// <summary>Un rayon enregistré dans l'ANCIENNE unité (mots retenus) rendu dans la nouvelle : × 2,1,
        /// arrondi à la dizaine. L'ancien défaut de 100 n'était pas un choix : il passe au nouveau défaut.</summary>
        public static int ConvertRadius(int old)
        {
            if (old == 100) return DefaultRadius;
            return ClampRadius((int)Math.Round(old * 2.1 / 10.0, MidpointRounding.AwayFromZero) * 10);
        }

        /// <summary>L'inverse, pour la clé qu'un Marabook d'avant la 2.2 relit dans les réglages.</summary>
        public static int LegacyRadius(int radius)
        {
            if (radius == DefaultRadius) return 100;
            var old = (int)Math.Round(radius / 2.1, MidpointRounding.AwayFromZero);
            return old < 20 ? 20 : old > 500 ? 500 : old;
        }

        public static List<string> ParseCommonWords(string text)
        {
            var words = new List<string>();
            if (string.IsNullOrEmpty(text)) return words;
            foreach (var raw in text.Split(new[] { ',', ';', '\n', '\r', '\t', ' ', '\u00A0' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = raw.Trim().ToLowerInvariant();
                if (word.Length > 0 && !words.Contains(word)) words.Add(word);
            }
            return words;
        }
        public List<string> DullVerbs = new List<string>(Grammalecte.StyleChecker.DefaultDullVerbs);
        /// <summary>Les réglages fins de Grammalecte : seulement les écarts aux défauts de Marabook.</summary>
        public Dictionary<string, bool> GrammarOptions = new Dictionary<string, bool>();

        public static readonly ProofFamily[] Families =
        {
            ProofFamily.Spelling, ProofFamily.Locutions, ProofFamily.Dialogue, ProofFamily.Grammar,
            ProofFamily.Coherence, ProofFamily.Typography, ProofFamily.StyleMarks, ProofFamily.Familiar
        };

        public static string FamilyLabel(ProofFamily family)
        {
            switch (family)
            {
                case ProofFamily.Spelling: return "Orthographe";
                case ProofFamily.Locutions: return "Locutions et petits signes";
                case ProofFamily.Dialogue: return "Dialogues";
                case ProofFamily.Grammar: return "Grammaire";
                case ProofFamily.Coherence: return "Cohérence du livre";
                case ProofFamily.Typography: return "Typographie";
                case ProofFamily.StyleMarks: return "Répétitions, adverbes, verbes ternes";
                default: return "Familier et néologismes";
            }
        }

        public static string LevelLabel(ProofLevel level)
        {
            switch (level)
            {
                case ProofLevel.Fault: return "Faute";
                case ProofLevel.Verify: return "À vérifier";
                case ProofLevel.Style: return "Style";
                default: return "Rien";
            }
        }

        /// <summary>Les niveaux qu'une famille peut prendre : une remarque de style ne devient pas une faute.</summary>
        public static ProofLevel[] LevelsFor(ProofFamily family)
        {
            return family == ProofFamily.StyleMarks || family == ProofFamily.Familiar
                ? new[] { ProofLevel.Style, ProofLevel.None }
                : new[] { ProofLevel.Fault, ProofLevel.Verify, ProofLevel.Style, ProofLevel.None };
        }

        public ProofLevel Level(ProofFamily family)
        {
            ProofLevel level;
            return Levels.TryGetValue(family, out level) ? level : DefaultLevel(family);
        }

        public void SetLevel(ProofFamily family, ProofLevel level)
        {
            var allowed = LevelsFor(family);
            if (Array.IndexOf(allowed, level) < 0) level = allowed[0];
            Levels[family] = level;
        }

        private static ProofLevel DefaultLevel(ProofFamily family)
        {
            switch (family)
            {
                case ProofFamily.Coherence:
                case ProofFamily.Typography: return ProofLevel.Verify;
                case ProofFamily.StyleMarks:
                case ProofFamily.Familiar: return ProofLevel.Style;
                default: return ProofLevel.Fault;
            }
        }

        public bool IsOff(string sub) { return Off.Contains(sub); }

        public void SetOff(string sub, bool off)
        {
            if (off) { if (!Off.Contains(sub)) Off.Add(sub); }
            else Off.Remove(sub);
        }

        // ---- ce qui tourne : les vérificateurs que le profil allume -------------------------------

        public bool SpellingOn { get { return Level(ProofFamily.Spelling) != ProofLevel.None; } }
        public bool GrammarOn { get { return Level(ProofFamily.Grammar) != ProofLevel.None; } }
        public bool TypographyOn { get { return Level(ProofFamily.Typography) != ProofLevel.None; } }
        public bool StyleOn { get { return Level(ProofFamily.StyleMarks) != ProofLevel.None; } }
        public bool LocutionsOn { get { return Level(ProofFamily.Locutions) != ProofLevel.None; } }
        public bool DialogueOn { get { return Level(ProofFamily.Dialogue) != ProofLevel.None; } }
        public bool CoherenceOn { get { return Level(ProofFamily.Coherence) != ProofLevel.None; } }
        public bool FamiliarOn { get { return Level(ProofFamily.Familiar) != ProofLevel.None && !IsOff(SubFamiliar); } }
        public bool NeologismsOn { get { return Level(ProofFamily.Familiar) != ProofLevel.None && !IsOff(SubNeologisms); } }
        public bool RepetitionsOn { get { return StyleOn && !IsOff(SubRepetitions); } }
        public bool AdverbsOn { get { return StyleOn && !IsOff(SubAdverbs); } }
        public bool DullVerbsOn { get { return StyleOn && !IsOff(SubDullVerbs); } }
        public bool DialogueVerbsOn { get { return StyleOn && !IsOff(SubDialogueVerbs); } }

        /// <summary>Tout est à « Rien » : le panneau le dit, au lieu d'annoncer un texte propre.</summary>
        public bool NothingOn
        {
            get
            {
                foreach (var family in Families)
                    if (Level(family) != ProofLevel.None) return false;
                return true;
            }
        }

        // ---- le niveau d'un signalement ------------------------------------------------------------

        /// <summary>La famille d'un signalement, par sa catégorie et le nom de sa règle. Les règles maison
        /// des lots suivants s'annoncent par leur préfixe : « dialogue- », « locution- », « coherence- ».</summary>
        public static ProofFamily FamilyOf(Finding finding)
        {
            var rule = finding.RuleId ?? "";
            if (rule.StartsWith("dialogue-", StringComparison.Ordinal) || IsDialogueComma(rule)) return ProofFamily.Dialogue;
            if (rule.StartsWith("locution-", StringComparison.Ordinal) || rule.StartsWith("signe-", StringComparison.Ordinal)) return ProofFamily.Locutions;
            if (rule.StartsWith("coherence-", StringComparison.Ordinal)) return ProofFamily.Coherence;
            switch (finding.Category)
            {
                case FindingCategory.Spelling: return ProofFamily.Spelling;
                case FindingCategory.Grammar: return ProofFamily.Grammar;
                case FindingCategory.Typography: return ProofFamily.Typography;
                case FindingCategory.Style: return ProofFamily.StyleMarks;
                default: return ProofFamily.Familiar;
            }
        }

        /// <summary>LA fonction du niveau : pure, sans état. La famille donne le plafond ; pour la grammaire au
        /// niveau Faute, un accord n'est une faute que s'il n'a qu'UNE correction possible — dès que plusieurs
        /// accords se défendent (ou qu'aucune correction n'est proposée), c'est à l'auteur de trancher :
        /// « À vérifier » (Rémi, 30/12).</summary>
        public ProofLevel LevelOf(Finding finding)
        {
            if (finding == null) return ProofLevel.None;
            if (Cuts(finding.RuleId)) return ProofLevel.None;
            var family = FamilyOf(finding);
            var level = Level(family);
            if (level == ProofLevel.Fault && family == ProofFamily.Grammar
                && (finding.Suggestions == null || finding.Suggestions.Count != 1)) return ProofLevel.Verify;
            if (level == ProofLevel.Fault && finding.Doubtful) return ProofLevel.Verify;
            return level;
        }

        // ---- les règles qui se contredisent --------------------------------------------------------

        /// <summary>Une ligne de la table des conflits : ce choix du profil coupe ces règles.</summary>
        public sealed class Conflict
        {
            public string Choice = "";
            public string[] Rules = new string[0];
        }

        private const string DialogueCommaRule = "virg_fin_dialogue";

        private static bool IsDialogueComma(string ruleId)
        {
            return !string.IsNullOrEmpty(ruleId) && ruleId.IndexOf(DialogueCommaRule, StringComparison.Ordinal) >= 0;
        }

        /// <summary>LA TABLE : quel choix coupe quelle règle. « virg_fin_dialogue » de Grammalecte veut le
        /// guillemet AVANT la virgule (« Viens », dit-il) : elle contredit la norme « guillemet avant l'incise »
        /// (« Viens, » dit-il), et n'a rien à dire quand l'auteur ne veut rien relever. Elle ne parle que sous
        /// la norme « après ». Les règles d'écriture épicène de Grammalecte proposent le point médian : elles
        /// contestent le point, et l'absence d'écriture inclusive.</summary>
        public List<Conflict> Conflicts()
        {
            var conflicts = new List<Conflict>();
            if (Quote != DialogueQuote.After)
                conflicts.Add(new Conflict
                {
                    Choice = Quote == DialogueQuote.Before ? "Guillemet avant l'incise" : "Dernière réplique : ne rien relever",
                    Rules = new[] { DialogueCommaRule }
                });
            if (Inclusive != InclusiveWriting.MiddleDot)
                conflicts.Add(new Conflict
                {
                    Choice = Inclusive == InclusiveWriting.Dot ? "Écriture inclusive au point" : "Pas d'écriture inclusive",
                    Rules = new[] { "eepi_" }
                });
            return conflicts;
        }

        /// <summary>Les options envoyées à Grammalecte : les réglages fins de l'auteur, et l'écriture épicène
        /// éteinte à la source quand la maison ne veut pas du point médian (ses règles ne proposent que lui).</summary>
        public Dictionary<string, bool> EffectiveGrammarOptions()
        {
            var options = new Dictionary<string, bool>(GrammarOptions);
            if (Inclusive != InclusiveWriting.MiddleDot) options["eepi"] = false;
            return options;
        }

        /// <summary>Vrai si le profil coupe cette règle (par un morceau de son nom).</summary>
        public bool Cuts(string ruleId)
        {
            if (string.IsNullOrEmpty(ruleId)) return false;
            foreach (var conflict in Conflicts())
                foreach (var rule in conflict.Rules)
                    if (ruleId.IndexOf(rule, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // ---- les profils d'office ------------------------------------------------------------------

        public static ProofProfile Roman()
        {
            var profile = new ProofProfile { Id = RomanId, Name = "Roman" };
            profile.Levels[ProofFamily.Spelling] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Locutions] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Dialogue] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Grammar] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Coherence] = ProofLevel.Verify;
            profile.Levels[ProofFamily.Typography] = ProofLevel.Verify;
            profile.Levels[ProofFamily.StyleMarks] = ProofLevel.Style;
            profile.Levels[ProofFamily.Familiar] = ProofLevel.None;
            profile.Quote = DialogueQuote.Before;
            profile.Inclusive = InclusiveWriting.MiddleDot;
            profile.Accents = Accents1990.Both;
            return profile;
        }

        public static ProofProfile House()
        {
            var profile = new ProofProfile { Id = HouseId, Name = "Ma maison d'édition" };
            profile.Levels[ProofFamily.Spelling] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Locutions] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Dialogue] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Grammar] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Coherence] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Typography] = ProofLevel.Fault;
            profile.Levels[ProofFamily.StyleMarks] = ProofLevel.None;
            profile.Levels[ProofFamily.Familiar] = ProofLevel.Style;
            profile.Quote = DialogueQuote.After;
            profile.Inclusive = InclusiveWriting.Absent;
            profile.Accents = Accents1990.Traditional;
            return profile;
        }

        public static ProofProfile SpellingOnly()
        {
            var profile = new ProofProfile { Id = SpellingOnlyId, Name = "Orthographe seule" };
            foreach (var family in Families) profile.Levels[family] = ProofLevel.None;
            profile.Levels[ProofFamily.Spelling] = ProofLevel.Fault;
            profile.Quote = DialogueQuote.None;
            return profile;
        }

        public static List<ProofProfile> BuiltIn()
        {
            return new List<ProofProfile> { Roman(), House(), SpellingOnly() };
        }

        public static bool IsBuiltIn(string id)
        {
            return id == RomanId || id == HouseId || id == SpellingOnlyId;
        }

        /// <summary>LA REPRISE : les options d'avant la 2.2 deviennent un profil. Rien ne se rallume, rien ne
        /// s'éteint — une famille éteinte passe à « Rien », une famille allumée prend son niveau, chaque
        /// sous-réglage décoché reste décoché. Les familles neuves (dialogues, locutions, cohérence) arrivent
        /// allumées : elles n'existaient pas, il n'y a rien à reprendre.</summary>
        public static ProofProfile FromLegacy(bool spelling, bool grammar, bool typography, bool style, bool familiar,
            bool neologisms, bool repetitions, bool adverbs, bool dullVerbs, bool dialogueVerbs, int radius,
            List<string> dullVerbList, Dictionary<string, bool> grammarOptions)
        {
            var profile = new ProofProfile { Id = LegacyId, Name = "Mes réglages" };
            profile.Levels[ProofFamily.Spelling] = spelling ? ProofLevel.Fault : ProofLevel.None;
            profile.Levels[ProofFamily.Grammar] = grammar ? ProofLevel.Fault : ProofLevel.None;
            profile.Levels[ProofFamily.Typography] = typography ? ProofLevel.Verify : ProofLevel.None;
            profile.Levels[ProofFamily.StyleMarks] = style ? ProofLevel.Style : ProofLevel.None;
            profile.Levels[ProofFamily.Familiar] = familiar || neologisms ? ProofLevel.Style : ProofLevel.None;
            profile.Levels[ProofFamily.Locutions] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Dialogue] = ProofLevel.Fault;
            profile.Levels[ProofFamily.Coherence] = ProofLevel.Verify;
            profile.SetOff(SubFamiliar, !familiar);
            profile.SetOff(SubNeologisms, !neologisms);
            profile.SetOff(SubRepetitions, !repetitions);
            profile.SetOff(SubAdverbs, !adverbs);
            profile.SetOff(SubDullVerbs, !dullVerbs);
            profile.SetOff(SubDialogueVerbs, !dialogueVerbs);
            profile.RepetitionRadius = ConvertRadius(radius); // les réglages d'avant la 2.2 : l'ancienne unité
            if (dullVerbList != null && dullVerbList.Count > 0) profile.DullVerbs = new List<string>(dullVerbList);
            if (grammarOptions != null)
                foreach (var pair in grammarOptions) profile.GrammarOptions[pair.Key] = pair.Value;
            // Avant la 2.2, « virg_fin_dialogue » était jetée d'office : la norme du roman.
            profile.Quote = DialogueQuote.Before;
            profile.Inclusive = InclusiveWriting.MiddleDot;
            profile.Accents = Accents1990.Both;
            return profile;
        }

        public static int ClampRadius(int radius)
        {
            return radius < 20 ? 20 : radius > 500 ? 500 : radius;
        }

        public ProofProfile Clone()
        {
            var copy = new ProofProfile
            {
                Id = Id, Name = Name, Quote = Quote, Inclusive = Inclusive, Accents = Accents,
                RepetitionRadius = RepetitionRadius, Off = new List<string>(Off), DullVerbs = new List<string>(DullVerbs),
                CommonWords = new List<string>(CommonWords)
            };
            foreach (var pair in Levels) copy.Levels[pair.Key] = pair.Value;
            foreach (var pair in GrammarOptions) copy.GrammarOptions[pair.Key] = pair.Value;
            return copy;
        }

        /// <summary>Mêmes réglages (le nom et l'identifiant ne comptent pas) : de quoi dire « modifié ».</summary>
        public bool SameSettings(ProofProfile other)
        {
            if (other == null) return false;
            return Json.Write(SettingsJson()) == Json.Write(other.SettingsJson());
        }

        // ---- lecture et écriture -------------------------------------------------------------------

        private static readonly string[] FamilyKeys = { "orthographe", "locutions", "dialogues", "grammaire", "coherence", "typographie", "style", "familier" };
        private static readonly string[] LevelKeys = { "faute", "a-verifier", "style", "rien" };
        private static readonly string[] QuoteKeys = { "avant", "apres", "rien" };
        private static readonly string[] InclusiveKeys = { "point-median", "point", "absente" };
        private static readonly string[] AccentKeys = { "traditionnels", "rectifies", "les-deux" };

        private Dictionary<string, object> SettingsJson()
        {
            var json = new Dictionary<string, object>();
            var levels = new Dictionary<string, object>();
            foreach (var family in Families) levels[FamilyKeys[(int)family]] = LevelKeys[(int)Level(family)];
            json["niveaux"] = levels;
            json["guillemet"] = QuoteKeys[(int)Quote];
            json["inclusive"] = InclusiveKeys[(int)Inclusive];
            json["accents1990"] = AccentKeys[(int)Accents];
            var off = new List<string>(Off);
            off.Sort(StringComparer.Ordinal);
            json["coupes"] = new List<object>(off.ToArray());
            // « rayonMots » : le rayon en mots du texte. L'ancienne clé « rayon » (mots retenus) n'est plus écrite.
            json["rayonMots"] = RepetitionRadius;
            json["motsCourants"] = new List<object>(CommonWords.ToArray());
            json["verbesTernes"] = new List<object>(DullVerbs.ToArray());
            var options = new Dictionary<string, object>();
            var names = new List<string>(GrammarOptions.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (var name in names) options[name] = GrammarOptions[name];
            json["grammalecte"] = options;
            return json;
        }

        public Dictionary<string, object> ToJson()
        {
            var json = SettingsJson();
            json["id"] = Id ?? "";
            json["nom"] = Name ?? "";
            return json;
        }

        /// <summary>Lecture TOLÉRANTE : null si ce n'est pas un objet ; une famille, un niveau ou une valeur
        /// inconnus (profil d'une version plus récente, fichier abîmé) prennent leur valeur d'office, sans
        /// erreur. Un profil illisible ne doit jamais empêcher un projet de s'ouvrir.</summary>
        public static ProofProfile FromJson(object value)
        {
            var json = Json.AsObject(value);
            if (json == null) return null;
            var profile = new ProofProfile();
            try
            {
                profile.Id = Json.AsString(Json.Field(json, "id")) ?? "";
                profile.Name = Json.AsString(Json.Field(json, "nom")) ?? "";
                var levels = Json.AsObject(Json.Field(json, "niveaux"));
                foreach (var family in Families)
                {
                    var read = levels == null ? null : Json.AsString(Json.Field(levels, FamilyKeys[(int)family]));
                    var index = read == null ? -1 : Array.IndexOf(LevelKeys, read);
                    profile.SetLevel(family, index < 0 ? DefaultLevel(family) : (ProofLevel)index);
                }
                var quote = Array.IndexOf(QuoteKeys, Json.AsString(Json.Field(json, "guillemet")) ?? "");
                if (quote >= 0) profile.Quote = (DialogueQuote)quote;
                var inclusive = Array.IndexOf(InclusiveKeys, Json.AsString(Json.Field(json, "inclusive")) ?? "");
                if (inclusive >= 0) profile.Inclusive = (InclusiveWriting)inclusive;
                var accents = Array.IndexOf(AccentKeys, Json.AsString(Json.Field(json, "accents1990")) ?? "");
                if (accents >= 0) profile.Accents = (Accents1990)accents;
                var off = Json.AsList(Json.Field(json, "coupes"));
                if (off != null)
                    foreach (var entry in off)
                        if (entry is string && !profile.Off.Contains((string)entry)) profile.Off.Add((string)entry);
                profile.RepetitionRadius = Json.Field(json, "rayonMots") != null
                    ? ClampRadius(Json.AsInt(Json.Field(json, "rayonMots"), DefaultRadius))
                    : ConvertRadius(Json.AsInt(Json.Field(json, "rayon"), 100));
                // Absente : la liste d'office. Présente, même vide : le choix de l'auteur.
                var common = Json.AsList(Json.Field(json, "motsCourants"));
                if (common != null)
                {
                    profile.CommonWords = new List<string>();
                    foreach (var entry in common)
                        if (entry is string && ((string)entry).Trim().Length > 0 && !profile.CommonWords.Contains(((string)entry).Trim().ToLowerInvariant()))
                            profile.CommonWords.Add(((string)entry).Trim().ToLowerInvariant());
                }
                var verbs = Json.AsList(Json.Field(json, "verbesTernes"));
                if (verbs != null)
                {
                    var list = new List<string>();
                    foreach (var entry in verbs)
                        if (entry is string && ((string)entry).Trim().Length > 0) list.Add(((string)entry).Trim().ToLowerInvariant());
                    if (list.Count > 0) profile.DullVerbs = list;
                }
                var options = Json.AsObject(Json.Field(json, "grammalecte"));
                if (options != null)
                    foreach (var pair in options)
                        if (pair.Value is bool) profile.GrammarOptions[pair.Key] = (bool)pair.Value;
            }
            catch
            {
                // Un morceau abîmé : ce qui a été lu reste, le reste garde ses valeurs d'office.
            }
            if (profile.Name.Trim().Length == 0) profile.Name = "Profil de correction";
            return profile;
        }
    }
}
