using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Correction
{
    /// <summary>Le détecteur de répétitions — premier étage de l'analyse de
    /// style. Signale un mot qui réapparaît dans un rayon de N mots, fenêtre
    /// glissante TRAVERSANT les paragraphes. Depuis le batch 27, il consomme
    /// le TOKENISEUR UNIQUE : le cœur des tokens est comparé (sans élision
    /// ni pronom enclitique — « dit-il » compte pour « dit », qui est
    /// mot-outil : silence sur l'incise ; « répondit-elle » compte pour
    /// « répondit », signalé s'il se répète), les nombres et romains ne
    /// comptent jamais, la clé de comparaison est FrenchTokenizer.Fold
    /// (casse et accents pliés, cœur = coeur). L'ondulé se pose sur le CŒUR
    /// (le verbe, pas le pronom). Limite assumée : formes exactes — la
    /// lemmatisation (cheval/chevaux) attend le .dic.</summary>
    public class RepetitionChecker : IChecker
    {
        /// <summary>Le rayon en MOTS DU TEXTE, tous comptés (30/12/2026, Rémi) : mots-outils et mots
        /// courts compris — « 40 mots plus haut » se compte sur la page. Avant, seuls les mots retenus
        /// avançaient le compteur (un sur deux environ) : un rayon de 100 en couvrait plus de 200, et un
        /// roman recevait une alerte tous les seize mots. Défaut 40.</summary>
        public int Radius = ProofProfile.DefaultRadius;

        /// <summary>Les mots très courants que l'auteur ne veut pas voir signalés (« plus », « tout »,
        /// « bien »…), clés PLIÉES (FrenchTokenizer.Fold). Vide = tout est signalé. La liste vit dans le
        /// profil de correction, modifiable (ProofProfile.CommonWords).</summary>
        public ICollection<string> Common;

        /// <summary>Les noms propres du projet — noms des fiches, noms propres du dictionnaire du projet —,
        /// clés pliées (voir NameSet). Un mot à capitale qui en fait partie n'est pas une répétition : un
        /// personnage se nomme autant de fois qu'il le faut. Lu à chaque passe.</summary>
        public Func<ICollection<string>> Names;

        /// <summary>Les clés pliées des noms propres : chaque mot à capitale des titres de fiches et des
        /// entrées du dictionnaire (« Odalric Vannier » donne « odalric » et « vannier »).</summary>
        public static HashSet<string> NameSet(IEnumerable<string> names)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (names == null) return set;
            foreach (var name in names)
            {
                if (string.IsNullOrEmpty(name)) continue;
                foreach (var token in FrenchTokenizer.Tokenize(name))
                    if (token.Kind == TokenKind.Word && token.CoreSurface.Length > 0 && char.IsUpper(token.CoreSurface[0]))
                        set.Add(token.Folded);
            }
            return set;
        }

        /// <summary>Les clés pliées d'une liste de mots courants.</summary>
        public static HashSet<string> CommonSet(IEnumerable<string> words)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (words != null)
                foreach (var word in words)
                    if (!string.IsNullOrEmpty(word)) set.Add(FrenchTokenizer.Fold(word.Trim()));
            return set;
        }

        /// <summary>Jamais de signalement sous N lettres (clé pliée) —
        /// « va », « eu » : le bruit pur.</summary>
        public int MinLength = 3;

        /// <summary>La racine d'un mot (chevaux → cheval, répondit →
        /// répondre), ou null si inconnue — le moteur d'orthographe la
        /// fournit (b45). Sans elle, la forme exacte, comme avant.</summary>
        public Func<string, string> Lemma;

        public string Id { get { return "repetition"; } }
        public string Label { get { return "Répétitions"; } }
        public FindingCategory Category { get { return FindingCategory.Style; } }

        /// <summary>Global par nature : la fenêtre glissante traverse les
        /// paragraphes — jamais de cache par paragraphe possible.</summary>
        public CheckerScope Scope { get { return CheckerScope.WholeDocument; } }

        public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
        {
            throw new System.NotSupportedException(
                "RepetitionChecker est WholeDocument : le pilote ne doit jamais appeler CheckParagraph.");
        }

        public List<Finding> Check(TextDocument document, StyleSheet styles)
        {
            var findings = new List<Finding>();
            var lastSeen = new Dictionary<string, int>();
            var lastSurface = new Dictionary<string, string>();
            var lastPlace = new Dictionary<string, int[]>(); // paragraphe, début, longueur de l'occurrence précédente (29/09)
            var wordIndex = 0;
            var names = Names != null ? Names() : null;

            for (var p = 0; p < document.Paragraphs.Count; p++)
            {
                var tokens = FrenchTokenizer.Tokenize(
                    PivotEdit.FlatText(document.Paragraphs[p]));
                foreach (var token in tokens)
                {
                    if (token.Kind != TokenKind.Word) continue;
                    wordIndex++; // tous les mots comptent dans la distance, retenus ou non
                    var folded = token.Folded;
                    if (folded.Length < MinLength || FrenchStopWords.Contains(folded))
                        continue;
                    if (Common != null && Common.Contains(folded)) continue;
                    if (names != null && token.CoreSurface.Length > 0 && char.IsUpper(token.CoreSurface[0]) && names.Contains(folded)) continue;
                    // La clé : la racine quand on la connaît (cheval et
                    // chevaux ne font qu'un), la forme pliée sinon.
                    var root = Lemma == null ? null : Lemma(token.CoreSurface);
                    var key = string.IsNullOrEmpty(root) ? folded : FrenchTokenizer.Fold(root);
                    if (FrenchStopWords.Contains(key)) continue;
                    if (Common != null && Common.Contains(key)) continue;

                    int previous;
                    if (lastSeen.TryGetValue(key, out previous)
                        && wordIndex - previous <= Radius)
                    {
                        var distance = wordIndex - previous;
                        var before = lastSurface[key];
                        var sameForm = FrenchTokenizer.Fold(before) == folded;
                        var place = lastPlace[key];
                        findings.Add(new Finding
                        {
                            ParagraphIndex = p,
                            Start = token.CoreStart,
                            Length = token.CoreLength,
                            RelatedParagraph = place[0], // l'occurrence précédente, à éclairer
                            RelatedStart = place[1],
                            RelatedLength = place[2],
                            Category = FindingCategory.Style,
                            Severity = FindingSeverity.Hint,
                            Message = "« " + token.CoreSurface + " »"
                                + (sameForm ? " déjà employé " : " : « " + before + " » employé ")
                                + (distance == 1 ? "juste avant"
                                    : distance + " mots plus haut"),
                            RuleId = "repetition",
                            CheckerId = Id,
                            Word = token.CoreSurface,
                            Suggests = SuggestionSource.Synonyms // le thésaurus, à la demande
                        });
                    }
                    lastSeen[key] = wordIndex;
                    lastSurface[key] = token.CoreSurface;
                    lastPlace[key] = new[] { p, token.CoreStart, token.CoreLength };
                }
            }
            return findings;
        }
    }
}
