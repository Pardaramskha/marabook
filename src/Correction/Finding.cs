using System.Collections.Generic;

namespace Marabook.Correction
{
    /// <summary>Catégorie d'un signalement — pilote la couleur de l'ondulé et
    /// les filtres du panneau Correction.</summary>
    public enum FindingCategory
    {
        Spelling,    // orthographe (batch 27, Hunspell maison)
        Grammar,     // grammaire (batch 27+, Grammalecte en sous-processus)
        Typography,  // typographie (Typonanny porté)
        Style,       // style — répétitions, tics, verbes ternes… (à nous)
        Familiar,    // familier (1.0.5) — élisions et contractions de l'oral : « y’a », « t’as », « j’suis », « p’tit »
        Neologism    // néologismes (1.0.5) — bien formés, absents du dictionnaire : féminins, -able, -mancie, préfixes…
    }

    public enum FindingSeverity { Hint, Warning, Error }

    /// <summary>D'où viennent les suggestions d'un signalement (revue du
    /// 13/09) — UN résolveur côté interface au lieu de deux aiguillages par
    /// chaînes : Inline = portées par le signalement (grammaire,
    /// typographie) ; Spelling = le moteur d'orthographe, à la demande ;
    /// Synonyms = le thésaurus, à la demande (répétitions, verbes ternes).</summary>
    public enum SuggestionSource { Inline, Spelling, Synonyms }

    /// <summary>Un signalement de correction : une plage du pivot (offsets
    /// PLATS de PivotEdit — 1 caractère = 1, un élément = 1), une catégorie,
    /// un message, des suggestions. Architecturalement une ANNOTATION du
    /// batch 22 produite par une machine : mêmes unités, même navigation,
    /// même filtrage papier — pas un nouveau sous-système.</summary>
    public class Finding
    {
        public int ParagraphIndex;
        public int Start;   // offset plat dans le paragraphe
        public int Length;
        public FindingCategory Category;
        public FindingSeverity Severity = FindingSeverity.Warning;
        public string Message = "";  // court — panneau, infobulle
        public string Detail;        // long, optionnel — panneau déplié
        public List<string> Suggestions = new List<string>();
        public string RuleId = "";   // stable par règle (« repetition »…)
        // Le NIVEAU lu par l'auteur (2.2.0, lot 1) : posé par le pilote d'après le profil de correction.
        public ProofLevel Level = ProofLevel.Verify;
        // Une règle qui DOUTE d'elle-même (2.2.0, lot 4) : une locution discutée par les dictionnaires, une
        // confusion que seul le sens tranche. Jamais une « Faute » : au mieux « À vérifier ».
        public bool Doubtful;
        public string CheckerId = "";// l'origine : quel vérificateur l'a produit
        public string Word = "";     // le mot signalé TEL QU'AFFICHÉ (casse
                                     // d'origine) — clé des listes d'ignorés
        public SuggestionSource Suggests = SuggestionSource.Inline;
        // La plage LIÉE (29/09) : l'occurrence précédente d'une répétition —
        // l'éditeur l'éclaire quand on survole le signalement. -1 = aucune.
        public int RelatedParagraph = -1;
        public int RelatedStart;
        public int RelatedLength;

        public int End { get { return Start + Length; } }

        /// <summary>Copie de surface (batch 30) : le cache par CONTENU du
        /// pilote sert la même entrée à deux paragraphes identiques — chaque
        /// consommateur reçoit SA copie, sinon le ParagraphIndex reposé du
        /// second écraserait celui du premier. La liste de suggestions est
        /// partagée (jamais mutée après production).</summary>
        public Finding CloneForParagraph(int paragraphIndex)
        {
            return new Finding
            {
                ParagraphIndex = paragraphIndex,
                Start = Start,
                Length = Length,
                Category = Category,
                Severity = Severity,
                Message = Message,
                Detail = Detail,
                Suggestions = Suggestions,
                RuleId = RuleId,
                Level = Level,
                Doubtful = Doubtful,
                CheckerId = CheckerId,
                Word = Word,
                Suggests = Suggests,
                RelatedParagraph = RelatedParagraph,
                RelatedStart = RelatedStart,
                RelatedLength = RelatedLength
            };
        }
    }
}
